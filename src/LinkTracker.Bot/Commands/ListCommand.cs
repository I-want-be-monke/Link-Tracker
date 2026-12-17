using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using System.Text;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Commands
{
    public class ListCommand : ITelegramCommand
    {
        private readonly ITelegramBotClient _botClient;
        private readonly ILinkRepository _linkRepository;
        private readonly IUserStateRepository _userStateRepository;
        private readonly IKeyboardProvider _keyboardProvider;
        private readonly ILogger<ListCommand> _logger;

        public ListCommand(
            ITelegramBotClient botClient,
            ILinkRepository linkRepository,
            IUserStateRepository userStateRepository,
            IKeyboardProvider keyboardProvider,
            ILogger<ListCommand> logger)
        {
            _botClient = botClient;
            _linkRepository = linkRepository;
            _userStateRepository = userStateRepository;
            _keyboardProvider = keyboardProvider;
            _logger = logger;
        }

        public bool CanHandle(Message message)
        {
            return message?.Text?.Trim().StartsWith("/list") == true;
        }

        public async Task HandleAsync(Message message, CancellationToken cancellationToken)
        {
            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            var chatId = message.Chat.Id;
            using (_logger.BeginScope(new Dictionary<string, object>
            {
                ["ChatId"] = chatId,
                ["Command"] = "/list"
            }))
            {
                try
                {
                    _logger.LogInformation("Начало обработки команды /list");


                    await _userStateRepository.ResetAsync(chatId, cancellationToken);


                    string? tag = ParseTag(message.Text);
                    if (!string.IsNullOrEmpty(tag))
                    {
                        _logger.LogDebug("Запрошен список ссылок с тегом {Tag}", tag);
                    }


                    IReadOnlyList<Models.Link> links;
                    try
                    {
                        links = await _linkRepository.GetByChatIdAsync(chatId, tag, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Ошибка при получении ссылок из репозитория");
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "Не удалось получить список ссылок из-за технической ошибки. Попробуйте позже.",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken);
                        return;
                    }


                    if (links.Count == 0)
                    {
                        var emptyMessage = string.IsNullOrEmpty(tag)
                            ? "У вас нет отслеживаемых ссылок."
                            : $"Нет ссылок с тегом '{tag}'.";
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: emptyMessage,
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken);
                        return;
                    }


                    var messageText = BuildLinksMessage(links);
                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: messageText,
                        replyMarkup: _keyboardProvider.GetMainKeyboard(),
                        cancellationToken: cancellationToken);

                    _logger.LogInformation("Успешно отправлен список из {Count} ссылок", links.Count);
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning("Операция отменена пользователем или таймаутом");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Необработанная ошибка при выполнении команды /list");
                    await SafeSendErrorMessage(chatId, cancellationToken);
                }
            }
        }

        private static string? ParseTag(string? commandText)
        {
            if (string.IsNullOrWhiteSpace(commandText))
            {
                return null;
            }

            var parts = commandText.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 1 ? parts[1] : null;
        }

        private static string BuildLinksMessage(IReadOnlyList<Models.Link> links)
        {
            if (links == null || links.Count == 0)
            {
                return string.Empty;
            }

            var sb = new StringBuilder("Ваши отслеживаемые ссылки:\n\n");
            foreach (var link in links)
            {
                sb.Append("🔗 ").AppendLine(link.Url);
                if (link.Tags != null && link.Tags.Count > 0)
                {
                    sb.Append("   Теги: ").AppendLine(string.Join(", ", link.Tags));
                }
                sb.AppendLine(); // пустая строка между ссылками
            }
            return sb.ToString();
        }

        private async Task SafeSendErrorMessage(long chatId, CancellationToken cancellationToken)
        {
            try
            {
                await _botClient.SendMessage(
                    chatId: chatId,
                    text: "Произошла ошибка при выводе списка ссылок. Пожалуйста, попробуйте позже.",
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