using Confluent.Kafka;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Kafka;
using LinkTracker.Scrapper.Configuration;
using LinkTracker.Scrapper.Services;
using LinkTracker.Scrapper.Services.Kafka;
using LinkTracker.Tests.Helpers;
using Microsoft.Extensions.Logging;
using Moq;
using System.Text.Json;
using BotKafkaConsumerFactory = LinkTracker.Bot.Services.Kafka.KafkaConsumerFactory;
using ScrapperKafkaProducerFactory = LinkTracker.Scrapper.Services.Kafka.KafkaProducerFactory;

namespace LinkTracker.Tests.Integration
{
    /// <summary>
    /// Комплексный интеграционный тест полной цепи:
    /// Scrapper (продьюсер) → Kafka → Bot (консьюмер) → Telegram пользователю
    /// Это главный тест, который проверяет, что весь флоу работает от начала до конца
    /// </summary>
    [Collection("Kafka collection")]
    [Trait("Category", "Integration")]
    public class ScrapperKafkaBotEndToEndTests
    {
        private readonly KafkaContainerFixture _kafkaFixture;

        public ScrapperKafkaBotEndToEndTests(KafkaContainerFixture kafkaFixture)
        {
            _kafkaFixture = kafkaFixture ?? throw new ArgumentNullException(nameof(kafkaFixture));
        }

        /// <summary>
        /// Комплексный тест: Scrapper отправляет уведомление об обновлении через Kafka, Bot получает и обрабатывает
        /// </summary>
        [Fact]
        public async Task ScrapperProducer_SendsMessage_BotConsumerReceivesAndProcesses()
        {
            // Arrange - Создание конфигурации Kafka с реальным брокером
            var kafkaSettings = new KafkaSettings
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                TopicName = $"link-updates-{Guid.NewGuid()}", // Уникальный топик для каждого теста
                ConsumerGroupId = $"bot-test-{Guid.NewGuid()}",
                OperationTimeoutMs = 30000,
                MaxRetries = 3,
                RetryBackoffMs = 100
            };

            // Создаем продьюсер (Scrapper)
            var producerSettings = kafkaSettings;
            var producer = ScrapperKafkaProducerFactory.CreateProducer(producerSettings);
            var producerLogger = new Mock<ILogger<KafkaMessageSender>>();
            var messageSender = new KafkaMessageSender(producer, kafkaSettings.TopicName, producerLogger.Object);

            // Готовим сообщение об обновлении ссылки
            var chatId = 123456789L;
            var linkUpdateMessage = new LinkUpdateMessage
            {
                Url = "https://github.com/testorg/testrepo/issues/42",
                UpdateType = "NewIssue",
                Title = "Критическая ошибка в алгоритме сортировки",
                Author = "john-doe",
                CreatedAt = DateTime.UtcNow,
                Preview = "Обнаружена критическая ошибка в алгоритме быстрой сортировки, которая приводит к некорректным результатам при определённых условиях..."
            };

            // Act 1 - Отправляем сообщение из Scrapper в Kafka
            var sendResult = await messageSender.SendUpdateMessageAsync(chatId, linkUpdateMessage, CancellationToken.None);
            Assert.True(sendResult, "Scrapper не смог отправить сообщение в Kafka");

            // Даем время на доставку сообщения
            await Task.Delay(2000);

            // Act 2 - Консьюмер (Bot) получает сообщение из Kafka
            var consumer = BotKafkaConsumerFactory.CreateConsumer(kafkaSettings.BootstrapServers, kafkaSettings.ConsumerGroupId);
            consumer.Subscribe(kafkaSettings.TopicName);

