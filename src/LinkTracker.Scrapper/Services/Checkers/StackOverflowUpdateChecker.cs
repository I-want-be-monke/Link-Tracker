using LinkTracker.Scrapper.Clients.StackOverflow;
using System.Text.RegularExpressions;

namespace LinkTracker.Scrapper.Services.Checkers
{
    /// <summary>
    /// Update checker for StackOverflow questions
    /// </summary>
    public class StackOverflowUpdateChecker : IUpdateChecker
    {
        private static readonly Regex StackOverflowRegex = new Regex(
            @"stackoverflow\.com/questions/(\d+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly IStackOverflowClient _stackOverflowClient;
        private readonly ILogger<StackOverflowUpdateChecker> _logger;

        public StackOverflowUpdateChecker(IStackOverflowClient stackOverflowClient, ILogger<StackOverflowUpdateChecker> logger)
        {
            _stackOverflowClient = stackOverflowClient ?? throw new ArgumentNullException(nameof(stackOverflowClient));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public bool SupportsUrl(string url)
        {
            return !string.IsNullOrEmpty(url) && url.Contains("stackoverflow.com", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<UpdateCheckResult> CheckForUpdateAsync(string url, DateTime? lastKnownUpdate, CancellationToken cancellationToken)
        {
            try
            {
                var match = StackOverflowRegex.Match(url);
                if (!match.Success || !int.TryParse(match.Groups[1].Value, out var questionId))
                {
                    _logger.LogWarning("Failed to extract question ID from StackOverflow URL: {Url}", url);
                    return UpdateCheckResult.NotSupported(url);
                }

                _logger.LogDebug("Checking StackOverflow question - ID: {QuestionId}", questionId);

                var remoteUpdatedAt = await _stackOverflowClient.GetQuestionUpdatedAtAsync(questionId);

                if (!remoteUpdatedAt.HasValue)
                {
                    return UpdateCheckResult.Success(null);
                }

                var hasUpdate = !lastKnownUpdate.HasValue || remoteUpdatedAt.Value > lastKnownUpdate.Value;

                if (hasUpdate)
                {
                    _logger.LogDebug("Question update detected - Remote: {RemoteTime}, Last Known: {LastKnown}",
                        remoteUpdatedAt, lastKnownUpdate);
                }

                return UpdateCheckResult.Success(remoteUpdatedAt.Value);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking StackOverflow URL for updates: {Url}", url);
                return UpdateCheckResult.Error(ex.Message);
            }
        }
    }
}
