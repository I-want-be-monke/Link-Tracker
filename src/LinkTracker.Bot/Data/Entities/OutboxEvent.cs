namespace LinkTracker.Bot.Data.Entities
{
    /// <summary>
    /// Статус события в Outbox
    /// </summary>
    public enum OutboxEventStatus
    {
        /// <summary>
        /// Событие создано, ждет обработки
        /// </summary>
        Pending = 0,

        /// <summary>
        /// Событие успешно отправлено в Kafka
        /// </summary>
        Sent = 1,

        /// <summary>
        /// Ошибка при отправке события
        /// </summary>
        Failed = 2,

        /// <summary>
        /// Событие отправлено, но ожидает подтверждения
        /// </summary>
        InProgress = 3
    }

    /// <summary>
    /// Сущность для реализации паттерна Transactional Outbox
    /// Гарантирует, что сообщение будет отправлено в Kafka даже при сбое
    /// </summary>
    public class OutboxEvent
    {
        /// <summary>
        /// Уникальный идентификатор события
        /// </summary>
        public long Id { get; set; }

        /// <summary>
        /// ID чата Telegram (для отслеживания)
        /// </summary>
        public long ChatId { get; set; }

        /// <summary>
        /// Тип события (например, "LinkUpdateEvent")
        /// </summary>
        public string EventType { get; set; } = string.Empty;

        /// <summary>
        /// Полезная нагрузка события в JSON формате
        /// </summary>
        public string Payload { get; set; } = string.Empty;

        /// <summary>
        /// Статус события (Pending, Sent, Failed, InProgress)
        /// </summary>
        public OutboxEventStatus Status { get; set; } = OutboxEventStatus.Pending;

        /// <summary>
        /// Текущее количество попыток отправки
        /// </summary>
        public int RetryCount { get; set; } = 0;

        /// <summary>
        /// Максимальное количество повторных попыток
        /// </summary>
        public int MaxRetries { get; set; } = 5;

        /// <summary>
        /// Текст ошибки при последней попытке
        /// </summary>
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// Время создания события
        /// </summary>
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Время последнего обновления события
        /// </summary>
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Время следующей попытки отправки
        /// </summary>
        public DateTime? NextRetryAt { get; set; }

        /// <summary>
        /// Время, когда событие было успешно отправлено
        /// </summary>
        public DateTime? SentAt { get; set; }

        /// <summary>
        /// Внешний ID события в Kafka
        /// </summary>
        public string? KafkaMessageId { get; set; }

        /// <summary>
        /// Версия для оптимистичной блокировки (при необходимости)
        /// </summary>
        public int Version { get; set; } = 0;
    }
}
