using LinkTracker.Scrapper.Clients.Bot;
using LinkTracker.Scrapper.Services.Grpc;

namespace LinkTracker.Scrapper.Services
{
    /// <summary>
    /// Сервис уведомлений с двухуровневым fallback: gRPC → REST API → Kafka
    /// </summary>
    public class NotificationService : INotificationService
    {
        private readonly ILinkUpdateGrpcClient _grpcClient;
        private readonly IBotApiClient _restClient;
        private readonly IMessageSender _kafkaFallback;
        private readonly ILogger<NotificationService> _logger;

        public NotificationService(
            ILinkUpdateGrpcClient grpcClient,
            IBotApiClient restClient,
            IMessageSender kafkaFallback,
            ILogger<NotificationService> logger)
        {
            _grpcClient = grpcClient ?? throw new ArgumentNullException(nameof(grpcClient));
            _restClient = restClient ?? throw new ArgumentNullException(nameof(restClient));
            _kafkaFallback = kafkaFallback ?? throw new ArgumentNullException(nameof(kafkaFallback));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<bool> NotifyLinkUpdateAsync(long chatId, string url, CancellationToken cancellationToken = default)
        {
            try
            {
                // Попытка 1: gRPC
                _logger.LogDebug("Attempting to notify via gRPC for chat {ChatId}, url {Url}", chatId, url);
                try
                {
                    bool grpcNotified = await _grpcClient.NotifyLinkUpdateAsync(chatId, url);

                    if (grpcNotified)
                    {
                        _logger.LogInformation("Notification successfully sent via gRPC to chat {ChatId}", chatId);
                        return true;
                    }
                }
                catch (Exception grpcEx)
                {
                    _logger.LogWarning(grpcEx, "gRPC notification failed for chat {ChatId}, attempting fallback", chatId);
                }

                // Попытка 2: REST API
                _logger.LogDebug("Attempting to notify via REST API for chat {ChatId}, url {Url}", chatId, url);
                try
                {
                    await _restClient.NotifyLinkUpdateAsync(chatId, url, cancellationToken);
                    _logger.LogInformation("Notification successfully sent via REST API to chat {ChatId}", chatId);
                    return true;
                }
                catch (Exception restEx)
                {
                    _logger.LogWarning(restEx, "REST API notification failed for chat {ChatId}, attempting Kafka fallback", chatId);
                }

                // Попытка 3: Kafka (последний уровень fallback)
                _logger.LogDebug("Attempting to notify via Kafka (fallback) for chat {ChatId}, url {Url}", chatId, url);
                try
                {
                    var message = new LinkUpdateMessage
                    {
                        Url = url,
                        UpdateType = "LinkUpdate",
                        Title = "Link Update",
                        Author = "System",
                        CreatedAt = DateTime.UtcNow,
                        Preview = $"Update for {url}"
                    };

                    bool kafkaSuccess = await _kafkaFallback.SendUpdateMessageAsync(chatId, message, cancellationToken);

                    if (kafkaSuccess)
                    {
                        _logger.LogInformation("Notification successfully queued via Kafka (fallback) for chat {ChatId}", chatId);
                        return true;
                    }

                    _logger.LogError("Failed to queue notification via Kafka (fallback) for chat {ChatId}", chatId);
                    return false;
                }
                catch (Exception kafkaEx)
                {
                    _logger.LogError(kafkaEx, "Kafka fallback notification failed for chat {ChatId}. All notification methods exhausted", chatId);
                    return false;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in notification service for chat {ChatId}", chatId);
                return false;
            }
        }
    }
}