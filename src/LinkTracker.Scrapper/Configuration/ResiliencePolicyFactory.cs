using Polly;
using Polly.Timeout;

namespace LinkTracker.Scrapper.Configuration;

/// <summary>
/// Factory for creating Polly resilience policies
/// </summary>
public static class ResiliencePolicyFactory
{
    /// <summary>
    /// Creates a combined timeout + retry policy with circuit breaker
    /// </summary>
    public static IAsyncPolicy<HttpResponseMessage> CreateHttpClientPolicy(
        ResilienceSettings settings,
        ILogger logger,
        string clientName)
    {
        var timeout = CreateTimeoutPolicy(settings, clientName);
        var retry = CreateRetryPolicy(settings, logger);
        var circuitBreaker = CreateCircuitBreakerPolicy(settings, logger);

        return Policy.WrapAsync(timeout, retry, circuitBreaker);
    }

    /// <summary>
    /// Creates a timeout policy for the specified client
    /// </summary>
    private static IAsyncPolicy<HttpResponseMessage> CreateTimeoutPolicy(
        ResilienceSettings settings,
        string clientName)
    {
        var timeoutSeconds = clientName switch
        {
            "GitHub" => settings.Timeout.GitHubClient.TimeoutSeconds,
            "StackOverflow" => settings.Timeout.StackOverflowClient.TimeoutSeconds,
            "BotApi" => settings.Timeout.BotApiClient.TimeoutSeconds,
            _ => 15
        };

        return Policy.TimeoutAsync<HttpResponseMessage>(
            TimeSpan.FromSeconds(timeoutSeconds),
            TimeoutStrategy.Optimistic);
    }

    /// <summary>
    /// Creates a retry policy with constant backoff for retryable HTTP status codes
    /// </summary>
    private static IAsyncPolicy<HttpResponseMessage> CreateRetryPolicy(
        ResilienceSettings settings,
        ILogger logger)
    {
        var retryableStatusCodes = settings.Retry.RetryableStatusCodes;

        return Policy
            .Handle<HttpRequestException>()
            .Or<OperationCanceledException>()
            .OrResult<HttpResponseMessage>(r => retryableStatusCodes.Contains((int)r.StatusCode))
            .WaitAndRetryAsync(
                retryCount: settings.Retry.MaxRetryAttempts,
                sleepDurationProvider: _ => TimeSpan.FromMilliseconds(settings.Retry.DelayMilliseconds),
                onRetry: (outcome, timespan, retryCount, context) =>
                {
                    var message = outcome.Exception?.Message ?? $"Status: {outcome.Result?.StatusCode}";
                    logger.LogWarning(
                        "Retry attempt {RetryCount}/{MaxAttempts} after {DelayMs}ms. Reason: {Reason}",
                        retryCount,
                        settings.Retry.MaxRetryAttempts,
                        settings.Retry.DelayMilliseconds,
                        message);
                });
    }

    /// <summary>
    /// Creates a circuit breaker policy using sliding window
    /// </summary>
    private static IAsyncPolicy<HttpResponseMessage> CreateCircuitBreakerPolicy(
        ResilienceSettings settings,
        ILogger logger)
    {
        return Policy
            .Handle<HttpRequestException>()
            .Or<OperationCanceledException>()
            .OrResult<HttpResponseMessage>(r => !r.IsSuccessStatusCode)
            .CircuitBreakerAsync(
                handledEventsAllowedBeforeBreaking: settings.CircuitBreaker.MinimumThroughput,
                durationOfBreak: TimeSpan.FromSeconds(settings.CircuitBreaker.BreakDurationSeconds),
                onBreak: (outcome, timespan) =>
                {
                    logger.LogError(
                        "Circuit breaker opened for {Duration}s. Failure: {Failure}",
                        timespan.TotalSeconds,
                        outcome.Exception?.Message ?? $"Status: {outcome.Result?.StatusCode}");
                },
                onReset: () =>
                {
                    logger.LogInformation("Circuit breaker reset to closed state");
                });
    }
}
