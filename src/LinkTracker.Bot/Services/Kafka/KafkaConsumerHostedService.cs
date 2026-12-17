using Confluent.Kafka;
using LinkTracker.Bot.Models;
using System.Text.Json;

namespace LinkTracker.Bot.Services.Kafka
{
    /// <summary>
    /// Интерфейс консьюмера Kafka для получения уведомлений об обновлении ссылок
    /// </summary>
    public interface IKafkaConsumer : IHostedService
    {
    }

    /// <summary>
    /// Реализация hosted service для консьюмера Kafka с обработкой ошибок и DLQ поддержкой
    /// </summary>
    public class KafkaConsumerHostedService : IKafkaConsumer
    {
        private readonly IConsumer<string, string> _consumer;
        private readonly string _topicName;
        private readonly IUpdateNotificationService _notificationService;
        private readonly IDeadLetterQueueProducer? _dlqProducer;
        private readonly DeadLetterQueueConfiguration _dlqConfiguration;
        private readonly ILogger<KafkaConsumerHostedService> _logger;
        private CancellationTokenSource? _cancellationTokenSource;
        private Task? _consumerTask;

        /// <summary>
        /// Словарь для отслеживания количества попыток обработки для каждого сообщения
        /// </summary>
        private readonly Dictionary<string, int> _messageRetryCount = new();

        public KafkaConsumerHostedService(
            IConsumer<string, string> consumer,
            string topicName,
            IUpdateNotificationService notificationService,
            ILogger<KafkaConsumerHostedService> logger,
            IDeadLetterQueueProducer? dlqProducer = null,
            DeadLetterQueueConfiguration? dlqConfiguration = null)
        {
            _consumer = consumer ?? throw new ArgumentNullException(nameof(consumer));
            _topicName = topicName ?? throw new ArgumentNullException(nameof(topicName));
            _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _dlqProducer = dlqProducer;
            _dlqConfiguration = dlqConfiguration ?? new DeadLetterQueueConfiguration();
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Запуск консьюмера Kafka для топика: {TopicName}", _topicName);
            _logger.LogInformation("Конфигурация DLQ: Enabled={Enabled}, MaxRetries={MaxRetries}",
                _dlqConfiguration.Enabled, _dlqConfiguration.MaxRetries);

            _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _consumer.Subscribe(new[] { _topicName });

            _consumerTask = Task.Run(() => ConsumeMessagesAsync(_cancellationTokenSource.Token), _cancellationTokenSource.Token);

            return Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Остановка консьюмера Kafka");
            _cancellationTokenSource?.Cancel();

            if (_consumerTask != null)
            {
                try
                {
                    await _consumerTask;
                }
                catch (OperationCanceledException)
                {
                    _logger.LogInformation("Задача консьюмера была отменена");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при ожидании завершения задачи консьюмера");
                }
            }

            _consumer.Unsubscribe();
            _consumer.Dispose();
            _cancellationTokenSource?.Dispose();
        }

        private async Task ConsumeMessagesAsync(CancellationToken cancellationToken)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    try
                    {
                        var message = _consumer.Consume(cancellationToken);

                        if (message != null)
                        {
                            _logger.LogInformation("Получено сообщение из Kafka с ключом: {Key}, партиция: {Partition}, offset: {Offset}",
                                message.Message.Key, message.Partition, message.Offset);

                            await HandleMessageAsync(message, cancellationToken);
                        }
                    }
                    catch (ConsumeException ex)
                    {
                        _logger.LogError(ex, "Ошибка консьюмера: {ErrorCode} - {Reason}",
                            ex.Error.Code, ex.Error.Reason);
                    }
                    catch (OperationCanceledException)
                    {
                        _logger.LogInformation("Операция консьюмера отменена");
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Критическая ошибка в консьюмере Kafka");
            }
        }

