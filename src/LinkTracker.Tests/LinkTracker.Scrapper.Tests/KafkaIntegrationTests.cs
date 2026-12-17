using Confluent.Kafka;
using LinkTracker.Scrapper.Configuration;
using LinkTracker.Scrapper.Services;
using LinkTracker.Scrapper.Services.Kafka;
using Microsoft.Extensions.Logging;
using Moq;
using System.Text.Json;

namespace LinkTracker.Tests.LinkTracker.Scrapper.Tests
{
    /// <summary>
    /// Тесты для Kafka интеграции в Scrapper
    /// </summary>
    public class KafkaIntegrationTests
    {
        private readonly Mock<ILogger<KafkaMessageSender>> _loggerMock;
        private readonly KafkaSettings _kafkaSettings;

        public KafkaIntegrationTests()
        {
            _loggerMock = new Mock<ILogger<KafkaMessageSender>>();
            _kafkaSettings = new KafkaSettings
            {
                BootstrapServers = "localhost:9092",
                TopicName = "test-link-updates",
                ConsumerGroupId = "test-group",
                OperationTimeoutMs = 30000,
                MaxRetries = 3,
                RetryBackoffMs = 100
            };
        }

        /// <summary>
        /// Тест создания Kafka продьюсера
        /// </summary>
        [Fact]
        public void KafkaProducerFactory_CreateProducer_ReturnsValidProducer()
        {
            // Act
            var producer = KafkaProducerFactory.CreateProducer(_kafkaSettings);

            // Assert
            Assert.NotNull(producer);

            // Cleanup
            producer?.Dispose();
        }

        /// <summary>
        /// Тест создания Kafka консьюмера
        /// </summary>
        [Fact]
        public void KafkaConsumerFactory_CreateConsumer_ReturnsValidConsumer()
        {
            // Act
            var consumer = KafkaConsumerFactory.CreateConsumer(_kafkaSettings);

            // Assert
            Assert.NotNull(consumer);

            // Cleanup
            consumer?.Dispose();
        }

        /// <summary>
        /// Тест отправки сообщения через KafkaMessageSender
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_SendUpdateMessageAsync_WithValidMessage_ShouldSucceed()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            var deliveryResult = new DeliveryResult<string, string>
            {
                Status = PersistenceStatus.Persisted,
                Offset = 0,
                Partition = 0
            };

            producerMock
                .Setup(p => p.ProduceAsync(It.IsAny<string>(), It.IsAny<Message<string, string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(deliveryResult);

            var sender = new KafkaMessageSender(producerMock.Object, _kafkaSettings.TopicName, _loggerMock.Object);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo",
                UpdateType = "NewIssue",
                Title = "Test Issue",
                Author = "testuser",
                CreatedAt = DateTime.UtcNow,
                Preview = "Test preview"
            };

            // Act
            var result = await sender.SendUpdateMessageAsync(123456, message, CancellationToken.None);

            // Assert
            Assert.True(result);
            producerMock.Verify(
                p => p.ProduceAsync(
                    It.Is<string>(topic => topic == _kafkaSettings.TopicName),
                    It.IsAny<Message<string, string>>(),
                    It.IsAny<CancellationToken>()),
                Times.Once);

            // Cleanup
            await sender.DisposeAsync();
        }

        /// <summary>
        /// Тест отправки с некорректным chatId
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_SendUpdateMessageAsync_WithInvalidChatId_ShouldThrow()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            var sender = new KafkaMessageSender(producerMock.Object, _kafkaSettings.TopicName, _loggerMock.Object);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo",
                UpdateType = "NewIssue"
            };

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => sender.SendUpdateMessageAsync(-1, message, CancellationToken.None));

            // Cleanup
            await sender.DisposeAsync();
        }

        /// <summary>
        /// Тест отправки с пустым URL
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_SendUpdateMessageAsync_WithEmptyUrl_ShouldThrow()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            var sender = new KafkaMessageSender(producerMock.Object, _kafkaSettings.TopicName, _loggerMock.Object);

            var message = new LinkUpdateMessage
            {
                Url = string.Empty,
                UpdateType = "NewIssue"
            };

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentException>(
                () => sender.SendUpdateMessageAsync(123456, message, CancellationToken.None));

            // Cleanup
            await sender.DisposeAsync();
        }

        /// <summary>
        /// Тест обработки ошибок Kafka
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_SendUpdateMessageAsync_WhenProducerThrows_ShouldReturnFalse()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            var exception = new ProduceException<string, string>(
                new Error(ErrorCode.Local_TimedOut, "Producer timed out"),
                null);

            producerMock
                .Setup(p => p.ProduceAsync(It.IsAny<string>(), It.IsAny<Message<string, string>>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(exception);

            var sender = new KafkaMessageSender(producerMock.Object, _kafkaSettings.TopicName, _loggerMock.Object);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo",
                UpdateType = "NewIssue"
            };

            // Act
            var result = await sender.SendUpdateMessageAsync(123456, message, CancellationToken.None);

            // Assert
            Assert.False(result);

            // Cleanup
            await sender.DisposeAsync();
        }

        /// <summary>
        /// Тест корректного форматирования сообщения JSON
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_SendUpdateMessageAsync_ShouldSerializeCorrectly()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            string? capturedJson = null;

            producerMock
                .Setup(p => p.ProduceAsync(It.IsAny<string>(), It.IsAny<Message<string, string>>(), It.IsAny<CancellationToken>()))
                .Callback<string, Message<string, string>, CancellationToken>((topic, msg, ct) =>
                {
                    capturedJson = msg.Value;
                })
                .ReturnsAsync(new DeliveryResult<string, string>
                {
                    Status = PersistenceStatus.Persisted,
                    Offset = 0,
                    Partition = 0
                });

            var sender = new KafkaMessageSender(producerMock.Object, _kafkaSettings.TopicName, _loggerMock.Object);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo",
                UpdateType = "NewIssue",
                Title = "Test Issue",
                Author = "testuser",
                CreatedAt = DateTime.UtcNow,
                Preview = "Test preview"
            };

            const long chatId = 123456;

            // Act
            var result = await sender.SendUpdateMessageAsync(chatId, message, CancellationToken.None);

            // Assert
            Assert.True(result);
            Assert.NotNull(capturedJson);

            var deserializedMessage = JsonSerializer.Deserialize<JsonElement>(capturedJson);
            Assert.Equal(chatId, deserializedMessage.GetProperty("chatId").GetInt64());
            Assert.Equal(message.Url, deserializedMessage.GetProperty("url").GetString());

            // Cleanup
            await sender.DisposeAsync();
        }
    }
}
