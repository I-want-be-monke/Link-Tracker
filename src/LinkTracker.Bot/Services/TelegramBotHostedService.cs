using LinkTracker.Bot.Handlers;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace LinkTracker.Bot.Services;

public sealed class TelegramBotHostedService(
    ITelegramBotClientWrapper client,
    IServiceScopeFactory scopeFactory,
    ILoggerFactory loggerFactory,
    IHostApplicationLifetime lifetime,
    ILogger<TelegramBotHostedService> logger) : IHostedService, IDisposable
{
    private CancellationTokenSource? _polling;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (_polling is not null)
        {
            return;
        }

        await client.DeleteWebhookAsync(cancellationToken);
        await RegisterBotCommandsAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        _polling = CancellationTokenSource.CreateLinkedTokenSource(lifetime.ApplicationStopping);
        client.StartReceiving(
            new ScopedUpdateHandler(scopeFactory, loggerFactory, lifetime),
            new ReceiverOptions { AllowedUpdates = Array.Empty<UpdateType>() },
            _polling.Token);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        Dispose();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        var polling = Interlocked.Exchange(ref _polling, null);
        polling?.Cancel();
        polling?.Dispose();
    }

    private async Task RegisterBotCommandsAsync(CancellationToken cancellationToken)
    {
        var commands = new[]
        {
            new BotCommand { Command = "start", Description = "Начало работы" },
            new BotCommand { Command = "track", Description = "Добавить ссылку" },
            new BotCommand { Command = "untrack", Description = "Удалить ссылку" },
            new BotCommand { Command = "list", Description = "Мои ссылки" },
            new BotCommand { Command = "cancel", Description = "Отменить действие" },
            new BotCommand { Command = "help", Description = "Список команд" }
        };

        try
        {
            logger.LogInformation("→ Отправка команд на сервер Telegram");
            await client.SetMyCommandsAsync(commands, cancellationToken);
            logger.LogInformation("✓ Команды бота успешно зарегистрированы ({CommandCount} команд)", commands.Length);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "⚠ Ошибка при регистрации команд бота (это некритично)");
        }
    }
}

// Внутренний обработчик обновлений, создающий scope для каждого обновления
internal class ScopedUpdateHandler : IUpdateHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ScopedUpdateHandler> _logger;

    private readonly IHostApplicationLifetime _lifetime;

    public ScopedUpdateHandler(IServiceScopeFactory scopeFactory, ILoggerFactory loggerFactory, IHostApplicationLifetime lifetime)
    {
        _lifetime = lifetime;
        _scopeFactory = scopeFactory;
        _logger = loggerFactory.CreateLogger<ScopedUpdateHandler>();
    }

    public async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        if (update != null)
        {
            var chatId = update.Message?.Chat?.Id ?? update.CallbackQuery?.Message?.Chat?.Id;
            using (_logger.BeginScope(new { UpdateId = update.Id, ChatId = chatId }))
            {
                try
                {
                    using (var scope = _scopeFactory.CreateScope())
                    {
                        var updateHandler = scope.ServiceProvider.GetRequiredService<UpdateHandler>();
                        await updateHandler.HandleUpdateAsync(botClient, update, cancellationToken);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Ошибка при обработке обновления");
                }
            }
        }
    }

    public Task HandleErrorAsync(ITelegramBotClient botClient, Exception exception, HandleErrorSource source, CancellationToken cancellationToken)
    {
        if (exception is Telegram.Bot.Exceptions.ApiRequestException { ErrorCode: 409 })
        {
            _logger.LogError("Другой экземпляр бота уже получает обновления. Остановка приложения.");
            _lifetime.StopApplication();
        }
        else if (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "Ошибка при получении обновлений Telegram ({Source})", source);
        }

        return Task.CompletedTask;
    }
}
