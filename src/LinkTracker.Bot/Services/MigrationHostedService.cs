using LinkTracker.Bot.Data;
using Microsoft.EntityFrameworkCore;

namespace LinkTracker.Bot.Services;

/// <summary>
/// Хостинг-сервис для применения миграций базы данных при старте приложения.
/// Использует асинхронный подход с поддержкой graceful handling.
/// </summary>
public class MigrationHostedService : IHostedService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<MigrationHostedService> _logger;

    public MigrationHostedService(IServiceProvider services, ILogger<MigrationHostedService> logger)
    {
        _services = services;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<LinkTrackerDbContext>();

        try
        {
            _logger.LogInformation("Начало применения миграций базы данных");
            await context.Database.MigrateAsync(cancellationToken);
            _logger.LogInformation("Миграции базы данных успешно применены");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Критическая ошибка при применении миграций. Приложение завершается");
            throw;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
