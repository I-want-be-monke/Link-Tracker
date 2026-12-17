using Confluent.Kafka;
using LinkTracker.Bot.Models;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Kafka;
using Microsoft.Extensions.Logging;
using Moq;
using System.Text.Json;

namespace LinkTracker.Tests.LinkTracker.Bot.Tests
{
    /// <summary>
    /// Тесты для Kafka консьюмера в Bot с поддержкой обработки ошибок и DLQ
    /// </summary>
    public class KafkaConsumerHostedServiceTests
    {
        private readonly Mock<IConsumer<string, string>> _consumerMock;
        private readonly Mock<IUpdateNotificationService> _notificationServiceMock;
        private readonly Mock<IDeadLetterQueueProducer> _dlqProducerMock;
        private readonly Mock<ILogger<KafkaConsumerHostedService>> _loggerMock;

        public KafkaConsumerHostedServiceTests()
        {
            _consumerMock = new Mock<IConsumer<string, string>>();
            _notificationServiceMock = new Mock<IUpdateNotificationService>();
            _dlqProducerMock = new Mock<IDeadLetterQueueProducer>();
            _loggerMock = new Mock<ILogger<KafkaConsumerHostedService>>();
        }

        /// <summary>
        /// Тест инициализации консьюмера
        /// </summary>
        [Fact]
        public async Task KafkaConsumerHostedService_StartAsync_SubscribesToTopic()
        {
            // Arrange
            var topicName = "link-updates";
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

            _consumerMock
                .Setup(c => c.Subscribe(It.IsAny<IEnumerable<string>>()))
                .Verifiable();

            _consumerMock
                .SetupSequence(c => c.Consume(It.IsAny<CancellationToken>()))
                .Returns(() =>
                {
                    return null!;
                });

            _consumerMock
                .Setup(c => c.Unsubscribe());

            _consumerMock
                .Setup(c => c.Dispose());

            var service = new KafkaConsumerHostedService(
                _consumerMock.Object,
                topicName,
                _notificationServiceMock.Object,
                _loggerMock.Object);

            // Act
            await service.StartAsync(cts.Token);
            cts.Cancel();
            await Task.Delay(100);

            // Assert
            _consumerMock.Verify(c => c.Subscribe(It.IsAny<IEnumerable<string>>()), Times.Once);

            // Cleanup
            await service.StopAsync(CancellationToken.None);
        }

        /// <summary>
        /// Тест остановки консьюмера
        /// </summary>
        [Fact]
        public async Task KafkaConsumerHostedService_StopAsync_UnsubscribesAndDisposes()
        {
            // Arrange
            var topicName = "link-updates";
            var cts = new CancellationTokenSource();

            _consumerMock
                .Setup(c => c.Subscribe(It.IsAny<IEnumerable<string>>()))
                .Verifiable();

            _consumerMock
                .Setup(c => c.Consume(It.IsAny<CancellationToken>()))
                .Returns(() =>
                {
                    return null!;
                });

            _consumerMock
                .Setup(c => c.Unsubscribe())
                .Verifiable();

            _consumerMock
                .Setup(c => c.Dispose())
                .Verifiable();

            var service = new KafkaConsumerHostedService(
                _consumerMock.Object,
                topicName,
                _notificationServiceMock.Object,
                _loggerMock.Object);

            await service.StartAsync(cts.Token);
            await Task.Delay(50);

            // Act
            cts.Cancel();
            await Task.Delay(100);
            await service.StopAsync(CancellationToken.None);

            // Assert
            _consumerMock.Verify(c => c.Unsubscribe(), Times.Once);
            _consumerMock.Verify(c => c.Dispose(), Times.Once);
        }

