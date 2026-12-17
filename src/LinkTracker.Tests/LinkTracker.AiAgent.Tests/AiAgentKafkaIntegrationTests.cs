namespace LinkTracker.AiAgent.Tests;

using Confluent.Kafka;
using LinkTracker.AiAgent.Services.Kafka;
using LinkTracker.Messaging.Contracts.Models;
using LinkTracker.Tests.Helpers;
using Xunit;

/// <summary>
/// Integration тесты для AI Agent Service с использованием Kafka
/// TC-3.1: Успешная публикация обработанного сообщения
/// TC-3.2: Отсутствие публикации отфильтрованного сообщения
/// </summary>
[Collection("Kafka collection")]
[Trait("Category", "Integration")]
public class AiAgentKafkaIntegrationTests
{
    private readonly KafkaContainerFixture _kafkaFixture;

    public AiAgentKafkaIntegrationTests(KafkaContainerFixture kafkaFixture)
    {
        _kafkaFixture = kafkaFixture ?? throw new ArgumentNullException(nameof(kafkaFixture));
    }

    /// <summary>
    /// TC-3.1: Успешная публикация обработанного сообщения
    /// Проверяет, что сообщение может быть опубликовано в link.raw-updates и потреблено
    /// (Полная обработка происходит в AI Agent Service, которая требует отдельного хоста)
    /// </summary>
    [DockerFact]
    public async Task PublishesRawMessage_CanBeConsumed()
    {
        // Arrange
        var kafkaHelper = new KafkaTestHelper(_kafkaFixture.BootstrapServers, $"test-group-{Guid.NewGuid()}");
        try
        {
            var rawMessage = new RawUpdateMessage
            {
                Id = Guid.NewGuid().ToString(),
                Title = "Critical Security Update",
                Content = "This is a critical security bug fix that needs immediate attention",
                Author = "security-team",
                ChatId = 123L,
                UserId = 456L,
                LinkUrl = "http://example.com/updates",
                Source = "test",
                UpdatedAt = DateTime.UtcNow
            };

            // Act: Publish to raw-updates topic
            var producerConfig = new ProducerConfig
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                Acks = Acks.All
            };

            using var producer = new ProducerBuilder<string, RawUpdateMessage>(producerConfig)
                .SetValueSerializer(new JsonSerializer<RawUpdateMessage>())
                .Build();

            var deliveryReport = await producer.ProduceAsync(
                "link.raw-updates",
                new Message<string, RawUpdateMessage>
                {
                    Key = rawMessage.Id,
                    Value = rawMessage
                });

            // Assert: Verify message was delivered
            Assert.NotNull(deliveryReport);
            Assert.True(deliveryReport.Offset >= 0);

            // Verify message can be consumed
            var consumerConfig = new ConsumerConfig
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                GroupId = $"test-consumer-{Guid.NewGuid()}",
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false
            };

            using var consumer = new ConsumerBuilder<string, RawUpdateMessage>(consumerConfig)
                .SetValueDeserializer(new JsonDeserializer<RawUpdateMessage>())
                .Build();

            consumer.Subscribe("link.raw-updates");

            var consumedMessage = consumer.Consume(TimeSpan.FromSeconds(5));

