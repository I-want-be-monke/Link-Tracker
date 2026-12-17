using LinkTracker.Bot.Data;
using LinkTracker.Bot.Models;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Repositories.ORM;
using LinkTracker.Bot.Repositories.SQL;
using Microsoft.EntityFrameworkCore;

namespace LinkTracker.Bot.Extensions;

/// <summary>
/// Extension методы для конфигурации зависимостей (DI).
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Регистрирует контекст базы данных и репозитории в зависимости от выбранного типа доступа.
    /// </summary>
    /// <param name="services">Коллекция сервисов.</param>
    /// <param name="connectionString">Строка подключения к базе данных.</param>
    /// <param name="accessType">Тип доступа к данным (SQL или ORM).</param>
    public static IServiceCollection AddDataAccessServices(
        this IServiceCollection services,
        string connectionString,
        DataAccessType accessType)
    {
        // Регистрация контекста базы данных
        services.AddDbContext<LinkTrackerDbContext>(options =>
            options.UseNpgsql(connectionString));

        // Регистрация репозиториев на основе типа доступа
        if (accessType == DataAccessType.SQL)
        {
            services.AddScoped<IUserRepository>(sp =>
                new SqlUserRepository(
                    connectionString,
                    sp.GetRequiredService<ILogger<SqlUserRepository>>()));
            services.AddScoped<ILinkRepository>(sp =>
                new SqlLinkRepository(
                    connectionString,
                    sp.GetRequiredService<ILogger<SqlLinkRepository>>()));
        }
        else
        {
            services.AddScoped<IUserRepository>(sp =>
                new OrmUserRepository(
                    sp.GetRequiredService<LinkTrackerDbContext>(),
                    sp.GetRequiredService<ILogger<OrmUserRepository>>()));
            services.AddScoped<ILinkRepository>(sp =>
                new OrmLinkRepository(
                    sp.GetRequiredService<LinkTrackerDbContext>(),
                    sp.GetRequiredService<ILogger<OrmLinkRepository>>()));
        }

        return services;
    }

    /// <summary>
    /// Парсит строку конфигурации в тип DataAccessType.
    /// </summary>
    /// <param name="accessTypeString">Строка конфигурации (например, "SQL" или "ORM").</param>
    /// <returns>Значение DataAccessType.</returns>
    public static DataAccessType ParseAccessType(string accessTypeString)
    {
        return Enum.TryParse<DataAccessType>(accessTypeString, ignoreCase: true, out var result)
            ? result
            : DataAccessType.ORM;
    }
}
