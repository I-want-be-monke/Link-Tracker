using LinkTracker.Scrapper.Repositories;
using LinkTracker.Scrapper.Services.Checkers;

namespace LinkTracker.Scrapper.Services
{
    /// <summary>
    /// Интерфейс сервиса для проверки ссылок и уведомления об обновлениях
    /// </summary>
    public interface ILinkScrapingService
    {
        /// <summary>
        /// Проверяет все ссылки на обновления
        /// </summary>
        Task CheckLinksAsync(CancellationToken cancellationToken);
    }

    /// <summary>
    /// Сервис для проверки ссылок из различных источников с использованием паттерна стратегия
    /// </summary>
    public class LinkScrapingService : ILinkScrapingService
    {
        private readonly ILinkRepository _linkRepository;
        private readonly IUpdateChecker _updateChecker;
        private readonly INotificationService _notificationService;
        private readonly ILogger<LinkScrapingService> _logger;

        public LinkScrapingService(
            ILinkRepository linkRepository,
            IUpdateChecker updateChecker,
            INotificationService notificationService,
            ILogger<LinkScrapingService> logger)
        {
            _linkRepository = linkRepository ?? throw new ArgumentNullException(nameof(linkRepository));
            _updateChecker = updateChecker ?? throw new ArgumentNullException(nameof(updateChecker));
            _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Проверяет все ссылки на обновления и отправляет уведомления пользователям
        /// </summary>
        public async Task CheckLinksAsync(CancellationToken cancellationToken)
        {
            var links = await _linkRepository.GetAllAsync(cancellationToken);
            _logger.LogInformation("Начало проверки {LinkCount} ссылок", links.Count);

            int checkedCount = 0;
            int updatedCount = 0;
            int errorCount = 0;

            foreach (var link in links)
            {
                try
                {
                    using (_logger.BeginScope(new Dictionary<string, object>
                    {
                        ["LinkId"] = link.Id,
                        ["Url"] = link.Url,
                        ["ChatId"] = link.ChatId
                    }))
                    {
                        _logger.LogInformation("Проверка ссылки: {Url}", link.Url);

                        var result = await _updateChecker.CheckForUpdateAsync(link.Url, link.LastKnownUpdate, cancellationToken);

                        if (result.ErrorMessage != null)
                        {
                            _logger.LogWarning("Не удалось проверить ссылку: {ErrorMessage}", result.ErrorMessage);
                            checkedCount++;
                            continue;
                        }

                        await _linkRepository.UpdateLastCheckedAtAsync(link.Id, cancellationToken);

                        if (result.HasUpdate)
                        {
                            updatedCount++;
                            _logger.LogInformation("Обнаружено обновление для ссылки");

                            try
                            {
                                bool notified = await _notificationService.NotifyLinkUpdateAsync(link.ChatId, link.Url, cancellationToken);
                                if (notified)
                                {
                                    await _linkRepository.UpdateLastKnownUpdateAsync(link.Id, result.CurrentRemoteUpdate, cancellationToken);
                                    _logger.LogInformation("Уведомление успешно отправлено");
                                }
                                else
                                {
                                    _logger.LogWarning("Не удалось отправить уведомление об обновлении ссылки");
                                }
                            }
                            catch (Exception notifyEx)
                            {
                                _logger.LogError(notifyEx, "Ошибка при отправке уведомления об обновлении ссылки");
                            }
                        }
                        else
                        {
                            _logger.LogDebug("Обновлений для ссылки не найдено");
                        }

                        checkedCount++;
                    }
                }
                catch (Exception ex)
                {
                    errorCount++;
                    _logger.LogError(ex, "Ошибка при проверке ссылки");
                }
            }

            _logger.LogInformation("Цикл проверки ссылок завершён. Результаты - Проверено: {CheckedCount}, Обновлено: {UpdatedCount}, Ошибок: {ErrorCount}",
                checkedCount, updatedCount, errorCount);
        }
    }
}