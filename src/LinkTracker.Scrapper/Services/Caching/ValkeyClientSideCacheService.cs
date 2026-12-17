using LinkTracker.Scrapper.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using System.Text.Json;

namespace LinkTracker.Scrapper.Services.Caching
{
    /// <summary>
    /// Реализация Valkey кэш-сервиса с поддержкой Client Side Caching (CLIENT TRACKING)
    /// </summary>
    public class ValkeyClientSideCacheService : ICacheService, IAsyncDisposable
    {
        private readonly ValkeySettings _settings;
        private readonly ILogger<ValkeyClientSideCacheService> _logger;
        private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        private IConnectionMultiplexer? _connection;
        private bool _isInitialized;

        // Кэш на стороне клиента для Client Side Caching
        private readonly IMemoryCache _localCache = new MemoryCache(new MemoryCacheOptions());

        public ValkeyClientSideCacheService(
            IOptions<ValkeySettings> options,
            ILogger<ValkeyClientSideCacheService> logger)
        {
            _settings = options.Value;
            _logger = logger;
        }

        /// <summary>
        /// Инициализировать подключение к Valkey кластеру с поддержкой Client Side Caching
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

                // Инициализировать Client Tracking для Client Side Caching
                if (_settings.EnableClientSideCaching)
                {
                    await InitializeClientTrackingAsync();
                }

                _isInitialized = true;

                if (_settings.EnableLogging)
                {
                    _logger.LogInformation(
                        "Valkey cache service initialized with endpoints: {Endpoints}, Client Side Caching: {ClientCachingEnabled}",
                        _settings.Endpoints,
                        _settings.EnableClientSideCaching);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to initialize Valkey connection");
                throw;
            }
        }

        /// <summary>
        /// Инициализировать CLIENT TRACKING для Client Side Caching
        /// </summary>
        private async Task InitializeClientTrackingAsync()
        {
            try
            {
                if (_connection is null)
                {
                    return;
                }

                var db = _connection.GetDatabase();

                // Включить CLIENT TRACKING с OPTIN модом (отслеживать только явно указанные ключи)
                // BCAST - режим трансляции для всех ключей
                // NOLOOP - не получать инвалидации для собственных команд
                await db.ExecuteAsync("CLIENT", "TRACKING", "ON", "OPTIN", "NOLOOP");

                if (_settings.EnableLogging)
                {
                    _logger.LogInformation("CLIENT TRACKING initialized for Client Side Caching");
                }

                // Подписаться на инвалидации кэша
                SetupTrackingSubscription();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to initialize CLIENT TRACKING, Client Side Caching will not be used");
            }
        }

        /// <summary>
        /// Настроить подписку на инвалидации от SERVER INVALIDATE
        /// </summary>
        private void SetupTrackingSubscription()
        {
            try
            {
                if (_connection is null)
                {
                    return;
                }

                // Подписаться на Pub/Sub сообщения об инвалидации
                var pubSub = _connection.GetSubscriber();

                // При CLIENT TRACKING инвалидации приходят через __redis__:invalidate channel
                pubSub.SubscribeAsync(RedisChannel.Literal("__redis__:invalidate"), async (channel, message) =>
                {
                    try
                    {
                        if (_settings.EnableLogging)
                        {
                            _logger.LogDebug("Received cache invalidation: {Message}", message);
                        }

                        // Очистить локальный кэш при инвалидации
                        // Так как IMemoryCache не предоставляет методы очистки по префиксу,
                        // мы создадим новый кэш или будем полагаться на TTL
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error processing cache invalidation");
                    }
                });

                if (_settings.EnableLogging)
                {
                    _logger.LogInformation("Cache tracking subscription initialized");
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to setup tracking subscription");
            }
        }

        public async Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
        {
            try
            {
                await EnsureInitializedAsync();

                // Первая попытка - проверить локальный кэш (Client Side Caching)
                if (_settings.EnableClientSideCaching)
                {
                    if (_localCache.TryGetValue(key, out var cachedValue))
                    {
                        if (_settings.EnableLogging)
                        {
                            _logger.LogDebug("Client-side cache hit for key: {Key}", key);
                        }
                        return (T?)cachedValue;
                    }
                }

                // Вторая попытка - запрос к серверу
                if (_connection is null)
                {
                    _logger.LogWarning("Cache connection is not available, returning null for key: {Key}", key);
                    return default;
                }

                var db = _connection.GetDatabase();

                // Отметить ключ для отслеживания если Client Side Caching включён
                if (_settings.EnableClientSideCaching)
                {
                    await db.ExecuteAsync("CLIENT", "CACHING", "YES");
                }

                var value = await db.StringGetAsync(key);

                if (!value.HasValue)
                {
                    if (_settings.EnableLogging)
                    {
                        _logger.LogDebug("Cache miss for key: {Key}", key);
                    }
                    return default;
                }

                var deserialized = JsonSerializer.Deserialize<T>(value.ToString(), _jsonOptions);

                // Сохранить в локальный кэш если Client Side Caching включён
                if (_settings.EnableClientSideCaching && deserialized is not null)
                {
                    var ttl = TimeSpan.FromSeconds(_settings.LinksCacheTtlSeconds);
                    _localCache.Set(key, deserialized, new MemoryCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = ttl,
                        Size = EstimateSize(value.ToString())
                    });

                    if (_settings.EnableLogging)
                    {
                        _logger.LogDebug("Cached value in client-side cache for key: {Key}", key);
                    }
                }

                if (_settings.EnableLogging)
                {
                    _logger.LogDebug("Server cache hit for key: {Key}", key);
                }

                return deserialized;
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

                // Также сохранить в локальный кэш
                if (_settings.EnableClientSideCaching)
                {
                    _localCache.Set(key, value, new MemoryCacheEntryOptions
                    {
                        AbsoluteExpirationRelativeToNow = expiry,
                        Size = EstimateSize(serialized)
                    });
                }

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

                // Удалить из локального кэша
                if (_settings.EnableClientSideCaching)
                {
                    _localCache.Remove(key);
                }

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

                // Удалить из локального кэша
                if (_settings.EnableClientSideCaching)
                {
                    foreach (var key in keysArray)
                    {
                        _localCache.Remove(key.ToString());
                    }
                }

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

                // Сначала проверить локальный кэш
                if (_settings.EnableClientSideCaching)
                {
                    if (_localCache.TryGetValue(key, out _))
                    {
                        return true;
                    }
                }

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

        /// <summary>
        /// Оценить размер значения для ограничения локального кэша
        /// </summary>
        private long EstimateSize(string value)
        {
            return System.Text.Encoding.UTF8.GetByteCount(value);
        }

        public async ValueTask DisposeAsync()
        {
            if (_connection is not null)
            {
                await _connection.CloseAsync();
                _connection?.Dispose();
            }

            if (_localCache is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}
