using LinkTracker.Scrapper.Metrics;

namespace LinkTracker.Scrapper.Middleware
{
    /// <summary>
    /// Middleware для инструментирования API запросов в Scrapper
    /// </summary>
    public class MetricsMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<MetricsMiddleware> _logger;

        public MetricsMiddleware(RequestDelegate next, ILogger<MetricsMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            // Инкрементируем счетчик входящих API запросов
            var endpoint = context.Request.Path.ToString();
            var source = context.Request.Host.Host == "localhost" ||
                         context.Request.Host.Host == "127.0.0.1" ? "localhost" : "external";

            ScrapperMetrics.Instance.ApiRequestsTotal.WithLabels(source).Inc();

            // Измеряем длительность обработки запроса
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // Продолжаем обработку
                await _next(context);
            }
            finally
            {
                sw.Stop();
                // Наблюдаем длительность в histogram
                ScrapperMetrics.Instance.RequestDurationMsTotal.WithLabels("api_request", source).Observe(sw.ElapsedMilliseconds);
            }
        }
    }
}
