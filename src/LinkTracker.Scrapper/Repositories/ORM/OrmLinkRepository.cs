using LinkTracker.Bot.Data;
using LinkTracker.Bot.Data.Entities;
using LinkTracker.Scrapper.Models;
using Microsoft.EntityFrameworkCore;

namespace LinkTracker.Scrapper.Repositories.ORM
{
    /// <summary>
    /// ORM-реализация репозитория для управления ссылками с использованием Entity Framework Core
    /// </summary>
    public class OrmLinkRepository : ILinkRepository
    {
        private readonly LinkTrackerDbContext _context;
        private readonly ILogger<OrmLinkRepository> _logger;

        /// <summary>
        /// Инициализирует новый экземпляр <see cref="OrmLinkRepository"/>
        /// </summary>
        /// <param name="context">DbContext для доступа к данным</param>
        /// <param name="logger">Логгер для записи информации и ошибок</param>
        public OrmLinkRepository(LinkTrackerDbContext context, ILogger<OrmLinkRepository> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Добавляет новую ссылку с тегами для чата асинхронно
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="url">URL ссылки</param>
        /// <param name="tags">Теги, разделённые запятой</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <exception cref="ArgumentException">Если chatId <= 0 или url пуста</exception>
        /// <exception cref="InvalidOperationException">Если уже существует данная ссылка для этого чата</exception>
        public async Task AddAsync(long chatId, string url, string? tags, CancellationToken cancellationToken = default)
        {
            // Валидация входных данных
            if (chatId <= 0)
            {
                _logger.LogWarning("Попытка добавить ссылку с некорректным chatId: {ChatId}", chatId);
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                _logger.LogWarning("Попытка добавить ссылку с пустым URL для чата {ChatId}", chatId);
                throw new ArgumentException("URL не может быть пустым", nameof(url));
            }

            url = url.Trim();

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                _logger.LogDebug("Начало добавления ссылки {Url} для чата {ChatId}", url, chatId);

                // Проверка существования ссылки для данного чата
                var linkChatExists = await _context.LinkChats
                    .AnyAsync(lc => lc.ChatId == chatId &&
                                   _context.Links.Any(l => l.Id == lc.LinkId && l.Url == url),
                             cancellationToken);

                if (linkChatExists)
                {
                    _logger.LogWarning("Ссылка {Url} уже существует для чата {ChatId}", url, chatId);
                    throw new InvalidOperationException($"Ссылка {url} уже добавлена для этого чата");
                }

                // Получаем или создаём ссылку
                var link = await _context.Links
                    .FirstOrDefaultAsync(l => l.Url == url, cancellationToken);

                if (link == null)
                {
                    link = new LinkEntity
                    {
                        Url = url,
                        AddedAt = DateTime.UtcNow,
                        Status = (int)LinkStatus.Unchanged
                    };
                    _context.Links.Add(link);
                    // The join rows need the database-generated key, within the same transaction.
                    await _context.SaveChangesAsync(cancellationToken);
                }

                // Добавляем связь с чатом
                var linkChat = new LinkChat
                {
                    LinkId = link.Id,
                    ChatId = chatId
                };
                _context.LinkChats.Add(linkChat);

                // Обработка тегов (если они переданы)
                if (!string.IsNullOrWhiteSpace(tags))
                {
                    var tagNames = tags
                        .Split(',', StringSplitOptions.RemoveEmptyEntries)
                        .Select(t => t.Trim())
                        .Where(t => !string.IsNullOrEmpty(t))
                        .Distinct()
                        .ToList();

                    if (tagNames.Count > 0)
                    {
                        // Получаем существующие теги одним запросом
                        var existingTags = await _context.Tags
                            .Where(t => tagNames.Contains(t.Name))
                            .ToDictionaryAsync(t => t.Name, t => t, cancellationToken);

                        // Определяем новые теги
                        var newTagNames = tagNames.Except(existingTags.Keys).ToList();

                        // Добавляем новые теги
                        var newTags = newTagNames.Select(name => new Tag { Name = name }).ToList();
                        if (newTags.Count > 0)
                        {
                            _context.Tags.AddRange(newTags);
                            await _context.SaveChangesAsync(cancellationToken);
                        }

                        // Собираем все теги для добавления
                        var allTags = existingTags.Values.Concat(
                            _context.Tags.Local.Where(t => newTagNames.Contains(t.Name))
                        ).ToList();

                        // Добавляем связи LinkTag (проверяя на дубликаты)
                        foreach (var tag in allTags)
                        {
                            var linkTagExists = await _context.LinkTags
                                .AnyAsync(lt => lt.LinkId == link.Id && lt.TagId == tag.Id,
                                         cancellationToken);

                            if (!linkTagExists)
                            {
                                _context.LinkTags.Add(new LinkTag { LinkId = link.Id, TagId = tag.Id });
                            }
                        }
                    }
                }

                // Единственный SaveChanges в конце
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                _logger.LogInformation("Ссылка {Url} успешно добавлена для чата {ChatId}", url, chatId);
            }
            catch (DbUpdateException ex)
            {
                await transaction.RollbackAsync(cancellationToken);
                _logger.LogError(ex, "Ошибка БД при добавлении ссылки {Url} для чата {ChatId}", url, chatId);
                throw;
            }
            catch (OperationCanceledException)
            {
                await transaction.RollbackAsync(cancellationToken);
                _logger.LogWarning("Операция добавления ссылки {Url} отменена", url);
                throw;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync(cancellationToken);
                _logger.LogError(ex, "Неожиданная ошибка при добавлении ссылки {Url} для чата {ChatId}", url, chatId);
                throw;
            }
        }

