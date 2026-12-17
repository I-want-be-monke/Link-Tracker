namespace LinkTracker.Scrapper.Models
{
    public class Link
    {
        public int Id { get; set; }
        public long ChatId { get; set; }
        public string Url { get; set; } = string.Empty;
        public IList<string> Tags { get; set; } = new List<string>();
        public DateTime AddedAt { get; set; }
        public DateTime LastUpdatedAt { get; set; }
        public DateTime? CheckedAt { get; set; }
        public DateTime? LastKnownUpdate { get; set; }
        public int Status { get; set; }
    }
}
