namespace LinkTracker.Messaging.Contracts.Configuration;

public class SummarizationSettings
{
    public bool Enabled { get; set; } = true;
    public string SummarizerType { get; set; } = "Truncate"; // Truncate or YandexGpt
    public int TextThreshold { get; set; } = 500;
    public int MaxSummaryLength { get; set; } = 300;
    public string YandexGptApiKey { get; set; } = string.Empty;
    public string YandexGptModelUri { get; set; } = string.Empty;
}
