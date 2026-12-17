namespace LinkTracker.Messaging.Contracts.Configuration;

public class PrioritizationSettings
{
    public bool Enabled { get; set; } = true;
    public List<string> HighKeywords { get; set; } = new();
    public List<string> LowKeywords { get; set; } = new();
    public int GroupingWindowMs { get; set; } = 30000;
}