        /// <summary>
        /// Обрабатывает сообщение с учетом типа ошибки и повторных попыток
        /// </summary>
        private async Task HandleMessageAsync(ConsumeResult<string, string> message, CancellationToken cancellationToken)
        {
            var messageKey = message.Message.Key;
            var messageContent = message.Message.Value;

            try
            {
                await ProcessMessageAsync(messageContent, cancellationToken);
                _consumer.Commit(message);
                _logger.LogInformation("Сообщение успешно обработано и закоммичено");

                // Очищаем счетчик повторов для этого сообщения
                _messageRetryCount.Remove(messageKey);
            }
            catch (MessageProcessingException ex) when (ex.ErrorType == MessageProcessingErrorType.DeserializationError)
            {
                _logger.LogError(ex, "Ошибка десериализации сообщения. Отправляем в DLQ без повторных попыток");
                _consumer.Commit(message);
                await SendToDeadLetterQueueAsync(messageContent, ex.Message, 0, cancellationToken);
                _messageRetryCount.Remove(messageKey);
            }
            catch (MessageProcessingException ex) when (ex.ErrorType == MessageProcessingErrorType.ValidationError)
            {
                _logger.LogError(ex, "Ошибка валидации сообщения. Отправляем в DLQ без повторных попыток");
                _consumer.Commit(message);
                await SendToDeadLetterQueueAsync(messageContent, ex.Message, 0, cancellationToken);
                _messageRetryCount.Remove(messageKey);
            }
            catch (MessageProcessingException ex) when (ex.ErrorType == MessageProcessingErrorType.ProcessingError)
            {
                // Это ошибка бизнес-логики - пытаемся повторить
                await HandleProcessingErrorAsync(message, messageKey, messageContent, ex, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при обработке сообщения");
                await HandleProcessingErrorAsync(message, messageKey, messageContent,
                    new MessageProcessingException(MessageProcessingErrorType.ProcessingError, ex.Message, null, ex),
                    cancellationToken);
            }
        }

        /// <summary>
        /// Обрабатывает ошибку обработки с повторными попытками
        /// </summary>
        private async Task HandleProcessingErrorAsync(
            ConsumeResult<string, string> message,
            string messageKey,
            string messageContent,
            MessageProcessingException ex,
            CancellationToken cancellationToken)
        {
            // Получаем текущее количество попыток
            if (!_messageRetryCount.ContainsKey(messageKey))
            {
                _messageRetryCount[messageKey] = 0;
            }

            _messageRetryCount[messageKey]++;
            var currentRetryCount = _messageRetryCount[messageKey];

            _logger.LogWarning(ex,
                "Ошибка обработки сообщения. Попытка {CurrentRetry} из {MaxRetries}",
                currentRetryCount, _dlqConfiguration.MaxRetries);

            if (currentRetryCount >= _dlqConfiguration.MaxRetries)
            {
                _logger.LogError(
                    "Исчерпаны все повторные попытки ({MaxRetries}). Отправляем сообщение в DLQ",
                    _dlqConfiguration.MaxRetries);

                _consumer.Commit(message);
                await SendToDeadLetterQueueAsync(messageContent, ex.Message, currentRetryCount, cancellationToken);
                _messageRetryCount.Remove(messageKey);
            }
            else
            {
                // Не коммитим offset и не удаляем из словаря - сообщение будет переобработано
                _logger.LogInformation(
                    "Ожидание {DelayMs}ms перед повторной попыткой обработки сообщения",
                    _dlqConfiguration.RetryBackoffMs);

                await Task.Delay(_dlqConfiguration.RetryBackoffMs, cancellationToken);
            }
        }

        /// <summary>
        /// Отправляет сообщение в Dead Letter Queue
        /// </summary>
        private async Task SendToDeadLetterQueueAsync(
            string messageContent,
            string errorReason,
            int retryCount,
            CancellationToken cancellationToken)
        {
            if (_dlqConfiguration.Enabled && _dlqProducer != null)
            {
                try
                {
                    await _dlqProducer.SendToDeadLetterQueueAsync(
                        messageContent,
                        errorReason,
                        retryCount,
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при отправке сообщения в DLQ");
                }
            }
        }

        private async Task ProcessMessageAsync(string messageJson, CancellationToken cancellationToken)
        {
            // Валидация на null
            if (string.IsNullOrWhiteSpace(messageJson))
            {
                throw new MessageProcessingException(
                    MessageProcessingErrorType.ValidationError,
                    "Сообщение пусто или содержит только пробелы",
                    messageJson);
            }

            try
            {
                // Попытка десериализации
                var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                var notification = JsonSerializer.Deserialize<LinkUpdateNotification>(messageJson, options);

                if (notification == null)
                {
                    throw new MessageProcessingException(
                        MessageProcessingErrorType.DeserializationError,
                        "Результат десериализации вернул null",
                        messageJson);
                }

                // Валидация данных
                ValidateNotification(notification, messageJson);

                _logger.LogInformation("Обработка уведомления для чата: {ChatId}, URL: {Url}",
                    notification.ChatId, notification.Url);

                var updateDto = new LinkUpdateDto
                {
                    ChatId = notification.ChatId,
                    Url = notification.Url,
                    Description = notification.Description
                };

                await _notificationService.NotifyUserAsync(updateDto, cancellationToken);

                _logger.LogInformation("Уведомление успешно обработано");
            }
            catch (JsonException ex)
            {
                throw new MessageProcessingException(
                    MessageProcessingErrorType.DeserializationError,
                    $"Ошибка десериализации JSON: {ex.Message}",
                    messageJson,
                    ex);
            }
            catch (MessageProcessingException)
            {
                // Пробрасываем наши исключения дальше
                throw;
            }
            catch (Exception ex)
            {
                throw new MessageProcessingException(
                    MessageProcessingErrorType.ProcessingError,
                    $"Ошибка при обработке уведомления: {ex.Message}",
                    messageJson,
                    ex);
            }
        }

        /// <summary>
        /// Валидирует данные уведомления
        /// </summary>
        private static void ValidateNotification(LinkUpdateNotification notification, string originalMessage)
        {
            if (notification.ChatId <= 0)
            {
                throw new MessageProcessingException(
                    MessageProcessingErrorType.ValidationError,
                    $"Некорректное значение ChatId: {notification.ChatId}. Должно быть положительным числом",
                    originalMessage);
            }

            if (string.IsNullOrWhiteSpace(notification.Url))
            {
                throw new MessageProcessingException(
                    MessageProcessingErrorType.ValidationError,
                    "URL в сообщении пуст или содержит только пробелы",
                    originalMessage);
            }

            if (notification.Url.Length > 2048)
            {
                throw new MessageProcessingException(
                    MessageProcessingErrorType.ValidationError,
                    $"URL слишком длинный: {notification.Url.Length} символов (максимум 2048)",
                    originalMessage);
            }
        }
    }

    /// <summary>
    /// DTO для получения уведомлений об обновлении ссылок из Kafka
    /// </summary>
    public class LinkUpdateNotification
    {
        public long ChatId { get; set; }
        public string Url { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? UpdateType { get; set; }
        public string? Title { get; set; }
        public string? Author { get; set; }
        public DateTime? CreatedAt { get; set; }
        public string? Preview { get; set; }
    }
}
