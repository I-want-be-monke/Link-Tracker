namespace LinkTracker.Scrapper.Clients.GitHub
{
    /// <summary>
    /// Параметры конфигурации для GitHub API клиента
    /// </summary>
    public class GitHubOptions
    {
        /// <summary>
        /// Токен доступа к GitHub API
        /// </summary>
        public string Token { get; set; } = string.Empty;

        /// <summary>
        /// Количество последних issues для получения (по умолчанию 10)
        /// </summary>
        public int IssuesPageSize { get; set; } = 10;

        /// <summary>
        /// Таймаут для HTTP запросов в секундах (по умолчанию 30 секунд)
        /// </summary>
        public int RequestTimeoutSeconds { get; set; } = 30;
    }
}
