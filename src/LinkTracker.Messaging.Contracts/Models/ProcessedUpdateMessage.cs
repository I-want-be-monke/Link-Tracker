namespace LinkTracker.Messaging.Contracts.Models;

public class ProcessedUpdateMessage
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string LinkUrl { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string OriginalContent { get; set; } = string.Empty;
    public string? SummarizedContent { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public long ChatId { get; set; }
    public long UserId { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string Source { get; set; } = string.Empty;
    public Priority Priority { get; set; } = Priority.Medium;
    public bool WasFiltered { get; set; }
    public bool WasSummarized { get; set; }
    public bool WasGrouped { get; set; }
    public List<string> GroupedMessageIds { get; set; } = new();
    public Dictionary<string, string> Metadata { get; set; } = new();
    public ProcessingMetadata ProcessingMetadata { get; set; } = new();
}

public class ProcessingMetadata
{
    public string RawMessageId { get; set; } = string.Empty;
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
    public string ProcessedBy { get; set; } = "ai-agent";
    public int ContentLengthBefore { get; set; }
    public int ContentLengthAfter { get; set; }
    public string? SummarizerUsed { get; set; } = string.Empty;
}
