using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Grpc;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Commands
{
    public class StartCommand : ITelegramCommand
    {
        private readonly ITelegramBotClient _botClient;
        private readonly IUserRepository _userRepository;
        private readonly IScrapperGrpcClient _scrapperGrpcClient;
        private readonly IKeyboardProvider _keyboardProvider;
        private readonly ILogger<StartCommand> _logger;

        public StartCommand(
            ITelegramBotClient botClient,
            IUserRepository userRepository,
            IScrapperGrpcClient scrapperGrpcClient,
            IKeyboardProvider keyboardProvider,
            ILogger<StartCommand> logger)
        {
            _botClient = botClient;
            _userRepository = userRepository;
            _scrapperGrpcClient = scrapperGrpcClient;
            _keyboardProvider = keyboardProvider;
            _logger = logger;
        }

        public bool CanHandle(Message message)
        {
            return message?.Text?.Trim() == "/start";
        }

        public async Task HandleAsync(Message message, CancellationToken cancellationToken)
        {
            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            var chatId = message.Chat.Id;
            var username = message.From?.Username ?? "unknown";

            using (_logger.BeginScope(new Dictionary<string, object>
            {
                ["ChatId"] = chatId,
                ["Command"] = "/start",
                ["Username"] = username
            }))
            {
                try
                {
                    _logger.LogInformation("Начало обработки команды /start");

                    // 1. Сохранение пользователя
                    try
                    {
                        await _userRepository.AddOrUpdateAsync(chatId, username, cancellationToken);
                        _logger.LogDebug("Пользователь успешно сохранён в репозитории");
                    }
                    catch (Exception ex)
                    {
                        // Логируем ошибку, но не прерываем выполнение, т.к. пользователь может продолжить,
                        // но отсутствие записи может повлиять на другие команды.
                        _logger.LogError(ex, "Не удалось сохранить пользователя. Некоторые функции могут быть недоступны.");
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "⚠️ Не удалось зарегистрировать вашу учётную запись. Некоторые функции могут работать некорректно. Пожалуйста, попробуйте позже.",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken);
                        // Выходим, чтобы избежать дальнейших проблем
                        return;
                    }

                    // 2. Регистрация чата в Scrapper через gRPC
                    bool registered = false;
                    try
                    {
                        registered = await _scrapperGrpcClient.RegisterChatAsync(chatId, cancellationToken);
                        _logger.LogInformation("Регистрация в Scrapper {Result}", registered ? "успешна" : "не удалась");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Ошибка при вызове gRPC-метода RegisterChatAsync");
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "❌ Не удалось подключиться к сервису отслеживания ссылок. Повторите попытку позже.",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken);
                        return;
                    }

                    if (!registered)
                    {
                        _logger.LogWarning("Scrapper вернул false при регистрации чата");
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "⚠️ Сервис отслеживания не смог зарегистрировать этот чат. Возможно, он уже зарегистрирован.",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken);
                        return;
                    }

                    // 3. Успешное завершение – отправка приветствия
                    var welcomeText = "Добро пожаловать! Выберите команду:";
                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: welcomeText,
                        replyMarkup: _keyboardProvider.GetMainKeyboard(),
                        cancellationToken: cancellationToken);

                    _logger.LogInformation("Команда /start успешно обработана");
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning("Операция отменена пользователем или таймаутом");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Необработанная ошибка при выполнении команды /start");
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
                    text: "Произошла внутренняя ошибка. Пожалуйста, попробуйте позже.",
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
