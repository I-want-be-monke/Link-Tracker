using LinkTracker.Scrapper.Models;
using System.Collections.Concurrent;

namespace LinkTracker.Scrapper.Repositories
{
    /// <summary>
    /// In-memory реализация репозитория ссылок для тестирования
    /// </summary>
    public class InMemoryLinkRepository : ILinkRepository
    {
        private readonly ConcurrentDictionary<string, Link> _links = new();
        private int _nextId = 1;

        /// <summary>
        /// Добавляет ссылку в памяти асинхронно
        /// </summary>
        public Task AddAsync(long chatId, string url, string? tags, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("URL не может быть пустым", nameof(url));
            }

            var key = $"{chatId}:{url}";

            // Проверка существования
            if (_links.ContainsKey(key))
            {
                throw new InvalidOperationException($"Ссылка {url} уже добавлена для этого чата");
            }

            // Parse tags string to list
            var tagsList = new List<string>();
            if (!string.IsNullOrWhiteSpace(tags))
            {
                tagsList = tags
                    .Split(",", StringSplitOptions.RemoveEmptyEntries)
                    .Select(t => t.Trim())
                    .Where(t => !string.IsNullOrEmpty(t))
                    .ToList();
            }

            var link = new Link
            {
                Id = Interlocked.Increment(ref _nextId),
                ChatId = chatId,
                Url = url,
                Tags = tagsList,
                AddedAt = DateTime.UtcNow,
                LastUpdatedAt = DateTime.UtcNow
            };
            _links.TryAdd(key, link);

            return Task.CompletedTask;
        }

        /// <summary>
        /// Удаляет ссылку из памяти асинхронно
        /// </summary>
        public Task RemoveAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                throw new ArgumentException("URL не может быть пустым", nameof(url));
            }

            var key = $"{chatId}:{url}";
            _links.TryRemove(key, out _);

            return Task.CompletedTask;
        }

        /// <summary>
        /// Получает все ссылки из памяти асинхронно
        /// </summary>
        public Task<List<Link>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_links.Values.ToList());
        }

        /// <summary>
        /// Получает все ссылки для конкретного чата из памяти асинхронно
        /// </summary>
        public Task<List<Link>> GetByChatIdAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            var result = _links.Values
                .Where(l => l.ChatId == chatId)
                .ToList();

            return Task.FromResult(result);
        }

        /// <summary>
        /// Проверяет существование ссылки в памяти асинхронно
        /// </summary>
        public Task<bool> ExistsAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                return Task.FromResult(false);
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                return Task.FromResult(false);
            }

            var key = $"{chatId}:{url}";
            return Task.FromResult(_links.ContainsKey(key));
        }

        /// <summary>
        /// Обновляет время последней проверки ссылки асинхронно
        /// </summary>
        public Task<bool> UpdateLastCheckedAtAsync(int linkId, CancellationToken cancellationToken = default)
        {
            if (linkId <= 0)
            {
                throw new ArgumentException("Link ID должен быть больше 0", nameof(linkId));
            }

            var link = _links.Values.FirstOrDefault(l => l.Id == linkId);
            if (link == null)
            {
                return Task.FromResult(false);
            }

            link.LastUpdatedAt = DateTime.UtcNow;

            return Task.FromResult(true);
        }

        /// <summary>
        /// Updates the last known remote update time for a link
        /// </summary>
        public Task<bool> UpdateLastKnownUpdateAsync(int linkId, DateTime? lastKnownUpdate, CancellationToken cancellationToken = default)
        {
            if (linkId <= 0)
            {
                throw new ArgumentException("Link ID должен быть больше 0", nameof(linkId));
            }

            var link = _links.Values.FirstOrDefault(l => l.Id == linkId);
            if (link == null)
            {
                return Task.FromResult(false);
            }

            link.LastKnownUpdate = lastKnownUpdate;
            return Task.FromResult(true);
        }
    }
}
