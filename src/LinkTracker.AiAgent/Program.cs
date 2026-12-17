using LinkTracker.AiAgent.Configuration;
using LinkTracker.AiAgent.Services;
using LinkTracker.AiAgent.Services.Kafka;
using LinkTracker.AiAgent.Services.Summarizers;
using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Services;
using Microsoft.Extensions.Options;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Configure Serilog
builder.Host.UseSerilog((context, loggerConfig) =>
    loggerConfig
        .MinimumLevel.Information()
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .WriteTo.Console());

// Add configuration options
builder.Services.Configure<AiAgentConfiguration>(builder.Configuration.GetSection("AiAgent"));
builder.Services.Configure<AiAgentKafkaSettings>(builder.Configuration.GetSection("Kafka"));
builder.Services.Configure<SchemaRegistrySettings>(builder.Configuration.GetSection("SchemaRegistry"));
builder.Services.Configure<DeadLetterQueueSettings>(builder.Configuration.GetSection("DeadLetterQueue"));
builder.Services.Configure<PrioritizationSettings>(builder.Configuration.GetSection("AiAgent:Prioritization"));
builder.Services.Configure<GroupingSettings>(builder.Configuration.GetSection("AiAgent:Grouping"));

// Add services to the container
builder.Services.AddControllers();
builder.Services.AddHealthChecks();

// Register Kafka factory and services
builder.Services.AddSingleton<KafkaFactory>();
builder.Services.AddSingleton<IFilteringService, FilteringService>();

// Register summarizer based on configuration
builder.Services.AddSingleton<ISummarizer>(provider =>
{
    var config = provider.GetRequiredService<IOptions<AiAgentConfiguration>>();
    var logger = Log.Logger;
    var maxLength = config.Value.Summarization.MaxSummaryLength;

    return config.Value.Summarization.SummarizerType.ToLowerInvariant() switch
    {
        "yandexgpt" => new YandexGptSummarizer(
            config.Value.Summarization.YandexGptApiKey,
            config.Value.Summarization.YandexGptModelUri,
            maxLength,
            logger),
        _ => new TruncateSummarizer(maxLength)
    };
});

builder.Services.AddSingleton<ISummarizationService, SummarizationService>();
builder.Services.AddSingleton<IPrioritizationService, PrioritizationService>();
builder.Services.AddSingleton<IGroupingService, GroupingService>();

// Register Kafka consumer as hosted service
builder.Services.AddHostedService<KafkaRawUpdateConsumer>();

// Register Serilog as singleton
builder.Services.AddSingleton(Log.Logger);

var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
