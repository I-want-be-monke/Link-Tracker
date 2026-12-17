namespace LinkTracker.Scrapper.Services
{
    /// <summary>
    /// Сервис для отправки уведомлений об обновлениях ссылок пользователям
    /// </summary>
    public interface INotificationService
    {
        /// <summary>
        /// Отправляет уведомление об обновлении ссылки
        /// </summary>
        /// <param name="chatId">Идентификатор чата Telegram</param>
        /// <param name="url">URL, который был обновлён</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>true, если уведомление успешно отправлено; иначе false</returns>
        Task<bool> NotifyLinkUpdateAsync(long chatId, string url, CancellationToken cancellationToken = default);
    }
}