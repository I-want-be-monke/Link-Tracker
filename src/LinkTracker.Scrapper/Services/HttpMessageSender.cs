namespace LinkTracker.Scrapper.Services
{
    /// <summary>
    /// HTTP реализация отправки сообщений об обновлениях с поддержкой retry
    /// </summary>
    public class HttpMessageSender : IMessageSender
    {
        private const int MaxPreviewLength = 500;
        private readonly HttpClient _httpClient;
        private readonly ILogger<HttpMessageSender> _logger;

        public HttpMessageSender(HttpClient httpClient, ILogger<HttpMessageSender> logger)
        {
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<bool> SendUpdateMessageAsync(long chatId, LinkUpdateMessage message, CancellationToken cancellationToken)
        {
            // Валидация входных параметров
            if (chatId <= 0)
            {
                _logger.LogError("Invalid chatId: {ChatId}", chatId);
                throw new ArgumentOutOfRangeException(nameof(chatId), "Chat ID must be positive");
            }

            if (message == null)
            {
                throw new ArgumentNullException(nameof(message));
            }

            if (string.IsNullOrWhiteSpace(message.Url))
            {
                _logger.LogError("Message URL is empty or null");
                throw new ArgumentException("Message URL cannot be empty", nameof(message));
            }

            using var scope = _logger.BeginScope(new Dictionary<string, object>
            {
                ["ChatId"] = chatId,
                ["Url"] = message.Url,
                ["UpdateType"] = message.UpdateType
            });

            try
            {
                _logger.LogInformation("Sending update notification for UpdateType: {UpdateType}", message.UpdateType);

                var notification = new UpdateNotificationDto(
                    chatId,
                    message.Url,
                    FormatUpdateMessage(message)
                );

                var response = await _httpClient.PostAsJsonAsync("/api/updates", notification, cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Failed to send update notification. Status code: {StatusCode}", response.StatusCode);
                    return false;
                }

                _logger.LogInformation("Update notification sent successfully");
                return true;
            }
            catch (TaskCanceledException ex)
            {
                _logger.LogWarning(ex, "Request timeout while sending update notification");
                return false;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "HTTP error while sending update notification");
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while sending update notification");
                return false;
            }
        }

        private string FormatUpdateMessage(LinkUpdateMessage message)
        {
            var lines = new List<string>
            {
                $"Update: {message.UpdateType}",
                $"URL: {message.Url}",
                $"{message.Title}",
                $"Author: {message.Author}",
                $"Created: {message.CreatedAt:O}",
                ""
            };

            if (!string.IsNullOrEmpty(message.Preview))
            {
                var truncatedPreview = TruncatePreview(message.Preview, MaxPreviewLength);
                lines.Add("Preview:");
                lines.Add(truncatedPreview);
            }

            return string.Join("\n", lines);
        }

        private string TruncatePreview(string preview, int maxLength)
        {
            if (string.IsNullOrEmpty(preview))
            {
                return string.Empty;
            }

            if (preview.Length <= maxLength)
            {
                return preview;
            }

            return preview.Substring(0, maxLength) + "...";
        }
    }
}
