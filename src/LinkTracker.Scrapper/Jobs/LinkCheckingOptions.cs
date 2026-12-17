namespace LinkTracker.Scrapper.Jobs
{
    /// <summary>
    /// Параметры конфигурации для фонового сервиса проверки ссылок
    /// </summary>
    public class LinkCheckingOptions
    {
        /// <summary>
        /// Интервал между проверками ссылок (по умолчанию 60 секунд)
        /// </summary>
        public TimeSpan CheckInterval { get; set; } = TimeSpan.FromSeconds(60);

        /// <summary>
        /// Максимальное количество последовательных ошибок перед остановкой сервиса (по умолчанию 5)
        /// </summary>
        public int MaxConsecutiveFailures { get; set; } = 5;
    }
}
