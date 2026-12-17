namespace LinkTracker.Scrapper.Clients.StackOverflow
{
    /// <summary>
    /// Информация об ответе на StackOverflow
    /// </summary>
    public class StackOverflowAnswer
    {
        [System.Text.Json.Serialization.JsonPropertyName("answer_id")]
        public int AnswerId { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("body")]
        public string Body { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("owner")]
        public StackOverflowUser? Owner { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("creation_date")]
        public long CreationDate { get; set; }
    }

    /// <summary>
    /// Информация о пользователе StackOverflow
    /// </summary>
    public class StackOverflowUser
    {
        [System.Text.Json.Serialization.JsonPropertyName("display_name")]
        public string DisplayName { get; set; } = string.Empty;
    }

    /// <summary>
    /// Ответ API StackOverflow со списком ответов
    /// </summary>
    public class StackOverflowAnswersResponse
    {
        [System.Text.Json.Serialization.JsonPropertyName("items")]
        public IReadOnlyList<StackOverflowAnswer>? Items { get; set; }
    }
}
