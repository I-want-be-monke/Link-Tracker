namespace LinkTracker.Messaging.Contracts.Configuration;

public class GroupingSettings
{
    public bool Enabled { get; set; } = true;
    public int WindowMs { get; set; } = 30000;
    public int MaxBatchSize { get; set; } = 100;
}
