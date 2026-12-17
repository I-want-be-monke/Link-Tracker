namespace LinkTracker.Bot.Repositories
{
    public interface IUserRepository
    {
        ValueTask AddOrUpdateAsync(long userId, string username, CancellationToken cancellationToken = default);
        ValueTask<bool> ContainsAsync(long userId, CancellationToken cancellationToken = default);
    }
}