namespace LinkTracker.Bot.Configuration;

/// <summary>
/// Rate Limiting settings
/// </summary>
public class RateLimitingSettings
{
    /// <summary>
    /// Enable or disable rate limiting
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Maximum number of requests per minute per IP address
    /// </summary>
    public int RequestsPerMinutePerIp { get; set; } = 60;

    /// <summary>
    /// Paths that should be excluded from rate limiting
    /// </summary>
    public string[] ExcludedPaths { get; set; } = { "/health", "/metrics" };
}

/// <summary>
/// Combined resilience settings
/// </summary>
public class ResilienceSettings
{
    public RateLimitingSettings RateLimiting { get; set; } = new();
}