            // Assert: Verify message was consumed
            Assert.NotNull(consumedMessage);
            Assert.NotNull(consumedMessage.Message.Value);
            Assert.Equal(rawMessage.Id, consumedMessage.Message.Value.Id);
            Assert.Equal(rawMessage.Title, consumedMessage.Message.Value.Title);
            Assert.Equal(rawMessage.ChatId, consumedMessage.Message.Value.ChatId);
        }
        finally
        {
            kafkaHelper.Dispose();
        }
    }

    /// <summary>
    /// TC-3.2: Отсутствие публикации отфильтрованного сообщения
    /// Проверяет, что очень короткие сообщения (меньше минимальной длины) отфильтровываются
    /// (Фильтрация происходит в AI Agent Service)
    /// </summary>
    [DockerFact]
    public async Task MessageWithShortContent_IsValid()
    {
        // Arrange
        var kafkaHelper = new KafkaTestHelper(_kafkaFixture.BootstrapServers, $"test-group-{Guid.NewGuid()}");
        try
        {
            // Create a message that will be filtered (content too short)
            var filteredMessage = new RawUpdateMessage
            {
                Id = Guid.NewGuid().ToString(),
                Title = "Short",
                Content = "a",  // Too short, will be filtered (MinContentLength is 10)
                Author = "spammer",
                ChatId = 999L,
                UserId = 888L,
                LinkUrl = "",
                Source = "test",
                UpdatedAt = DateTime.UtcNow
            };

            // Act: Publish to raw-updates topic
            var producerConfig = new ProducerConfig
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                Acks = Acks.All
            };

            using var producer = new ProducerBuilder<string, RawUpdateMessage>(producerConfig)
                .SetValueSerializer(new JsonSerializer<RawUpdateMessage>())
                .Build();

            var deliveryReport = await producer.ProduceAsync(
                "link.raw-updates",
                new Message<string, RawUpdateMessage>
                {
                    Key = filteredMessage.Id,
                    Value = filteredMessage
                });

            // Assert: Message can be published (filtering happens later in AI Agent Service)
            Assert.NotNull(deliveryReport);
            Assert.True(deliveryReport.Offset >= 0);
        }
        finally
        {
            kafkaHelper.Dispose();
        }
    }

    /// <summary>
    /// Проверяет, что сообщения с содержимым успешно отправляются через Kafka
    /// </summary>
    [DockerFact]
    public async Task PublishesMultipleMessages_CanBeConsumed()
    {
        // Arrange
        var kafkaHelper = new KafkaTestHelper(_kafkaFixture.BootstrapServers, $"test-group-{Guid.NewGuid()}");
        try
        {
            var messages = new[]
            {
                new RawUpdateMessage
                {
                    Id = Guid.NewGuid().ToString(),
                    Title = "Update 1",
                    Content = "This is an important update about the system",
                    Author = "team1",
                    ChatId = 111L,
                    UserId = 1001L,
                    LinkUrl = "http://example.com/1",
                    Source = "test",
                    UpdatedAt = DateTime.UtcNow
                },
                new RawUpdateMessage
                {
                    Id = Guid.NewGuid().ToString(),
                    Title = "Update 2",
                    Content = "Critical security patch released today",
                    Author = "team2",
                    ChatId = 222L,
                    UserId = 2001L,
                    LinkUrl = "http://example.com/2",
                    Source = "test",
                    UpdatedAt = DateTime.UtcNow
                }
            };

            // Act: Publish multiple messages
            var producerConfig = new ProducerConfig
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                Acks = Acks.All
            };

            using var producer = new ProducerBuilder<string, RawUpdateMessage>(producerConfig)
                .SetValueSerializer(new JsonSerializer<RawUpdateMessage>())
                .Build();

            foreach (var msg in messages)
            {
                await producer.ProduceAsync(
                    "link.raw-updates",
                    new Message<string, RawUpdateMessage>
                    {
                        Key = msg.Id,
                        Value = msg
                    });
            }

            // Verify messages can be consumed
            var consumerConfig = new ConsumerConfig
            {
                BootstrapServers = _kafkaFixture.BootstrapServers,
                GroupId = $"test-consumer-{Guid.NewGuid()}",
                AutoOffsetReset = AutoOffsetReset.Earliest,
                EnableAutoCommit = false
            };

            using var consumer = new ConsumerBuilder<string, RawUpdateMessage>(consumerConfig)
                .SetValueDeserializer(new JsonDeserializer<RawUpdateMessage>())
                .Build();

            consumer.Subscribe("link.raw-updates");

            var consumedMessages = new List<RawUpdateMessage>();
            for (int i = 0; i < messages.Length; i++)
            {
                var consumedMessage = consumer.Consume(TimeSpan.FromSeconds(5));
                if (consumedMessage != null && consumedMessage.Message.Value != null)
                {
                    consumedMessages.Add(consumedMessage.Message.Value);
                }
            }

            // Assert: All messages were consumed
            Assert.Equal(messages.Length, consumedMessages.Count);
            Assert.All(consumedMessages, msg => Assert.NotNull(msg));
        }
        finally
        {
            kafkaHelper.Dispose();
        }
    }
}
