using System.Text.Json.Serialization;

namespace LinkTracker.Bot.Models
{
    public class LinkUpdateDto
    {
        [JsonPropertyName("chatId")]
        public long ChatId { get; set; }

        [JsonPropertyName("url")]
        public string Url { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string? Description { get; set; }
    }
}
