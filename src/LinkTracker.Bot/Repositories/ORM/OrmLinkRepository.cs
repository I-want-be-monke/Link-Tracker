using LinkTracker.Bot.Data;
using LinkTracker.Bot.Data.Entities;
using LinkTracker.Bot.Models;
using Microsoft.EntityFrameworkCore;

namespace LinkTracker.Bot.Repositories.ORM
{
    public class OrmLinkRepository : ILinkRepository
    {
        private readonly LinkTrackerDbContext _context;
        private readonly ILogger<OrmLinkRepository> _logger;

        public OrmLinkRepository(LinkTrackerDbContext context, ILogger<OrmLinkRepository> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task AddAsync(long chatId, string url, IEnumerable<string> tags, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(url);

            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            try
            {
                // Create a linked CancellationTokenSource with 15-second timeout for DB operations
                // to prevent the polling loop from being blocked indefinitely
                using (var dbTimeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                {
                    dbTimeoutCts.CancelAfter(TimeSpan.FromSeconds(15));
                    var dbCancellationToken = dbTimeoutCts.Token;

                    using (var transaction = await _context.Database.BeginTransactionAsync(dbCancellationToken))
                    {
                        try
                        {
                            // Получаем или создаём ссылку
                            var existingLink = await _context.Links
                                .FirstOrDefaultAsync(l => l.Url == url, dbCancellationToken);

                            LinkEntity link;
                            if (existingLink == null)
                            {
                                link = new LinkEntity
                                {
                                    Url = url,
                                    AddedAt = DateTime.UtcNow,
                                    Status = 0
                                };
                                _context.Links.Add(link);
                                await _context.SaveChangesAsync(dbCancellationToken);
                                _logger.LogInformation("Created new link with URL: {Url}", url);
                            }
                            else
                            {
                                link = existingLink;
                            }

                            // Проверяем, не существует ли уже LinkChat для этого чата и ссылки
                            var existingLinkChat = await _context.LinkChats
                                .FirstOrDefaultAsync(lc => lc.LinkId == link.Id && lc.ChatId == chatId, dbCancellationToken);

                            if (existingLinkChat == null)
                            {
                                // Создаём новую подписку ссылка-чат
                                var linkChat = new LinkChat
                                {
                                    LinkId = link.Id,
                                    ChatId = chatId
                                };
                                _context.LinkChats.Add(linkChat);
                                await _context.SaveChangesAsync(dbCancellationToken);
                                _logger.LogInformation("Created link-chat subscription for ChatId: {ChatId}, Url: {Url}", chatId, url);
                            }

                            // Обрабатываем теги (независимо от того, существует ли уже подписка)
                            var tagList = tags?.ToList() ?? new List<string>();
                            if (tagList.Count > 0)
                            {
                                var tagNames = tagList
                                    .Distinct()
                                    .ToList();

                                // Получаем существующие теги и создаём недостающие
                                var existingTags = await _context.Tags
                                    .Where(t => tagNames.Contains(t.Name))
                                    .ToListAsync(dbCancellationToken);

                                var existingTagNames = existingTags.Select(t => t.Name).ToHashSet();
                                var newTagNames = tagNames.Where(t => !existingTagNames.Contains(t)).ToList();

                                // Добавляем новые теги в контекст
                                List<Tag> newTags = new();
                                foreach (var tagName in newTagNames)
                                {
                                    var newTag = new Tag { Name = tagName };
                                    _context.Tags.Add(newTag);
                                    newTags.Add(newTag);
                                }


                                if (newTags.Count > 0)
                                {
                                    await _context.SaveChangesAsync(dbCancellationToken);
                                    _logger.LogInformation("Created {TagCount} new tags", newTags.Count);
                                }

                                var allTags = existingTags.Concat(newTags).ToList();

                                // Получаем существующие связи ссылка-тег
                                var existingLinkTags = await _context.LinkTags
                                    .Where(lt => lt.LinkId == link.Id && allTags.Select(t => t.Id).Contains(lt.TagId))
                                    .ToListAsync(dbCancellationToken);

                                var existingTagIds = existingLinkTags.Select(lt => lt.TagId).ToHashSet();

                                // Добавляем новые связи ссылка-тег
                                List<LinkTag> linkTagsToAdd = new();
                                foreach (var tag in allTags)
                                {
                                    if (!existingTagIds.Contains(tag.Id))
                                    {
                                        var linkTag = new LinkTag
                                        {
                                            LinkId = link.Id,
                                            TagId = tag.Id
                                        };
                                        _context.LinkTags.Add(linkTag);
                                        linkTagsToAdd.Add(linkTag);
                                    }
                                }

                                // Сохраняем связи за один раз
                                if (linkTagsToAdd.Count > 0)
                                {
                                    await _context.SaveChangesAsync(dbCancellationToken);
                                    _logger.LogInformation("Associated {LinkTagCount} tags with link {LinkId}", linkTagsToAdd.Count, link.Id);
                                }
                            }

                            await transaction.CommitAsync(dbCancellationToken);
                            _logger.LogInformation("Successfully added link: {Url} for chat {ChatId}", url, chatId);
                        }
                        catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UNIQUE constraint failed") ?? false)
                        {
                            await transaction.RollbackAsync(dbCancellationToken);
                            _logger.LogWarning("Link or tag already exists: {Url} for chat {ChatId}", url, chatId);
                            throw;
                        }
                        catch (Exception ex)
                        {
                            await transaction.RollbackAsync(dbCancellationToken);
                            _logger.LogError(ex, "Error adding link: {Url} for chat {ChatId}", url, chatId);
                            throw;
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Add operation was cancelled for URL: {Url}", url);
                throw;
            }
        }

        public async Task<bool> RemoveAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(url);

            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            try
            {
                using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
                {
                    try
                    {
                        var link = await _context.Links
                            .FirstOrDefaultAsync(l => l.Url == url, cancellationToken);

                        if (link == null)
                        {
                            _logger.LogDebug("Link not found for removal: {Url}", url);
                            return false;
                        }

                        var linkChat = await _context.LinkChats
                            .FirstOrDefaultAsync(lc => lc.LinkId == link.Id && lc.ChatId == chatId, cancellationToken);

                        if (linkChat == null)
                        {
                            _logger.LogDebug("LinkChat not found for removal - ChatId: {ChatId}, Url: {Url}", chatId, url);
                            return false;
                        }

                        // Удаляем подписку
                        _context.LinkChats.Remove(linkChat);
                        await _context.SaveChangesAsync(cancellationToken);
                        _logger.LogInformation("Removed link-chat subscription for ChatId: {ChatId}, Url: {Url}", chatId, url);

                        // Проверяем, есть ли ещё подписки на эту ссылку
                        var hasSubscriptions = await _context.LinkChats
                            .AnyAsync(lc => lc.LinkId == link.Id, cancellationToken);

                        if (!hasSubscriptions)
                        {
                            // Удаляем все связанные теги (на случай отсутствия каскадного удаления)
                            var linkTags = await _context.LinkTags
                                .Where(lt => lt.LinkId == link.Id)
                                .ToListAsync(cancellationToken);

                            if (linkTags.Count > 0)
                            {
                                _context.LinkTags.RemoveRange(linkTags);
                                await _context.SaveChangesAsync(cancellationToken);
                            }

                            // Удаляем саму ссылку
                            _context.Links.Remove(link);
                            await _context.SaveChangesAsync(cancellationToken);
                            _logger.LogInformation("Removed link with no remaining subscriptions: {Url}", url);
                        }

                        await transaction.CommitAsync(cancellationToken);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        _logger.LogError(ex, "Error removing link: {Url} from chat {ChatId}", url, chatId);
                        throw;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Remove operation was cancelled for URL: {Url}", url);
                throw;
            }
        }

        public async Task<IReadOnlyList<Link>> GetByChatIdAsync(long chatId, string? tag = null, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            try
            {
                var linksQuery = _context.LinkChats
                    .AsNoTracking()
                    .Where(lc => lc.ChatId == chatId)
                    .Join(_context.Links.AsNoTracking(),
                        lc => lc.LinkId,
                        l => l.Id,
                        (lc, l) => l);

                List<LinkEntity> links;

                if (tag != null)
                {
                    var tagEntity = await _context.Tags
                        .AsNoTracking()
                        .FirstOrDefaultAsync(t => t.Name == tag, cancellationToken);

                    if (tagEntity == null)
                    {
                        _logger.LogDebug("Tag not found: {Tag}", tag);
                        return new List<Link>().AsReadOnly();
                    }

                    links = await linksQuery
                        .Where(l => _context.LinkTags.AsNoTracking()
                            .Where(lt => lt.LinkId == l.Id && lt.TagId == tagEntity.Id)
                            .Any())
                        .ToListAsync(cancellationToken);
                }
                else
                {
                    links = await linksQuery.ToListAsync(cancellationToken);
                }

                if (links.Count == 0)
                {
                    _logger.LogDebug("No links found for chat {ChatId}{TagFilter}", chatId, tag != null ? $" with tag '{tag}'" : "");
                    return new List<Link>().AsReadOnly();
                }

                var linkIds = links.Select(l => l.Id).ToList();

                // Получаем теги для всех ссылок одним запросом
                var linkTags = await _context.LinkTags
                    .AsNoTracking()
                    .Where(lt => linkIds.Contains(lt.LinkId))
                    .Join(_context.Tags.AsNoTracking(),
                        lt => lt.TagId,
                        t => t.Id,
                        (lt, t) => new { lt.LinkId, t.Name })
                    .GroupBy(x => x.LinkId)
                    .ToDictionaryAsync(g => g.Key, g => g.Select(x => x.Name).ToList(), cancellationToken);

                var result = links
                    .OrderByDescending(l => l.AddedAt)
                    .Select(l => new Link
                    {
                        Id = l.Id,
                        ChatId = chatId,
                        Url = l.Url,
                        AddedAt = l.AddedAt,
                        Tags = linkTags.ContainsKey(l.Id) ? (IList<string>)linkTags[l.Id] : new List<string>()
                    })
                    .ToList()
                    .AsReadOnly();

                _logger.LogDebug("Retrieved {LinkCount} links for chat {ChatId}{TagFilter}", result.Count, chatId, tag != null ? $" with tag '{tag}'" : "");
                return result;
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("GetByChatId operation was cancelled for chat {ChatId}", chatId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving links for chat {ChatId}", chatId);
                throw;
            }
        }

        public async Task<bool> ExistsAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }
            ArgumentException.ThrowIfNullOrWhiteSpace(url);

            try
            {
                var exists = await _context.LinkChats
                    .AsNoTracking()
                    .Where(lc => lc.ChatId == chatId)
                    .Join(_context.Links.AsNoTracking(),
                        lc => lc.LinkId,
                        l => l.Id,
                        (lc, l) => l)
                    .AnyAsync(l => l.Url == url, cancellationToken);

                _logger.LogDebug("Link existence check for chat {ChatId}, url {Url}: {Exists}", chatId, url, exists);
                return exists;
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Exists operation was cancelled for chat {ChatId}, url {Url}", chatId, url);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking link existence for chat {ChatId}, url {Url}", chatId, url);
                throw;
            }
        }

        public async Task<IReadOnlyList<string>> GetAllTagsForChatAsync(long chatId, CancellationToken cancellationToken = default)
        {
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            try
            {
                var tags = await _context.LinkChats
                    .AsNoTracking()
                    .Where(lc => lc.ChatId == chatId)
                    .Join(_context.LinkTags.AsNoTracking(),
                        lc => lc.LinkId,
                        lt => lt.LinkId,
                        (lc, lt) => lt.TagId)
                    .Distinct()
                    .Join(_context.Tags.AsNoTracking(),
                        tagId => tagId,
                        t => t.Id,
                        (tagId, t) => t.Name)
                    .OrderBy(name => name)
                    .ToListAsync(cancellationToken);

                _logger.LogDebug("Retrieved {TagCount} unique tags for chat {ChatId}", tags.Count, chatId);
                return tags.AsReadOnly();
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("GetAllTagsForChat operation was cancelled for chat {ChatId}", chatId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving tags for chat {ChatId}", chatId);
                throw;
            }
        }

        public async Task<bool> UpdateTagsAsync(long chatId, string url, IEnumerable<string> newTags, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(url, nameof(url));
            if (chatId <= 0)
            {
                throw new ArgumentException("Chat ID must be greater than 0", nameof(chatId));
            }

            try
            {
                using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
                {
                    try
                    {
                        var link = await _context.Links
                            .FirstOrDefaultAsync(l => l.Url == url, cancellationToken);

                        if (link == null)
                        {
                            _logger.LogDebug("Link not found to update tags: {Url}", url);
                            return false;
                        }

                        var linkChat = await _context.LinkChats
                            .FirstOrDefaultAsync(lc => lc.LinkId == link.Id && lc.ChatId == chatId, cancellationToken);

                        if (linkChat == null)
                        {
                            _logger.LogDebug("LinkChat not found for tag update - ChatId: {ChatId}, Url: {Url}", chatId, url);
                            return false;
                        }

                        // Получаем все существующие теги для этой ссылки
                        var existingLinkTags = await _context.LinkTags
                            .Where(lt => lt.LinkId == link.Id)
                            .ToListAsync(cancellationToken);

                        // Удаляем старые теги
                        _context.LinkTags.RemoveRange(existingLinkTags);
                        await _context.SaveChangesAsync(cancellationToken);

                        // Добавляем новые теги
                        var tagList = newTags?.ToList() ?? new List<string>();
                        if (tagList.Count > 0)
                        {
                            var tagNames = tagList.Distinct().ToList();

                            // Получаем или создаём теги
                            var existingTags = await _context.Tags
                                .Where(t => tagNames.Contains(t.Name))
                                .ToListAsync(cancellationToken);

                            var existingTagNames = existingTags.Select(t => t.Name).ToHashSet();
                            var newTagNames = tagNames.Where(t => !existingTagNames.Contains(t)).ToList();

                            List<Tag> tagsToAdd = new();
                            foreach (var tagName in newTagNames)
                            {
                                var newTag = new Tag { Name = tagName };
                                _context.Tags.Add(newTag);
                                tagsToAdd.Add(newTag);
                            }

                            if (tagsToAdd.Count > 0)
                            {
                                await _context.SaveChangesAsync(cancellationToken);
                                _logger.LogInformation("Created {TagCount} new tags for update", tagsToAdd.Count);
                            }

                            var allTags = existingTags.Concat(tagsToAdd).ToList();

                            // Добавляем новые связи ссылка-тег
                            List<LinkTag> linkTagsToAdd = new();
                            foreach (var tag in allTags)
                            {
                                var linkTag = new LinkTag
                                {
                                    LinkId = link.Id,
                                    TagId = tag.Id
                                };
                                _context.LinkTags.Add(linkTag);
                                linkTagsToAdd.Add(linkTag);
                            }

                            if (linkTagsToAdd.Count > 0)
                            {
                                await _context.SaveChangesAsync(cancellationToken);
                                _logger.LogInformation("Updated {LinkTagCount} tags for link {LinkId}", linkTagsToAdd.Count, link.Id);
                            }
                        }

                        await transaction.CommitAsync(cancellationToken);
                        _logger.LogInformation("Tags updated for link: {Url} in chat {ChatId}", url, chatId);
                        return true;
                    }
                    catch (Exception ex)
                    {
                        await transaction.RollbackAsync(cancellationToken);
                        _logger.LogError(ex, "Error updating tags for link: {Url} in chat {ChatId}", url, chatId);
                        throw;
                    }
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("UpdateTags operation was cancelled for URL: {Url}", url);
                throw;
            }
        }
    }
}
