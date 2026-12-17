using Microsoft.Extensions.Options;

namespace LinkTracker.Scrapper.Clients.Bot;

public interface IBotApiClient
{
    Task NotifyLinkUpdateAsync(long chatId, string url, CancellationToken cancellationToken = default);
}

public class BotApiOptions
{
    public string BotApiUrl { get; set; } = "http://localhost:5000";
}

public class BotApiClient : IBotApiClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<BotApiClient> _logger;
    private readonly string _botApiUrl;

    public BotApiClient(HttpClient httpClient, ILogger<BotApiClient> logger, IOptions<BotApiOptions> options)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(options);

        _httpClient = httpClient;
        _logger = logger;
        _botApiUrl = options.Value.BotApiUrl;
        _httpClient.BaseAddress = new Uri(_botApiUrl);
        _httpClient.Timeout = TimeSpan.FromSeconds(10);
    }

    public async Task NotifyLinkUpdateAsync(long chatId, string url, CancellationToken cancellationToken = default)
    {
        if (chatId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(chatId), "Chat ID must be greater than 0");
        }

        ArgumentNullException.ThrowIfNull(url);

        using (_logger.BeginScope(new Dictionary<string, object>
        {
            ["ChatId"] = chatId,
            ["Url"] = url,
            ["Endpoint"] = "/api/updates"
        }))
        {
            try
            {
                var notification = new LinkUpdateNotification
                {
                    ChatId = chatId,
                    Url = url
                };

                var json = System.Text.Json.JsonSerializer.Serialize(notification);
                var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

                var response = await _httpClient.PostAsync("/api/updates", content, cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Ошибка уведомления бота об обновлении: {StatusCode}", response.StatusCode);
                    response.EnsureSuccessStatusCode();
                }
                else
                {
                    _logger.LogDebug("Уведомление об обновлении ссылки отправлено в бот");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error notifying bot about link update for chat {ChatId}", chatId);
                throw;
            }
        }
    }
}
