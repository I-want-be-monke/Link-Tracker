using LinkTracker.Scrapper.Configuration;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using System.Text.Json;

namespace LinkTracker.Scrapper.Services.Caching
{
    /// <summary>
    /// Реализация кэш-сервиса на основе Valkey с поддержкой Client Side Caching
    /// </summary>
    public class ValkeyDistributedCacheService : ICacheService, IAsyncDisposable
    {
        private readonly ValkeySettings _settings;
        private readonly ILogger<ValkeyDistributedCacheService> _logger;
        private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        private IConnectionMultiplexer? _connection;
        private bool _isInitialized;

        public ValkeyDistributedCacheService(
            IOptions<ValkeySettings> options,
            ILogger<ValkeyDistributedCacheService> logger)
        {
            _settings = options.Value;
            _logger = logger;
        }

        /// <summary>
        /// Инициализировать подключение к Valkey кластеру
        /// </summary>
        public async Task InitializeAsync()
        {
            if (_isInitialized)
            {
                return;
            }

            try
            {
                var configOptions = ConfigurationOptions.Parse(_settings.Endpoints);
                configOptions.ConnectTimeout = _settings.ConnectTimeoutMs;
                configOptions.AsyncTimeout = _settings.ConnectTimeoutMs;
                configOptions.AllowAdmin = false;

                if (!string.IsNullOrEmpty(_settings.Password))
                {
                    configOptions.Password = _settings.Password;
                }

                _connection = await ConnectionMultiplexer.ConnectAsync(configOptions);

                _connection.ConnectionFailed += (sender, args) =>
                {
                    _logger.LogError("Valkey connection failed: {Message}", args.Exception?.Message);
                };

                _connection.ConnectionRestored += (sender, args) =>
                {
                    _logger.LogInformation("Valkey connection restored");
                };

                _isInitialized = true;

                if (_settings.EnableLogging)
                {
                    _logger.LogInformation("Valkey cache service initialized with endpoints: {Endpoints}", _settings.Endpoints);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to initialize Valkey connection");
                throw;
            }
        }

        public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        {
            try
            {
                await EnsureInitializedAsync();

                if (_connection is null)
                {
                    _logger.LogWarning("Cache connection is not available, returning null for key: {Key}", key);
                    return default;
                }

                var db = _connection.GetDatabase();
                var value = await db.StringGetAsync(key);

                if (!value.HasValue)
                {
                    if (_settings.EnableLogging)
                    {
                        _logger.LogDebug("Cache miss for key: {Key}", key);
                    }
                    return default;
                }

                if (_settings.EnableLogging)
                {
                    _logger.LogDebug("Cache hit for key: {Key}", key);
                }

                return JsonSerializer.Deserialize<T>(value.ToString(), _jsonOptions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reading from cache for key: {Key}", key);
                return default;
            }
        }

        public async Task SetAsync<T>(string key, T value, TimeSpan? ttl = null, CancellationToken cancellationToken = default)
        {
            try
            {
                await EnsureInitializedAsync();

                if (_connection is null)
                {
                    _logger.LogWarning("Cache connection is not available, cannot set key: {Key}", key);
                    return;
                }

                var db = _connection.GetDatabase();
                var serialized = JsonSerializer.Serialize(value, _jsonOptions);
                var expiry = ttl ?? TimeSpan.FromSeconds(_settings.LinksCacheTtlSeconds);

                await db.StringSetAsync(key, serialized, expiry);

                if (_settings.EnableLogging)
                {
                    _logger.LogDebug("Cached key: {Key} with TTL: {TtlSeconds}s", key, expiry.TotalSeconds);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error writing to cache for key: {Key}", key);
            }
        }

        public async Task<bool> DeleteAsync(string key, CancellationToken cancellationToken = default)
        {
            try
            {
                await EnsureInitializedAsync();

                if (_connection is null)
                {
                    _logger.LogWarning("Cache connection is not available, cannot delete key: {Key}", key);
                    return false;
                }

                var db = _connection.GetDatabase();
                var removed = await db.KeyDeleteAsync(key);

                if (_settings.EnableLogging && removed)
                {
                    _logger.LogDebug("Deleted cache key: {Key}", key);
                }

                return removed;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting from cache for key: {Key}", key);
                return false;
            }
        }

        public async Task<long> DeleteByPrefixAsync(string keyPrefix, CancellationToken cancellationToken = default)
        {
            try
            {
                await EnsureInitializedAsync();

                if (_connection is null)
                {
                    _logger.LogWarning("Cache connection is not available, cannot delete keys with prefix: {Prefix}", keyPrefix);
                    return 0;
                }

                var db = _connection.GetDatabase();
                var server = _connection.GetServer(_connection.GetEndPoints().First());

                var keys = server.Keys(pattern: keyPrefix, pageSize: 1000);
                var keysArray = keys.ToArray();

                if (keysArray.Length == 0)
                {
                    return 0;
                }

                var deleted = await db.KeyDeleteAsync(keysArray);

                if (_settings.EnableLogging)
                {
                    _logger.LogDebug("Deleted {DeletedCount} cache keys with prefix: {Prefix}", deleted, keyPrefix);
                }

                return deleted;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting cache keys with prefix: {Prefix}", keyPrefix);
                return 0;
            }
        }

        public async Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
        {
            try
            {
                await EnsureInitializedAsync();

                if (_connection is null)
                {
                    _logger.LogWarning("Cache connection is not available, cannot check key: {Key}", key);
                    return false;
                }

                var db = _connection.GetDatabase();
                return await db.KeyExistsAsync(key);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking existence of cache key: {Key}", key);
                return false;
            }
        }

        public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                await EnsureInitializedAsync();

                if (_connection is null)
                {
                    return false;
                }

                var db = _connection.GetDatabase();
                await db.PingAsync();
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Cache availability check failed");
                return false;
            }
        }

        /// <summary>
        /// Инициализировать подключение при необходимости
        /// </summary>
        private async Task EnsureInitializedAsync()
        {
            if (!_isInitialized)
            {
                await InitializeAsync();
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_connection is not null)
            {
                await _connection.CloseAsync();
                _connection?.Dispose();
            }
        }
    }
}
