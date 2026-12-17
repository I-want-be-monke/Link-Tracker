namespace LinkTracker.Messaging.Contracts.Configuration;

public class FilteringSettings
{
    public bool Enabled { get; set; } = true;
    public int MinContentLength { get; set; } = 10;
    public List<string> StopWords { get; set; } = new();
    public List<string> ExcludedAuthors { get; set; } = new();
}
