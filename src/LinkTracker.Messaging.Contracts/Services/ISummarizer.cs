namespace LinkTracker.Messaging.Contracts.Services;

public interface ISummarizer
{
    Task<string> Summarize(string content, CancellationToken cancellationToken = default);
    string Name { get; }
}
