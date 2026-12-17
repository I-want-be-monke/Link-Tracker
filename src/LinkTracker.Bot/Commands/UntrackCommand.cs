using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Grpc;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Commands
{
    public class UntrackCommand : ITelegramCommand
    {
        private readonly ITelegramBotClient _botClient;
        private readonly ILinkRepository _linkRepository;
        private readonly IUserStateRepository _userStateRepository;
        private readonly IScrapperGrpcClient _scrapperGrpcClient;
        private readonly IKeyboardProvider _keyboardProvider;
        private readonly ILogger<UntrackCommand> _logger;

        public UntrackCommand(
            ITelegramBotClient botClient,
            ILinkRepository linkRepository,
            IUserStateRepository userStateRepository,
            IScrapperGrpcClient scrapperGrpcClient,
            IKeyboardProvider keyboardProvider,
            ILogger<UntrackCommand> logger)
        {
            _botClient = botClient;
            _linkRepository = linkRepository;
            _userStateRepository = userStateRepository;
            _scrapperGrpcClient = scrapperGrpcClient;
            _keyboardProvider = keyboardProvider;
            _logger = logger;
        }

        public bool CanHandle(Message message)
        {
            return message?.Text?.Trim().StartsWith("/untrack") == true;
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
                ["Command"] = "/untrack"
            }))
            {
                try
                {
                    _logger.LogInformation("Начало обработки команды /untrack");

                    // Разбор аргументов
                    var parts = message.Text?.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? Array.Empty<string>();
                    if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[1]))
                    {
                        _logger.LogWarning("Не указан URL для удаления");
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "❌ Пожалуйста, укажите ссылку: `/untrack <url>`",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken);
                        return;
                    }

                    var url = parts[1];
                    _logger.LogDebug("Попытка удаления ссылки {Url}", url);


                    bool exists = await _linkRepository.ExistsAsync(chatId, url, cancellationToken);
                    if (!exists)
                    {
                        _logger.LogInformation("Ссылка не найдена для удаления");
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "❌ Ссылка не найдена в отслеживании.",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken);
                        return;
                    }

                    // Сначала удаляем через gRPC (внешний сервис)
                    bool removedFromScrapper = false;
                    try
                    {
                        removedFromScrapper = await _scrapperGrpcClient.RemoveLinkAsync(chatId, url, cancellationToken);
                        if (!removedFromScrapper)
                        {
                            _logger.LogWarning("Scrapper не смог удалить ссылку (вернул false)");
                            await _botClient.SendMessage(
                                chatId: chatId,
                                text: "⚠️ Не удалось удалить ссылку в сервисе отслеживания. Попробуйте позже.",
                                replyMarkup: _keyboardProvider.GetMainKeyboard(),
                                cancellationToken: cancellationToken);
                            return;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Ошибка при вызове gRPC RemoveLinkAsync");
                        await _botClient.SendMessage(
                            chatId: chatId,
                            text: "❌ Ошибка связи с сервисом отслеживания. Повторите попытку позже.",
                            replyMarkup: _keyboardProvider.GetMainKeyboard(),
                            cancellationToken: cancellationToken);
                        return;
                    }

                    // Если gRPC успешно удалил, удаляем локально
                    await _linkRepository.RemoveAsync(chatId, url, cancellationToken);
                    _logger.LogInformation("Ссылка успешно удалена из локального репозитория и Scrapper");

                    // Сброс состояния пользователя (если был в диалоге)
                    await _userStateRepository.ResetAsync(chatId, cancellationToken);
                    _logger.LogDebug("Состояние пользователя сброшено");


                    await _botClient.SendMessage(
                        chatId: chatId,
                        text: "✅ Ссылка успешно удалена из отслеживания.",
                        replyMarkup: _keyboardProvider.GetMainKeyboard(),
                        cancellationToken: cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning("Операция отменена пользователем или таймаутом");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Необработанная ошибка при выполнении команды /untrack");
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
                    text: "❌ Произошла ошибка при удалении ссылки. Пожалуйста, попробуйте позже.",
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