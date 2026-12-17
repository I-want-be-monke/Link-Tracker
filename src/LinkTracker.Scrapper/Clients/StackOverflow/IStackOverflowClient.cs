using Microsoft.Extensions.Options;

namespace LinkTracker.Scrapper.Clients.StackOverflow
{
    /// <summary>
    /// Информация о вопросе на StackOverflow
    /// </summary>
    public class StackOverflowQuestion
    {
        [System.Text.Json.Serialization.JsonPropertyName("question_id")]
        public int QuestionId { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("body")]
        public string Body { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("owner")]
        public StackOverflowUser? Owner { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("creation_date")]
        public long CreationDate { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("last_activity_date")]
        public long LastActivityDate { get; set; }
    }

    /// <summary>
    /// Клиент для работы с StackOverflow API
    /// </summary>
    public interface IStackOverflowClient
    {
        /// <summary>
        /// Получает дату последнего обновления вопроса
        /// </summary>
        /// <param name="questionId">ID вопроса на StackOverflow (должен быть > 0)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <returns>Дата последнего обновления в UTC или null, если вопрос не найден</returns>
        /// <exception cref="ArgumentOutOfRangeException">Выброшено, если questionId <= 0</exception>
        /// <exception cref="HttpRequestException">Выброшено в случае ошибки сети или API</exception>
        Task<DateTime?> GetQuestionUpdatedAtAsync(int questionId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Получает список недавних ответов на вопрос
        /// </summary>
        /// <param name="questionId">ID вопроса на StackOverflow (должен быть > 0)</param>
        /// <param name="cancellationToken">Токен отмены операции</param>
        /// <returns>Список ответов или пустой список, если их нет. Никогда не возвращает null</returns>
        /// <exception cref="ArgumentOutOfRangeException">Выброшено, если questionId <= 0</exception>
        /// <exception cref="HttpRequestException">Выброшено в случае ошибки сети или API</exception>
        Task<IReadOnlyList<StackOverflowAnswer>> GetRecentAnswersAsync(int questionId, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Реализация клиента для работы с StackOverflow API
    /// </summary>
    public class StackOverflowClient : IStackOverflowClient
    {
        private const string ApiBaseUrl = "https://api.stackexchange.com/2.3";
        private const string SiteParameter = "stackoverflow";
        private const string SortParameter = "creation";
        private const string OrderParameter = "desc";
        private const int DefaultHttpClientTimeout = 15; // секунды

        private readonly HttpClient _httpClient;
        private readonly ILogger<StackOverflowClient> _logger;
        private readonly string? _accessToken;

        public StackOverflowClient(
            HttpClient httpClient,
            ILogger<StackOverflowClient> logger,
            IOptions<StackOverflowOptions> options)
        {
            ArgumentNullException.ThrowIfNull(httpClient);
            ArgumentNullException.ThrowIfNull(logger);
            ArgumentNullException.ThrowIfNull(options);

            _httpClient = httpClient;
            _logger = logger;
            _accessToken = options.Value.AccessToken;

            // Устанавливаем базовый URL и таймаут
            _httpClient.BaseAddress = new Uri(ApiBaseUrl);
            _httpClient.Timeout = TimeSpan.FromSeconds(DefaultHttpClientTimeout);
        }

        /// <summary>
        /// Получает дату последнего обновления вопроса
        /// </summary>
        public async Task<DateTime?> GetQuestionUpdatedAtAsync(int questionId, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(questionId);

            try
            {
                var url = BuildUrl($"questions/{questionId}", new Dictionary<string, string>
                {
                    { "site", SiteParameter }
                });

                var response = await _httpClient.GetAsync(url, cancellationToken);

                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    _logger.LogInformation("StackOverflow question {QuestionId} not found", questionId);
                    return null;
                }

                response.EnsureSuccessStatusCode();

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var soResponse = System.Text.Json.JsonSerializer.Deserialize<StackOverflowResponse>(content,
                    GetJsonSerializerOptions());

                var firstItem = soResponse?.Items?.FirstOrDefault();
                if (firstItem != null)
                {
                    return ConvertUnixTimestampToDateTime(firstItem.LastActivityDate);
                }

                _logger.LogWarning("No items in StackOverflow response for question {QuestionId}", questionId);
                return null;
            }
            catch (ArgumentOutOfRangeException)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error while fetching StackOverflow question {QuestionId}", questionId);
                throw;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "Operation cancelled while fetching StackOverflow question {QuestionId}", questionId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while fetching StackOverflow question {QuestionId}", questionId);
                throw;
            }
        }

        /// <summary>
        /// Получает список недавних ответов на вопрос
        /// </summary>
        public async Task<IReadOnlyList<StackOverflowAnswer>> GetRecentAnswersAsync(int questionId, CancellationToken cancellationToken = default)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(questionId);

            try
            {
                var url = BuildUrl($"questions/{questionId}/answers", new Dictionary<string, string>
                {
                    { "site", SiteParameter },
                    { "sort", SortParameter },
                    { "order", OrderParameter }
                });

                var response = await _httpClient.GetAsync(url, cancellationToken);

                if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
                {
                    _logger.LogInformation("StackOverflow question {QuestionId} not found", questionId);
                    return Array.Empty<StackOverflowAnswer>();
                }

                response.EnsureSuccessStatusCode();

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var soResponse = System.Text.Json.JsonSerializer.Deserialize<StackOverflowAnswersResponse>(content,
                    GetJsonSerializerOptions());

                return soResponse?.Items ?? Array.Empty<StackOverflowAnswer>();
            }
            catch (ArgumentOutOfRangeException)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error while fetching answers for StackOverflow question {QuestionId}", questionId);
                throw;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "Operation cancelled while fetching answers for StackOverflow question {QuestionId}", questionId);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while fetching answers for StackOverflow question {QuestionId}", questionId);
                throw;
            }
        }

        /// <summary>
        /// Строит URL для API запроса с параметрами
        /// </summary>
        private string BuildUrl(string endpoint, Dictionary<string, string> queryParameters)
        {
            var builder = new UriBuilder(_httpClient.BaseAddress!.OriginalString);
            builder.Path += endpoint;

            var queryParts = queryParameters
                .Select(kvp => $"{Uri.EscapeDataString(kvp.Key)}={Uri.EscapeDataString(kvp.Value)}")
                .ToList();

            // Добавляем токен доступа, если он задан
            if (!string.IsNullOrWhiteSpace(_accessToken))
            {
                queryParts.Add($"access_token={Uri.EscapeDataString(_accessToken)}");
            }

            if (queryParts.Count > 0)
            {
                builder.Query = string.Join("&", queryParts);
            }

            return builder.Uri.PathAndQuery;
        }

        /// <summary>
        /// Преобразует Unix timestamp в DateTime (UTC)
        /// </summary>
        private static DateTime ConvertUnixTimestampToDateTime(long unixTimestamp)
        {
            try
            {
                return DateTimeOffset.FromUnixTimeSeconds(unixTimestamp).UtcDateTime;
            }
            catch (ArgumentOutOfRangeException ex)
            {
                throw new InvalidOperationException(
                    $"Unix timestamp {unixTimestamp} is out of valid range for DateTime conversion", ex);
            }
        }

        /// <summary>
        /// Получает настройки для десериализации JSON
        /// </summary>
        private static System.Text.Json.JsonSerializerOptions GetJsonSerializerOptions()
        {
            return new System.Text.Json.JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };
        }
    }
}
