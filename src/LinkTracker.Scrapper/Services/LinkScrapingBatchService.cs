using LinkTracker.Scrapper.Clients.GitHub;
using LinkTracker.Scrapper.Clients.StackOverflow;
using LinkTracker.Scrapper.Repositories;
using LinkTracker.Scrapper.Services.Grpc;
using System.Net;
using System.Text.RegularExpressions;

namespace LinkTracker.Scrapper.Services
{
    /// <summary>
    /// Сервис для проверки ссылок из различных источников с пакетной обработкой
    /// </summary>
    public class LinkScrapingBatchService : ILinkScrapingService
    {
        private static readonly Regex GitHubRegex = new Regex(
            @"github\.com/([^/]+)/([^/?#]+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex StackOverflowQuestionIdRegex = new Regex(
            @"stackoverflow\.com/questions/(\d+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static readonly Regex StackOverflowTitleRegex = new Regex(
            @"stackoverflow\.com/questions/(\d+)/([^/?#]+)",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly ILinkRepository _linkRepository;
        private readonly IGitHubClient _gitHubClient;
        private readonly IStackOverflowClient _stackOverflowClient;
        private readonly IMessageSender _messageSender;
        private readonly ILinkUpdateGrpcClient _grpcClient;
        private readonly ILogger<LinkScrapingBatchService> _logger;
        private readonly LinkProcessingConfiguration _config;

        public LinkScrapingBatchService(
            ILinkRepository linkRepository,
            IGitHubClient gitHubClient,
            IStackOverflowClient stackOverflowClient,
            IMessageSender messageSender,
            ILinkUpdateGrpcClient grpcClient,
            ILogger<LinkScrapingBatchService> logger,
            IConfiguration configuration)
        {
            _linkRepository = linkRepository;
            _gitHubClient = gitHubClient;
            _stackOverflowClient = stackOverflowClient;
            _messageSender = messageSender;
            _grpcClient = grpcClient;
            _logger = logger;

            var configSection = configuration.GetSection("LinkProcessing");
            _config = new LinkProcessingConfiguration();

            if (configSection.Exists())
            {
                _config.BatchSize = configSection.GetValue("BatchSize", 100);
                _config.MaxParallelThreads = configSection.GetValue("MaxParallelThreads", 1);
                _config.MaxLinkAgeInDays = configSection.GetValue("MaxLinkAgeInDays", 30);
            }
        }

        public async Task CheckLinksAsync(CancellationToken cancellationToken)
        {
            var startTime = DateTime.UtcNow;
            var links = await _linkRepository.GetAllAsync(cancellationToken).ConfigureAwait(false);

            _logger.LogInformation("Начало проверки {LinkCount} ссылок. Размер пакета: {BatchSize}, Макс. параллельных потоков: {MaxParallelThreads}",
                links.Count, _config.BatchSize, _config.MaxParallelThreads);

            // Примечание: фильтрация по возрасту отключена, чтобы не пропускать обновления старых ссылок.
            // Раскомментируйте, если хотите фильтровать по возрасту и понимаете риски пропуска обновлений.
            // var filteredLinks = FilterLinksByAge(links).ToList();

            var batches = DivideIntoBatches(links, _config.BatchSize);
            _logger.LogInformation("Создано {BatchCount} пакетов для обработки", batches.Count);

            int totalProcessed = 0;
            int totalUpdated = 0;
            int totalErrors = 0;
            var allErrors = new List<(int LinkId, string Url, Exception Exception)>();

            // Параллельная обработка пакетов с правильным управлением семафором
            using var semaphore = new SemaphoreSlim(_config.MaxParallelThreads, _config.MaxParallelThreads);
            var batchTasks = batches.Select(batch => ProcessBatchWithSemaphoreAsync(
                batch, semaphore, cancellationToken));

            var results = await Task.WhenAll(batchTasks).ConfigureAwait(false);

            foreach (var result in results)
            {
                totalProcessed += result.ProcessedCount;
                totalUpdated += result.UpdatedCount;
                totalErrors += result.ErrorCount;
                allErrors.AddRange(result.Errors);

                _logger.LogInformation("Пакет обработан: {ProcessedCount} проверено, {UpdatedCount} обновлений, {ErrorCount} ошибок за {ProcessingTimeMs}мс",
                    result.ProcessedCount, result.UpdatedCount, result.ErrorCount,
                    result.ProcessingTime.TotalMilliseconds);
            }

            // Сводка ошибок
            if (allErrors.Any())
            {
                _logger.LogWarning("При обработке ссылок возникли ошибки:");
                foreach (var (linkId, url, ex) in allErrors)
                {
                    _logger.LogWarning("LinkId: {LinkId}, URL: {Url} - Ошибка: {ErrorMessage}",
                        linkId, url, ex.Message);
                }
            }

            var elapsed = DateTime.UtcNow - startTime;
            _logger.LogInformation("Цикл проверки ссылок завершён за {ElapsedSeconds:F2} секунд. Результаты - Обработано: {TotalProcessed}, Обновлений: {TotalUpdated}, Ошибок: {TotalErrors}",
                elapsed.TotalSeconds, totalProcessed, totalUpdated, totalErrors);
        }

        private async Task<LinkBatchProcessResult> ProcessBatchWithSemaphoreAsync(
            List<Models.Link> batch,
            SemaphoreSlim semaphore,
            CancellationToken cancellationToken)
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                return await ProcessBatchAsync(batch, cancellationToken);
            }
            finally
            {
                semaphore.Release();
            }
        }

