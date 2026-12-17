using System.Text.Json.Serialization;

namespace LinkTracker.Scrapper.Clients.GitHub
{
    public class GitHubRepository
    {
        [JsonPropertyName("updated_at")]
        public DateTime UpdatedAt { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }
    }
}
