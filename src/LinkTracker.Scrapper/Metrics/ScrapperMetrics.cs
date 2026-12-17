using Prometheus;

namespace LinkTracker.Scrapper.Metrics
{
    /// <summary>
    /// Scrapper сервис метрики
    /// </summary>
    public class ScrapperMetrics
    {
        private static readonly Lazy<ScrapperMetrics> _instance = new(() => new ScrapperMetrics());

        public static ScrapperMetrics Instance => _instance.Value;

        /// <summary>
        /// Gauge - количество ссылок в БД, поставленных на мониторинг
        /// Labels: tracked_source - домен отслеживаемой ссылки (github, stackoverflow)
        /// </summary>
        public Gauge LinksOnTrackTotal { get; }

        /// <summary>
        /// Histogram - длительность одной операции в миллисекундах
        /// Labels: scope - предмет запроса (database, llm_agent, external_source)
        ///         scope_type - тип предмета (название таблицы БД, версия/имя LLM, название домена источника)
        /// </summary>
        public Histogram RequestDurationMsTotal { get; }

        /// <summary>
        /// Counter - счетчик пришедших к API запросов
        /// Labels: source - источник запроса к API
        /// </summary>
        public Counter ApiRequestsTotal { get; }

        /// <summary>
        /// Counter - количество обновлений найденных при проверке
        /// Labels: source - источник обновления (github, stackoverflow)
        /// </summary>
        public Counter UpdatesFoundTotal { get; }

        /// <summary>
        /// Gauge - количество активных операций проверки ссылок
        /// </summary>
        public Gauge ActiveCheckOperations { get; }

        private ScrapperMetrics()
        {
            LinksOnTrackTotal = Prometheus.Metrics.CreateGauge(
                "scrapper_links_on_track_total",
                "Number of links in database set for monitoring",
                new GaugeConfiguration
                {
                    LabelNames = new[] { "tracked_source" }
                });

            RequestDurationMsTotal = Prometheus.Metrics.CreateHistogram(
                "scrapper_request_duration_ms_total",
                "Duration of request in milliseconds",
                new HistogramConfiguration
                {
                    LabelNames = new[] { "scope", "scope_type" },
                    Buckets = new[] { 10.0, 50.0, 100.0, 250.0, 500.0, 1000.0, 2500.0, 5000.0, 10000.0 }
                });

            ApiRequestsTotal = Prometheus.Metrics.CreateCounter(
                "scrapper_api_requests_total",
                "Total number of API requests received",
                new CounterConfiguration
                {
                    LabelNames = new[] { "source" }
                });

            UpdatesFoundTotal = Prometheus.Metrics.CreateCounter(
                "scrapper_updates_found_total",
                "Total number of updates found during checking",
                new CounterConfiguration
                {
                    LabelNames = new[] { "source" }
                });

            ActiveCheckOperations = Prometheus.Metrics.CreateGauge(
                "scrapper_active_check_operations",
                "Number of active link checking operations");
        }
    }
}
