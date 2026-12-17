using LinkTracker.Scrapper.Metrics;
using LinkTracker.Scrapper.Services;
using Microsoft.Extensions.Options;

namespace LinkTracker.Scrapper.Jobs
{
    /// <summary>
    /// Фоновый сервис для периодической проверки ссылок
    /// </summary>
    public class LinkCheckingBackgroundService : BackgroundService
    {
        private readonly IServiceScopeFactory _serviceScopeFactory;
        private readonly ILogger<LinkCheckingBackgroundService> _logger;
        private readonly IOptions<LinkCheckingOptions> _options;
        private int _consecutiveFailures;

        public LinkCheckingBackgroundService(
            IServiceScopeFactory serviceScopeFactory,
            ILogger<LinkCheckingBackgroundService> logger,
            IOptions<LinkCheckingOptions> options)
        {
            _serviceScopeFactory = serviceScopeFactory;
            _logger = logger;
            _options = options;
            _consecutiveFailures = 0;
        }

        /// <summary>
        /// Выполняет периодическую проверку ссылок с использованием PeriodicTimer
        /// </summary>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("Link checking background service started with interval {IntervalSeconds} seconds",
                _options.Value.CheckInterval.TotalSeconds);

            using var periodicTimer = new PeriodicTimer(_options.Value.CheckInterval);

            try
            {
                while (await periodicTimer.WaitForNextTickAsync(stoppingToken))
                {
                    await ExecuteCheckAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Link checking service stopped gracefully");
            }
            finally
            {
                periodicTimer.Dispose();
            }
        }

        /// <summary>
        /// Выполняет одну итерацию проверки ссылок
        /// </summary>
        private async Task ExecuteCheckAsync(CancellationToken stoppingToken)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // Увеличиваем счетчик активных операций
                ScrapperMetrics.Instance.ActiveCheckOperations.Inc();

                using var scope = _serviceScopeFactory.CreateScope();
                var scrapingService = scope.ServiceProvider.GetRequiredService<ILinkScrapingService>();

                await scrapingService.CheckLinksAsync(stoppingToken);

                _consecutiveFailures = 0;
                _logger.LogDebug("Link check cycle completed successfully");
            }
            catch (OperationCanceledException)
            {
                // Re-throw to allow outer loop to handle graceful shutdown
                throw;
            }
            catch (Exception ex)
            {
                _consecutiveFailures++;
                _logger.LogError(ex, "Link check cycle failed (failure #{FailureCount} of {MaxFailures})",
                    _consecutiveFailures, _options.Value.MaxConsecutiveFailures);

                if (_consecutiveFailures >= _options.Value.MaxConsecutiveFailures)
                {
                    _logger.LogCritical("Too many consecutive failures ({FailureCount}), stopping service",
                        _consecutiveFailures);
                    throw new InvalidOperationException(
                        $"Too many consecutive link check failures ({_consecutiveFailures}). Service stopped.",
                        ex);
                }

                // Add delay before retry to avoid immediate re-attempt on transient errors
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
            }
            finally
            {
                sw.Stop();
                // Наблюдаем длительность проверки в histogram
                ScrapperMetrics.Instance.RequestDurationMsTotal.WithLabels("link_check", "background_job").Observe(sw.ElapsedMilliseconds);
                // Уменьшаем счетчик активных операций
                ScrapperMetrics.Instance.ActiveCheckOperations.Dec();
            }
        }
    }
}
