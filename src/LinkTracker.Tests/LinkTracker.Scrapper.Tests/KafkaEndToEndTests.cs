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
    /// Интеграционные тесты для цепи Scrapper → Kafka → Bot
    /// </summary>
    public class KafkaEndToEndTests
    {
        private readonly Mock<ILogger<KafkaMessageSender>> _producerLoggerMock;

        public KafkaEndToEndTests()
        {
            _producerLoggerMock = new Mock<ILogger<KafkaMessageSender>>();
        }

        /// <summary>
        /// Тест: Продьюсер отправляет валидное сообщение в Kafka
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_SendsValidMessage_ToKafka()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            var settings = new KafkaSettings
            {
                BootstrapServers = "localhost:9092",
                TopicName = "link-updates",
                ConsumerGroupId = "test-group"
            };

            var deliveryResult = new DeliveryResult<string, string>
            {
                Status = PersistenceStatus.Persisted,
                Offset = 0,
                Partition = 0,
                Topic = settings.TopicName
            };

            producerMock
                .Setup(p => p.ProduceAsync(
                    It.IsAny<string>(),
                    It.IsAny<Message<string, string>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(deliveryResult);

            var sender = new KafkaMessageSender(
                producerMock.Object,
                settings.TopicName,
                _producerLoggerMock.Object);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo",
                UpdateType = "NewIssue",
                Title = "Test Issue",
                Author = "testuser",
                CreatedAt = DateTime.UtcNow,
                Preview = "Test preview content"
            };

            // Act
            var result = await sender.SendUpdateMessageAsync(123456, message, CancellationToken.None);

            // Assert
            Assert.True(result);
            producerMock.Verify(
                p => p.ProduceAsync(
                    It.Is<string>(t => t == settings.TopicName),
                    It.IsAny<Message<string, string>>(),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        /// <summary>
        /// Тест: Продьюсер отправляет сообщение с правильным JSON форматом
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_SendsMessageInCorrectJsonFormat()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            var settings = new KafkaSettings
            {
                BootstrapServers = "localhost:9092",
                TopicName = "link-updates"
            };

            Message<string, string>? capturedMessage = null;

            var deliveryResult = new DeliveryResult<string, string>
            {
                Status = PersistenceStatus.Persisted,
                Offset = 0,
                Partition = 0
            };

            producerMock
                .Setup(p => p.ProduceAsync(
                    It.IsAny<string>(),
                    It.IsAny<Message<string, string>>(),
                    It.IsAny<CancellationToken>()))
                .Callback<string, Message<string, string>, CancellationToken>(
                    (topic, msg, ct) => { capturedMessage = msg; })
                .ReturnsAsync(deliveryResult);

            var sender = new KafkaMessageSender(
                producerMock.Object,
                settings.TopicName,
                _producerLoggerMock.Object);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo",
                UpdateType = "NewIssue",
                Title = "New Issue Title",
                Author = "author123",
                CreatedAt = DateTime.UtcNow,
                Preview = "Issue description preview"
            };

            // Act
            await sender.SendUpdateMessageAsync(999, message, CancellationToken.None);

            // Assert
            Assert.NotNull(capturedMessage);
            var jsonDoc = JsonDocument.Parse(capturedMessage.Value);
            var root = jsonDoc.RootElement;

            Assert.Equal(999, root.GetProperty("chatId").GetInt64());
            Assert.Equal("https://github.com/test/repo", root.GetProperty("url").GetString());
            Assert.Equal("NewIssue", root.GetProperty("updateType").GetString());
            Assert.Equal("New Issue Title", root.GetProperty("title").GetString());
            Assert.Equal("author123", root.GetProperty("author").GetString());
        }

        /// <summary>
        /// Тест: Продьюсер обрабатывает ошибку при отправке
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_HandleProduceException_ReturnsFalse()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            var settings = new KafkaSettings
            {
                BootstrapServers = "localhost:9092",
                TopicName = "link-updates"
            };

            producerMock
                .Setup(p => p.ProduceAsync(
                    It.IsAny<string>(),
                    It.IsAny<Message<string, string>>(),
                    It.IsAny<CancellationToken>()))
                .ThrowsAsync(new ProduceException<string, string>(
                    new Error(ErrorCode.BrokerNotAvailable, "Broker not available"),
                    null));

            var sender = new KafkaMessageSender(
                producerMock.Object,
                settings.TopicName,
                _producerLoggerMock.Object);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo",
                UpdateType = "NewIssue",
                Title = "Test",
                Author = "test",
                CreatedAt = DateTime.UtcNow,
                Preview = "Test"
            };

            // Act
            var result = await sender.SendUpdateMessageAsync(123, message, CancellationToken.None);

            // Assert
            Assert.False(result);
        }

        /// <summary>
        /// Тест: Продьюсер валидирует данные перед отправкой
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_ValidatesMessageBeforeSending()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            var settings = new KafkaSettings
            {
                BootstrapServers = "localhost:9092",
                TopicName = "link-updates"
            };

            var sender = new KafkaMessageSender(
                producerMock.Object,
                settings.TopicName,
                _producerLoggerMock.Object);

            var messageWithEmptyUrl = new LinkUpdateMessage
            {
                Url = "",
                UpdateType = "NewIssue",
                Title = "Test",
                Author = "test",
                CreatedAt = DateTime.UtcNow,
                Preview = "Test"
            };

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentException>(
                () => sender.SendUpdateMessageAsync(123, messageWithEmptyUrl, CancellationToken.None));

            // Verify that ProduceAsync was never called
            producerMock.Verify(
                p => p.ProduceAsync(
                    It.IsAny<string>(),
                    It.IsAny<Message<string, string>>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        /// <summary>
        /// Тест: Продьюсер отклоняет отрицательные ChatId
        /// </summary>
        [Fact]
        public async Task KafkaMessageSender_RejectsNegativeChatId()
        {
            // Arrange
            var producerMock = new Mock<IProducer<string, string>>();
            var settings = new KafkaSettings
            {
                BootstrapServers = "localhost:9092",
                TopicName = "link-updates"
            };

            var sender = new KafkaMessageSender(
                producerMock.Object,
                settings.TopicName,
                _producerLoggerMock.Object);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/test/repo",
                UpdateType = "NewIssue",
                Title = "Test",
                Author = "test",
                CreatedAt = DateTime.UtcNow,
                Preview = "Test"
            };

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => sender.SendUpdateMessageAsync(-123, message, CancellationToken.None));
        }
    }
}
