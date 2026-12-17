using Telegram.Bot.Polling;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Services;

public interface ITelegramBotClientWrapper
{
    Task SetMyCommandsAsync(IEnumerable<BotCommand> commands, CancellationToken cancellationToken = default);
    void StartReceiving(IUpdateHandler updateHandler, ReceiverOptions receiverOptions, CancellationToken cancellationToken);
    Task DeleteWebhookAsync(CancellationToken cancellationToken = default);
}
