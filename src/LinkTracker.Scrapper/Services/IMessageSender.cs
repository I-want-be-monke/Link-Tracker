namespace LinkTracker.Scrapper.Services
{
    /// <summary>
    /// Интерфейс для отправки сообщений об обновлениях
    /// </summary>
    public interface IMessageSender
    {
        /// <summary>
        /// Отправляет сообщение об обновлении ссылки
        /// </summary>
        /// <returns>true если сообщение успешно отправлено, false если произошла ошибка</returns>
        Task<bool> SendUpdateMessageAsync(long chatId, LinkUpdateMessage message, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Сообщение об обновлении ссылки
    /// </summary>
    public class LinkUpdateMessage
    {
        public string Url { get; set; } = string.Empty;
        public string UpdateType { get; set; } = string.Empty; // "NewIssue", "NewPullRequest", "NewAnswer", "NewComment"
        public string Title { get; set; } = string.Empty; // название Issue/PR/вопроса
        public string Author { get; set; } = string.Empty; // имя пользователя автора
        public DateTime CreatedAt { get; set; }
        public string Preview { get; set; } = string.Empty; // первые 200 символов описания
    }
}
