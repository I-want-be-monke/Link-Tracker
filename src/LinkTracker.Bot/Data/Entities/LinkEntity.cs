namespace LinkTracker.Bot.Data.Entities
{
    /// <summary>
    /// Сущность ссылки
    /// </summary>
    public class LinkEntity
    {
        /// <summary>
        /// Уникальный идентификатор ссылки
        /// </summary>
        public int Id { get; set; }

        /// <summary>
        /// URL ссылки
        /// </summary>
        public string Url { get; set; } = string.Empty;

        /// <summary>
        /// Дата добавления ссылки
        /// </summary>
        public DateTime AddedAt { get; set; }

        /// <summary>
        /// Дата последней проверки статуса ссылки
        /// </summary>
        public DateTime? CheckedAt { get; set; }

        /// <summary>
        /// Last known update time from remote source
        /// </summary>
        public DateTime LastUpdatedAt { get; set; } = DateTime.MinValue;

        /// <summary>
        /// Статус ссылки (0 = не изменена, 1 = изменена)
        /// </summary>
        public int Status { get; set; } = (int)LinkStatus.Unchanged;
    }
}
