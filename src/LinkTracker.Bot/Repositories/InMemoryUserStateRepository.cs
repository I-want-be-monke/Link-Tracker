using LinkTracker.Bot.Models;
using System.Collections.Concurrent;

namespace LinkTracker.Bot.Repositories
{
    public class InMemoryUserStateRepository : IUserStateRepository
    {
        private readonly ConcurrentDictionary<long, UserState> _states = new();
        private readonly ILogger<InMemoryUserStateRepository> _logger;

        public InMemoryUserStateRepository(ILogger<InMemoryUserStateRepository> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public UserState GetOrCreate(long chatId)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chatId);

            var state = _states.GetOrAdd(chatId, new UserState { ChatId = chatId });
            _logger.LogInformation("User state retrieved or created for ChatId: {ChatId}", chatId);
            return state;
        }

        public void Update(UserState state)
        {
            ArgumentNullException.ThrowIfNull(state);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(state.ChatId);

            _states.AddOrUpdate(state.ChatId, state, (_, _) => state);
            _logger.LogInformation("User state updated for ChatId: {ChatId}, State: {State}", state.ChatId, state.State);
        }

        public void Reset(long chatId)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(chatId);

            var resetState = new UserState { ChatId = chatId, State = UserStateType.None };
            _states.AddOrUpdate(chatId, resetState, (_, _) => resetState);
            _logger.LogInformation("User state reset for ChatId: {ChatId}", chatId);
        }

        public ValueTask<UserState> GetOrCreateAsync(long chatId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new ValueTask<UserState>(GetOrCreate(chatId));
        }

        public ValueTask UpdateAsync(UserState state, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Update(state);
            return default;
        }

        public ValueTask ResetAsync(long chatId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Reset(chatId);
            return default;
        }
    }
}
