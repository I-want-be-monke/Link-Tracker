using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Commands
{
    public class TrackCommand : ITelegramCommand
    {
        private readonly ITelegramBotClient _botClient;
        private readonly IUserStateRepository _userStateRepository;
        private readonly ILinkRepository _linkRepository;
        private readonly IKeyboardProvider _keyboardProvider;
        private readonly ILogger<TrackCommand> _logger;

        public TrackCommand(
            ITelegramBotClient botClient,
            IUserStateRepository userStateRepository,
            ILinkRepository linkRepository,
            IKeyboardProvider keyboardProvider,
            ILogger<TrackCommand> logger)
        {
            _botClient = botClient;
            _userStateRepository = userStateRepository;
            _linkRepository = linkRepository;
            _keyboardProvider = keyboardProvider;
            _logger = logger;
        }

        public bool CanHandle(Message message)
        {
            return message?.Text?.Trim() == "/track";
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
                ["Command"] = "/track"
            }))
            {
                try
                {
                    _logger.LogInformation("Начало обработки команды /track");

                    // 1. Получаем текущее состояние пользователя (или создаём новое)
                    var state = await _userStateRepository.GetOrCreateAsync(chatId, cancellationToken).ConfigureAwait(false);

                    // 2. Проверяем, не занят ли пользователь другим диалогом
                    if (state.State != Models.UserStateType.None && state.State != Models.UserStateType.AwaitingLink)
                    {
                        _logger.LogWarning("Пользователь уже в процессе {CurrentState}, прерываем команду /track", state.State);
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "Сначала завершите текущую операцию с помощью /cancel.",
                            replyMarkup: _keyboardProvider.GetCancelKeyboard(),
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                        return;
                    }


                    state.State = Models.UserStateType.AwaitingLink;
                    state.PendingLink = null;
                    await _userStateRepository.UpdateAsync(state, cancellationToken).ConfigureAwait(false);

                    _logger.LogInformation("Состояние пользователя изменено на AwaitingLink");


                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: "Пожалуйста, отправьте ссылку для отслеживания:",
                        replyMarkup: _keyboardProvider.GetCancelKeyboard(),
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    _logger.LogInformation("Команда /track успешно обработана, ожидается ввод ссылки");
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning("Операция отменена пользователем или таймаутом");
                    // Не отправляем сообщение об ошибке, просто выходим
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Необработанная ошибка при выполнении команды /track");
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
                    text: "Произошла ошибка при запуске отслеживания. Пожалуйста, попробуйте позже.",
                    replyMarkup: _keyboardProvider.GetMainKeyboard(), // или клавиатура по умолчанию
                    cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (Exception sendEx)
            {
                _logger.LogError(sendEx, "Не удалось отправить сообщение об ошибке пользователю {ChatId}", chatId);
            }
        }
    }
}
