namespace LinkTracker.AiAgent.Services.Kafka;

using Confluent.Kafka;
using Confluent.SchemaRegistry;
using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Models;
using Microsoft.Extensions.Options;
using Serilog;
using System.Text.Json;

public class KafkaFactory
{
    private readonly AiAgentKafkaSettings _kafkaSettings;
    private readonly SchemaRegistrySettings _schemaRegistrySettings;
    private readonly ISchemaRegistryClient _schemaRegistry;
    private readonly ILogger _logger;

    public KafkaFactory(
        IOptions<AiAgentKafkaSettings> kafkaOptions,
        IOptions<SchemaRegistrySettings> schemaRegistryOptions,
        ILogger logger)
    {
        _kafkaSettings = kafkaOptions.Value;
        _schemaRegistrySettings = schemaRegistryOptions.Value;
        _logger = logger;

        // Initialize Schema Registry client
        var schemaRegistryConfig = new SchemaRegistryConfig { Url = _schemaRegistrySettings.Url };
        _schemaRegistry = new CachedSchemaRegistryClient(schemaRegistryConfig);
    }

    public IConsumer<string, RawUpdateMessage> CreateRawUpdateConsumer()
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = _kafkaSettings.BootstrapServers,
            GroupId = _kafkaSettings.ConsumerGroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
            MaxPollIntervalMs = 300000
        };

        return new ConsumerBuilder<string, RawUpdateMessage>(config)
            .SetValueDeserializer(new JsonDeserializer<RawUpdateMessage>())
            .SetErrorHandler((_, e) =>
            {
                _logger.Error("Kafka Consumer error: {Error}", e.Reason);
            })
            .Build();
    }

    public IProducer<string, ProcessedUpdateMessage> CreateProcessedUpdateProducer()
    {
        var config = new ProducerConfig
        {
            BootstrapServers = _kafkaSettings.BootstrapServers,
            Acks = Acks.All,
            CompressionType = CompressionType.Snappy
        };

        return new ProducerBuilder<string, ProcessedUpdateMessage>(config)
            .SetValueSerializer(new JsonSerializer<ProcessedUpdateMessage>())
            .SetErrorHandler((_, e) =>
            {
                _logger.Error("Kafka Producer error: {Error}", e.Reason);
            })
            .Build();
    }

    public IProducer<string, string> CreateDlqProducer()
    {
        var config = new ProducerConfig
        {
            BootstrapServers = _kafkaSettings.BootstrapServers,
            Acks = Acks.All
        };

        return new ProducerBuilder<string, string>(config)
            .SetErrorHandler((_, e) =>
            {
                _logger.Error("Kafka DLQ Producer error: {Error}", e.Reason);
            })
            .Build();
    }
}

/// <summary>
/// JSON Serializer for Kafka
/// </summary>
public class JsonSerializer<T> : ISerializer<T>
{
    public byte[] Serialize(T data, SerializationContext context)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }
        return System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(data));
    }
}

/// <summary>
/// JSON Deserializer for Kafka
/// </summary>
public class JsonDeserializer<T> : IDeserializer<T>
{
    public T Deserialize(ReadOnlySpan<byte> data, bool isNull, SerializationContext context)
    {
        if (isNull)
        {
            throw new JsonException("Unexpected Kafka tombstone.");
        }
        return JsonSerializer.Deserialize<T>(data) ?? throw new JsonException("Expected a JSON message.");
    }
}
