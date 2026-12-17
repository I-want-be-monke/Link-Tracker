namespace LinkTracker.Bot.Models
{
    public class User
    {
        public long Id { get; set; }
        public string? Username { get; set; }
        public DateTime FirstSeen { get; set; }
        public DateTime LastSeen { get; set; }
    }
}