using LinkTracker.Bot.Models;
using System.Collections.Concurrent;

namespace LinkTracker.Bot.Repositories
{
    public class InMemoryUserRepository : IUserRepository
    {
        private readonly ConcurrentDictionary<long, User> _users = new();
        private readonly ILogger<InMemoryUserRepository> _logger;

        public InMemoryUserRepository(ILogger<InMemoryUserRepository> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public ValueTask AddOrUpdateAsync(long userId, string username, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
            cancellationToken.ThrowIfCancellationRequested();

            var utcNow = DateTime.UtcNow;
            var isNew = false;

            _users.AddOrUpdate(userId,
                new User { Id = userId, Username = username, FirstSeen = utcNow, LastSeen = utcNow },
                (_, existing) =>
                {
                    // Create a new object to avoid race conditions
                    var updated = new User
                    {
                        Id = existing.Id,
                        Username = username ?? existing.Username,
                        FirstSeen = existing.FirstSeen,
                        LastSeen = utcNow
                    };
                    return updated;
                });

            if (isNew)
            {
                _logger.LogInformation("User with ID {UserId} created with username '{Username}'", userId, username);
            }
            else
            {
                _logger.LogInformation("User with ID {UserId} updated with username '{Username}'", userId, username);
            }

            return default;
        }

        public ValueTask<bool> ContainsAsync(long userId, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(userId);
            cancellationToken.ThrowIfCancellationRequested();

            var exists = _users.ContainsKey(userId);
            return new ValueTask<bool>(exists);
        }
    }
}
