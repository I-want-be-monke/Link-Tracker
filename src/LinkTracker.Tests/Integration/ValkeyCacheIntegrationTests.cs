using LinkTracker.Scrapper.Configuration;
using LinkTracker.Scrapper.Services.Caching;
using LinkTracker.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Testcontainers.Redis;

namespace LinkTracker.Tests.Integration
{
    /// <summary>
    /// Интеграционные тесты для кэш-сервиса Valkey с Testcontainers
    /// </summary>
    public class ValkeyCacheIntegrationTests : IAsyncLifetime
    {
        private readonly RedisContainer _redisContainer;
        private readonly ServiceProvider _serviceProvider;
        private readonly ILogger<ValkeyCacheIntegrationTests> _logger;
        private ICacheService _cacheService = null!;

        public ValkeyCacheIntegrationTests()
        {
            _redisContainer = new RedisBuilder()
                .WithImage("valkey/valkey:latest")
                .Build();

            _serviceProvider = new ServiceCollection()
                .AddLogging(x => x.AddConsole())
                .BuildServiceProvider();

            _logger = _serviceProvider.GetRequiredService<ILogger<ValkeyCacheIntegrationTests>>();
        }

        public async Task InitializeAsync()
        {
            await _redisContainer.StartAsync();

            var connectionString = _redisContainer.GetConnectionString();
            _logger.LogInformation("Redis container started with connection string: {ConnectionString}", connectionString);

            // Регистрируем Valkey настройки
            var services = new ServiceCollection();
            services.AddLogging(x => x.AddConsole());
            services.Configure<ValkeySettings>(options =>
            {
                options.Endpoints = _redisContainer.GetConnectionString();
                options.LinksCacheTtlSeconds = 300;
                options.EnableClientSideCaching = false;
                options.EnableLogging = true;
                options.ConnectTimeoutMs = 5000;
            });

            services.AddSingleton<ICacheService, ValkeyDistributedCacheService>();

            var sp = services.BuildServiceProvider();
            _cacheService = sp.GetRequiredService<ICacheService>();

            if (_cacheService is ValkeyDistributedCacheService valkeyService)
            {
                await valkeyService.InitializeAsync();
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
        public async Task SetAsync_ShouldStoreValue_InCache()
        {
            // Arrange
            const string key = "test:key:1";
            var testData = new TestObject { Id = 1, Name = "Test", Value = 42 };

            // Act
            await _cacheService.SetAsync(key, testData);
            var result = await _cacheService.GetAsync<TestObject>(key);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(1, result!.Id);
            Assert.Equal("Test", result.Name);
            Assert.Equal(42, result.Value);
        }

        [DockerFact]
        public async Task GetAsync_ShouldReturnNull_WhenKeyNotExists()
        {
            // Arrange
            const string key = "test:nonexistent:key";

            // Act
            var result = await _cacheService.GetAsync<string>(key);

            // Assert
            Assert.Null(result);
        }

        [DockerFact]
        public async Task DeleteAsync_ShouldRemoveKey_FromCache()
        {
            // Arrange
            const string key = "test:delete:key";
            var testData = "test value";

            await _cacheService.SetAsync(key, testData);
            var beforeDelete = await _cacheService.ExistsAsync(key);

            // Act
            var deleteResult = await _cacheService.DeleteAsync(key);
            var afterDelete = await _cacheService.ExistsAsync(key);

            // Assert
            Assert.True(beforeDelete);
            Assert.True(deleteResult);
            Assert.False(afterDelete);
        }

        [DockerFact]
        public async Task ExistsAsync_ShouldReturnTrue_WhenKeyExists()
        {
            // Arrange
            const string key = "test:exists:key";
            const string value = "test value";

            // Act
            await _cacheService.SetAsync(key, value);
            var exists = await _cacheService.ExistsAsync(key);

            // Assert
            Assert.True(exists);
        }

        [DockerFact]
        public async Task DeleteByPrefixAsync_ShouldRemoveAllKeysWithPrefix()
        {
            // Arrange
            const string prefix = "links:123";
            var keys = new[] { "links:123:item1", "links:123:item2", "links:123:item3" };
            var values = new[] { "value1", "value2", "value3" };

            // Act - Set all keys
            for (int i = 0; i < keys.Length; i++)
            {
                await _cacheService.SetAsync(keys[i], values[i]);
            }

            // Verify all keys exist
            foreach (var key in keys)
            {
                Assert.True(await _cacheService.ExistsAsync(key));
            }

            // Delete by prefix
            var deletedCount = await _cacheService.DeleteByPrefixAsync($"{prefix}:*");

            // Assert
            Assert.Equal(3, deletedCount);
            foreach (var key in keys)
            {
                Assert.False(await _cacheService.ExistsAsync(key));
            }
        }

        [DockerFact]
        public async Task SetAsync_WithCustomTtl_ShouldExpireValue()
        {
            // Arrange
            const string key = "test:ttl:key";
            const string value = "test value";
            var ttl = TimeSpan.FromSeconds(2);

            // Act
            await _cacheService.SetAsync(key, value, ttl);
            var beforeExpiry = await _cacheService.GetAsync<string>(key);

            // Wait for expiry
            await Task.Delay(2500);

            var afterExpiry = await _cacheService.GetAsync<string>(key);

            // Assert
            Assert.NotNull(beforeExpiry);
            Assert.Null(afterExpiry);
        }

        [DockerFact]
        public async Task IsAvailableAsync_ShouldReturnTrue_WhenConnectionIsHealthy()
        {
            // Act
            var isAvailable = await _cacheService.IsAvailableAsync();

            // Assert
            Assert.True(isAvailable);
        }

        [DockerFact]
        public async Task SetAsync_WithComplexObject_ShouldSerializeAndDeserialize()
        {
            // Arrange
            const string key = "test:complex:object";
            var complexObject = new ComplexTestObject
            {
                Id = 1,
                Name = "Test Link",
                Url = "https://example.com",
                Tags = new[] { "tag1", "tag2", "tag3" },
                AddedAt = DateTime.UtcNow,
                Metadata = new MetadataObject { Score = 85.5, IsFavorite = true }
            };

            // Act
            await _cacheService.SetAsync(key, complexObject);
            var result = await _cacheService.GetAsync<ComplexTestObject>(key);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(1, result!.Id);
            Assert.Equal("Test Link", result.Name);
            Assert.Equal("https://example.com", result.Url);
            Assert.NotNull(result.Tags);
            Assert.Equal(3, result.Tags.Length);
        }

        [DockerFact]
        public async Task MultipleOperations_ShouldWorkCorrectly()
        {
            // Arrange
            var chatId = 123456L;
            var links = new[]
            {
                new { Id = 1, Url = "https://github.com", Tags = "github" },
                new { Id = 2, Url = "https://stackoverflow.com", Tags = "stackoverflow" },
                new { Id = 3, Url = "https://example.com", Tags = "general" }
            };

            var cacheKey = $"links:{chatId}";

            // Act - Set cache
            await _cacheService.SetAsync(cacheKey, links);

            // Verify cache hit
            var cachedLinks = await _cacheService.GetAsync<dynamic>(cacheKey);
            Assert.NotNull(cachedLinks);

            // Delete specific link from cache (simulating cache invalidation)
            await _cacheService.DeleteAsync(cacheKey);

            // Verify cache miss
            var afterDelete = await _cacheService.GetAsync<dynamic>(cacheKey);

            // Assert
            Assert.Null(afterDelete);
        }
    }

    /// <summary>
    /// Тестовый класс для сериализации
    /// </summary>
    public class TestObject
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public int Value { get; set; }
    }

    /// <summary>
    /// Сложный тестовый объект
    /// </summary>
    public class ComplexTestObject
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public string? Url { get; set; }
        public string[]? Tags { get; set; }
        public DateTime AddedAt { get; set; }
        public MetadataObject? Metadata { get; set; }
    }

    /// <summary>
    /// Объект метаданных
    /// </summary>
    public class MetadataObject
    {
        public double Score { get; set; }
        public bool IsFavorite { get; set; }
    }
}
