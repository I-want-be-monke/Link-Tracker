namespace LinkTracker.Scrapper.Services
{
    /// <summary>
    /// Конфигурация для обработки ссылок
    /// </summary>
    public class LinkProcessingConfiguration
    {
        /// <summary>
        /// Размер батча ссылок для обработки (по умолчанию 100)
        /// </summary>
        public int BatchSize { get; set; } = 100;

        /// <summary>
        /// Количество параллельных потоков для обработки батчей (по умолчанию 1)
        /// </summary>
        public int MaxParallelThreads { get; set; } = 1;

        /// <summary>
        /// Максимальный возраст ссылки в днях для проверки (по умолчанию 30)
        /// </summary>
        public int MaxLinkAgeInDays { get; set; } = 30;
    }

    /// <summary>
    /// Результат обработки батча ссылок
    /// </summary>
    public class LinkBatchProcessResult
    {
        public int ProcessedCount { get; set; }
        public int UpdatedCount { get; set; }
        public int ErrorCount { get; set; }
        public List<(int LinkId, string Url, Exception Exception)> Errors { get; set; } = new();
        public TimeSpan ProcessingTime { get; set; }
    }
}
