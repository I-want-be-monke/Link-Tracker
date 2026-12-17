using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Metrics;
using LinkTracker.Bot.Models;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Handlers;

public class UpdateHandler : IUpdateHandler
{
    private readonly IEnumerable<ITelegramCommand> _commands;
    private readonly IMessageHandler _dialogMessageHandler;
    private readonly IUserStateRepository _userStateRepository;
    private readonly ILogger<UpdateHandler> _logger;

    public UpdateHandler(
        IEnumerable<ITelegramCommand> commands,
        IMessageHandler dialogMessageHandler,
        IUserStateRepository userStateRepository,
        ILogger<UpdateHandler> logger)
    {
        _commands = commands;
        _dialogMessageHandler = dialogMessageHandler;
        _userStateRepository = userStateRepository;
        _logger = logger;
    }

    public async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
    {
        // Обработка только текстовых сообщений
        if (update.Message is not { } message || string.IsNullOrWhiteSpace(message.Text))
        {
            _logger.LogDebug("⊘ Пустое или нетекстовое сообщение получено (UpdateId: {UpdateId})", update.Id);
            return;
        }

        // Инкрементируем счетчик сообщений пользователей
        BotMetrics.Instance.UserMessagesTotal.WithLabels("text").Inc();

        using (_logger.BeginScope(new Dictionary<string, object?>
        {
            ["UpdateId"] = update.Id,
            ["ChatId"] = message.Chat.Id,
            ["UserId"] = message.From?.Id
        }))
        {
            try
            {

                // Получение текущего состояния пользователя
                var userState = await _userStateRepository.GetOrCreateAsync(message.Chat.Id, cancellationToken).ConfigureAwait(false);

                // If user is in a dialog and sends a command, interrupt the dialog and process the command
                if (userState.State != UserStateType.None && message.Text.StartsWith("/"))
                {
                    _logger.LogInformation("⚠ Пользователь отправил команду '{Command}' во время диалога (state={State}). Диалог прерывается", message.Text, userState.State);
                    await _userStateRepository.ResetAsync(message.Chat.Id, cancellationToken).ConfigureAwait(false);
                    _logger.LogInformation("✓ Состояние диалога сброшено");
                    // Continue to process the command below
                }
                // If user is in a dialog and sends a regular message, treat it as dialog input
                else if (userState.State != UserStateType.None)
                {
                    _logger.LogInformation("◆ Обработка сообщения диалога. Текущее состояние: {State}", userState.State);
                    try
                    {
                        await _dialogMessageHandler.HandleMessageAsync(message, cancellationToken);
                        _logger.LogInformation("✓ Сообщение диалога успешно обработано");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "✗ Ошибка при обработке сообщения диалога (состояние: {State})", userState.State);
                    }
                    return;
                }

                // Поиск команды, которая может обработать сообщение
                var matchedCommands = _commands
                    .Where(cmd => cmd is not UnknownCommand && cmd.CanHandle(message))
                    .ToList();

                if (matchedCommands.Count == 1)
                {
                    var commandName = matchedCommands[0].GetType().Name;
                    _logger.LogInformation("⚡ Найдена команда: {CommandName}", commandName);

                    // Регистрируем выполнение команды в метриках
                    var command = ExtractCommandName(message.Text ?? "");
                    BotMetrics.Instance.CommandRequestsTotal.WithLabels(command).Inc();

                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        await matchedCommands[0].HandleAsync(message, cancellationToken);
                        _logger.LogInformation("✓ Команда успешно выполнена");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "✗ Ошибка при выполнении команды {CommandName}", commandName);
                    }
                    finally
                    {
                        sw.Stop();
                        BotMetrics.Instance.CommandDurationMsTotal.WithLabels(command, "command").Observe(sw.ElapsedMilliseconds);
                    }
                }
                else if (matchedCommands.Count == 0)
                {
                    // Обработка неизвестной команды
                    _logger.LogInformation("❓ Неизвестная команда. Ищем UnknownCommand обработчик");
                    var unknownCommand = _commands.FirstOrDefault(cmd => cmd is UnknownCommand);
                    if (unknownCommand != null)
                    {
                        try
                        {
                            await unknownCommand.HandleAsync(message, cancellationToken);
                            _logger.LogInformation("✓ Неизвестная команда обработана");
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "✗ Ошибка при обработке неизвестной команды");
                        }
                    }
                    else
                    {
                        _logger.LogError("✗ UnknownCommand не зарегистрирована в DI контейнере");
                    }
                }
                else
                {
                    // Несколько команд соответствуют сообщению - обработка первой
                    _logger.LogWarning("⚠ Найдено несколько команд для сообщения '{MessageText}'. Будет использована первая", message.Text);
                    try
                    {
                        await matchedCommands[0].HandleAsync(message, cancellationToken);
                        _logger.LogInformation("✓ Первая команда успешно выполнена");
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "✗ Ошибка при выполнении первой команды из списка");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "✗ Неожиданная ошибка при обработке обновления");
            }
        }
    }

    public Task HandleErrorAsync(ITelegramBotClient botClient, Exception exception, Telegram.Bot.Polling.HandleErrorSource source, CancellationToken cancellationToken)
    {
        _logger.LogError(exception, "✗ Ошибка при опросе обновлений: {Source}", source);
        return Task.CompletedTask;
    }

    private string ExtractCommandName(string text)
    {
        if (string.IsNullOrEmpty(text) || !text.StartsWith("/"))
        {
            return "unknown";
        }

        var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var command = parts[0].TrimStart('/').ToLowerInvariant();
        return command;
    }
}
