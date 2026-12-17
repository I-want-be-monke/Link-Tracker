using System.Text.Json.Serialization;

namespace LinkTracker.Scrapper.Clients.Bot
{
    public class LinkUpdateNotification
    {
        [JsonPropertyName("chatId")]
        public long ChatId { get; set; }

        [JsonPropertyName("url")]
        public string Url { get; set; } = string.Empty;

        [JsonPropertyName("description")]
        public string Description { get; set; } = "ќбнаружено обновление по отслеживаемой ссылке";
    }
}
