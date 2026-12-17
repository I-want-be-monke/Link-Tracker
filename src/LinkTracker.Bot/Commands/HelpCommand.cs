using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Services;
using Telegram.Bot;
using Telegram.Bot.Types;

public class HelpCommand : ITelegramCommand
{
    private readonly ITelegramBotClient _botClient;
    private readonly ILogger<HelpCommand> _logger;
    private readonly IKeyboardProvider _keyboardProvider;
    private readonly IHelpTextProvider _helpTextProvider;

    public HelpCommand(
        ITelegramBotClient botClient,
        ILogger<HelpCommand> logger,
        IKeyboardProvider keyboardProvider,
        IHelpTextProvider helpTextProvider)
    {
        _botClient = botClient;
        _logger = logger;
        _keyboardProvider = keyboardProvider;
        _helpTextProvider = helpTextProvider;
    }

    public bool CanHandle(Message message) => message?.Text?.Trim() == "/help";

    public async Task HandleAsync(Message message, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        using (_logger.BeginScope(new Dictionary<string, object> { ["ChatId"] = chatId, ["Command"] = "/help" }))
        {
            try
            {
                _logger.LogInformation("Обработка команды help");
                var helpText = _helpTextProvider.GetHelpText();
                await _botClient.SendMessage(
                    chatId: chatId,
                    text: helpText,
                    replyMarkup: _keyboardProvider.GetMainKeyboard(),
                    cancellationToken: cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при обработке команды help");
                await SafeSendErrorMessage(chatId, cancellationToken);
            }
        }
    }

    private async Task SafeSendErrorMessage(long chatId, CancellationToken cancellationToken)
    {
        try
        {
            await _botClient.SendMessage(
                chatId: chatId,
                text: "Произошла ошибка при выводе справки. Пожалуйста, попробуйте позже.",
                cancellationToken: cancellationToken);
        }
        catch (Exception sendEx)
        {
            _logger.LogError(sendEx, "Не удалось отправить сообщение об ошибке");
        }
    }
}