namespace LinkTracker.Messaging.Contracts.Configuration;

public class AiAgentKafkaSettings
{
    public string BootstrapServers { get; set; } = "localhost:9092";
    public string ConsumerGroupId { get; set; } = "ai-agent";
    public string RawUpdatesTopic { get; set; } = "link.raw-updates";
    public string ProcessedUpdatesTopic { get; set; } = "link.processed-updates";
}
