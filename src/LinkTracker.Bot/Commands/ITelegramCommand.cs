using Telegram.Bot.Types;

namespace LinkTracker.Bot.Commands
{
    public interface ITelegramCommand
    {
        bool CanHandle(Message message);
        Task HandleAsync(Message message, CancellationToken cancellationToken);
    }
}