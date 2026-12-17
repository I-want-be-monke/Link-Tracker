using Prometheus;

namespace LinkTracker.Bot.Metrics
{
    /// <summary>
    /// Bot сервис метрики
    /// </summary>
    public class BotMetrics
    {
        private static readonly Lazy<BotMetrics> _instance = new(() => new BotMetrics());

        public static BotMetrics Instance => _instance.Value;

        /// <summary>
        /// Counter - количество обработанных команд в боте
        /// Labels: command - команда которая была обработана (start, track, untrack и т.д.)
        /// </summary>
        public Counter CommandRequestsTotal { get; }

        /// <summary>
        /// Histogram - длительность одной операции в миллисекундах
        /// Labels: scope - предмет запроса (scrapper_sync_api, scrapper_async_api)
        ///         scope_type - тип предмета (метод в API)
        /// </summary>
        public Histogram CommandDurationMsTotal { get; }

        /// <summary>
        /// Counter - счетчик отправленных нотификаций
        /// </summary>
        public Counter SentNotificationTotal { get; }

        /// <summary>
        /// Gauge - количество активных ссылок в БД, установленных на мониторинг
        /// Labels: user_id - ID пользователя
        /// </summary>
        public Gauge ActiveLinksPerUser { get; }

        /// <summary>
        /// Counter - количество пользовательских сообщений в секунду
        /// Labels: message_type - тип сообщения (text, callback_query и т.д.)
        /// </summary>
        public Counter UserMessagesTotal { get; }

        private BotMetrics()
        {
            CommandRequestsTotal = Prometheus.Metrics.CreateCounter(
                "bot_command_requests_total",
                "Total number of commands processed in bot",
                new CounterConfiguration
                {
                    LabelNames = new[] { "command" }
                });

            CommandDurationMsTotal = Prometheus.Metrics.CreateHistogram(
                "bot_command_duration_ms_total",
                "Duration of command execution in milliseconds",
                new HistogramConfiguration
                {
                    LabelNames = new[] { "scope", "scope_type" },
                    Buckets = new[] { 10.0, 50.0, 100.0, 250.0, 500.0, 1000.0, 2500.0, 5000.0, 10000.0 }
                });

            SentNotificationTotal = Prometheus.Metrics.CreateCounter(
                "bot_sent_notification_total",
                "Total number of notifications sent");

            ActiveLinksPerUser = Prometheus.Metrics.CreateGauge(
                "bot_active_links_per_user",
                "Number of active tracked links per user",
                new GaugeConfiguration
                {
                    LabelNames = new[] { "user_id" }
                });

            UserMessagesTotal = Prometheus.Metrics.CreateCounter(
                "bot_user_messages_total",
                "Total number of user messages received",
                new CounterConfiguration
                {
                    LabelNames = new[] { "message_type" }
                });
        }
    }
}
