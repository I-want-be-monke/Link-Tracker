namespace LinkTracker.Messaging.Contracts.Services;

public interface ISummarizationService
{
    Task<(string SummarizedContent, bool WasSummarized, string SummarizerUsed)> SummarizeIfNeeded(
        string content,
        CancellationToken cancellationToken = default);
}
