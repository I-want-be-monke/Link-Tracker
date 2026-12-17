using LinkTracker.Scrapper.Extensions;
using LinkTracker.Bot.Data;
using LinkTracker.Scrapper.Clients.Bot;
using LinkTracker.Scrapper.Clients.GitHub;
using LinkTracker.Scrapper.Clients.StackOverflow;
using LinkTracker.Scrapper.Configuration;
using LinkTracker.Scrapper.Jobs;
using LinkTracker.Scrapper.Metrics;
using LinkTracker.Scrapper.Middleware;
using LinkTracker.Scrapper.Models;
using LinkTracker.Scrapper.Repositories;
using LinkTracker.Scrapper.Repositories.ORM;
using LinkTracker.Scrapper.Repositories.SQL;
using LinkTracker.Scrapper.Services;
using LinkTracker.Scrapper.Services.Checkers;
using LinkTracker.Scrapper.Services.Grpc;
using LinkTracker.Scrapper.Services.Kafka;
using Microsoft.EntityFrameworkCore;
using Prometheus;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Конфигурирование Kestrel для поддержки HTTP/2
builder.WebHost.ConfigureKestrel(options =>
{
    if (builder.Environment.IsDevelopment())
    {
        // Режим разработки: HTTP и HTTPS на localhost
        // HTTP/1.1 для REST API
        options.ListenLocalhost(5048, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1AndHttp2;
        });
        // HTTPS для REST API
        options.ListenLocalhost(7197, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1AndHttp2;
            listenOptions.UseHttps();
        });
        // Отдельный порт для gRPC с HTTP/2
        options.ListenLocalhost(5049, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http2;
        });
        // Отдельный порт для metrics
        options.ListenLocalhost(8010, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1;
        });
    }
    else
    {
        // Production: только HTTP на всех интерфейсах для Docker контейнера
        // HTTPS обрабатывается reverse proxy
        var scrapperPort = int.Parse(Environment.GetEnvironmentVariable("SCRAPPER_PORT") ?? "8080");
        var metricsPort = int.Parse(Environment.GetEnvironmentVariable("SCRAPPER_METRICS_PORT") ?? "8010");
        options.ListenAnyIP(scrapperPort, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1AndHttp2;
        });
        // Отдельный порт для gRPC с HTTP/2
        options.ListenAnyIP(5002, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http2;
        });
        // Отдельный порт для metrics
        options.ListenAnyIP(metricsPort, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1;
        });
    }
});

// Включение поддержки HTTP/2 без TLS для gRPC
AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

// Конфигурирование логирования через Serilog
builder.Host.UseSerilog((context, config) =>
{
    config
        .MinimumLevel.Information()
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "LinkTracker.Scrapper")
        .WriteTo.Console(
            outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz}] [{Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}")
        .WriteTo.File(
            path: "logs/scrapper-.log",
            rollingInterval: RollingInterval.Day,
            outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz}] [{Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}");
});

// Логирование конфигурации при старте
var logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateLogger();
logger.Information("Запуск LinkTracker.Scrapper");

// Добавляем сервисы OpenAPI (Swagger)
builder.Services.AddOpenApi();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

var accessType = builder.Configuration.GetSection("DataAccess:AccessType").Value ?? "ORM";
logger.Information("Режим доступа к данным: {AccessType}", accessType);

builder.Services.AddDbContext<LinkTrackerDbContext>(options =>
    options.UseNpgsql(connectionString));

// Регистрация репозиториев данных
if (accessType.Equals("SQL", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddSingleton<ILinkRepository>(sp => new SqlLinkRepository(
        connectionString,
        sp.GetRequiredService<ILogger<SqlLinkRepository>>()));
    builder.Services.AddSingleton<ITelegramChatRepository>(sp => new SqlTelegramChatRepository(
        connectionString,
        sp.GetRequiredService<ILogger<SqlTelegramChatRepository>>()));
}
else
{
    builder.Services.AddScoped<ILinkRepository, OrmLinkRepository>();
    builder.Services.AddScoped<ITelegramChatRepository, OrmTelegramChatRepository>();
}

// Регистрация конфигурационных параметров
builder.Services.Configure<GitHubOptions>(builder.Configuration.GetSection("GitHubClient"));
builder.Services.Configure<StackOverflowOptions>(builder.Configuration.GetSection("StackOverflowClient"));
builder.Services.Configure<BotApiOptions>(builder.Configuration);
builder.Services.Configure<LinkCheckingOptions>(builder.Configuration.GetSection("LinkChecking"));
builder.Services.Configure<ResilienceSettings>(builder.Configuration.GetSection("Resilience"));

// Регистрация HTTP-клиентов с Polly политиками (Timeout + Retry + CircuitBreaker)
var resilienceSettings = builder.Configuration.GetSection("Resilience").Get<ResilienceSettings>()
    ?? new ResilienceSettings();

builder.Services.AddHttpClient<IGitHubClient, GitHubClient>();
builder.Services.AddHttpClient<IStackOverflowClient, StackOverflowClient>();
builder.Services.AddHttpClient<IBotApiClient, BotApiClient>();

builder.Services.AddHttpClient<IMessageSender, HttpMessageSender>((sp, client) =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var botApiUrl = config["BotApiUrl"] ?? "http://localhost:5000";
    client.BaseAddress = new Uri(botApiUrl);
    client.Timeout = TimeSpan.FromSeconds(resilienceSettings.Timeout.BotApiClient.TimeoutSeconds);
});

// Регистрация Kafka конфигурации
builder.Services.Configure<KafkaSettings>(builder.Configuration.GetSection("Kafka"));

