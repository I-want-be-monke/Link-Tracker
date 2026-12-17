namespace LinkTracker.Messaging.Contracts.Models;

public class RawUpdateMessage
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string LinkUrl { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public long ChatId { get; set; }
    public long UserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string Source { get; set; } = string.Empty;
    public Dictionary<string, string> Metadata { get; set; } = new();
}
