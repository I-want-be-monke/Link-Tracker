namespace LinkTracker.Scrapper.Clients.GitHub
{
    /// <summary>
    /// Информация об Issue на GitHub
    /// </summary>
    public class GitHubIssue
    {
        [System.Text.Json.Serialization.JsonPropertyName("number")]
        public int Number { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("body")]
        public string? Body { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("user")]
        public GitHubUser? User { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("created_at")]
        public DateTime CreatedAt { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("updated_at")]
        public DateTime UpdatedAt { get; set; }
    }

    /// <summary>
    /// Информация о пользователе GitHub
    /// </summary>
    public class GitHubUser
    {
        [System.Text.Json.Serialization.JsonPropertyName("login")]
        public string Login { get; set; } = string.Empty;
    }

    /// <summary>
    /// Ответ API GitHub со списком Issues
    /// </summary>
    public class GitHubIssuesResponse
    {
        [System.Text.Json.Serialization.JsonPropertyName("items")]
        public List<GitHubIssue> Items { get; set; } = new();
    }
}
