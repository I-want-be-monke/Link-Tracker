using LinkTracker.Scrapper.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Moq.Protected;
using Polly;
using Polly.CircuitBreaker;
using Polly.Timeout;
using System.Net;

namespace LinkTracker.Tests.LinkTracker.Scrapper.Tests;

/// <summary>
/// Tests for resilience patterns (Timeout, Retry, Circuit Breaker)
/// </summary>
public class ResiliencePatternTests
{
    private readonly ResilienceSettings _defaultSettings = new()
    {
        Timeout = new TimeoutSettings
        {
            GitHubClient = new() { TimeoutSeconds = 1 },
            StackOverflowClient = new() { TimeoutSeconds = 1 },
            BotApiClient = new() { TimeoutSeconds = 1 }
        },
        Retry = new RetrySettings
        {
            MaxRetryAttempts = 3,
            DelayMilliseconds = 100,
            RetryableStatusCodes = new[] { 500, 502, 503, 504 }
        },
        CircuitBreaker = new CircuitBreakerSettings
        {
            FailureThreshold = 50,
            SamplingDurationSeconds = 30,
            MinimumThroughput = 3,
            BreakDurationSeconds = 1
        }
    };

    // FR-1: Timeout tests
    #region FR-1 Timeout Tests

    [Fact]
    public async Task TC_1_1_Timeout_ExceedsWhenResponseTooSlow()
    {
        // Arrange
        var handlerMock = new Mock<HttpMessageHandler>();
        var responseDelay = TimeSpan.FromSeconds(2);

        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .Returns(async (HttpRequestMessage request, CancellationToken ct) =>
            {
                await Task.Delay(responseDelay, ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var logger = NullLogger<ResiliencePatternTests>.Instance;
        var policy = ResiliencePolicyFactory.CreateHttpClientPolicy(_defaultSettings, logger, "GitHub");

        // Act & Assert
        var startTime = DateTime.UtcNow;

        Func<CancellationToken, Task<HttpResponseMessage>> action = async (ct) =>
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/test/test");
            return await httpClient.SendAsync(req, ct);
        };

        var exception = await Assert.ThrowsAsync<TimeoutRejectedException>(async () =>
        {
            await policy.ExecuteAsync(action, CancellationToken.None);
        });

        var elapsed = DateTime.UtcNow - startTime;

        Assert.True(elapsed < responseDelay,
            $"Timeout should trigger within ~1s, but took {elapsed.TotalSeconds}s");
    }

    #endregion

    // FR-2: Retry tests
    #region FR-2 Retry Tests

    [Fact]
    public async Task TC_2_1_Retry_On500_EventuallySucceeds()
    {
        // Arrange
        var handlerMock = new Mock<HttpMessageHandler>();
        var callCount = 0;

        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() =>
            {
                callCount++;
                if (callCount < 3)
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError);
                }
                return new HttpResponseMessage(HttpStatusCode.OK);
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var logger = NullLogger<ResiliencePatternTests>.Instance;
        var policy = ResiliencePolicyFactory.CreateHttpClientPolicy(_defaultSettings, logger, "GitHub");

        // Act - создаём новый запрос при каждом вызове
        var response = await policy.ExecuteAsync(async () =>
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/test/test");
            return await httpClient.SendAsync(req);
        });

        // Assert
        Assert.NotNull(response);
        Assert.True(response.IsSuccessStatusCode);
        Assert.Equal(3, callCount);
    }

    [Fact]
    public async Task TC_2_2_NoRetry_On400()
    {
        // Arrange
        var handlerMock = new Mock<HttpMessageHandler>();
        var callCount = 0;

        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() =>
            {
                callCount++;
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var logger = NullLogger<ResiliencePatternTests>.Instance;
        var policy = ResiliencePolicyFactory.CreateHttpClientPolicy(_defaultSettings, logger, "GitHub");

        // Act
        var response = await policy.ExecuteAsync(async () =>
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/test/test");
            return await httpClient.SendAsync(req);
        });

        // Assert
        Assert.NotNull(response);
        Assert.False(response.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1, callCount);
    }

    [Fact]
    public async Task TC_2_3_RetryInterval_Respects_ConstantBackoff()
    {
        // Arrange
        var handlerMock = new Mock<HttpMessageHandler>();
        var callTimes = new List<DateTime>();

        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(() =>
            {
                callTimes.Add(DateTime.UtcNow);
                if (callTimes.Count < 3)
                {
                    return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                }
                return new HttpResponseMessage(HttpStatusCode.OK);
            });

        var httpClient = new HttpClient(handlerMock.Object);
        var logger = NullLogger<ResiliencePatternTests>.Instance;
        var policy = ResiliencePolicyFactory.CreateHttpClientPolicy(_defaultSettings, logger, "GitHub");

        // Act
        await policy.ExecuteAsync(async () =>
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/test/test");
            return await httpClient.SendAsync(req);
        });

        // Assert
        Assert.Equal(3, callTimes.Count);

        var delay1 = (callTimes[1] - callTimes[0]).TotalMilliseconds;
        var delay2 = (callTimes[2] - callTimes[1]).TotalMilliseconds;

        Assert.True(delay1 >= 90 && delay1 <= 150, $"First retry delay should be ~100ms, got {delay1}ms");
        Assert.True(delay2 >= 90 && delay2 <= 150, $"Second retry delay should be ~100ms, got {delay2}ms");
    }

    #endregion

    // FR-5-9: Circuit Breaker tests
    #region FR-5-9 Circuit Breaker Tests

    [Fact]
    public async Task TC_4_1_CircuitBreaker_OpensOn_FailureThreshold()
    {
        // Arrange
        var handlerMock = new Mock<HttpMessageHandler>();

        handlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>())
            .ReturnsAsync(new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var httpClient = new HttpClient(handlerMock.Object);

        // Создаём изолированный circuit breaker (без retry и timeout) для чистоты теста
        var circuitBreakerPolicy = Policy
            .HandleResult<HttpResponseMessage>(r => !r.IsSuccessStatusCode)
            .CircuitBreakerAsync(
                handledEventsAllowedBeforeBreaking: _defaultSettings.CircuitBreaker.MinimumThroughput,
                durationOfBreak: TimeSpan.FromSeconds(_defaultSettings.CircuitBreaker.BreakDurationSeconds)
            );

        // Act - отправляем ровно столько ошибок, чтобы разомкнуть цепь
        for (int i = 0; i < _defaultSettings.CircuitBreaker.MinimumThroughput; i++)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/test/test");
            var response = await circuitBreakerPolicy.ExecuteAsync(async () => await httpClient.SendAsync(request));
            Assert.False(response.IsSuccessStatusCode);
        }

        // Теперь цепь должна быть разомкнута — следующий вызов выбросит BrokenCircuitException<HttpResponseMessage>
        var finalRequest = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/test/test");
        var exception = await Assert.ThrowsAsync<BrokenCircuitException<HttpResponseMessage>>(async () =>
        {
            await circuitBreakerPolicy.ExecuteAsync(async () => await httpClient.SendAsync(finalRequest));
        });

        Assert.NotNull(exception);
    }

    #endregion
}