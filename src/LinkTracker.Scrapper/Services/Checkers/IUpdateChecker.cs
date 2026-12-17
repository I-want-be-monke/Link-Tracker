namespace LinkTracker.Scrapper.Services.Checkers
{
    /// <summary>
    /// Strategy for checking updates on specific URL types
    /// </summary>
    public interface IUpdateChecker
    {
        /// <summary>
        /// Checks if the URL is supported by this checker
        /// </summary>
        bool SupportsUrl(string url);

        /// <summary>
        /// Checks for updates on the URL
        /// </summary>
        /// <param name="url">The URL to check</param>
        /// <param name="lastKnownUpdate">The last known update time, or null if never checked</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>Update check result</returns>
        Task<UpdateCheckResult> CheckForUpdateAsync(string url, DateTime? lastKnownUpdate, CancellationToken cancellationToken);
    }
}
