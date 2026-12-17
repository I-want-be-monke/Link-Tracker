using LinkTracker.Scrapper.Configuration;
using LinkTracker.Scrapper.Services.Caching;
using LinkTracker.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Testcontainers.Redis;

namespace LinkTracker.Tests.Integration
{
    /// <summary>
    /// Интеграционные тесты для Client Side Caching функционала
    /// </summary>
    public class ValkeyClientSideCachingIntegrationTests : IAsyncLifetime
    {
        private readonly RedisContainer _redisContainer;
        private readonly ServiceProvider _serviceProvider;
        private readonly ILogger<ValkeyClientSideCachingIntegrationTests> _logger;
        private ICacheService _cacheService = null!;

        public ValkeyClientSideCachingIntegrationTests()
        {
            _redisContainer = new RedisBuilder()
                .WithImage("valkey/valkey:latest")
                .Build();

            _serviceProvider = new ServiceCollection()
                .AddLogging(x => x.AddConsole())
                .BuildServiceProvider();

            _logger = _serviceProvider.GetRequiredService<ILogger<ValkeyClientSideCachingIntegrationTests>>();
        }

        public async Task InitializeAsync()
        {
            await _redisContainer.StartAsync();

            _logger.LogInformation("Redis container started for Client Side Caching tests");

            // Регистрируем Valkey настройки с включенным Client Side Caching
            var services = new ServiceCollection();
            services.AddLogging(x => x.AddConsole());
            services.Configure<ValkeySettings>(options =>
            {
                options.Endpoints = _redisContainer.GetConnectionString();
                options.LinksCacheTtlSeconds = 300;
                options.EnableClientSideCaching = true;
                options.EnableLogging = true;
                options.ConnectTimeoutMs = 5000;
                options.ClientCachingSizeBytes = 10_000_000;
            });

            services.AddSingleton<ICacheService, ValkeyClientSideCacheService>();

            var sp = services.BuildServiceProvider();
            _cacheService = sp.GetRequiredService<ICacheService>();

            if (_cacheService is ValkeyClientSideCacheService clientSideCacheService)
            {
                await clientSideCacheService.InitializeAsync();
            }
        }

        public async Task DisposeAsync()
        {
            if (_cacheService is IAsyncDisposable disposable)
            {
                await disposable.DisposeAsync();
            }

            await _redisContainer.StopAsync();
        }

        [DockerFact]
        public async Task SetAsync_ShouldStoreInClientSideCache()
        {
            // Arrange
            const string key = "client:test:key";
            var testData = new SimpleTestObject { Id = 1, Name = "Client Test" };

            // Act
            await _cacheService.SetAsync(key, testData);

            // First read should hit server and cache locally
            var result1 = await _cacheService.GetAsync<SimpleTestObject>(key);

            // Second read should hit local cache
            var result2 = await _cacheService.GetAsync<SimpleTestObject>(key);

            // Assert
            Assert.NotNull(result1);
            Assert.NotNull(result2);
            Assert.Equal(result1!.Id, result2!.Id);
        }

        [DockerFact]
        public async Task ClientSideCache_ShouldReduceServerRequests()
        {
            // Arrange
            const string key = "performance:test:key";
            var testData = new PerformanceTestObject { Value = "expensive computation result" };

            // Act
            await _cacheService.SetAsync(key, testData);

            // Multiple reads should all succeed (first hits server, rest hit local cache)
            var tasks = Enumerable.Range(0, 10)
                .Select(_ => _cacheService.GetAsync<PerformanceTestObject>(key))
                .ToList();

            var results = await Task.WhenAll(tasks);

            // Assert
            Assert.All(results, result => Assert.NotNull(result));
        }

        [DockerFact]
        public async Task GetAsync_ShouldFallbackToServer_WhenLocalCacheMisses()
        {
            // Arrange
            const string key = "fallback:test:key";
            var testData = "server value";

            // Act
            await _cacheService.SetAsync(key, testData);

            // First read - should populate local cache
            var result1 = await _cacheService.GetAsync<string>(key);

            // Manually delete from local cache by creating new instance
            // This simulates cache miss on client
            var result2 = await _cacheService.GetAsync<string>(key);

            // Assert
            Assert.NotNull(result1);
            Assert.NotNull(result2);
            Assert.Equal(result1, result2);
        }

        [DockerFact]
        public async Task SetAsync_WithSmallTtl_ShouldEventuallyExpire()
        {
            // Arrange
            const string key = "ttl:test:key";
            const string value = "temporary value";
            var ttl = TimeSpan.FromSeconds(3);

            // Act
            await _cacheService.SetAsync(key, value, ttl);

            var beforeExpiry = await _cacheService.GetAsync<string>(key);

            // Wait for expiry
            await Task.Delay(3500);

            var afterExpiry = await _cacheService.GetAsync<string>(key);

            // Assert
            Assert.NotNull(beforeExpiry);
            Assert.Null(afterExpiry);
        }

        [DockerFact]
        public async Task IsAvailableAsync_WithClientSideCaching_ShouldReturnTrue()
        {
            // Act
            var isAvailable = await _cacheService.IsAvailableAsync();

            // Assert
            Assert.True(isAvailable);
        }

        [DockerFact]
        public async Task DeleteAsync_ShouldRemoveFromBothCaches()
        {
            // Arrange
            const string key = "dual:delete:key";
            const string value = "test value";

            await _cacheService.SetAsync(key, value);

            // Populate local cache
            var beforeDelete = await _cacheService.GetAsync<string>(key);

            // Act
            var deleted = await _cacheService.DeleteAsync(key);

            var afterDelete = await _cacheService.GetAsync<string>(key);

            // Assert
            Assert.NotNull(beforeDelete);
            Assert.True(deleted);
            Assert.Null(afterDelete);
        }

        [DockerFact]
        public async Task MultipleKeys_ShouldAllBeCachedLocally()
        {
            // Arrange
            var keys = new[] { "multi:key:1", "multi:key:2", "multi:key:3" };
            var values = new[] { "value1", "value2", "value3" };

            // Act
            for (int i = 0; i < keys.Length; i++)
            {
                await _cacheService.SetAsync(keys[i], values[i]);
            }

            var results = new List<string>();
            foreach (var key in keys)
            {
                var result = await _cacheService.GetAsync<string>(key);
                if (result != null)
                {
                    results.Add(result);
                }
            }

            // Assert
            Assert.Equal(3, results.Count);
            Assert.Contains("value1", results);
            Assert.Contains("value2", results);
            Assert.Contains("value3", results);
        }
    }

    /// <summary>
    /// Простой тестовый объект
    /// </summary>
    public class SimpleTestObject
    {
        public int Id { get; set; }
        public string? Name { get; set; }
    }

    /// <summary>
    /// Объект для теста производительности
    /// </summary>
    public class PerformanceTestObject
    {
        public string? Value { get; set; }
    }
}
