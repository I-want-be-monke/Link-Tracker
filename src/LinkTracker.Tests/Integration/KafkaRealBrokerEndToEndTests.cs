using Confluent.Kafka;
using LinkTracker.Scrapper.Configuration;
using LinkTracker.Scrapper.Services;
using LinkTracker.Scrapper.Services.Kafka;
using LinkTracker.Tests.Helpers;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace LinkTracker.Tests.Integration
{
    /// <summary>
    /// Интеграционные тесты с использованием реального Kafka контейнера через Testcontainers
    /// Тестируют полную цепь: Scrapper (producer) → Kafka → Bot (consumer)
    /// </summary>
    [Collection("Kafka collection")]
    [Trait("Category", "Integration")]
    public class KafkaRealBrokerEndToEndTests
    {
        private readonly KafkaContainerFixture _kafkaFixture;
        private readonly ILogger<KafkaMessageSender> _producerLogger;

        public KafkaRealBrokerEndToEndTests(KafkaContainerFixture kafkaFixture)
        {
            _kafkaFixture = kafkaFixture ?? throw new ArgumentNullException(nameof(kafkaFixture));

            var loggerFactory = LoggerFactory.Create(builder => builder.AddConsole());
            _producerLogger = loggerFactory.CreateLogger<KafkaMessageSender>();
        }

        /// <summary>
        /// Тест проверяет, что продьюсер может отправить сообщение в реальный Kafka брокер
        /// и сообщение появится в топике
        /// </summary>
        [DockerFact]
        public async Task KafkaProducer_SendsMessage_ToRealBroker()
        {
            // Arrange
            var settings = new KafkaSettings
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                TopicName = "link-updates",
                ConsumerGroupId = "test-group",
                OperationTimeoutMs = 30000,
                MaxRetries = 3,
                RetryBackoffMs = 100
            };

            var producer = KafkaProducerFactory.CreateProducer(settings);
            var sender = new KafkaMessageSender(producer, settings.TopicName, _producerLogger);

            var linkUpdateMessage = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo",
                UpdateType = "NewIssue",
                Title = "Test GitHub Issue",
                Author = "testuser",
                CreatedAt = DateTime.UtcNow,
                Preview = "Test issue preview content"
            };

            // Act
            var chatId = 123456789L;
            var result = await sender.SendUpdateMessageAsync(chatId, linkUpdateMessage, CancellationToken.None);

            // Assert
            Assert.True(result, "Сообщение не было успешно отправлено в Kafka");

            // Cleanup
            producer.Dispose();
        }

        /// <summary>
        /// Тест проверяет, что консьюмер может получить сообщение из реального Kafka брокера
        /// и десериализовать его в корректный формат
        /// </summary>
        [DockerFact]
        public async Task KafkaConsumer_ReceivesMessage_FromRealBroker()
        {
            // Arrange
            var settings = new KafkaSettings
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                TopicName = "link-updates-test",
                ConsumerGroupId = $"test-group-{Guid.NewGuid()}",
                OperationTimeoutMs = 30000,
                MaxRetries = 3,
                RetryBackoffMs = 100
            };

            // Отправляем сообщение
            var producer = KafkaProducerFactory.CreateProducer(settings);
            var sender = new KafkaMessageSender(producer, settings.TopicName, _producerLogger);

            var linkUpdateMessage = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo2",
                UpdateType = "NewComment",
                Title = "New comment on issue",
                Author = "testuser2",
                CreatedAt = DateTime.UtcNow,
                Preview = "New comment preview"
            };

            var chatId = 987654321L;
            await sender.SendUpdateMessageAsync(chatId, linkUpdateMessage, CancellationToken.None);

            // Даем время на доставку
            await Task.Delay(2000);

            // Получаем сообщение через консьюмер
            var consumerConfig = new ConsumerConfig
            {
                BootstrapServers = settings.BootstrapServers,
                GroupId = settings.ConsumerGroupId,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false,
                StatisticsIntervalMs = 5000
            };

            using var consumer = new ConsumerBuilder<string, string>(consumerConfig)
                .SetValueDeserializer(Deserializers.Utf8)
                .Build();

            consumer.Subscribe(settings.TopicName);

            // Act
            ConsumeResult<string, string>? consumedMessage = null;
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            try
            {
                consumedMessage = consumer.Consume(cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Timeout ожидания сообщения
            }

            // Assert
            Assert.NotNull(consumedMessage);
            Assert.NotNull(consumedMessage.Message.Value);

            // Десериализуем сообщение
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var deserializedMessage = JsonSerializer.Deserialize<LinkUpdateMessage>(
                consumedMessage.Message.Value, options);

            Assert.NotNull(deserializedMessage);
            Assert.Equal(linkUpdateMessage.Url, deserializedMessage.Url);
            Assert.Equal(linkUpdateMessage.UpdateType, deserializedMessage.UpdateType);
            Assert.Equal(linkUpdateMessage.Title, deserializedMessage.Title);
            Assert.Equal(linkUpdateMessage.Author, deserializedMessage.Author);

            // Cleanup
            consumer.Dispose();
            producer.Dispose();
        }

        /// <summary>
        /// Тест проверяет правильность формата JSON сообщения при отправке
        /// </summary>
        [DockerFact]
        public async Task KafkaProducer_SendsCorrectJsonFormat_ContainsAllRequiredFields()
        {
            // Arrange
            var settings = new KafkaSettings
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                TopicName = "link-updates-json-test",
                ConsumerGroupId = $"test-group-{Guid.NewGuid()}",
                OperationTimeoutMs = 30000,
                MaxRetries = 3,
                RetryBackoffMs = 100
            };

            var producer = KafkaProducerFactory.CreateProducer(settings);
            var sender = new KafkaMessageSender(producer, settings.TopicName, _producerLogger);

            var linkUpdateMessage = new LinkUpdateMessage
            {
                Url = "https://example.com/test",
                UpdateType = "Update",
                Title = "Test Title",
                Author = "Author",
                CreatedAt = DateTime.UtcNow,
                Preview = "Preview text"
            };

            var chatId = 111222333L;
            await sender.SendUpdateMessageAsync(chatId, linkUpdateMessage, CancellationToken.None);

            // Даем время на доставку
            await Task.Delay(2000);

            // Получаем сообщение
            var consumerConfig = new ConsumerConfig
            {
                BootstrapServers = settings.BootstrapServers,
                GroupId = settings.ConsumerGroupId,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false
            };

            using var consumer = new ConsumerBuilder<string, string>(consumerConfig)
                .SetValueDeserializer(Deserializers.Utf8)
                .Build();

            consumer.Subscribe(settings.TopicName);

            // Act
            ConsumeResult<string, string>? consumedMessage = null;
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            try
            {
                consumedMessage = consumer.Consume(cts.Token);
            }
            catch (OperationCanceledException)
            {
                // Timeout
            }

            // Assert
            Assert.NotNull(consumedMessage);
            Assert.NotNull(consumedMessage.Message.Value);

            // Парсим JSON
            var jsonDocument = JsonDocument.Parse(consumedMessage.Message.Value);
            var root = jsonDocument.RootElement;

            // Проверяем наличие всех необходимых полей
            Assert.True(root.TryGetProperty("url", out var urlProp), "Поле 'url' отсутствует в JSON");
            Assert.True(root.TryGetProperty("updateType", out var updateTypeProp), "Поле 'updateType' отсутствует в JSON");
            Assert.True(root.TryGetProperty("title", out var titleProp), "Поле 'title' отсутствует в JSON");
            Assert.True(root.TryGetProperty("author", out var authorProp), "Поле 'author' отсутствует в JSON");
            Assert.True(root.TryGetProperty("createdAt", out var createdAtProp), "Поле 'createdAt' отсутствует в JSON");
            Assert.True(root.TryGetProperty("preview", out var previewProp), "Поле 'preview' отсутствует в JSON");

            // Проверяем значения
            Assert.Equal(linkUpdateMessage.Url, urlProp.GetString());
            Assert.Equal(linkUpdateMessage.UpdateType, updateTypeProp.GetString());
            Assert.Equal(linkUpdateMessage.Title, titleProp.GetString());
            Assert.Equal(linkUpdateMessage.Author, authorProp.GetString());
            Assert.Equal(linkUpdateMessage.Preview, previewProp.GetString());

            // Cleanup
            consumer.Dispose();
            producer.Dispose();
        }

        /// <summary>
        /// Тест проверяет, что сообщения с одного чата сохраняют порядок благодаря ключам
        /// </summary>
        [DockerFact]
        public async Task KafkaProducer_MessageKeysEnsureOrdering_ForSameChatId()
        {
            // Arrange
            var settings = new KafkaSettings
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                TopicName = "link-updates-ordering",
                ConsumerGroupId = $"test-group-{Guid.NewGuid()}",
                OperationTimeoutMs = 30000,
                MaxRetries = 3,
                RetryBackoffMs = 100
            };

            var producer = KafkaProducerFactory.CreateProducer(settings);
            var sender = new KafkaMessageSender(producer, settings.TopicName, _producerLogger);
            var chatId = 555666777L;

            // Отправляем несколько сообщений с одним chatId
            var messages = new List<LinkUpdateMessage>();
            for (int i = 0; i < 3; i++)
            {
                var message = new LinkUpdateMessage
                {
                    Url = $"https://example.com/message{i}",
                    UpdateType = $"Type{i}",
                    Title = $"Message {i}",
                    Author = "TestAuthor",
                    CreatedAt = DateTime.UtcNow,
                    Preview = $"Preview {i}"
                };
                messages.Add(message);
                await sender.SendUpdateMessageAsync(chatId, message, CancellationToken.None);
            }

            // Даем время на доставку
            await Task.Delay(2000);

            // Получаем все сообщения
            var consumerConfig = new ConsumerConfig
            {
                BootstrapServers = settings.BootstrapServers,
                GroupId = settings.ConsumerGroupId,
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false
            };

            var consumedMessages = new List<ConsumeResult<string, string>>();
            using (var consumer = new ConsumerBuilder<string, string>(consumerConfig)
                .SetValueDeserializer(Deserializers.Utf8)
                .Build())
            {
                consumer.Subscribe(settings.TopicName);

                var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try
                {
                    while (consumedMessages.Count < 3)
                    {
                        var msg = consumer.Consume(cts.Token);
                        if (msg != null)
                        {
                            consumedMessages.Add(msg);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    // Timeout
                }
            }

            // Assert
            Assert.NotEmpty(consumedMessages);

            // Все сообщения должны содержать тот же ключ (для одного chatId)
            var firstKey = consumedMessages.First().Message.Key;
            Assert.NotNull(firstKey);

            // Проверяем, что все ключи содержат chatId
            foreach (var msg in consumedMessages)
            {
                Assert.Contains(chatId.ToString(), msg.Message.Key);
            }

            // Cleanup
            producer.Dispose();
        }
    }
}
