using Confluent.Kafka;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Kafka;

namespace LinkTracker.Bot.Extensions;

public static class KafkaExtensions
{
    public static void AddKafkaMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        var servers = configuration["Kafka:BootstrapServers"] ?? "localhost:9092";
        var group = configuration["Kafka:ConsumerGroupId"] ?? "link-tracker-bot";
        var topic = configuration["Kafka:TopicName"] ?? "link-updates";
        var dlq = configuration.GetSection("DeadLetterQueue").Get<DeadLetterQueueConfiguration>()
            ?? new DeadLetterQueueConfiguration();

        services.AddSingleton(dlq);
        services.AddSingleton<IProducer<string, string>>(_ =>
            new ProducerBuilder<string, string>(new ProducerConfig { BootstrapServers = servers }).Build());
        services.AddSingleton<IDeadLetterQueueProducer, DeadLetterQueueProducer>();
        services.AddSingleton(_ => KafkaConsumerFactory.CreateConsumer(servers, group));
        services.AddSingleton(sp => new KafkaConsumerHostedService(
            sp.GetRequiredService<IConsumer<string, string>>(),
            topic,
            sp.GetRequiredService<IUpdateNotificationService>(),
            sp.GetRequiredService<ILogger<KafkaConsumerHostedService>>(),
            sp.GetRequiredService<IDeadLetterQueueProducer>(),
            dlq));
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<KafkaConsumerHostedService>());
        services.AddSingleton<IKafkaConsumer>(sp => sp.GetRequiredService<KafkaConsumerHostedService>());
    }
}
