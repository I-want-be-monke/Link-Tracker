namespace LinkTracker.AiAgent.Services.Summarizers;

using LinkTracker.Messaging.Contracts.Services;
using Serilog;

public class YandexGptSummarizer : ISummarizer
{
    private readonly string _apiKey;
    private readonly string _modelUri;
    private readonly int _maxLength;
    private readonly HttpClient _httpClient;
    private readonly ILogger _logger;

    public YandexGptSummarizer(string apiKey, string modelUri, int maxLength = 300, ILogger? logger = null)
    {
        _apiKey = apiKey;
        _modelUri = modelUri;
        _maxLength = maxLength;
        _httpClient = new HttpClient();
        _logger = logger ?? Serilog.Log.Logger;
    }

    public string Name => "YandexGpt";

    public async Task<string> Summarize(string content, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        try
        {
            var prompt = $"Summarize the following text in approximately {_maxLength} characters, preserving key information:\n\n{content}";

            // Placeholder for Yandex GPT API call
            // This is a basic structure; actual implementation would depend on Yandex API format
            var requestBody = new
            {
                modelUri = _modelUri,
                completionOptions = new
                {
                    stream = false,
                    temperature = 0.5,
                    maxTokens = _maxLength / 4 // Rough estimate: ~4 chars per token
                },
                messages = new[]
                {
                    new { role = "user", text = prompt }
                }
            };

            var request = new HttpRequestMessage(HttpMethod.Post, "https://llm.api.cloud.yandex.net/foundationModels/v1/completion")
            {
                Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(requestBody), System.Text.Encoding.UTF8, "application/json")
            };

            request.Headers.Add("Authorization", $"Bearer {_apiKey}");
            request.Headers.Add("x-folder-id", _modelUri.Split('/')[2]); // Extract folder ID from modelUri

            var response = await _httpClient.SendAsync(request, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);
                // Parse JSON response and extract summarized text
                // This is a placeholder; actual parsing would depend on Yandex API response format
                _logger.Debug("Successfully summarized content using Yandex GPT");
                return responseContent; // Return parsed summary
            }
            else
            {
                _logger.Warning("Yandex GPT API call failed with status code: {StatusCode}", response.StatusCode);
                // Fall back to truncation
                return TruncateContent(content);
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error calling Yandex GPT API, falling back to truncation");
            return TruncateContent(content);
        }
    }

    private string TruncateContent(string content)
    {
        if (content.Length <= _maxLength)
        {
            return content;
        }

        return content.Substring(0, _maxLength).TrimEnd() + "...";
    }
}
