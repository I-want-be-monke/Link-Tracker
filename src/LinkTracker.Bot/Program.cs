using Grpc.Net.Client;
using LinkTracker.Bot;
using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Configuration;
using LinkTracker.Bot.Extensions;
using LinkTracker.Bot.Handlers;
using LinkTracker.Bot.Metrics;
using LinkTracker.Bot.Middleware;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Grpc;
using LinkTracker.Bot.Services.Kafka;
using LinkTracker.Bot.Services.Kafka.SchemaRegistry;
using Prometheus;
using Serilog;
using Telegram.Bot;

var builder = WebApplication.CreateBuilder(args);

// Конфигурирование Kestrel для поддержки HTTP/2
builder.WebHost.ConfigureKestrel(options =>
{
    if (builder.Environment.IsDevelopment())
    {
        // Режим разработки: HTTP и HTTPS на localhost
        options.ListenLocalhost(5205, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1AndHttp2;
        });
        options.ListenLocalhost(7175, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1AndHttp2;
            listenOptions.UseHttps();
        });
        // Metrics порт в режиме разработки
        options.ListenLocalhost(8011, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1;
        });
    }
    else
    {
        // Production: только HTTP на всех интерфейсах для Docker контейнера
        // HTTPS обрабатывается reverse proxy
        // Bot слушает на порту 8081, Scrapper на 8080
        var botPort = int.Parse(Environment.GetEnvironmentVariable("BOT_PORT") ?? "8081");
        var metricsPort = int.Parse(Environment.GetEnvironmentVariable("BOT_METRICS_PORT") ?? "8011");
        options.ListenAnyIP(5004, o => o.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http2);
        options.ListenAnyIP(botPort, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1AndHttp2;
        });
        // Metrics порт в production
        options.ListenAnyIP(metricsPort, listenOptions =>
        {
            listenOptions.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1;
        });
    }
});

// Конфигурирование логирования через Serilog
builder.Host.UseSerilog((context, config) =>
{
    config
        .MinimumLevel.Information()
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "LinkTracker.Bot")
        .WriteTo.Console(
            outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz}] [{Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}")
        .WriteTo.File(
            path: "logs/bot-.log",
            rollingInterval: RollingInterval.Day,
            outputTemplate: "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz}] [{Level:u3}] [{SourceContext}] {Message:lj}{NewLine}{Exception}");
});

// Конфигурирование параметров бота
builder.Services.Configure<BotConfiguration>(builder.Configuration.GetSection("BotConfiguration"));
builder.Services.Configure<ResilienceSettings>(builder.Configuration.GetSection("Resilience"));

var botConfig = builder.Configuration.GetSection("BotConfiguration").Get<BotConfiguration>()
    ?? throw new InvalidOperationException("BotConfiguration section not found in configuration");

botConfig.Validate();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

var accessTypeString = builder.Configuration.GetSection("DataAccess:AccessType").Value ?? "ORM";
var accessType = ServiceCollectionExtensions.ParseAccessType(accessTypeString);

// Регистрация контекста базы данных и репозиториев
builder.Services.AddDataAccessServices(connectionString, accessType);

// Регистрация хранилища состояния пользователей (in-memory)
builder.Services.AddSingleton<IUserStateRepository, InMemoryUserStateRepository>();

// Регистрация Telegram Bot клиента
builder.Services.AddSingleton<ITelegramBotClient>(sp => new TelegramBotClient(botConfig.BotToken));
builder.Services.AddSingleton<ITelegramBotClientWrapper>(sp => new TelegramBotClientWrapper(
    sp.GetRequiredService<ITelegramBotClient>(),
    sp.GetRequiredService<ILogger<TelegramBotClientWrapper>>()));

// Регистрация сервисов
builder.Services.AddScoped<IMessageHandler, DialogMessageHandler>();
builder.Services.AddSingleton<IUpdateNotificationService, UpdateNotificationService>();
builder.Services.AddScoped<UpdateHandler>();

// Регистрация gRPC сервисов и клиентов
builder.Services.AddGrpc();
builder.Services.AddSingleton<IScrapperGrpcClient, ScrapperGrpcClient>();