        /// <summary>
        /// Удаляет ссылку для чата асинхронно
        /// </summary>
        /// <remarks>
        /// Если ссылка больше не используется ни одним чатом, она полностью удаляется из БД.
        /// Связанные теги удаляются автоматически благодаря каскадному удалению.
        /// </remarks>
        /// <param name="chatId">ID чата</param>
        /// <param name="url">URL ссылки</param>
        /// <param name="cancellationToken">Токен отмены</param>
        public async Task RemoveAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                _logger.LogWarning("Попытка удалить ссылку с некорректным chatId: {ChatId}", chatId);
                throw new ArgumentException("Chat ID должен быть больше 0", nameof(chatId));
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                _logger.LogWarning("Попытка удалить ссылку с пустым URL для чата {ChatId}", chatId);
                throw new ArgumentException("URL не может быть пустым", nameof(url));
            }

            url = url.Trim();

            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
            try
            {
                _logger.LogDebug("Начало удаления ссылки {Url} для чата {ChatId}", url, chatId);

                // Получаем ссылку
                var link = await _context.Links
                    .FirstOrDefaultAsync(l => l.Url == url, cancellationToken);

                if (link == null)
                {
                    _logger.LogWarning("Ссылка {Url} не найдена при попытке удаления", url);
                    return;
                }

                // Получаем связь LinkChat
                var linkChat = await _context.LinkChats
                    .FirstOrDefaultAsync(lc => lc.LinkId == link.Id && lc.ChatId == chatId,
                                       cancellationToken);

                if (linkChat == null)
                {
                    _logger.LogWarning("Ссылка {Url} не привязана к чату {ChatId}", url, chatId);
                    return;
                }

                // Удаляем связь
                _context.LinkChats.Remove(linkChat);

                // Проверяем, остались ли подписки на эту ссылку
                var hasSubscriptions = await _context.LinkChats
                    .AnyAsync(lc => lc.LinkId == link.Id && lc.ChatId != chatId, cancellationToken);

                // Если нет подписок, удаляем саму ссылку (LinkTag удалятся каскадно)
                if (!hasSubscriptions)
                {
                    _context.Links.Remove(link);
                    _logger.LogDebug("Ссылка {Url} удалена полностью (нет других подписок)", url);
                }

                // Единственный SaveChanges
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);