// Регистрация отправителя сообщений на основе конфигурации
var notificationTransportSection = builder.Configuration.GetSection("NotificationTransport");
var transportType = notificationTransportSection.GetValue("Type", "Kafka");

if (transportType.Equals("Kafka", StringComparison.OrdinalIgnoreCase))
{
    var kafkaSettings = builder.Configuration.GetSection("Kafka").Get<KafkaSettings>()
        ?? throw new InvalidOperationException("Раздел конфигурации Kafka не найден");

    builder.Services.AddSingleton<IMessageSender>(sp =>
    {
        var producer = KafkaProducerFactory.CreateProducer(kafkaSettings);
        var loggerKafka = sp.GetRequiredService<ILogger<KafkaMessageSender>>();
        return new KafkaMessageSender(producer, kafkaSettings.TopicName, loggerKafka);
    });

    logger.Information("Используется Kafka для отправки уведомлений");
}
else if (transportType.Equals("Http", StringComparison.OrdinalIgnoreCase))
{
    // HTTP транспорт уже зарегистрирован выше
    logger.Information("Используется HTTP для отправки уведомлений");
}
else
{
    throw new InvalidOperationException($"Неизвестный тип транспорта для уведомлений: {transportType}");
}

// Регистрация gRPC сервисов
builder.Services.AddGrpc();

builder.Services.AddSingleton(provider =>
{
    var botGrpcUrl = builder.Configuration.GetValue<string>("BotGrpcUrl")
        ?? (builder.Environment.IsDevelopment() ? "https://localhost:7175" : "http://bot:5004");

    var handler = new SocketsHttpHandler();
    if (builder.Environment.IsDevelopment())
    {
        // Отключаем проверку SSL сертификата в режиме разработки
        handler.AutomaticDecompression = System.Net.DecompressionMethods.All;
    }

    var channelOptions = new Grpc.Net.Client.GrpcChannelOptions
    {
        HttpHandler = handler
    };
    return Grpc.Net.Client.GrpcChannel.ForAddress(botGrpcUrl, channelOptions);
});
builder.Services.AddSingleton<ILinkUpdateGrpcClient, LinkUpdateGrpcClient>();

// Поддержка незашифрованного HTTP/2 для gRPC подключений
AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

// Register update checkers
builder.Services.AddScoped<GitHubUpdateChecker>();
builder.Services.AddScoped<StackOverflowUpdateChecker>();
builder.Services.AddScoped<IUpdateChecker>(sp =>
{
    var checkers = new IUpdateChecker[]
    {
        sp.GetRequiredService<GitHubUpdateChecker>(),
        sp.GetRequiredService<StackOverflowUpdateChecker>()
    };
    return new CompositeUpdateChecker(checkers, sp.GetRequiredService<ILogger<CompositeUpdateChecker>>());
});

// Register notification service
builder.Services.AddScoped<INotificationService, NotificationService>();

// Регистрация Prometheus метрик для Scrapper
builder.Services.AddSingleton(ScrapperMetrics.Instance);

// Register Valkey cache service
builder.Services.Configure<LinkTracker.Scrapper.Configuration.ValkeySettings>(
    builder.Configuration.GetSection("Valkey"));

var valkeyConfig = builder.Configuration.GetSection("Valkey").Get<LinkTracker.Scrapper.Configuration.ValkeySettings>();
if (valkeyConfig?.EnableClientSideCaching == true)
{
    builder.Services.AddSingleton<LinkTracker.Scrapper.Services.Caching.ICacheService,
        LinkTracker.Scrapper.Services.Caching.ValkeyClientSideCacheService>();
    logger.Information("ValkeyClientSideCacheService registered (Client Side Caching enabled)");
}
else
{
    builder.Services.AddSingleton<LinkTracker.Scrapper.Services.Caching.ICacheService,
        LinkTracker.Scrapper.Services.Caching.ValkeyDistributedCacheService>();
    logger.Information("ValkeyDistributedCacheService registered (Client Side Caching disabled)");
}

// Регистрация бизнес-сервисов
builder.Services.AddScoped<ILinkScrapingService, LinkScrapingService>();

// Регистрация фонового сервиса проверки ссылок
builder.Services.AddHostedService<LinkCheckingBackgroundService>();

var app = builder.Build();

// Применяем миграции
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<LinkTrackerDbContext>();
    var migrationLogger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    try
    {
        migrationLogger.LogInformation("Начало применения миграций базы данных");
        await dbContext.Database.MigrateAsync();
        migrationLogger.LogInformation("Миграции базы данных успешно применены");
    }
    catch (Exception ex)
    {
        migrationLogger.LogError(ex, "Критическая ошибка при применении миграций. Приложение завершается");
        throw;
    }
}

// Добавляем middleware для инструментирования API запросов
app.UseMiddleware<MetricsMiddleware>();

// Развертывание Swagger для документации API в режиме разработки
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Добавляем Prometheus метрики middleware
app.UseRouting();
app.UseHttpMetrics();

// gRPC сервисы
app.MapGrpcService<TelegramChatGrpcService>();
app.MapGrpcService<LinkGrpcService>();

// Регистрируем /metrics эндпоинт
app.MapMetrics();

app.MapScrapperEndpoints();

try
{
    var startLogger = app.Services.GetRequiredService<ILogger<Program>>();
    startLogger.LogInformation("Приложение LinkTracker.Scrapper успешно запущено");
    await app.RunAsync();
}
catch (Exception ex)
{
    var crashLogger = Log.ForContext<Program>();
    crashLogger.Fatal(ex, "Критическая ошибка: приложение неожиданно завершилось");
    throw;
}