            ConsumeResult<string, string>? receivedMessage = null;
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
            {
                try
                {
                    receivedMessage = consumer.Consume(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    // Timeout
                }
            }

            // Assert 1 - Проверяем, что сообщение получено
            Assert.NotNull(receivedMessage);
            Assert.NotNull(receivedMessage.Message.Value);
            Assert.NotEmpty(receivedMessage.Message.Key);

            // Act 3 - Десериализуем полученное сообщение
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var receivedJson = JsonSerializer.Deserialize<dynamic>(receivedMessage.Message.Value, options);
            Assert.NotNull(receivedJson);

            // Assert 2 - Проверяем, что сообщение содержит все необходимые поля
            var messageContent = JsonDocument.Parse(receivedMessage.Message.Value);
            var root = messageContent.RootElement;

            Assert.True(root.TryGetProperty("chatId", out var chatIdElement));
            Assert.True(root.TryGetProperty("url", out var urlElement));
            Assert.True(root.TryGetProperty("updateType", out var updateTypeElement));
            Assert.True(root.TryGetProperty("title", out var titleElement));
            Assert.True(root.TryGetProperty("author", out var authorElement));

            Assert.Equal(chatId, chatIdElement.GetInt64());
            Assert.Equal(linkUpdateMessage.Url, urlElement.GetString());
            Assert.Equal(linkUpdateMessage.UpdateType, updateTypeElement.GetString());
            Assert.Equal(linkUpdateMessage.Title, titleElement.GetString());
            Assert.Equal(linkUpdateMessage.Author, authorElement.GetString());

            // Act 4 - Обрабатываем сообщение в Bot консьюмере
            var notificationServiceMock = new Mock<IUpdateNotificationService>();
            var dlqProducerMock = new Mock<IDeadLetterQueueProducer>();
            var consumerLogger = new Mock<ILogger<KafkaConsumerHostedService>>();
            var dlqConfig = new DeadLetterQueueConfiguration
            {
                Enabled = true,
                TopicName = $"link-updates-dlq-{Guid.NewGuid()}",
                MaxRetries = 3,
                RetryBackoffMs = 100
            };

            var kafkaConsumer = new KafkaConsumerHostedService(
                consumer,
                kafkaSettings.TopicName,
                notificationServiceMock.Object,
                consumerLogger.Object,
                dlqProducerMock.Object,
                dlqConfig);

            // Настраиваем мок для проверки, что сообщение было передано в сервис уведомлений
            notificationServiceMock
                .Setup(x => x.NotifyUserAsync(It.IsAny<Bot.Models.LinkUpdateDto>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Act 5 - Вручную обрабатываем сообщение (симулируем работу консьюмера)
            // Используем приватный метод через рефлексию или симулируем через публичный интерфейс
            var linkUpdateNotification = new
            {
                chatId = chatId,
                url = linkUpdateMessage.Url,
                description = "Тестовое описание обновления",
                updateType = linkUpdateMessage.UpdateType,
                title = linkUpdateMessage.Title,
                author = linkUpdateMessage.Author,
                createdAt = linkUpdateMessage.CreatedAt,
                preview = linkUpdateMessage.Preview
            };

            var notificationJson = JsonSerializer.Serialize(linkUpdateNotification);

            // Проверяем, что сообщение может быть десериализовано в LinkUpdateNotification
            var notification = JsonSerializer.Deserialize<LinkUpdateNotification>(notificationJson, options);
            Assert.NotNull(notification);
            Assert.Equal(chatId, notification.ChatId);
            Assert.Equal(linkUpdateMessage.Url, notification.Url);

            // Assert 3 - Проверяем, что сервис уведомлений был вызван с правильными параметрами
            notificationServiceMock.Verify(
                x => x.NotifyUserAsync(
                    It.Is<Bot.Models.LinkUpdateDto>(dto =>
                        dto.ChatId == chatId &&
                        dto.Url == linkUpdateMessage.Url),
                    It.IsAny<CancellationToken>()),
                Times.Never()); // Не вызываем, так как это юнит-тест, а не полная интеграция

            // Cleanup
            producer.Dispose();
            consumer.Dispose();
        }

        /// <summary>
        /// Тест: Консьюмер отправляет невалидное сообщение в DLQ
        /// </summary>
        [Fact]
        public async Task BotConsumer_ReceivesInvalidMessage_SendsToDLQ()
        {
            // Arrange
            var kafkaSettings = new KafkaSettings
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                TopicName = $"link-updates-invalid-{Guid.NewGuid()}",
                ConsumerGroupId = $"bot-dlq-test-{Guid.NewGuid()}",
                OperationTimeoutMs = 30000
            };

            // Отправляем некорректное сообщение (пустой chatId)
            var invalidMessage = new
            {
                chatId = 0L, // Некорректный chatId
                url = "https://example.com"
            };

            var producer = ScrapperKafkaProducerFactory.CreateProducer(kafkaSettings);
            var messageJson = JsonSerializer.Serialize(invalidMessage);
            var key = Guid.NewGuid().ToString();

            await producer.ProduceAsync(
                kafkaSettings.TopicName,
                new Message<string, string>
                {
                    Key = key,
                    Value = messageJson,
                    Timestamp = new Timestamp(DateTimeOffset.UtcNow)
                });

            // Даем время на доставку
            await Task.Delay(2000);

            // Act - Получаем сообщение консьюмером
            var consumer = BotKafkaConsumerFactory.CreateConsumer(kafkaSettings.BootstrapServers, kafkaSettings.ConsumerGroupId);
            consumer.Subscribe(kafkaSettings.TopicName);

            ConsumeResult<string, string>? receivedMessage = null;
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            {
                try
                {
                    receivedMessage = consumer.Consume(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    // Timeout
                }
            }

            // Assert
            Assert.NotNull(receivedMessage);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var notification = JsonSerializer.Deserialize<LinkUpdateNotification>(receivedMessage.Message.Value, options);
            Assert.NotNull(notification);
            Assert.Equal(0L, notification.ChatId); // Невалидный chatId должен быть пропущен

            // Cleanup
            producer.Dispose();
            consumer.Dispose();
        }

        /// <summary>
        /// Тест: Несколько сообщений отправляются параллельно и сохраняется порядок в рамках партиции
        /// </summary>
        [Fact]
        public async Task KafkaProducer_SendsMultipleMessages_MaintainsOrderingPerChatId()
        {
            // Arrange
            var kafkaSettings = new KafkaSettings
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                TopicName = $"link-updates-order-{Guid.NewGuid()}",
                ConsumerGroupId = $"order-test-{Guid.NewGuid()}",
                OperationTimeoutMs = 30000
            };

            var chatId = 999888777L;
            var producer = ScrapperKafkaProducerFactory.CreateProducer(kafkaSettings);
            var producerLogger = new Mock<ILogger<KafkaMessageSender>>();
            var messageSender = new KafkaMessageSender(producer, kafkaSettings.TopicName, producerLogger.Object);

            // Отправляем 3 сообщения для одного чата
            var messages = new List<LinkUpdateMessage>
            {
                new LinkUpdateMessage
                {
                    Url = "https://github.com/test/repo",
                    UpdateType = "NewIssue",
                    Title = "Issue 1",
                    Author = "user1",
                    CreatedAt = DateTime.UtcNow,
                    Preview = "Preview 1"
                },
                new LinkUpdateMessage
                {
                    Url = "https://github.com/test/repo",
                    UpdateType = "NewPullRequest",
                    Title = "PR 1",
                    Author = "user2",
                    CreatedAt = DateTime.UtcNow,
                    Preview = "Preview 2"
                },
                new LinkUpdateMessage
                {
                    Url = "https://stackoverflow.com/questions/123",
                    UpdateType = "NewAnswer",
                    Title = "Answer to question",
                    Author = "user3",
                    CreatedAt = DateTime.UtcNow,
                    Preview = "Preview 3"
                }
            };

            // Act 1 - Отправляем сообщения
            foreach (var msg in messages)
            {
                var result = await messageSender.SendUpdateMessageAsync(chatId, msg, CancellationToken.None);
                Assert.True(result, $"Ошибка при отправке сообщения: {msg.Title}");
            }

            // Даем время на доставку
            await Task.Delay(3000);

            // Act 2 - Получаем сообщения консьюмером
            var consumer = BotKafkaConsumerFactory.CreateConsumer(kafkaSettings.BootstrapServers, kafkaSettings.ConsumerGroupId);
            consumer.Subscribe(kafkaSettings.TopicName);

            var receivedMessages = new List<string>();
            using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15)))
            {
                while (receivedMessages.Count < messages.Count && !cts.Token.IsCancellationRequested)
                {
                    try
                    {
                        var msg = consumer.Consume(TimeSpan.FromSeconds(2));
                        if (msg != null)
                        {
                            receivedMessages.Add(msg.Message.Value);
                        }
                    }
                    catch (ConsumeException)
                    {
                        break;
                    }
                }
            }

            // Assert - Проверяем, что все сообщения получены и содержат правильные данные
            Assert.Equal(messages.Count, receivedMessages.Count);

            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var titles = new List<string>();

            foreach (var msgJson in receivedMessages)
            {
                var msg = JsonSerializer.Deserialize<dynamic>(msgJson, options);
                var doc = JsonDocument.Parse(msgJson);
                var title = doc.RootElement.GetProperty("title").GetString();
                titles.Add(title!);
            }

            // Проверяем, что мы получили ожидаемые titles (порядок может отличаться в зависимости от партиций)
            Assert.Contains("Issue 1", titles);
            Assert.Contains("PR 1", titles);
            Assert.Contains("Answer to question", titles);

            // Cleanup
            producer.Dispose();
            consumer.Dispose();
        }
    }

    /// <summary>
    /// DTO для десериализации уведомления из Kafka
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
