namespace LinkTracker.Scrapper.Configuration
{
    /// <summary>
    /// Параметры конфигурации Kafka
    /// </summary>
    public class KafkaSettings
    {
        /// <summary>
        /// Список brokers Kafka через запятую
        /// </summary>
        public string BootstrapServers { get; set; } = "localhost:9092";

        /// <summary>
        /// Топик для отправки уведомлений об обновлении ссылок
        /// </summary>
        public string TopicName { get; set; } = "link-updates";

        /// <summary>
        /// ID группы консьюмеров
        /// </summary>
        public string ConsumerGroupId { get; set; } = "link-tracker-bot";

        /// <summary>
        /// URL Schema Registry для поддержки Avro
        /// </summary>
        public string? SchemaRegistryUrl { get; set; }

        /// <summary>
        /// Таймаут для операций Kafka в миллисекундах
        /// </summary>
        public int OperationTimeoutMs { get; set; } = 30000;

        /// <summary>
        /// Максимальное количество повторных попыток для неудачных сообщений
        /// </summary>
        public int MaxRetries { get; set; } = 3;

        /// <summary>
        /// Задержка перед повтором в миллисекундах
        /// </summary>
        public int RetryBackoffMs { get; set; } = 100;
    }
}
