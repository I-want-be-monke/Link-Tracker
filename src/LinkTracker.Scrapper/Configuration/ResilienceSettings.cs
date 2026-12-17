namespace LinkTracker.Scrapper.Configuration;

/// <summary>
/// Timeout settings for different HTTP clients
/// </summary>
public class TimeoutSettings
{
    public TimeoutClientSettings GitHubClient { get; set; } = new();
    public TimeoutClientSettings StackOverflowClient { get; set; } = new();
    public TimeoutClientSettings BotApiClient { get; set; } = new();
}

public class TimeoutClientSettings
{
    public int TimeoutSeconds { get; set; } = 15;
}

/// <summary>
/// Retry settings with constant backoff strategy
/// </summary>
public class RetrySettings
{
    /// <summary>
    /// Maximum number of retry attempts
    /// </summary>
    public int MaxRetryAttempts { get; set; } = 3;

    /// <summary>
    /// Delay between retries in milliseconds (constant backoff)
    /// </summary>
    public int DelayMilliseconds { get; set; } = 200;

    /// <summary>
    /// HTTP status codes that should trigger a retry
    /// </summary>
    public int[] RetryableStatusCodes { get; set; } = { 500, 502, 503, 504 };
}

/// <summary>
/// Circuit Breaker settings using sliding window
/// </summary>
public class CircuitBreakerSettings
{
    /// <summary>
    /// Failure rate threshold in percentage (0-100)
    /// </summary>
    public int FailureThreshold { get; set; } = 50;

    /// <summary>
    /// Sampling duration in seconds for the sliding window
    /// </summary>
    public int SamplingDurationSeconds { get; set; } = 30;

    /// <summary>
    /// Minimum number of calls within the sampling duration to trigger evaluation
    /// </summary>
    public int MinimumThroughput { get; set; } = 3;

    /// <summary>
    /// Duration the circuit breaker remains open before trying again (in seconds)
    /// </summary>
    public int BreakDurationSeconds { get; set; } = 30;
}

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
    public TimeoutSettings Timeout { get; set; } = new();
    public RetrySettings Retry { get; set; } = new();
    public CircuitBreakerSettings CircuitBreaker { get; set; } = new();
    public RateLimitingSettings RateLimiting { get; set; } = new();
}
