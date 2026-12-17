namespace LinkTracker.Bot;

/// <summary>
/// Конфигурация для Telegram бота
/// </summary>
public class BotConfiguration
{
    /// <summary>
    /// Токен бота для доступа к Telegram API
    /// </summary>
    public string BotToken { get; set; } = string.Empty;

    /// <summary>
    /// Проверяет валидность конфигурации
    /// </summary>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(BotToken))
        {
            throw new InvalidOperationException("BotToken не может быть пустым");
        }
    }
}