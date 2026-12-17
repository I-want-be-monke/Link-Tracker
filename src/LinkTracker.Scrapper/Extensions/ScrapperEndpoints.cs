using LinkTracker.Scrapper.Services.Caching;
using LinkTracker.Scrapper.Models;
using LinkTracker.Scrapper.Repositories;

namespace LinkTracker.Scrapper.Extensions;

public static class ScrapperEndpoints
{
    public static void MapScrapperEndpoints(this WebApplication app)
    {
        app.MapPost("/tg-chat/{id}", async (long id, ITelegramChatRepository repository, ILogger<Program> logger, CancellationToken ct) =>
        {
            using (logger.BeginScope(new Dictionary<string, object> { ["ChatId"] = id }))
            {
                try
                {
                    logger.LogInformation("Запрос на регистрацию Telegram чата получен");
                    await repository.AddAsync(id, ct);
                    logger.LogInformation("Telegram чат успешно зарегистрирован");
                    return Results.Ok(new { success = true, message = "Чат зарегистрирован" });
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Ошибка при регистрации Telegram чата");
                    return Results.StatusCode(500);
                }
            }
        })
        .WithName("RegisterTelegramChat")
        .WithOpenApi()
        .ExcludeFromDescription(); // Исключить из gRPC документации

        // Конечная точка для удаления Telegram чата
        app.MapDelete("/tg-chat/{id}", async (long id, ICacheService cache, ITelegramChatRepository repository, ILogger<Program> logger, CancellationToken ct) =>
        {
            using (logger.BeginScope(new Dictionary<string, object> { ["ChatId"] = id }))
            {
                try
                {
                    logger.LogInformation("Запрос на удаление Telegram чата получен");
                    if (!await repository.ExistsAsync(id, ct))
                    {
                        logger.LogWarning("Чат не найден");
                        return Results.NotFound();
                    }

                    await repository.RemoveAsync(id, ct);
                    await cache.DeleteAsync(LinkCacheKey.ForChat(id), ct);
                    logger.LogInformation("Telegram чат успешно удален");
                    return Results.Ok(new { success = true, message = "Чат удален" });
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Ошибка при удалении Telegram чата");
                    return Results.StatusCode(500);
                }
            }
        })
        .WithName("RemoveTelegramChat")
        .WithOpenApi()
        .ExcludeFromDescription(); // Исключить из gRPC документации

        // Конечная точка для добавления ссылки в отслеживание
        app.MapPost("/links", async ([Microsoft.AspNetCore.Mvc.FromBody] LinkUpdateRequest request, ICacheService cache, ILinkRepository linkRepo, ITelegramChatRepository chatRepo, ILogger<Program> logger, CancellationToken ct) =>
        {
            using (logger.BeginScope(new Dictionary<string, object>
            {
                ["ChatId"] = request.ChatId,
                ["Url"] = request.Url
            }))
            {
                try
                {
                    logger.LogInformation("Запрос на добавление ссылки получен");

                    if (!await chatRepo.ExistsAsync(request.ChatId, ct))
                    {
                        logger.LogWarning("Чат не зарегистрирован");
                        return Results.BadRequest("Чат не зарегистрирован");
                    }

                    if (await linkRepo.ExistsAsync(request.ChatId, request.Url, ct))
                    {
                        logger.LogWarning("Ссылка уже отслеживается");
                        return Results.BadRequest("Ссылка уже отслеживается");
                    }

                    await linkRepo.AddAsync(request.ChatId, request.Url, request.Tags, ct);
                    await cache.DeleteAsync(LinkCacheKey.ForChat(request.ChatId), ct);
                    logger.LogInformation("Ссылка успешно добавлена в отслеживание");
                    return Results.Ok(new { success = true, message = "Ссылка добавлена" });
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Ошибка при добавлении ссылки");
                    return Results.StatusCode(500);
                }
            }
        })
        .WithName("TrackLink")
        .WithOpenApi()
        .ExcludeFromDescription(); // Исключить из gRPC документации

        // Конечная точка для удаления ссылки из отслеживания
        app.MapDelete("/links", async ([Microsoft.AspNetCore.Mvc.FromBody] LinkUpdateRequest request, ICacheService cache, ILinkRepository linkRepo, ILogger<Program> logger, CancellationToken ct) =>
        {
            using (logger.BeginScope(new Dictionary<string, object>
            {
                ["ChatId"] = request.ChatId,
                ["Url"] = request.Url
            }))
            {
                try
                {
                    logger.LogInformation("Запрос на удаление ссылки получен");

                    if (!await linkRepo.ExistsAsync(request.ChatId, request.Url, ct))
                    {
                        logger.LogWarning("Ссылка не найдена");
                        return Results.NotFound();
                    }

                    await linkRepo.RemoveAsync(request.ChatId, request.Url, ct);
                    await cache.DeleteAsync(LinkCacheKey.ForChat(request.ChatId), ct);
                    logger.LogInformation("Ссылка успешно удалена из отслеживания");
                    return Results.Ok(new { success = true, message = "Ссылка удалена" });
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Ошибка при удалении ссылки");
                    return Results.StatusCode(500);
                }
            }
        })
        .WithName("RemoveLink")
        .WithOpenApi();

        // Конечная точка для получения всех ссылок
        app.MapGet("/links", async (ILinkRepository linkRepo, ILogger<Program> logger, CancellationToken ct) =>
        {
            try
            {
                logger.LogInformation("Запрос получения всех ссылок");
                var links = await linkRepo.GetAllAsync(ct);
                logger.LogInformation("Получено {LinkCount} ссылок", links.Count());
                return Results.Ok(new LinksResponse { Links = links });
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Ошибка при получении списка ссылок");
                return Results.StatusCode(500);
            }
        })
        .WithName("GetLinks")
        .WithOpenApi();

        // Конечная точка для проверки состояния приложения
        app.MapGet("/health", (ILogger<Program> logger) =>
        {
            logger.LogInformation("Запрос статуса приложения получен");
            return Results.Ok(new { status = "healthy", timestamp = DateTime.UtcNow });
        })
        .WithName("HealthCheck")
        .WithOpenApi();
    }
}
