namespace LinkTracker.Messaging.Contracts.Configuration;

public class DeadLetterQueueSettings
{
    public bool Enabled { get; set; } = true;
    public string TopicName { get; set; } = "link-updates-dlq";
    public int MaxRetries { get; set; } = 3;
    public int RetryBackoffMs { get; set; } = 1000;
    public int RetryMessageTtlMinutes { get; set; } = 60;
}
