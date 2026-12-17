namespace LinkTracker.Scrapper.Services.Caching;

internal static class LinkCacheKey
{
    public static string ForChat(long chatId) => $"links:v2:{chatId}";
}
