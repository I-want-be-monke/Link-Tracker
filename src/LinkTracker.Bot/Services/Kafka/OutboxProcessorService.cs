using Confluent.Kafka;
using LinkTracker.Bot.Data.Entities;
using LinkTracker.Bot.Repositories;

namespace LinkTracker.Bot.Services.Kafka
{
    /// <summary>
    /// Background Service для обработки событий из Transactional Outbox
    /// Гарантирует, что каждое событие будет отправлено в Kafka хотя бы один раз
    /// </summary>
    public class OutboxProcessorService : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly IProducer<string, string> _kafkaProducer;
        private readonly string _topicName;
        private readonly ILogger<OutboxProcessorService> _logger;
        private readonly int _processingIntervalSeconds;
        private readonly int _batchSize;

        public OutboxProcessorService(
            IServiceProvider serviceProvider,
            IProducer<string, string> kafkaProducer,
            string topicName,
            ILogger<OutboxProcessorService> logger,
            int processingIntervalSeconds = 5,
            int batchSize = 50)
        {
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
            _kafkaProducer = kafkaProducer ?? throw new ArgumentNullException(nameof(kafkaProducer));
            _topicName = topicName ?? throw new ArgumentNullException(nameof(topicName));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _processingIntervalSeconds = processingIntervalSeconds;
            _batchSize = batchSize;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation(
                "Запуск OutboxProcessorService. Интервал проверки: {IntervalSeconds}s, Размер батча: {BatchSize}",
                _processingIntervalSeconds, _batchSize);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessOutboxEventsAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    _logger.LogInformation("OutboxProcessorService был отменен");
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при обработке Outbox событий");
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(_processingIntervalSeconds), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            _logger.LogInformation("OutboxProcessorService остановлен");
        }

        private async Task ProcessOutboxEventsAsync(CancellationToken cancellationToken)
        {
            using (var scope = _serviceProvider.CreateScope())
            {
                var outboxRepository = scope.ServiceProvider.GetRequiredService<IOutboxEventRepository>();

                // Получаем события готовые к отправке
                var pendingEvents = await outboxRepository.GetPendingEventsAsync(_batchSize, cancellationToken);

                if (pendingEvents.Count == 0)
                {
                    return;
                }

                _logger.LogInformation(
                    "Обработка {Count} Outbox событий",
                    pendingEvents.Count);

                var tasks = pendingEvents.Select(async @event =>
                {
                    await ProcessSingleEventAsync(@event, outboxRepository, cancellationToken);
                }).ToList();

                await Task.WhenAll(tasks);

                // Очищаем старые успешно отправленные события
                var deletedCount = await outboxRepository.DeleteOldSentEventsAsync(
                    TimeSpan.FromDays(7), cancellationToken);

                if (deletedCount > 0)
                {
                    _logger.LogInformation(
                        "Удалено {Count} старых успешно отправленных Outbox событий",
                        deletedCount);
                }
            }
        }

        private async Task ProcessSingleEventAsync(
            OutboxEvent @event,
            IOutboxEventRepository outboxRepository,
            CancellationToken cancellationToken)
        {
            try
            {
                // Обновляем статус на InProgress
                await outboxRepository.UpdateStatusAsync(
                    @event.Id,
                    OutboxEventStatus.InProgress,
                    cancellationToken: cancellationToken);

                // Отправляем сообщение в Kafka
                var key = $"{@event.ChatId}_{@event.Id}";
                var messageResult = await _kafkaProducer.ProduceAsync(
                    _topicName,
                    new Message<string, string>
                    {
                        Key = key,
                        Value = @event.Payload,
                        Timestamp = new Timestamp(@event.CreatedAt)
                    },
                    cancellationToken);

                if (messageResult.Status == PersistenceStatus.Persisted)
                {
                    // Успешно отправлено в Kafka
                    await outboxRepository.UpdateStatusAsync(
                        @event.Id,
                        OutboxEventStatus.Sent,
                        messageResult.TopicPartitionOffset.ToString(),
                        cancellationToken);

                    _logger.LogInformation(
                        "Outbox событие успешно отправлено в Kafka: EventId={EventId}, KafkaOffset={Offset}",
                        @event.Id, messageResult.TopicPartitionOffset);
                }
                else
                {
                    throw new InvalidOperationException(
                        $"Ошибка при отправке в Kafka: {messageResult.Status}");
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Ошибка при обработке Outbox события: EventId={EventId}, RetryCount={RetryCount}/{MaxRetries}",
                    @event.Id, @event.RetryCount + 1, @event.MaxRetries);

                // Вычисляем следующее время повтора с экспоненциальной задержкой
                var nextRetryAt = CalculateNextRetryTime(@event.RetryCount);
                var newRetryCount = @event.RetryCount + 1;

                if (newRetryCount >= @event.MaxRetries)
                {
                    // Исчерпаны все попытки
                    await outboxRepository.UpdateStatusAsync(
                        @event.Id,
                        OutboxEventStatus.Failed,
                        cancellationToken: cancellationToken);

                    _logger.LogError(
                        "Исчерпаны все попытки отправки Outbox события: EventId={EventId}, MaxRetries={MaxRetries}",
                        @event.Id, @event.MaxRetries);
                }
                else
                {
                    // Планируем следующую попытку
                    await outboxRepository.UpdateRetryInfoAsync(
                        @event.Id,
                        ex.Message,
                        newRetryCount,
                        nextRetryAt,
                        cancellationToken);

                    _logger.LogInformation(
                        "Отложена следующая попытка отправки Outbox события: EventId={EventId}, NextRetryAt={NextRetryAt}",
                        @event.Id, nextRetryAt);
                }
            }
        }

        /// <summary>
        /// Вычисляет время следующей попытки с экспоненциальной задержкой
        /// </summary>
        private DateTime CalculateNextRetryTime(int retryCount)
        {
            // Exponential backoff: 1s, 2s, 4s, 8s, 16s (максимум 1 минута)
            var seconds = Math.Min(Math.Pow(2, retryCount), 60);
            return DateTime.UtcNow.AddSeconds(seconds);
        }
    }

    /// <summary>
    /// Extension методы для регистрации Outbox процессора
    /// </summary>
    public static class OutboxProcessorExtensions
    {
        public static IServiceCollection AddOutboxProcessor(
            this IServiceCollection services,
            int processingIntervalSeconds = 5,
            int batchSize = 50)
        {
            services.AddScoped<IOutboxEventRepository, OutboxEventRepository>();
            services.AddHostedService(sp =>
            {
                var kafkaProducer = sp.GetRequiredService<IProducer<string, string>>();
                var topicName = sp.GetRequiredService<IConfiguration>()["Kafka:TopicName"] ?? "link-updates";
                var logger = sp.GetRequiredService<ILogger<OutboxProcessorService>>();

                return new OutboxProcessorService(
                    sp,
                    kafkaProducer,
                    topicName,
                    logger,
                    processingIntervalSeconds,
                    batchSize);
            });

            return services;
        }
    }
}
