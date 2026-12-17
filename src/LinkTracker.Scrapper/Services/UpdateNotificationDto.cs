using System.Text.Json.Serialization;

namespace LinkTracker.Scrapper.Services
{
    /// <summary>
    /// DTO для отправки сообщения об обновлении ссылки к боту
    /// </summary>
    internal class UpdateNotificationDto
    {
        [JsonPropertyName("chatId")]
        public long ChatId { get; set; }

        [JsonPropertyName("url")]
        public string Url { get; set; }

        [JsonPropertyName("description")]
        public string Description { get; set; }

        public UpdateNotificationDto(long chatId, string url, string description)
        {
            ChatId = chatId;
            Url = url;
            Description = description;
        }
    }
}
