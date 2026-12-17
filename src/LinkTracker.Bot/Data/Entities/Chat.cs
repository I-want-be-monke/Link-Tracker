namespace LinkTracker.Bot.Data.Entities
{
    public class Chat
    {
        public long Id { get; set; }
        public string? Username { get; set; }
        public DateTime FirstSeen { get; set; }
        public DateTime LastSeen { get; set; }
    }
}
