using LinkTracker.Bot.Models;

namespace LinkTracker.Bot.Repositories
{
    public interface IUserStateRepository
    {
        UserState GetOrCreate(long chatId);
        void Update(UserState state);
        void Reset(long chatId);

        ValueTask<UserState> GetOrCreateAsync(long chatId, CancellationToken cancellationToken = default);
        ValueTask UpdateAsync(UserState state, CancellationToken cancellationToken = default);
        ValueTask ResetAsync(long chatId, CancellationToken cancellationToken = default);
    }
}
