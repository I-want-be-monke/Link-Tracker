namespace LinkTracker.Scrapper.Services.Checkers
{
    /// <summary>
    /// Result of checking for updates on a URL
    /// </summary>
    public class UpdateCheckResult
    {
        public bool HasUpdate { get; set; }
        public DateTime? CurrentRemoteUpdate { get; set; }
        public string? ErrorMessage { get; set; }

        public static UpdateCheckResult Success(DateTime? remoteUpdateTime) =>
            new() { HasUpdate = remoteUpdateTime.HasValue && remoteUpdateTime.Value > DateTime.MinValue, CurrentRemoteUpdate = remoteUpdateTime };

        public static UpdateCheckResult NotSupported(string url) =>
            new() { HasUpdate = false, ErrorMessage = $"URL not supported: {url}" };

        public static UpdateCheckResult Error(string message) =>
            new() { HasUpdate = false, ErrorMessage = message };
    }
}
