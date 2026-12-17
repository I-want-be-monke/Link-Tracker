using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using Telegram.Bot;
using Telegram.Bot.Types;

public class CancelCommand : ITelegramCommand
{
    private readonly ITelegramBotClient _botClient;
    private readonly IUserStateRepository _userStateRepository;
    private readonly ILogger<CancelCommand> _logger;
    private readonly IKeyboardProvider _keyboardProvider;

    public CancelCommand(
        ITelegramBotClient botClient,
        IUserStateRepository userStateRepository,
        ILogger<CancelCommand> logger,
        IKeyboardProvider keyboardProvider)
    {
        _botClient = botClient;
        _userStateRepository = userStateRepository;
        _logger = logger;
        _keyboardProvider = keyboardProvider;
    }

    public bool CanHandle(Message message) => message?.Text?.Trim() == "/cancel";

    public async Task HandleAsync(Message message, CancellationToken cancellationToken)
    {
        var chatId = message.Chat.Id;
        using (_logger.BeginScope(new Dictionary<string, object> { ["ChatId"] = chatId, ["Command"] = "/cancel" }))
        {
            try
            {
                _logger.LogInformation("Обработка команды отмены");
                await _userStateRepository.ResetAsync(chatId, cancellationToken);
                await _botClient.SendMessage(
                    chatId: chatId,
                    text: "Операция отменена. Выберите команду:",
                    replyMarkup: _keyboardProvider.GetMainKeyboard(),
                    cancellationToken: cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка при обработке команды отмены");
                try
                {
                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: "Произошла ошибка при отмене операции. Пожалуйста, попробуйте позже.",
                        cancellationToken: cancellationToken);
                }
                catch (Exception sendEx)
                {
                    _logger.LogError(sendEx, "Не удалось отправить сообщение об ошибке");
                }
            }
        }
    }
}