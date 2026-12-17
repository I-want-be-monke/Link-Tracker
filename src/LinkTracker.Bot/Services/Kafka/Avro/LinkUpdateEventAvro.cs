namespace LinkTracker.Bot.Services.Kafka.Avro
{
    /// <summary>
    /// Представление события об обновлении ссылки в Avro формате
    /// </summary>
    public record LinkUpdateEventAvro
    {
        /// <summary>
        /// Уникальный идентификатор события в Outbox
        /// </summary>
        public long eventId { get; set; }

        /// <summary>
        /// ID чата в Telegram
        /// </summary>
        public long chatId { get; set; }

        /// <summary>
        /// ID ссылки
        /// </summary>
        public long linkId { get; set; }

        /// <summary>
        /// Тип события (LinkAdded, LinkUpdated, LinkRemoved и т.д.)
        /// </summary>
        public string eventType { get; set; } = string.Empty;

        /// <summary>
        /// URL ссылки
        /// </summary>
        public string url { get; set; } = string.Empty;

        /// <summary>
        /// Описание ссылки
        /// </summary>
        public string? description { get; set; }

        /// <summary>
        /// Теги ассоциированные со ссылкой
        /// </summary>
        public List<string> tags { get; set; } = new();

        /// <summary>
        /// Время события в мс со времени Unix epoch
        /// </summary>
        public long timestamp { get; set; }

        /// <summary>
        /// Источник события
        /// </summary>
        public string source { get; set; } = "link-tracker-bot";
    }

    /// <summary>
    /// Интерфейс для работы со сценариями Avro
    /// </summary>
    public interface IAvroSchemaRegistry
    {
        /// <summary>
        /// Получает ID схемы из Schema Registry
        /// </summary>
        Task<int> GetSchemaIdAsync(string subject, CancellationToken cancellationToken = default);

        /// <summary>
        /// Регистрирует новую схему в Schema Registry
        /// </summary>
        Task<int> RegisterSchemaAsync(string subject, string schema, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает версию схемы из Schema Registry
        /// </summary>
        Task<string> GetSchemaAsync(int schemaId, CancellationToken cancellationToken = default);
    }
}
