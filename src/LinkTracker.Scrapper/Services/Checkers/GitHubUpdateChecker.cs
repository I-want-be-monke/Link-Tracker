using LinkTracker.Scrapper.Clients.GitHub;
using System.Text.RegularExpressions;

namespace LinkTracker.Scrapper.Services.Checkers
{
    /// <summary>
    /// Update checker for GitHub repositories
    /// </summary>
    public class GitHubUpdateChecker : IUpdateChecker
    {
        private static readonly Regex GitHubRegex = new Regex(
            @"github\.com/([^/]+)/([^/?#]+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly IGitHubClient _gitHubClient;
        private readonly ILogger<GitHubUpdateChecker> _logger;

        public GitHubUpdateChecker(IGitHubClient gitHubClient, ILogger<GitHubUpdateChecker> logger)
        {
            _gitHubClient = gitHubClient ?? throw new ArgumentNullException(nameof(gitHubClient));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public bool SupportsUrl(string url)
        {
            return !string.IsNullOrEmpty(url) && url.Contains("github.com", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<UpdateCheckResult> CheckForUpdateAsync(string url, DateTime? lastKnownUpdate, CancellationToken cancellationToken)
        {
            try
            {
                var match = GitHubRegex.Match(url);
                if (!match.Success || match.Groups.Count < 3)
                {
                    _logger.LogWarning("Failed to extract owner/repo from GitHub URL: {Url}", url);
                    return UpdateCheckResult.NotSupported(url);
                }

                var owner = match.Groups[1].Value;
                var repo = match.Groups[2].Value;

                _logger.LogDebug("Checking GitHub repository - Owner: {Owner}, Repo: {Repo}", owner, repo);

                var remoteUpdatedAt = await _gitHubClient.GetRepositoryUpdatedAtAsync(owner, repo);

                if (!remoteUpdatedAt.HasValue)
                {
                    return UpdateCheckResult.Success(null);
                }

                var hasUpdate = !lastKnownUpdate.HasValue || remoteUpdatedAt.Value > lastKnownUpdate.Value;

                if (hasUpdate)
                {
                    _logger.LogDebug("Repository update detected - Remote: {RemoteTime}, Last Known: {LastKnown}",
                        remoteUpdatedAt, lastKnownUpdate);
                }

                return UpdateCheckResult.Success(remoteUpdatedAt.Value);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking GitHub URL for updates: {Url}", url);
                return UpdateCheckResult.Error(ex.Message);
            }
        }
    }
}
