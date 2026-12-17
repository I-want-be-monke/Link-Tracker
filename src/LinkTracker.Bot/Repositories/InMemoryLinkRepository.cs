using LinkTracker.Bot.Models;
using System.Collections.Concurrent;

namespace LinkTracker.Bot.Repositories
{
    public class InMemoryLinkRepository : ILinkRepository
    {
        private readonly ConcurrentDictionary<string, Link> _links = new();
        private int _nextId = 1;
        private readonly ILogger<InMemoryLinkRepository> _logger;

        public InMemoryLinkRepository(ILogger<InMemoryLinkRepository>? logger = null)
        {
            _logger = logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<InMemoryLinkRepository>.Instance;
        }

        public async Task AddAsync(long chatId, string url, IEnumerable<string> tags, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ArgumentException.ThrowIfNullOrWhiteSpace(url, nameof(url));
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            var key = $"{chatId}:{url}";

            // Process and validate tags: trim whitespace and filter empty strings
            var tagsList = new List<string>();
            if (tags != null)
            {
                tagsList = tags
                    .Select(t => t?.Trim() ?? string.Empty)
                    .Where(t => !string.IsNullOrEmpty(t))
                    .ToList();
            }

            var link = new Link
            {
                Id = Interlocked.Increment(ref _nextId),
                ChatId = chatId,
                Url = url,
                Tags = tagsList,
                AddedAt = DateTime.UtcNow
            };

            if (!_links.TryAdd(key, link))
            {
                throw new InvalidOperationException($"Link already exists in-memory: {url} for chat {chatId}");
            }

            _logger.LogInformation("Link added in-memory: {Url} for chat {ChatId}", url, chatId);
            await Task.CompletedTask.ConfigureAwait(false);
        }

        public async Task<bool> RemoveAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ArgumentException.ThrowIfNullOrWhiteSpace(url, nameof(url));
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            var key = $"{chatId}:{url}";
            bool removed = _links.TryRemove(key, out var _);

            if (removed)
            {
                _logger.LogInformation("Link removed in-memory: {Url} for chat {ChatId}", url, chatId);
            }
            else
            {
                _logger.LogDebug("Link not found to remove in-memory: {Url} for chat {ChatId}", url, chatId);
            }

            return await Task.FromResult(removed).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<Link>> GetByChatIdAsync(long chatId, string? tag = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            var links = _links.Values
                .Where(l => l.ChatId == chatId)
                .Where(l => tag == null || l.Tags.Contains(tag, StringComparer.Ordinal))
                .OrderByDescending(l => l.AddedAt)
                .ToList()
                .AsReadOnly();

            _logger.LogDebug("Retrieved {LinkCount} links for chat {ChatId}{TagFilter} from in-memory storage",
                links.Count, chatId, tag != null ? $" with tag '{tag}'" : "");

            return await Task.FromResult(links).ConfigureAwait(false);
        }

        public async Task<bool> ExistsAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ArgumentException.ThrowIfNullOrWhiteSpace(url, nameof(url));
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            var key = $"{chatId}:{url}";
            bool exists = _links.ContainsKey(key);

            _logger.LogTrace("Link existence check in-memory: {Url} for chat {ChatId}: {Exists}", url, chatId, exists);
            return await Task.FromResult(exists).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<string>> GetAllTagsForChatAsync(long chatId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            var tags = _links.Values
                .Where(l => l.ChatId == chatId && l.Tags.Count > 0)
                .SelectMany(l => l.Tags)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(t => t)
                .ToList()
                .AsReadOnly();

            _logger.LogDebug("Retrieved {TagCount} unique tags for chat {ChatId}", tags.Count, chatId);
            return await Task.FromResult(tags).ConfigureAwait(false);
        }

        public async Task<bool> UpdateTagsAsync(long chatId, string url, IEnumerable<string> newTags, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ArgumentException.ThrowIfNullOrWhiteSpace(url, nameof(url));
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            var key = $"{chatId}:{url}";
            if (!_links.TryGetValue(key, out var originalLink))
            {
                _logger.LogDebug("Link not found to update tags: {Url} for chat {ChatId}", url, chatId);
                return await Task.FromResult(false).ConfigureAwait(false);
            }

            // Process and validate new tags
            var processedTags = new List<string>();
            if (newTags != null)
            {
                processedTags = newTags
                    .Select(t => t?.Trim() ?? string.Empty)
                    .Where(t => !string.IsNullOrEmpty(t))
                    .ToList();
            }

            // Create a new Link object with updated tags for atomic replacement
            var updatedLink = new Link
            {
                Id = originalLink.Id,
                ChatId = originalLink.ChatId,
                Url = originalLink.Url,
                Tags = processedTags,
                AddedAt = originalLink.AddedAt
            };

            // Atomically replace the old link with the new one
            if (_links.TryUpdate(key, updatedLink, originalLink))
            {
                _logger.LogInformation("Tags updated for link: {Url} in chat {ChatId}", url, chatId);
                return await Task.FromResult(true).ConfigureAwait(false);
            }

            // If TryUpdate fails (object reference changed), retry once
            _logger.LogDebug("Concurrent update detected for link: {Url} in chat {ChatId}, retrying", url, chatId);
            if (_links.TryGetValue(key, out var retryLink))
            {
                var retryUpdatedLink = new Link
                {
                    Id = retryLink.Id,
                    ChatId = retryLink.ChatId,
                    Url = retryLink.Url,
                    Tags = processedTags,
                    AddedAt = retryLink.AddedAt
                };

                if (_links.TryUpdate(key, retryUpdatedLink, retryLink))
                {
                    _logger.LogInformation("Tags updated for link (retry): {Url} in chat {ChatId}", url, chatId);
                    return await Task.FromResult(true).ConfigureAwait(false);
                }
            }

            _logger.LogWarning("Failed to update tags for link: {Url} in chat {ChatId} due to concurrent modification", url, chatId);
            return await Task.FromResult(false).ConfigureAwait(false);
        }

        // Synchronous methods for backward compatibility with existing tests
        /// <summary>
        /// Synchronous wrapper for AddAsync (for tests only)
        /// </summary>
        public void Add(long chatId, string url, string? tags)
        {
            AddAsync(chatId, url, string.IsNullOrWhiteSpace(tags) ? new List<string>() : tags.Split(",").Select(t => t.Trim()).ToList(), CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous wrapper for AddAsync with IEnumerable tags (for tests only)
        /// </summary>
        public void Add(long chatId, string url, IEnumerable<string>? tags)
        {
            AddAsync(chatId, url, tags ?? new List<string>(), CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous wrapper for RemoveAsync (for tests only)
        /// </summary>
        public void Remove(long chatId, string url)
        {
            RemoveAsync(chatId, url, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous wrapper for ExistsAsync (for tests only)
        /// </summary>
        public bool Exists(long chatId, string url)
        {
            return ExistsAsync(chatId, url, CancellationToken.None).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Synchronous wrapper for GetByChatIdAsync (for tests only)
        /// </summary>
        public List<Link> GetByChatId(long chatId, string? tag = null)
        {
            var result = GetByChatIdAsync(chatId, tag, CancellationToken.None).GetAwaiter().GetResult();
            return result.ToList();
        }
    }
}
