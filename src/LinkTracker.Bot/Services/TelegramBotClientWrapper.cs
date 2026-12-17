using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Services;

public class TelegramBotClientWrapper : ITelegramBotClientWrapper
{
    private readonly ITelegramBotClient _client;
    private readonly ILogger<TelegramBotClientWrapper> _logger;

    public TelegramBotClientWrapper(ITelegramBotClient client, ILogger<TelegramBotClientWrapper> logger)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(logger);

        _client = client;
        _logger = logger;
    }

    public async Task SetMyCommandsAsync(IEnumerable<BotCommand> commands, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commands);

        await _client.SetMyCommands(commands, cancellationToken: cancellationToken);
    }

    public void StartReceiving(IUpdateHandler updateHandler, ReceiverOptions receiverOptions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(updateHandler);
        ArgumentNullException.ThrowIfNull(receiverOptions);

        _logger.LogInformation("Starting to receive updates");
        try
        {
            _client.StartReceiving(updateHandler, receiverOptions, cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error occurred while starting to receive updates");
            throw;
        }
    }

    public async Task DeleteWebhookAsync(CancellationToken cancellationToken = default)
    {
        await _client.DeleteWebhook(cancellationToken: cancellationToken);
    }
}