builder.Services.AddHostedService<MigrationHostedService>();
builder.Services.AddKafkaMessaging(builder.Configuration);

var schemaRegistryUrl = builder.Configuration.GetValue("SchemaRegistry:Url", "http://localhost:8081");
var schemaRegistryConfig = new SchemaRegistryConfig
{
    SchemaRegistryUrl = schemaRegistryUrl,
    BasicAuthUsername = builder.Configuration.GetValue<string>("SchemaRegistry:BasicAuthUsername"),
    BasicAuthPassword = builder.Configuration.GetValue<string>("SchemaRegistry:BasicAuthPassword")
};
builder.Services.AddAvroSerialization(schemaRegistryConfig);

builder.Services.AddOutboxProcessor(
    processingIntervalSeconds: builder.Configuration.GetValue("Outbox:ProcessingIntervalSeconds", 5),
    batchSize: builder.Configuration.GetValue("Outbox:BatchSize", 50));

AppContext.SetSwitch("System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport", true);

// Регистрация команд
builder.Services.AddTransient<ITelegramCommand, StartCommand>();
builder.Services.AddTransient<ITelegramCommand, HelpCommand>();
builder.Services.AddTransient<ITelegramCommand, TrackCommand>();
builder.Services.AddTransient<ITelegramCommand, UntrackCommand>();
builder.Services.AddTransient<ITelegramCommand, ListCommand>();
builder.Services.AddTransient<ITelegramCommand, CancelCommand>();
builder.Services.AddTransient<ITelegramCommand, UnknownCommand>();

// Регистрация Prometheus метрик
builder.Services.AddSingleton(BotMetrics.Instance);

// Регистрация GrpcChannel для клиента
builder.Services.AddSingleton(provider =>
{
    var scraperGrpcUrl = builder.Configuration.GetValue<string>("ScrapperGrpcUrl")
        ?? (builder.Environment.IsDevelopment() ? "http://localhost:5049" : "http://scrapper:5002");

    // Используем SocketsHttpHandler для лучшей поддержки HTTP/2
    var handler = new SocketsHttpHandler
    {
        // Явно указываем версию HTTP 2.0
        AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate,
        // Таймауты для предотвращения зависания соединений
        ConnectTimeout = TimeSpan.FromSeconds(10),
        KeepAlivePingDelay = TimeSpan.FromSeconds(30),
        KeepAlivePingTimeout = TimeSpan.FromSeconds(10)
    };

    return GrpcChannel.ForAddress(scraperGrpcUrl, new GrpcChannelOptions
    {
        HttpHandler = handler,
        // Явно указываем HTTP/2 для gRPC
        MaxReceiveMessageSize = null, // Снимаем ограничение на размер сообщений
        // Таймауты для операций gRPC
        MaxRetryAttempts = 3
    });
});

// Регистрация поставщиков клавиатуры и справки
builder.Services.AddSingleton<IKeyboardProvider, KeyboardProvider>();
builder.Services.AddSingleton<IHelpTextProvider, HelpTextProvider>();

if (builder.Configuration.GetValue("BotConfiguration:PollingEnabled", true))
{
    builder.Services.AddHostedService<TelegramBotHostedService>();
}

var app = builder.Build();

// Добавляем Rate Limiting middleware
app.UseRateLimiting();

// Добавляем Prometheus метрики middleware
app.UseRouting();
app.UseHttpMetrics();

// Настроим конечную точку gRPC
app.MapGrpcService<LinkUpdateGrpcService>();

// Регистрируем /metrics эндпоинт
app.MapMetrics();

// Регистрируем REST endpoints
app.MapApiEndpoints();

try
{
    var startLogger = app.Services.GetRequiredService<ILogger<Program>>();
    startLogger.LogInformation("Приложение LinkTracker.Bot успешно запущено");
    await app.RunAsync();
}
catch (Exception ex)
{
    var crashLogger = Log.ForContext<Program>();
    crashLogger.Fatal(ex, "Критическая ошибка: приложение неожиданно завершилось");
    throw;
}
