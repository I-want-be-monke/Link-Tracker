namespace LinkTracker.Bot.Models
{
    public enum UserStateType
    {
        None,
        AwaitingLink,
        AwaitingTags
    }

    public class UserState
    {
        public long ChatId { get; set; }
        public UserStateType State { get; set; } = UserStateType.None;
        public string? PendingLink { get; set; }
    }
}
