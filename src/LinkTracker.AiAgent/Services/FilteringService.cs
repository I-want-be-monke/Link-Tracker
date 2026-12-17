namespace LinkTracker.AiAgent.Services;

using LinkTracker.AiAgent.Configuration;
using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Models;
using LinkTracker.Messaging.Contracts.Services;
using Microsoft.Extensions.Options;
using Serilog;

public class FilteringService : IFilteringService
{
    private readonly FilteringSettings _settings;
    private readonly ILogger _logger;

    public FilteringService(IOptions<AiAgentConfiguration> options, ILogger logger)
    {
        _settings = options.Value.Filtering;
        _logger = logger;
    }

    public bool Filter(RawUpdateMessage message)
    {
        if (!_settings.Enabled)
        {
            return true; // Pass through if filtering is disabled
        }

        // Check minimum content length
        if (string.IsNullOrWhiteSpace(message.Content) || message.Content.Length < _settings.MinContentLength)
        {
            _logger.Information("Message {MessageId} filtered: content too short", message.Id);
            return false;
        }

        // Check stop words (case-insensitive)
        var contentLower = message.Content.ToLowerInvariant();
        foreach (var stopWord in _settings.StopWords)
        {
            if (contentLower.Contains(stopWord.ToLowerInvariant()))
            {
                _logger.Information("Message {MessageId} filtered: contains stop word '{StopWord}'", message.Id, stopWord);
                return false;
            }
        }

        // Check excluded authors
        if (!string.IsNullOrWhiteSpace(message.Author) && _settings.ExcludedAuthors.Any(a => a.Equals(message.Author, StringComparison.OrdinalIgnoreCase)))
        {
            _logger.Information("Message {MessageId} filtered: author '{Author}' is excluded", message.Id, message.Author);
            return false;
        }

        _logger.Debug("Message {MessageId} passed filtering", message.Id);
        return true;
    }
}
