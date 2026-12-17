namespace LinkTracker.AiAgent.Services;

using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Models;
using LinkTracker.Messaging.Contracts.Services;
using Microsoft.Extensions.Options;
using Serilog;

public class PrioritizationService : IPrioritizationService
{
    private readonly PrioritizationSettings _settings;
    private readonly ILogger _logger;

    public PrioritizationService(IOptions<PrioritizationSettings> options, ILogger logger)
    {
        _settings = options.Value;
        _logger = logger;
    }

    public Priority CalculatePriority(string? content)
    {
        if (!_settings.Enabled || string.IsNullOrWhiteSpace(content))
        {
            return Priority.Medium;
        }

        var lowerContent = content.ToLowerInvariant();

        // Check for high priority keywords first
        if (_settings.HighKeywords.Any(
            keyword => lowerContent.Contains(keyword.ToLowerInvariant())))
        {
            _logger.Debug("Content matched HIGH priority keyword");
            return Priority.High;
        }

        // Check for low priority keywords
        if (_settings.LowKeywords.Any(
            keyword => lowerContent.Contains(keyword.ToLowerInvariant())))
        {
            _logger.Debug("Content matched LOW priority keyword");
            return Priority.Low;
        }

        // Default to medium priority
        _logger.Debug("Content assigned default MEDIUM priority");
        return Priority.Medium;
    }
}
