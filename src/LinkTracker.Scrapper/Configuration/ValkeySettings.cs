namespace LinkTracker.Scrapper.Configuration
{
    /// <summary>
    /// Настройки для подключения к Valkey кластеру
    /// </summary>
    public class ValkeySettings
    {
        /// <summary>
        /// Endpoints кластера Valkey (например: "localhost:6379,localhost:6380,localhost:6381")
        /// </summary>
        public string Endpoints { get; set; } = "localhost:6379";

        /// <summary>
        /// Парль для подключения к Valkey (если требуется)
        /// </summary>
        public string? Password { get; set; }

        /// <summary>
        /// TTL для кэша ссылок (в секундах). По умолчанию 5 минут
        /// </summary>
        public int LinksCacheTtlSeconds { get; set; } = 300;

        /// <summary>
        /// Включить Client Side Caching для снижения сетевых запросов
        /// </summary>
        public bool EnableClientSideCaching { get; set; } = false;

        /// <summary>
        /// Размер кэша на клиенте для Client Side Caching (в байтах)
        /// </summary>
        public long ClientCachingSizeBytes { get; set; } = 10_000_000; // 10 MB по умолчанию

        /// <summary>
        /// Timeout для операций с Valkey (в миллисекундах)
        /// </summary>
        public int ConnectTimeoutMs { get; set; } = 5000;

        /// <summary>
        /// Максимальное количество попыток переподключения
        /// </summary>
        public int MaxRetries { get; set; } = 3;

        /// <summary>
        /// Включить логирование операций кэша для отладки
        /// </summary>
        public bool EnableLogging { get; set; } = false;
    }
}
