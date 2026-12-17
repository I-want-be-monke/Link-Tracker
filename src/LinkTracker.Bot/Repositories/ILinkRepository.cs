using LinkTracker.Bot.Models;

namespace LinkTracker.Bot.Repositories
{
    /// <summary>
    /// Асинхронный интерфейс для управления ссылками и подписками чатов.
    /// Все методы поддерживают CancellationToken для graceful shutdown и отмены операций.
    /// </summary>
    public interface ILinkRepository
    {
        /// <summary>
        /// Добавляет новую ссылку с тегами и подписку пользователя.
        /// </summary>
        /// <param name="chatId">ID чата (должен быть > 0)</param>
        /// <param name="url">URL ссылки (не может быть пустой)</param>
        /// <param name="tags">Коллекция тегов для ссылки (может быть пуста)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        Task AddAsync(long chatId, string url, IEnumerable<string> tags, CancellationToken cancellationToken = default);

        /// <summary>
        /// Удаляет ссылку и подписку пользователя.
        /// </summary>
        /// <param name="chatId">ID чата (должен быть > 0)</param>
        /// <param name="url">URL ссылки (не может быть пустой)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <returns>true если ссылка была удалена, false если ссылка не существовала</returns>
        Task<bool> RemoveAsync(long chatId, string url, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает все ссылки для конкретного чата.
        /// </summary>
        /// <param name="chatId">ID чата (должен быть > 0)</param>
        /// <param name="tag">Опциональный фильтр по тегу (если не указан, возвращает все ссылки)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <returns>Неизменяемый список ссылок (отсортирован по дате добавления по убыванию)</returns>
        Task<IReadOnlyList<Link>> GetByChatIdAsync(long chatId, string? tag = null, CancellationToken cancellationToken = default);

        /// <summary>
        /// Проверяет наличие ссылки в подписках чата.
        /// </summary>
        /// <param name="chatId">ID чата (должен быть > 0)</param>
        /// <param name="url">URL ссылки (не может быть пустой)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <returns>true если ссылка подписана для чата, false иначе</returns>
        Task<bool> ExistsAsync(long chatId, string url, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает все уникальные теги для конкретного чата.
        /// Полезно для автодополнения и отображения списка доступных тегов.
        /// </summary>
        /// <param name="chatId">ID чата (должен быть > 0)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <returns>Неизменяемый список уникальных тегов</returns>
        Task<IReadOnlyList<string>> GetAllTagsForChatAsync(long chatId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Обновляет теги существующей ссылки в подписках чата.
        /// </summary>
        /// <param name="chatId">ID чата (должен быть > 0)</param>
        /// <param name="url">URL ссылки (не может быть пустой)</param>
        /// <param name="newTags">Новая коллекция тегов</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <returns>true если теги были обновлены, false если ссылка не существует</returns>
        Task<bool> UpdateTagsAsync(long chatId, string url, IEnumerable<string> newTags, CancellationToken cancellationToken = default);
    }
}
