using LinkTracker.Bot.Models;
using LinkTracker.Bot.Services;

namespace LinkTracker.Bot.Extensions;

/// <summary>
/// Extension методы для конфигурации endpoints приложения.
/// </summary>
public static class WebApplicationExtensions
{
    /// <summary>
    /// Регистрирует REST endpoints для обновлений и health check.
    /// </summary>
    public static WebApplication MapApiEndpoints(this WebApplication app)
    {
        // Конечная точка API для получения обновлений от Scrapper
        app.MapPost("/api/updates", HandleUpdateNotification)
            .WithName("ReceiveUpdate")
            .WithOpenApi();

        // Конечная точка для проверки состояния приложения
        app.MapGet("/health", HandleHealthCheck)
            .WithName("HealthCheck")
            .WithOpenApi();

        return app;
    }

    private static async Task<IResult> HandleUpdateNotification(
        LinkUpdateDto? update,
        IUpdateNotificationService notificationService,
        ILogger<Program> logger)
    {
        // Валидация входящих данных
        if (update == null)
        {
            logger.LogWarning("Получено пустое обновление от Scrapper");
            return Results.BadRequest(new { error = "Update cannot be null" });
        }

        using (logger.BeginScope(new Dictionary<string, object>
        {
            ["ChatId"] = update.ChatId,
            ["Url"] = update.Url
        }))
        {
            try
            {
                logger.LogInformation("Получено уведомление об обновлении ссылки от Scrapper");
                await notificationService.NotifyUserAsync(update);
                logger.LogInformation("Уведомление успешно отправлено пользователю");
                return Results.Ok(new { success = true, message = "Обновление получено и обработано" });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Ошибка при обработке уведомления об обновлении");
                return Results.StatusCode(500);
            }
        }
    }

    private static IResult HandleHealthCheck(ILogger<Program> logger)
    {
        logger.LogInformation("Запрос статуса приложения получен");
        return Results.Ok(new { status = "healthy", timestamp = DateTime.UtcNow });
    }
}
