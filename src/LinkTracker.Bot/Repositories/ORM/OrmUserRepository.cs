using LinkTracker.Bot.Data;
using LinkTracker.Bot.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace LinkTracker.Bot.Repositories.ORM
{
    public class OrmUserRepository : IUserRepository
    {
        private readonly LinkTrackerDbContext _context;
        private readonly ILogger<OrmUserRepository> _logger;

        public OrmUserRepository(LinkTrackerDbContext context, ILogger<OrmUserRepository> logger)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async ValueTask AddOrUpdateAsync(long userId, string username, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);

            try
            {
                var chat = await _context.Chats.FindAsync(new object[] { userId }, cancellationToken: cancellationToken);

                if (chat == null)
                {
                    chat = new Chat
                    {
                        Id = userId,
                        Username = username,
                        FirstSeen = DateTime.UtcNow,
                        LastSeen = DateTime.UtcNow
                    };
                    await _context.Chats.AddAsync(chat, cancellationToken);
                    _logger.LogInformation("Новый чат {UserId} добавлен с username {Username}", userId, username);
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(username))
                    {
                        chat.Username = username;
                    }
                    chat.LastSeen = DateTime.UtcNow;
                    _logger.LogDebug("Чат {UserId} обновлён, LastSeen={LastSeen}", userId, chat.LastSeen);
                }

                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Ошибка при сохранении чата {UserId} в базу данных", userId);
                throw;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "Операция AddOrUpdateAsync для чата {UserId} отменена", userId);
                throw;
            }
        }

        public async ValueTask<bool> ContainsAsync(long userId, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);

            try
            {
                return await _context.Chats.AnyAsync(c => c.Id == userId, cancellationToken);
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "Операция ContainsAsync для чата {UserId} отменена", userId);
                throw;
            }
        }
    }
}
