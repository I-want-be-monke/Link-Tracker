namespace LinkTracker.AiAgent.Services;

using LinkTracker.AiAgent.Configuration;
using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Services;
using Microsoft.Extensions.Options;
using Serilog;

public class SummarizationService : ISummarizationService
{
    private readonly SummarizationSettings _settings;
    private readonly ISummarizer _summarizer;
    private readonly ILogger _logger;

    public SummarizationService(IOptions<AiAgentConfiguration> options, ISummarizer summarizer, ILogger logger)
    {
        _settings = options.Value.Summarization;
        _summarizer = summarizer;
        _logger = logger;
    }

    public async Task<(string SummarizedContent, bool WasSummarized, string SummarizerUsed)> SummarizeIfNeeded(
        string content,
        CancellationToken cancellationToken = default)
    {
        if (!_settings.Enabled || string.IsNullOrWhiteSpace(content))
        {
            return (content, false, "none");
        }

        // Only summarize if content is longer than threshold
        if (content.Length <= _settings.TextThreshold)
        {
            _logger.Debug("Content length {ContentLength} is below threshold {Threshold}, skipping summarization",
                content.Length, _settings.TextThreshold);
            return (content, false, "none");
        }

        try
        {
            _logger.Information("Summarizing content with {SummarizerName}, original length: {ContentLength}",
                _summarizer.Name, content.Length);

            var summarizedContent = await _summarizer.Summarize(content, cancellationToken);

            _logger.Information("Content summarized successfully by {SummarizerName}, new length: {ContentLength}",
                _summarizer.Name, summarizedContent.Length);

            return (summarizedContent, true, _summarizer.Name);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error during summarization, returning original content");
            return (content, false, _summarizer.Name);
        }
    }
}
