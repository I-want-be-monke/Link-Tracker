using System.Collections.Concurrent;

namespace LinkTracker.Scrapper.Repositories
{
    /// <summary>
    /// Интерфейс репозитория для управления Telegram чатами
    /// </summary>
    public interface ITelegramChatRepository
    {
        /// <summary>
        /// Добавляет чат в систему отслеживания асинхронно
        /// </summary>
        Task AddAsync(long chatId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Удаляет чат из системы отслеживания асинхронно
        /// </summary>
        Task RemoveAsync(long chatId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Проверяет существование чата асинхронно
        /// </summary>
        Task<bool> ExistsAsync(long chatId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает все зарегистрированные чаты асинхронно
        /// </summary>
        Task<List<long>> GetAllAsync(CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// In-memory реализация репозитория Telegram чатов
    /// </summary>
    public class InMemoryTelegramChatRepository : ITelegramChatRepository
    {
        private readonly ConcurrentDictionary<long, bool> _chats = new();

        /// <summary>
        /// Добавляет чат в памяти асинхронно
        /// </summary>
        public Task AddAsync(long chatId, CancellationToken cancellationToken = default)
        {
            _chats.TryAdd(chatId, true);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Удаляет чат из памяти асинхронно
        /// </summary>
        public Task RemoveAsync(long chatId, CancellationToken cancellationToken = default)
        {
            _chats.TryRemove(chatId, out _);
            return Task.CompletedTask;
        }

        /// <summary>
        /// Проверяет существование чата в памяти асинхронно
        /// </summary>
        public Task<bool> ExistsAsync(long chatId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_chats.ContainsKey(chatId));
        }

        /// <summary>
        /// Получает все чаты из памяти асинхронно
        /// </summary>
        public Task<List<long>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_chats.Keys.ToList());
        }
    }
}
