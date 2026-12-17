using LinkTracker.Bot.Models;
using Telegram.Bot;

namespace LinkTracker.Bot.Services
{
    public interface IUpdateNotificationService
    {
        Task NotifyUserAsync(LinkUpdateDto update, CancellationToken cancellationToken = default);
    }

    public class UpdateNotificationService : IUpdateNotificationService
    {
        private readonly ITelegramBotClient _botClient;
        private readonly ILogger<UpdateNotificationService> _logger;

        public UpdateNotificationService(
            ITelegramBotClient botClient,
            ILogger<UpdateNotificationService> logger)
        {
            _botClient = botClient;
            _logger = logger;
        }

        public async Task NotifyUserAsync(LinkUpdateDto update, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(update);

            using (_logger.BeginScope(new Dictionary<string, object>
            {
                ["ChatId"] = update.ChatId,
                ["Url"] = update.Url
            }))
            {
                try
                {
                    var message = update.Description ?? $"Обнаружено обновление в ссылке: {update.Url ?? "<null>"}";

                    // Telegram Bot API limit: maximum 4096 characters per message
                    const int telegramMessageLimit = 4096;
                    if (message.Length > telegramMessageLimit)
                    {
                        _logger.LogWarning("Сообщение превышает лимит Telegram ({MessageLength} > {Limit}), обрезаем до {FinalLength} символов",
                            message.Length, telegramMessageLimit, telegramMessageLimit - 3);
                        message = message[..(telegramMessageLimit - 3)] + "...";
                    }

                    await _botClient.SendMessage(
                        chatId: update.ChatId,
                        text: message,
                        cancellationToken: cancellationToken);

                    _logger.LogInformation("Уведомление об обновлении ссылки отправлено пользователю. Текст: {Message}", message);
                }
                catch (OperationCanceledException ex)
                {
                    _logger.LogWarning(ex, "Отправка уведомления была отменена");
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при отправке уведомления пользователю");
                    throw;
                }
            }
        }
    }
}
