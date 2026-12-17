using Microsoft.Extensions.Options;
using System.Text.Json;

namespace LinkTracker.Scrapper.Clients.GitHub
{
    /// <summary>
    /// Interface for GitHub API client
    /// </summary>
    public interface IGitHubClient
    {
        /// <summary>
        /// Gets the last updated time of a GitHub repository
        /// </summary>
        /// <param name="owner">Repository owner</param>
        /// <param name="repo">Repository name</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>DateTime of last update or null if repository not found</returns>
        /// <exception cref="ArgumentException">Thrown when owner or repo is null or empty</exception>
        /// <exception cref="HttpRequestException">Thrown on HTTP errors or network issues</exception>
        Task<DateTime?> GetRepositoryUpdatedAtAsync(string owner, string repo, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets recent issues for a GitHub repository
        /// </summary>
        /// <param name="owner">Repository owner</param>
        /// <param name="repo">Repository name</param>
        /// <param name="cancellationToken">Cancellation token</param>
        /// <returns>List of recent issues</returns>
        /// <exception cref="ArgumentException">Thrown when owner or repo is null or empty</exception>
        /// <exception cref="HttpRequestException">Thrown on HTTP errors or network issues</exception>
        Task<IReadOnlyList<GitHubIssue>> GetRecentIssuesAsync(string owner, string repo, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// GitHub API client implementation
    /// </summary>
    public class GitHubClient : IGitHubClient
    {
        private readonly HttpClient _httpClient;
        private readonly ILogger<GitHubClient> _logger;
        private readonly GitHubOptions _options;
        private const string AcceptHeader = "application/vnd.github.v3+json";
        private const string UserAgentHeader = "LinkTracker-Bot";
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public GitHubClient(HttpClient httpClient, ILogger<GitHubClient> logger, IOptions<GitHubOptions> options)
        {
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _options = options?.Value ?? throw new ArgumentNullException(nameof(options));

            InitializeHttpClient();
        }

        /// <summary>
        /// Initializes HTTP client with default headers and base address
        /// </summary>
        private void InitializeHttpClient()
        {
            _httpClient.BaseAddress = new Uri("https://api.github.com/");
            _httpClient.Timeout = TimeSpan.FromSeconds(_options.RequestTimeoutSeconds);

            // Clear existing headers to prevent duplicates
            _httpClient.DefaultRequestHeaders.Clear();
            _httpClient.DefaultRequestHeaders.Add("Accept", AcceptHeader);
            _httpClient.DefaultRequestHeaders.Add("User-Agent", UserAgentHeader);

            // Add authorization header if token is configured
            if (!string.IsNullOrWhiteSpace(_options.Token))
            {
                _httpClient.DefaultRequestHeaders.Add("Authorization", $"token {_options.Token}");
            }
        }

        /// <summary>
        /// Validates repository identifiers
        /// </summary>
        private static void ValidateRepositoryIdentifiers(string owner, string repo)
        {
            if (string.IsNullOrWhiteSpace(owner))
            {
                throw new ArgumentException("Repository owner cannot be null or empty", nameof(owner));
            }

            if (string.IsNullOrWhiteSpace(repo))
            {
                throw new ArgumentException("Repository name cannot be null or empty", nameof(repo));
            }
        }

        public async Task<DateTime?> GetRepositoryUpdatedAtAsync(string owner, string repo, CancellationToken cancellationToken = default)
        {
            ValidateRepositoryIdentifiers(owner, repo);

            var url = BuildApiUrl($"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}");

            try
            {
                _logger.LogInformation("Fetching repository info for {Owner}/{Repo}", owner, repo);

                var response = await _httpClient.GetAsync(url, cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    var statusCode = (int)response.StatusCode;
                    var errorContent = await response.Content.ReadAsStringAsync(cancellationToken);

                    _logger.LogError(
                        "GitHub API returned {StatusCode} for {Owner}/{Repo}. Response: {ResponseBody}",
                        statusCode, owner, repo, errorContent);

                    response.EnsureSuccessStatusCode();
                    return null;
                }

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var repository = JsonSerializer.Deserialize<GitHubRepository>(content, JsonOptions);

                return repository?.UpdatedAt;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error fetching GitHub repository {Owner}/{Repo}", owner, repo);
                throw;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "Request cancelled while fetching GitHub repository {Owner}/{Repo}", owner, repo);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error fetching GitHub repository {Owner}/{Repo}", owner, repo);
                throw;
            }
        }

        public async Task<IReadOnlyList<GitHubIssue>> GetRecentIssuesAsync(string owner, string repo, CancellationToken cancellationToken = default)
        {
            ValidateRepositoryIdentifiers(owner, repo);

            var url = BuildApiUrl(
                $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}/issues" +
                $"?state=all&sort=updated&per_page={_options.IssuesPageSize}");

            try
            {
                _logger.LogInformation("Fetching recent issues for {Owner}/{Repo}", owner, repo);

                var response = await _httpClient.GetAsync(url, cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    var statusCode = (int)response.StatusCode;
                    var errorContent = await response.Content.ReadAsStringAsync(cancellationToken);

                    _logger.LogError(
                        "GitHub API returned {StatusCode} for {Owner}/{Repo}/issues. Response: {ResponseBody}",
                        statusCode, owner, repo, errorContent);

                    response.EnsureSuccessStatusCode();
                    return new List<GitHubIssue>();
                }

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                var issues = JsonSerializer.Deserialize<List<GitHubIssue>>(content, JsonOptions)
                    ?? new List<GitHubIssue>();

                _logger.LogInformation("Successfully fetched {IssueCount} issues for {Owner}/{Repo}",
                    issues.Count, owner, repo);

                return issues.AsReadOnly();
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(ex, "HTTP error fetching GitHub issues for {Owner}/{Repo}", owner, repo);
                throw;
            }
            catch (OperationCanceledException ex)
            {
                _logger.LogWarning(ex, "Request cancelled while fetching GitHub issues for {Owner}/{Repo}", owner, repo);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error fetching GitHub issues for {Owner}/{Repo}", owner, repo);
                throw;
            }
        }

        /// <summary>
        /// Builds a relative URL for GitHub API
        /// </summary>
        private static string BuildApiUrl(string relativePath)
        {
            return relativePath;
        }
    }
}
