namespace LinkTracker.Scrapper.Services.Checkers
{
    /// <summary>
    /// Composite update checker that delegates to appropriate checkers based on URL type
    /// </summary>
    public class CompositeUpdateChecker : IUpdateChecker
    {
        private readonly IEnumerable<IUpdateChecker> _checkers;
        private readonly ILogger<CompositeUpdateChecker> _logger;

        public CompositeUpdateChecker(IEnumerable<IUpdateChecker> checkers, ILogger<CompositeUpdateChecker> logger)
        {
            _checkers = checkers ?? throw new ArgumentNullException(nameof(checkers));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public bool SupportsUrl(string url)
        {
            return _checkers.Any(c => c.SupportsUrl(url));
        }

        public async Task<UpdateCheckResult> CheckForUpdateAsync(string url, DateTime? lastKnownUpdate, CancellationToken cancellationToken)
        {
            var checker = _checkers.FirstOrDefault(c => c.SupportsUrl(url));
            if (checker == null)
            {
                _logger.LogWarning("No update checker found for URL: {Url}", url);
                return UpdateCheckResult.NotSupported(url);
            }

            return await checker.CheckForUpdateAsync(url, lastKnownUpdate, cancellationToken);
        }
    }
}
