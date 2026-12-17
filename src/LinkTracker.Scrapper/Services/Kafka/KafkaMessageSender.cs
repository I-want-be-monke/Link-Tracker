using Confluent.Kafka;
using System.Text.Json;

namespace LinkTracker.Scrapper.Services.Kafka
{
    /// <summary>
    /// Реализация Kafka для асинхронной отправки сообщений
    /// </summary>
    public class KafkaMessageSender : IMessageSender, IAsyncDisposable
    {
        private readonly IProducer<string, string> _producer;
        private readonly string _topicName;
        private readonly ILogger<KafkaMessageSender> _logger;

        public KafkaMessageSender(
            IProducer<string, string> producer,
            string topicName,
            ILogger<KafkaMessageSender> logger)
        {
            _producer = producer ?? throw new ArgumentNullException(nameof(producer));
            _topicName = topicName ?? throw new ArgumentNullException(nameof(topicName));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<bool> SendUpdateMessageAsync(long chatId, LinkUpdateMessage message, CancellationToken cancellationToken)
        {
            if (chatId <= 0)
            {
                _logger.LogError("Некорректный chatId: {ChatId}", chatId);
                throw new ArgumentOutOfRangeException(nameof(chatId), "Chat ID должен быть положительным числом");
            }

            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            if (string.IsNullOrWhiteSpace(message.Url))
            {
                _logger.LogError("URL сообщения пуст или null");
                throw new ArgumentException("URL сообщения не может быть пустым", nameof(message));
            }

            using var scope = _logger.BeginScope(new Dictionary<string, object>
            {
                ["ChatId"] = chatId,
                ["Url"] = message.Url,
                ["UpdateType"] = message.UpdateType
            });

            try
            {
                _logger.LogInformation("Отправка уведомления об обновлении в Kafka топик: {TopicName}", _topicName);

                var kafkaMessage = new
                {
                    chatId = chatId,
                    url = message.Url,
                    description = FormatUpdateMessage(message),
                    updateType = message.UpdateType,
                    title = message.Title,
                    author = message.Author,
                    createdAt = message.CreatedAt,
                    preview = message.Preview
                };

                var messageJson = JsonSerializer.Serialize(kafkaMessage);
                var key = $"{chatId}_{Guid.NewGuid()}"; // Уникальный ключ для упорядочивания сообщений на чат

                var kafkaResult = await _producer.ProduceAsync(
                    _topicName,
                    new Message<string, string>
                    {
                        Key = key,
                        Value = messageJson,
                        Timestamp = new Timestamp(DateTimeOffset.UtcNow)
                    },
                    cancellationToken);

                if (kafkaResult.Status == PersistenceStatus.Persisted)
                {
                    _logger.LogInformation("Сообщение сохранено в Kafka с offset: {Offset}", kafkaResult.Offset);
                    return true;
                }
                else
                {
                    _logger.LogWarning("Ошибка при сохранении сообщения в Kafka. Статус: {Status}", kafkaResult.Status);
                    return false;
                }
            }
            catch (ProduceException<string, string> ex)
            {
                _logger.LogError(ex, "Ошибка продьюсера Kafka: {ErrorCode} - {Reason}",
                    ex.Error.Code, ex.Error.Reason);
                return false;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "Операция отправки сообщения в Kafka была отменена");
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Неожиданная ошибка при отправке сообщения в Kafka");
                return false;
            }
        }

        private string FormatUpdateMessage(LinkUpdateMessage message)
        {
            var lines = new List<string>
            {
                $"Обновление: {message.UpdateType}",
                $"URL: {message.Url}",
                $"{message.Title}",
                $"Автор: {message.Author}",
                $"Создано: {message.CreatedAt:O}",
                ""
            };

            if (!string.IsNullOrEmpty(message.Preview))
            {
                lines.Add("Превью:");
                lines.Add(message.Preview);
            }

            return string.Join("\n", lines);
        }

        public async ValueTask DisposeAsync()
        {
            if (_producer != null)
            {
                _producer.Flush(TimeSpan.FromSeconds(10));
                _producer.Dispose();
            }

            await Task.CompletedTask;
        }
    }
}
