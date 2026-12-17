using LinkTracker.Bot.Configuration;
using System.Collections.Concurrent;

namespace LinkTracker.Bot.Middleware;

/// <summary>
/// Middleware for rate limiting based on IP address
/// Implements a token bucket algorithm with per-minute limits
/// </summary>
public class RateLimitingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RateLimitingMiddleware> _logger;
    private readonly RateLimitingSettings _settings;
    private readonly ConcurrentDictionary<string, RateLimitBucket> _buckets = new();

    public RateLimitingMiddleware(RequestDelegate next, ILogger<RateLimitingMiddleware> logger, RateLimitingSettings settings)
    {
        _next = next;
        _logger = logger;
        _settings = settings;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!_settings.Enabled)
        {
            await _next(context);
            return;
        }

        var path = context.Request.Path.Value;
        if (_settings.ExcludedPaths.Contains(path))
        {
            await _next(context);
            return;
        }

        var ipAddress = GetClientIpAddress(context);

        if (!IsRateLimitExceeded(ipAddress))
        {
            await _next(context);
            return;
        }

        _logger.LogWarning("Rate limit exceeded for IP {IpAddress}", ipAddress);
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new { error = "Rate limit exceeded" });
    }

    private string GetClientIpAddress(HttpContext context)
    {
        // Try to get the original IP from X-Forwarded-For (when behind reverse proxy)
        if (context.Request.Headers.TryGetValue("X-Forwarded-For", out var forwarded))
        {
            var ips = forwarded.ToString().Split(',');
            return ips[0].Trim();
        }

        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    private bool IsRateLimitExceeded(string ipAddress)
    {
        var now = DateTimeOffset.UtcNow;
        var bucket = _buckets.AddOrUpdate(
            ipAddress,
            _ => new RateLimitBucket(now, _settings.RequestsPerMinutePerIp),
            (_, existing) => existing.GetUpdatedBucket(now, _settings.RequestsPerMinutePerIp));

        var isExceeded = !bucket.TryConsume();

        // Clean up old buckets every so often to prevent memory leaks
        if (bucket.IsExpired(now))
        {
            _buckets.TryRemove(ipAddress, out _);
        }

        return isExceeded;
    }

    private class RateLimitBucket
    {
        private readonly int _capacity;
        private double _tokens;
        private DateTimeOffset _lastRefillTime;

        public RateLimitBucket(DateTimeOffset now, int requestsPerMinute)
        {
            _capacity = requestsPerMinute;
            _tokens = requestsPerMinute;
            _lastRefillTime = now;
        }

        public RateLimitBucket GetUpdatedBucket(DateTimeOffset now, int requestsPerMinute)
        {
            if (_capacity != requestsPerMinute)
            {
                return new RateLimitBucket(now, requestsPerMinute);
            }

            var elapsed = (now - _lastRefillTime).TotalSeconds;
            var tokensToAdd = elapsed * (_capacity / 60.0); // 60 seconds in a minute
            _tokens = Math.Min(_capacity, _tokens + tokensToAdd);
            _lastRefillTime = now;

            return this;
        }

        public bool TryConsume()
        {
            if (_tokens >= 1)
            {
                _tokens -= 1;
                return true;
            }

            return false;
        }

        public bool IsExpired(DateTimeOffset now)
        {
            return (now - _lastRefillTime).TotalMinutes > 2;
        }
    }
}

/// <summary>
/// Extension methods for rate limiting middleware
/// </summary>
public static class RateLimitingMiddlewareExtensions
{
    public static IApplicationBuilder UseRateLimiting(this IApplicationBuilder app, RateLimitingSettings? settings = null)
    {
        var serviceProvider = app.ApplicationServices;
        var logger = serviceProvider.GetRequiredService<ILogger<RateLimitingMiddleware>>();
        var config = serviceProvider.GetRequiredService<IConfiguration>();
        var rateLimitSettings = settings ?? config.GetSection("Resilience:RateLimiting").Get<RateLimitingSettings>() ?? new RateLimitingSettings();

        logger.LogInformation("Rate limiting middleware initialized. Enabled: {Enabled}, Requests per minute: {RequestsPerMinute}",
            rateLimitSettings.Enabled, rateLimitSettings.RequestsPerMinutePerIp);

        return app.UseMiddleware<RateLimitingMiddleware>(rateLimitSettings);
    }
}
