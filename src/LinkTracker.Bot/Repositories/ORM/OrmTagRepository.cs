using LinkTracker.Bot.Data;
using LinkTracker.Bot.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LinkTracker.Bot.Repositories.ORM
{
    public class OrmTagRepository : ITagRepository
    {
        private readonly LinkTrackerDbContext _context;
        private readonly ILogger<OrmTagRepository> _logger;

        public OrmTagRepository(LinkTrackerDbContext context, ILogger<OrmTagRepository> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task AddAsync(string tagName, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(tagName);

            var normalizedTagName = tagName.Trim().ToLowerInvariant();

            try
            {
                // Try to add the tag, relying on unique constraint in database
                var existingTag = await _context.Tags
                    .FirstOrDefaultAsync(t => t.Name == normalizedTagName, cancellationToken);

                if (existingTag != null)
                {
                    _logger.LogDebug("Tag '{TagName}' already exists", normalizedTagName);
                    return;
                }

                var tag = new Tag { Name = normalizedTagName };
                _context.Tags.Add(tag);
                await _context.SaveChangesAsync(cancellationToken);

                _logger.LogInformation("Tag '{TagName}' successfully added", normalizedTagName);
            }
            catch (DbUpdateException ex) when (ex.InnerException?.Message.Contains("UNIQUE constraint") ?? false)
            {
                // Handle race condition: another thread added the same tag
                _logger.LogDebug("Tag '{TagName}' was added concurrently, ignoring duplicate", normalizedTagName);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Add operation was cancelled for tag '{TagName}'", normalizedTagName);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error adding tag '{TagName}'", normalizedTagName);
                throw;
            }
        }

        public async Task<bool> RemoveAsync(string tagName, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(tagName);

            var normalizedTagName = tagName.Trim();

            try
            {
                var tag = await _context.Tags
                    .FirstOrDefaultAsync(t => t.Name == normalizedTagName, cancellationToken);

                if (tag == null)
                {
                    _logger.LogDebug("Tag '{TagName}' not found for removal", normalizedTagName);
                    return false;
                }

                // Check if tag is used in any LinkTag associations
                var hasAssociations = await _context.LinkTags
                    .AnyAsync(lt => lt.TagId == tag.Id, cancellationToken);

                if (hasAssociations)
                {
                    _logger.LogWarning("Cannot remove tag '{TagName}' because it is associated with links", normalizedTagName);
                    throw new InvalidOperationException(
                        $"Tag '{normalizedTagName}' cannot be removed because it is associated with one or more links. " +
                        "Remove the tag from all links first or delete the associated links.");
                }

                _context.Tags.Remove(tag);
                await _context.SaveChangesAsync(cancellationToken);

                _logger.LogInformation("Tag '{TagName}' successfully removed", normalizedTagName);
                return true;
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Remove operation was cancelled for tag '{TagName}'", normalizedTagName);
                throw;
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error removing tag '{TagName}'", normalizedTagName);
                throw;
            }
        }

        public async Task<List<string>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                var tags = await _context.Tags
                    .OrderBy(t => t.Name)
                    .Select(t => t.Name)
                    .ToListAsync(cancellationToken);

                _logger.LogDebug("Retrieved {TagCount} tags", tags.Count);
                return tags;
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("GetAll operation was cancelled");
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving all tags");
                throw;
            }
        }

        public async Task<bool> ExistsAsync(string tagName, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(tagName);

            var normalizedTagName = tagName.Trim().ToLowerInvariant();

            try
            {
                var exists = await _context.Tags
                    .AnyAsync(t => t.Name == normalizedTagName, cancellationToken);

                return exists;
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Exists operation was cancelled for tag '{TagName}'", normalizedTagName);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking existence of tag '{TagName}'", normalizedTagName);
                throw;
            }
        }
    }
}
