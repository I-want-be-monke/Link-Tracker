using Confluent.Kafka;

namespace LinkTracker.Bot.Services.Kafka
{
    /// <summary>
    /// Интерфейс для обработки сообщений в Dead Letter Queue
    /// </summary>
    public interface IDeadLetterQueueProducer
    {
        /// <summary>
        /// Отправляет сообщение в Dead Letter Queue с информацией об ошибке
        /// </summary>
        Task SendToDeadLetterQueueAsync(string originalMessage, string errorReason, int retryCount, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Реализация продьюсера для Dead Letter Queue
    /// </summary>
    public class DeadLetterQueueProducer : IDeadLetterQueueProducer
    {
        private readonly IProducer<string, string> _producer;
        private readonly DeadLetterQueueConfiguration _configuration;
        private readonly ILogger<DeadLetterQueueProducer> _logger;

        public DeadLetterQueueProducer(
            IProducer<string, string> producer,
            DeadLetterQueueConfiguration configuration,
            ILogger<DeadLetterQueueProducer> logger)
        {
            _producer = producer ?? throw new ArgumentNullException(nameof(producer));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task SendToDeadLetterQueueAsync(
            string originalMessage,
            string errorReason,
            int retryCount,
            CancellationToken cancellationToken)
        {
            try
            {
                var dlqMessage = new
                {
                    originalMessage,
                    errorReason,
                    retryCount,
                    timestamp = DateTime.UtcNow,
                    processingAttemptAt = DateTime.UtcNow.AddMinutes(_configuration.RetryMessageTtlMinutes)
                };

                var messageJson = System.Text.Json.JsonSerializer.Serialize(dlqMessage);
                var key = $"dlq_{Guid.NewGuid()}";

                var result = await _producer.ProduceAsync(
                    _configuration.TopicName,
                    new Confluent.Kafka.Message<string, string>
                    {
                        Key = key,
                        Value = messageJson,
                        Timestamp = new Confluent.Kafka.Timestamp(DateTimeOffset.UtcNow)
                    },
                    cancellationToken);

                if (result.Status == Confluent.Kafka.PersistenceStatus.Persisted)
                {
                    _logger.LogInformation(
                        "Сообщение отправлено в DLQ топик '{TopicName}' с причиной: {ErrorReason}",
                        _configuration.TopicName, errorReason);
                }
                else
                {
                    _logger.LogWarning(
                        "Ошибка при отправке сообщения в DLQ. Статус: {Status}",
                        result.Status);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Критическая ошибка при отправке сообщения в DLQ");
                throw;
            }
        }
    }
}