                _logger.LogInformation("Ссылка {Url} успешно удалена для чата {ChatId}", url, chatId);
            }
            catch (DbUpdateException ex)
            {
                await transaction.RollbackAsync(cancellationToken);
                _logger.LogError(ex, "Ошибка БД при удалении ссылки {Url} для чата {ChatId}", url, chatId);
                throw;
            }
            catch (OperationCanceledException)
            {
                await transaction.RollbackAsync(cancellationToken);
                _logger.LogWarning("Операция удаления ссылки {Url} отменена", url);
                throw;
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync(cancellationToken);
                _logger.LogError(ex, "Неожиданная ошибка при удалении ссылки {Url} для чата {ChatId}", url, chatId);
                throw;
            }
        }

        /// <summary>
        /// Получает все ссылки асинхронно
        /// </summary>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>Список всех ссылок</returns>
        public async Task<List<Link>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return await Subscriptions().ToListAsync(cancellationToken);
        }

        public Task<List<Link>> GetByChatIdAsync(long chatId, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chatId);
            return Subscriptions().Where(link => link.ChatId == chatId).ToListAsync(cancellationToken);
        }

        private IQueryable<Link> Subscriptions()
        {
            return from subscription in _context.LinkChats
                   join link in _context.Links on subscription.LinkId equals link.Id
                   select new Link
                   {
                       Id = link.Id,
                       ChatId = subscription.ChatId,
                       Url = link.Url,
                       AddedAt = link.AddedAt,
                       CheckedAt = link.CheckedAt,
                       LastUpdatedAt = link.LastUpdatedAt,
                       LastKnownUpdate = link.LastUpdatedAt == DateTime.MinValue ? null : link.LastUpdatedAt,
                       Status = link.Status,
                       Tags = (from lt in _context.LinkTags
                               join tag in _context.Tags on lt.TagId equals tag.Id
                               where lt.LinkId == link.Id
                               orderby tag.Name
                               select tag.Name).ToList()
                   };
        }

        /// <summary>
        /// Проверяет существование ссылки для чата асинхронно
        /// </summary>
        /// <param name="chatId">ID чата</param>
        /// <param name="url">URL ссылки</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>true, если ссылка существует для данного чата; иначе false</returns>
        public async Task<bool> ExistsAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                _logger.LogWarning("Попытка проверить существование ссылки для чата с некорректным ID: {ChatId}", chatId);
                return false;
            }

            if (string.IsNullOrWhiteSpace(url))
            {
                _logger.LogWarning("Попытка проверить существование пустой ссылки для чата {ChatId}", chatId);
                return false;
            }

            url = url.Trim();

            var exists = await _context.Links
                .AnyAsync(l => l.Url == url && _context.LinkChats
                    .Any(lc => lc.LinkId == l.Id && lc.ChatId == chatId),
                          cancellationToken);

            _logger.LogDebug("Проверка существования ссылки {Url} для чата {ChatId}: {Exists}", url, chatId, exists);
            return exists;
        }

        /// <summary>
        /// Обновляет время последней проверки ссылки асинхронно
        /// </summary>
        /// <param name="linkId">ID ссылки</param>
        /// <param name="cancellationToken">Токен отмены</param>
        /// <returns>true, если запись была обновлена; иначе false</returns>
        public async Task<bool> UpdateLastCheckedAtAsync(int linkId, CancellationToken cancellationToken = default)
        {
            if (linkId <= 0)
            {
                _logger.LogWarning("Попытка обновить время проверки с некорректным linkId: {LinkId}", linkId);
                throw new ArgumentException("Link ID должен быть больше 0", nameof(linkId));
            }

            _logger.LogDebug("Обновление времени последней проверки для ссылки {LinkId}", linkId);

            var link = await _context.Links
                .FirstOrDefaultAsync(l => l.Id == linkId, cancellationToken);

            if (link == null)
            {
                _logger.LogWarning("Ссылка с ID {LinkId} не найдена при попытке обновления времени проверки", linkId);
                return false;
            }

            link.CheckedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);

            _logger.LogDebug("Время последней проверки для ссылки {LinkId} обновлено на {CheckedAt}", linkId, link.CheckedAt);
            return true;
        }

        /// <summary>
        /// Updates the last known remote update time for a link
        /// </summary>
        /// <param name="linkId">Link ID</param>
        /// <param name="lastKnownUpdate">The last known update time from the remote source</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>true if the record was updated; otherwise false</returns>
        public async Task<bool> UpdateLastKnownUpdateAsync(int linkId, DateTime? lastKnownUpdate, CancellationToken cancellationToken = default)
        {
            if (linkId <= 0)
            {
                _logger.LogWarning("Attempt to update last known update with invalid linkId: {LinkId}", linkId);
                throw new ArgumentException("Link ID must be greater than 0", nameof(linkId));
            }

            _logger.LogDebug("Updating last known update time for link {LinkId} to {LastKnownUpdate}", linkId, lastKnownUpdate);

            var link = await _context.Links
                .FirstOrDefaultAsync(l => l.Id == linkId, cancellationToken);

            if (link == null)
            {
                _logger.LogWarning("Link with ID {LinkId} not found when updating last known update", linkId);
                return false;
            }

            link.LastUpdatedAt = lastKnownUpdate ?? DateTime.UtcNow;
            await _context.SaveChangesAsync(cancellationToken);

            _logger.LogDebug("Last known update time for link {LinkId} updated", linkId);
            return true;
        }
    }
}
