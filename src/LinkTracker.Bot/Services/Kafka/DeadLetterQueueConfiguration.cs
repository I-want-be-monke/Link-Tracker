namespace LinkTracker.Bot.Services.Kafka
{
    /// <summary>
    /// Конфигурация для Dead Letter Queue
    /// </summary>
    public class DeadLetterQueueConfiguration
    {
        /// <summary>
        /// Включена ли поддержка DLQ
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Название топика для DLQ
        /// </summary>
        public string TopicName { get; set; } = "link-updates-dlq";

        /// <summary>
        /// Максимальное количество повторных попыток перед отправкой в DLQ
        /// </summary>
        public int MaxRetries { get; set; } = 3;

        /// <summary>
        /// Задержка перед повтором в миллисекундах
        /// </summary>
        public int RetryBackoffMs { get; set; } = 1000;

        /// <summary>
        /// Время жизни сообщения в очереди повторных попыток (в минутах)
        /// </summary>
        public int RetryMessageTtlMinutes { get; set; } = 60;
    }
}
