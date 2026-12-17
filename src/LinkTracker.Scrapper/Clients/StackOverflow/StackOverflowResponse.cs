namespace LinkTracker.Scrapper.Clients.StackOverflow
{
    /// <summary>
    /// Ответ API StackOverflow со списком вопросов
    /// </summary>
    public class StackOverflowResponse
    {
        [System.Text.Json.Serialization.JsonPropertyName("items")]
        public IReadOnlyList<StackOverflowQuestion>? Items { get; set; }
    }
}