        private async Task<LinkBatchProcessResult> ProcessBatchAsync(
            List<Models.Link> batch,
            CancellationToken cancellationToken)
        {
            var startTime = DateTime.UtcNow;
            var result = new LinkBatchProcessResult();

            _logger.LogInformation("Обработка пакета из {BatchSize} ссылок", batch.Count);

            foreach (var link in batch)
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
                        _logger.LogDebug("Проверка ссылки: {Url}", link.Url);

                        var updateMessage = await CheckLinkAndGetUpdateAsync(link, cancellationToken).ConfigureAwait(false);

                        if (updateMessage != null)
                        {
                            result.UpdatedCount++;
                            _logger.LogInformation("Обнаружено обновление: {UpdateType}", updateMessage.UpdateType);

                            // Отправка уведомления
                            var notificationSent = await _messageSender.SendUpdateMessageAsync(
                                link.ChatId, updateMessage, cancellationToken).ConfigureAwait(false);

                            if (notificationSent)
                            {
                                _logger.LogInformation("Уведомление отправлено пользователю");
                                // Обновляем последнее известное обновление, чтобы избежать дублирующихся уведомлений
                                await _linkRepository.UpdateLastKnownUpdateAsync(
                                    link.Id, updateMessage.CreatedAt, cancellationToken).ConfigureAwait(false);
                            }
                            else
                            {
                                _logger.LogWarning("Не удалось отправить уведомление пользователю");
                            }
                        }
                        else
                        {
                            _logger.LogDebug("Обновлений не найдено");
                        }

                        // Всегда обновляем время последней проверки
                        await _linkRepository.UpdateLastCheckedAtAsync(link.Id, cancellationToken).ConfigureAwait(false);

                        result.ProcessedCount++;
                    }
                }
                catch (Exception ex)
                {
                    result.ErrorCount++;
                    result.Errors.Add((link.Id, link.Url, ex));
                    _logger.LogError(ex, "Ошибка при проверке ссылки {Url}", link.Url);
                }
            }

            result.ProcessingTime = DateTime.UtcNow - startTime;
            return result;
        }

        private async Task<LinkUpdateMessage?> CheckLinkAndGetUpdateAsync(Models.Link link, CancellationToken cancellationToken)
        {
            try
            {
                if (IsGitHubUrl(link.Url))
                {
                    _logger.LogDebug("Обнаружен URL GitHub");
                    var (owner, repo) = ExtractGitHubInfo(link.Url);
                    if (owner != null && repo != null)
                    {
                        _logger.LogDebug("Владелец: {Owner}, Репозиторий: {Repo}", owner, repo);
                        return await GetGitHubUpdateAsync(link, owner, repo, cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        _logger.LogWarning("Не удалось извлечь владельца/репозиторий из URL GitHub");
                        return null;
                    }
                }
                else if (IsStackOverflowUrl(link.Url))
                {
                    _logger.LogDebug("Обнаружен URL StackOverflow");
                    var questionId = ExtractStackOverflowQuestionId(link.Url);
                    var (title, _) = ExtractStackOverflowTitleFromUrl(link.Url);

                    if (questionId.HasValue)
                    {
                        _logger.LogDebug("ID вопроса: {QuestionId}", questionId);
                        return await GetStackOverflowUpdateAsync(link, questionId.Value, title ?? "StackOverflow Question", cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        _logger.LogWarning("Не удалось извлечь ID вопроса из URL StackOverflow");
                        return null;
                    }
                }
                else
                {
                    _logger.LogWarning("Тип URL не поддерживается (не GitHub и не StackOverflow)");
                    return null;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Непредвиденная ошибка при проверке обновлений ссылки");
                throw;
            }
        }

        private async Task<LinkUpdateMessage?> GetGitHubUpdateAsync(Models.Link link, string owner, string repo, CancellationToken cancellationToken)
        {
            var issues = await _gitHubClient.GetRecentIssuesAsync(owner, repo).ConfigureAwait(false);

            if (issues.Count > 0)
            {
                var issue = issues[0];
                var preview = TruncateStringUtf8(issue.Body ?? "", 200);

                // Возвращаем обновление только если оно новее того, что мы уже видели
                if (!link.LastKnownUpdate.HasValue || issue.CreatedAt > link.LastKnownUpdate.Value)
                {
                    return new LinkUpdateMessage
                    {
                        Url = link.Url,
                        UpdateType = "GitHub Issue/PR",
                        Title = issue.Title,
                        Author = issue.User?.Login ?? "Unknown",
                        CreatedAt = issue.CreatedAt,
                        Preview = preview
                    };
                }
            }

            return null;
        }

        private async Task<LinkUpdateMessage?> GetStackOverflowUpdateAsync(Models.Link link, int questionId, string title, CancellationToken cancellationToken)
        {
            var answers = await _stackOverflowClient.GetRecentAnswersAsync(questionId).ConfigureAwait(false);

            if (answers.Count > 0)
            {
                var answer = answers[0];
                var answerCreatedAt = UnixTimeStampToDateTime(answer.CreationDate);
                var preview = TruncateStringUtf8(HtmlDecode(answer.Body), 200);

                // Возвращаем обновление только если оно новее того, что мы уже видели
                if (!link.LastKnownUpdate.HasValue || answerCreatedAt > link.LastKnownUpdate.Value)
                {
                    return new LinkUpdateMessage
                    {
                        Url = link.Url,
                        UpdateType = "StackOverflow Answer",
                        Title = title,
                        Author = answer.Owner?.DisplayName ?? "Unknown",
                        CreatedAt = answerCreatedAt,
                        Preview = preview
                    };
                }
            }

            return null;
        }

        private List<List<Models.Link>> DivideIntoBatches(List<Models.Link> links, int batchSize)
        {
            var batches = new List<List<Models.Link>>();

            // Используем GetRange, чтобы избежать сложности O(n²) от Skip().Take()
            for (int i = 0; i < links.Count; i += batchSize)
            {
                int remainingCount = Math.Min(batchSize, links.Count - i);
                batches.Add(links.GetRange(i, remainingCount));
            }

            return batches;
        }

        private IEnumerable<Models.Link> FilterLinksByAge(IEnumerable<Models.Link> links)
        {
            // Примечание: фильтрация по возрасту отключена, чтобы не пропускать обновления старых ссылок.
            var cutoffDate = DateTime.UtcNow.AddDays(-_config.MaxLinkAgeInDays);
            var filtered = links.Where(l => l.AddedAt >= cutoffDate).ToList();

            var skippedCount = links.Count() - filtered.Count;
            if (skippedCount > 0)
            {
                _logger.LogWarning("Пропущено {SkippedCount} ссылок старше {MaxAgeDays} дней. " +
                    "Эти ссылки не будут проверяться на обновления.", skippedCount, _config.MaxLinkAgeInDays);
            }

            return filtered;
        }

        private bool IsGitHubUrl(string url)
        {
            return url.Contains("github.com", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsStackOverflowUrl(string url)
        {
            return url.Contains("stackoverflow.com", StringComparison.OrdinalIgnoreCase);
        }

        private (string? owner, string? repo) ExtractGitHubInfo(string url)
        {
            try
            {
                var match = GitHubRegex.Match(url);
                if (match.Success)
                {
                    return (match.Groups[1].Value, match.Groups[2].Value);
                }
                return (null, null);
            }
            catch (RegexMatchTimeoutException ex)
            {
                _logger.LogError(ex, "Тайм-аут регулярного выражения при извлечении информации GitHub из URL");
                return (null, null);
            }
        }

        private int? ExtractStackOverflowQuestionId(string url)
        {
            try
            {
                var match = StackOverflowQuestionIdRegex.Match(url);
                if (match.Success && int.TryParse(match.Groups[1].Value, out var id))
                {
                    return id;
                }
                return null;
            }
            catch (RegexMatchTimeoutException ex)
            {
                _logger.LogError(ex, "Тайм-аут регулярного выражения при извлечении ID вопроса StackOverflow из URL");
                return null;
            }
        }

        private (string? title, int? questionId) ExtractStackOverflowTitleFromUrl(string url)
        {
            try
            {
                var match = StackOverflowTitleRegex.Match(url);
                if (match.Success && int.TryParse(match.Groups[1].Value, out var questionId))
                {
                    var title = match.Groups[2].Value.Replace("-", " ");
                    return (title, questionId);
                }
                return (null, null);
            }
            catch (RegexMatchTimeoutException ex)
            {
                _logger.LogError(ex, "Тайм-аут регулярного выражения при извлечении заголовка StackOverflow из URL");
                return (null, null);
            }
        }

        private string TruncateStringUtf8(string input, int maxLength)
        {
            if (string.IsNullOrEmpty(input))
            {
                return string.Empty;
            }

            if (input.Length <= maxLength)
            {
                return input;
            }

            // Безопасное усечение UTF-8 строки без разрыва символов
            var truncated = input.Substring(0, maxLength);

            // Убеждаемся, что не обрезали посередине суррогатной пары
            while (truncated.Length > 0 && char.IsLowSurrogate(truncated[truncated.Length - 1]))
            {
                truncated = truncated.Substring(0, truncated.Length - 1);
            }

            return truncated + "...";
        }

        private string HtmlDecode(string? html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return string.Empty;
            }

            // Используем System.Net.WebUtility для правильного декодирования HTML
            return WebUtility.HtmlDecode(html);
        }

        private DateTime UnixTimeStampToDateTime(long unixTimeStamp)
        {
            // Используем DateTimeOffset для более чистого преобразования
            return DateTimeOffset.FromUnixTimeSeconds(unixTimeStamp).UtcDateTime;
        }
    }
}