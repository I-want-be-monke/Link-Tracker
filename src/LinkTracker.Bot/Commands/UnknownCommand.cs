using LinkTracker.Bot.Services;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Commands
{
    public class UnknownCommand : ITelegramCommand
    {
        private readonly ITelegramBotClient _botClient;
        private readonly IKeyboardProvider _keyboardProvider;
        private readonly ILogger<UnknownCommand> _logger;

        public UnknownCommand(
            ITelegramBotClient botClient,
            IKeyboardProvider keyboardProvider,
            ILogger<UnknownCommand> logger)
        {
            _botClient = botClient;
            _keyboardProvider = keyboardProvider;
            _logger = logger;
        }

        public bool CanHandle(Message message)
        {
            // Всегда true, но используется в последнюю очередь (fallback)
            return true;
        }

        public async Task HandleAsync(Message message, CancellationToken cancellationToken)
        {
            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            var chatId = message.Chat.Id;
            var messageText = message.Text ?? "<не текст>";

            using (_logger.BeginScope(new Dictionary<string, object>
            {
                ["ChatId"] = chatId,
                ["Command"] = "unknown",
                ["ReceivedText"] = messageText.Length > 100 ? messageText[..100] + "..." : messageText
            }))
            {
                try
                {
                    _logger.LogInformation("Обработка неизвестной команды");

                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: "Неизвестная команда. Используйте /help для справки.",
                        replyMarkup: _keyboardProvider.GetMainKeyboard(),
                        cancellationToken: cancellationToken);

                    _logger.LogDebug("Ответ об неизвестной команде отправлен");
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning("Операция отменена");
                    // Не отправляем сообщение об ошибке
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при обработке неизвестной команды");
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
                    text: "Произошла ошибка при обработке команды. Пожалуйста, попробуйте позже.",
                    replyMarkup: _keyboardProvider.GetMainKeyboard(),
                    cancellationToken: cancellationToken);
            }
            catch (Exception sendEx)
            {
                _logger.LogError(sendEx, "Не удалось отправить сообщение об ошибке пользователю {ChatId}", chatId);
            }
        }
    }
}