namespace LinkTracker.Scrapper.Models
{
    public class LinkUpdateRequest
    {
        public long ChatId { get; set; }
        public string Url { get; set; } = string.Empty;
        public string? Tags { get; set; }
    }
}