        /// <summary>
        /// Тест обработки валидного сообщения
        /// </summary>
        [Fact]
        public async Task KafkaConsumerHostedService_ProcessValidMessage_CommitsOffset()
        {
            // Arrange
            var topicName = "link-updates";
            var validMessage = new { chatId = 123, url = "https://github.com/test/repo", description = "Test" };
            var messageJson = JsonSerializer.Serialize(validMessage);

            var consumerResult = new ConsumeResult<string, string>
            {
                Message = new Message<string, string> { Key = "key1", Value = messageJson },
                Partition = 0,
                Offset = 0
            };

            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            var messageProcessed = false;

            _consumerMock
                .Setup(c => c.Subscribe(It.IsAny<IEnumerable<string>>()))
                .Verifiable();

            _consumerMock
                .SetupSequence(c => c.Consume(It.IsAny<CancellationToken>()))
                .Returns(consumerResult)
                .Returns(() => null!);

            _consumerMock
                .Setup(c => c.Commit(It.IsAny<ConsumeResult<string, string>>()))
                .Callback(() =>
                {
                    messageProcessed = true;
                    cts.Cancel(); // Отменяем цикл после первой обработки
                })
                .Verifiable();

            _notificationServiceMock
                .Setup(ns => ns.NotifyUserAsync(It.IsAny<LinkUpdateDto>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = new KafkaConsumerHostedService(
                _consumerMock.Object,
                topicName,
                _notificationServiceMock.Object,
                _loggerMock.Object);

            // Act
            await service.StartAsync(cts.Token);
            await Task.Delay(200);
            await service.StopAsync(CancellationToken.None);

            // Assert
            _consumerMock.Verify(c => c.Commit(It.IsAny<ConsumeResult<string, string>>()), Times.Once);
            _notificationServiceMock.Verify(ns => ns.NotifyUserAsync(It.IsAny<LinkUpdateDto>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.True(messageProcessed, "Message should have been processed");
        }

        /// <summary>
        /// Тест обработки сообщения с ошибкой десериализации
        /// </summary>
        [Fact]
        public async Task KafkaConsumerHostedService_InvalidJsonMessage_SendsToDLQWithoutRetry()
        {
            // Arrange
            var topicName = "link-updates";
            var invalidJson = "{invalid json}";

            var consumerResult = new ConsumeResult<string, string>
            {
                Message = new Message<string, string> { Key = "key1", Value = invalidJson },
                Partition = 0,
                Offset = 0
            };

            var dlqConfig = new DeadLetterQueueConfiguration { Enabled = true };
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

            _consumerMock
                .Setup(c => c.Subscribe(It.IsAny<IEnumerable<string>>()))
                .Verifiable();

            _consumerMock
                .SetupSequence(c => c.Consume(It.IsAny<CancellationToken>()))
                .Returns(consumerResult)      // Первый вызов - возвращаем ошибочное сообщение
                .Returns(() => null!);          // Все остальные вызовы - null

            _consumerMock
                .Setup(c => c.Commit(It.IsAny<ConsumeResult<string, string>>()))
                .Callback(() =>
                {
                    cts.Cancel(); // Отменяем цикл после обработки
                })
                .Verifiable();

            _dlqProducerMock
                .Setup(dlq => dlq.SendToDeadLetterQueueAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = new KafkaConsumerHostedService(
                _consumerMock.Object,
                topicName,
                _notificationServiceMock.Object,
                _loggerMock.Object,
                _dlqProducerMock.Object,
                dlqConfig);

            // Act
            await service.StartAsync(cts.Token);
            await Task.Delay(200);
            await service.StopAsync(CancellationToken.None);

            // Assert
            _consumerMock.Verify(c => c.Commit(It.IsAny<ConsumeResult<string, string>>()), Times.Once);
            _dlqProducerMock.Verify(
                dlq => dlq.SendToDeadLetterQueueAsync(It.IsAny<string>(), It.IsAny<string>(), 0, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        /// <summary>
        /// Тест обработки сообщения с ошибкой валидации (пустой URL)
        /// </summary>
        [Fact]
        public async Task KafkaConsumerHostedService_InvalidMessageData_SendsToDLQWithoutRetry()
        {
            // Arrange
            var topicName = "link-updates";
            var invalidMessage = new { chatId = -123, url = "", description = "Test" };
            var messageJson = JsonSerializer.Serialize(invalidMessage);

            var consumerResult = new ConsumeResult<string, string>
            {
                Message = new Message<string, string> { Key = "key1", Value = messageJson },
                Partition = 0,
                Offset = 0
            };

            var dlqConfig = new DeadLetterQueueConfiguration { Enabled = true };
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

            _consumerMock
                .Setup(c => c.Subscribe(It.IsAny<IEnumerable<string>>()))
                .Verifiable();

            _consumerMock
                .SetupSequence(c => c.Consume(It.IsAny<CancellationToken>()))
                .Returns(consumerResult)      // Первый вызов - возвращаем ошибочное сообщение
                .Returns(() => null!);          // Все остальные вызовы - null

            _consumerMock
                .Setup(c => c.Commit(It.IsAny<ConsumeResult<string, string>>()))
                .Callback(() =>
                {
                    cts.Cancel(); // Отменяем цикл после обработки
                })
                .Verifiable();

            _dlqProducerMock
                .Setup(dlq => dlq.SendToDeadLetterQueueAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = new KafkaConsumerHostedService(
                _consumerMock.Object,
                topicName,
                _notificationServiceMock.Object,
                _loggerMock.Object,
                _dlqProducerMock.Object,
                dlqConfig);

            // Act
            await service.StartAsync(cts.Token);
            await Task.Delay(200);
            await service.StopAsync(CancellationToken.None);

            // Assert
            _consumerMock.Verify(c => c.Commit(It.IsAny<ConsumeResult<string, string>>()), Times.Once);
            _dlqProducerMock.Verify(
                dlq => dlq.SendToDeadLetterQueueAsync(
                    It.IsAny<string>(),
                    It.Is<string>(msg => msg.Contains("Некорректное значение")),
                    0,
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }
    }
}
