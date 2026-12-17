using LinkTracker.Bot.Configuration;
using LinkTracker.Bot.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace LinkTracker.Tests.LinkTracker.Bot.Tests;

/// <summary>
/// Tests for Rate Limiting middleware
/// </summary>
public class RateLimitingMiddlewareTests
{
    // FR-4: Rate Limiting tests
    #region FR-4 Rate Limiting Tests

    [Fact]
    public async Task TC_3_1_RateLimiting_Returns429_WhenLimitExceeded()
    {
        // Arrange
        var settings = new RateLimitingSettings
        {
            Enabled = true,
            RequestsPerMinutePerIp = 5,
            ExcludedPaths = new[] { "/health" }
        };

        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = "/api/test";
        httpContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.1");

        var nextCalled = false;
        RequestDelegate next = async (ctx) =>
        {
            nextCalled = true;
            ctx.Response.StatusCode = 200;
            await ctx.Response.WriteAsync("OK");
        };

        var logger = NullLogger<RateLimitingMiddleware>.Instance;
        var middleware = new RateLimitingMiddleware(next, logger, settings);

        // Act - Make requests up to the limit (should succeed)
        for (int i = 0; i < 5; i++)
        {
            var context = new DefaultHttpContext();
            context.Request.Path = "/api/test";
            context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.1");
            context.Response.Body = new MemoryStream();

            await middleware.InvokeAsync(context);

            Assert.Equal(200, context.Response.StatusCode);
            Assert.True(nextCalled);
            nextCalled = false;
        }

        // Act - 6th request should be rate limited
        var limitedContext = new DefaultHttpContext();
        limitedContext.Request.Path = "/api/test";
        limitedContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.1");
        limitedContext.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(limitedContext);

        // Assert
        Assert.Equal(429, limitedContext.Response.StatusCode);
        Assert.False(nextCalled); // next should not be called when rate limited
    }

    [Fact]
    public async Task TC_3_1_RateLimiting_DifferentIPs_HaveSeparateLimits()
    {
        // Arrange
        var settings = new RateLimitingSettings
        {
            Enabled = true,
            RequestsPerMinutePerIp = 3,
            ExcludedPaths = new[] { "/health" }
        };

        RequestDelegate next = async (ctx) =>
        {
            ctx.Response.StatusCode = 200;
            await ctx.Response.WriteAsync("OK");
        };

        var logger = NullLogger<RateLimitingMiddleware>.Instance;
        var middleware = new RateLimitingMiddleware(next, logger, settings);

        // Act & Assert - IP 1 makes 3 requests (should succeed)
        for (int i = 0; i < 3; i++)
        {
            var context = new DefaultHttpContext();
            context.Request.Path = "/api/test";
            context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.1");
            context.Response.Body = new MemoryStream();

            await middleware.InvokeAsync(context);
            Assert.Equal(200, context.Response.StatusCode);
        }

        // IP 1's 4th request should be rate limited
        var ip1Limited = new DefaultHttpContext();
        ip1Limited.Request.Path = "/api/test";
        ip1Limited.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.1");
        ip1Limited.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(ip1Limited);
        Assert.Equal(429, ip1Limited.Response.StatusCode);

        // IP 2 should still have 3 requests available (separate limit)
        for (int i = 0; i < 3; i++)
        {
            var context = new DefaultHttpContext();
            context.Request.Path = "/api/test";
            context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.2");
            context.Response.Body = new MemoryStream();

            await middleware.InvokeAsync(context);
            Assert.Equal(200, context.Response.StatusCode);
        }
    }

    [Fact]
    public async Task TC_3_1_RateLimiting_ExcludedPaths_BypassLimit()
    {
        // Arrange
        var settings = new RateLimitingSettings
        {
            Enabled = true,
            RequestsPerMinutePerIp = 2,
            ExcludedPaths = new[] { "/health", "/metrics" }
        };

        RequestDelegate next = async (ctx) =>
        {
            ctx.Response.StatusCode = 200;
            await ctx.Response.WriteAsync("OK");
        };

        var logger = NullLogger<RateLimitingMiddleware>.Instance;
        var middleware = new RateLimitingMiddleware(next, logger, settings);

        // Act - Make 2 requests to /api/test (at limit)
        for (int i = 0; i < 2; i++)
        {
            var context = new DefaultHttpContext();
            context.Request.Path = "/api/test";
            context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.1");
            context.Response.Body = new MemoryStream();

            await middleware.InvokeAsync(context);
            Assert.Equal(200, context.Response.StatusCode);
        }

        // Request to /health should bypass rate limiting
        var healthContext = new DefaultHttpContext();
        healthContext.Request.Path = "/health";
        healthContext.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.1");
        healthContext.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(healthContext);

        // Assert - /health request should succeed despite hitting limit on /api/test
        Assert.Equal(200, healthContext.Response.StatusCode);
    }

    [Fact]
    public async Task RateLimiting_Disabled_AllRequestsSucceed()
    {
        // Arrange
        var settings = new RateLimitingSettings
        {
            Enabled = false,
            RequestsPerMinutePerIp = 1
        };

        var callCount = 0;
        RequestDelegate next = async (ctx) =>
        {
            callCount++;
            ctx.Response.StatusCode = 200;
            await ctx.Response.WriteAsync("OK");
        };

        var logger = NullLogger<RateLimitingMiddleware>.Instance;
        var middleware = new RateLimitingMiddleware(next, logger, settings);

        // Act - Make multiple requests (should all succeed even though limit is 1)
        for (int i = 0; i < 5; i++)
        {
            var context = new DefaultHttpContext();
            context.Request.Path = "/api/test";
            context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.1");
            context.Response.Body = new MemoryStream();

            await middleware.InvokeAsync(context);
            Assert.Equal(200, context.Response.StatusCode);
        }

        // Assert
        Assert.Equal(5, callCount);
    }

    #endregion
}
