namespace LinkTracker.AiAgent.Services.Summarizers;

using LinkTracker.Messaging.Contracts.Services;

public class TruncateSummarizer : ISummarizer
{
    private readonly int _maxLength;

    public TruncateSummarizer(int maxLength = 300)
    {
        _maxLength = maxLength;
    }

    public string Name => "Truncate";

    public Task<string> Summarize(string content, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return Task.FromResult(string.Empty);
        }

        if (content.Length <= _maxLength)
        {
            return Task.FromResult(content);
        }

        var truncated = content.Substring(0, _maxLength).TrimEnd() + "...";
        return Task.FromResult(truncated);
    }
}
