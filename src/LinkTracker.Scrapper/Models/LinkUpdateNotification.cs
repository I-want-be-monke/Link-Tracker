using System.Text.Json.Serialization;

namespace LinkTracker.Scrapper.Models
{
    /// <summary>
    /// DTO для отправки информации об обновлении ссылки
    /// </summary>
    public class LinkUpdateNotification
    {
        [JsonPropertyName("chatId")]
        public long ChatId { get; set; }

        [JsonPropertyName("url")]
        public string Url { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("updateType")]
        public string? UpdateType { get; set; }

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("author")]
        public string? Author { get; set; }

        [JsonPropertyName("createdAt")]
        public DateTime? CreatedAt { get; set; }

        [JsonPropertyName("preview")]
        public string? Preview { get; set; }
    }
}
