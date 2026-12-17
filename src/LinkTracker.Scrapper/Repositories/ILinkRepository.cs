using LinkTracker.Scrapper.Models;

namespace LinkTracker.Scrapper.Repositories
{
    /// <summary>
    /// Интерфейс репозитория для управления ссылками
    /// </summary>
    public interface ILinkRepository
    {
        /// <summary>
        /// Добавляет новую ссылку с тегами для чата
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="url">URL ссылки</param>
        /// <param name="tags">Теги, разделённые запятой</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>Task</returns>
        Task AddAsync(long chatId, string url, string? tags, CancellationToken cancellationToken = default);

        /// <summary>
        /// Удаляет ссылку для чата
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="url">URL ссылки</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>Task</returns>
        Task RemoveAsync(long chatId, string url, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает все ссылки
        /// </summary>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>Список ссылок</returns>
        Task<List<Link>> GetAllAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает все ссылки для конкретного чата
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>Список ссылок</returns>
        Task<List<Link>> GetByChatIdAsync(long chatId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Проверяет существование ссылки для чата
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="url">URL ссылки</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>true, если ссылка существует; иначе false</returns>
        Task<bool> ExistsAsync(long chatId, string url, CancellationToken cancellationToken = default);

        /// <summary>
        /// Обновляет время последней проверки ссылки
        /// </summary>
        /// <param name="linkId">ID ссылки</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>true, если запись была обновлена; иначе false</returns>
        Task<bool> UpdateLastCheckedAtAsync(int linkId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Updates the last known remote update time for a link
        /// </summary>
        /// <param name="linkId">Link ID</param>
        /// <param name="lastKnownUpdate">The last known update time from the remote source</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>true if the record was updated; otherwise false</returns>
        Task<bool> UpdateLastKnownUpdateAsync(int linkId, DateTime? lastKnownUpdate, CancellationToken cancellationToken = default);
    }
}
