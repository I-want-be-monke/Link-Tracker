using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Handlers;
using LinkTracker.Bot.Models;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Handlers;

public class UpdateHandlerTests
{
    private readonly Mock<ITelegramBotClient> _botClientMock;
    private readonly List<ITelegramCommand> _commands;
    private readonly Mock<IMessageHandler> _messageHandlerMock;
    private readonly Mock<IUserStateRepository> _userStateRepoMock;
    private readonly UpdateHandler _handler;

    public UpdateHandlerTests()
    {
        _botClientMock = new Mock<ITelegramBotClient>();
        _messageHandlerMock = new Mock<IMessageHandler>();
        _userStateRepoMock = new Mock<IUserStateRepository>();

        // Моки команд
        var startCommandMock = new Mock<ITelegramCommand>();
        startCommandMock.Setup(c => c.CanHandle(It.Is<Message>(m => m.Text == "/start"))).Returns(true);
        startCommandMock.Setup(c => c.CanHandle(It.Is<Message>(m => m.Text != "/start"))).Returns(false);

        var helpCommandMock = new Mock<ITelegramCommand>();
        helpCommandMock.Setup(c => c.CanHandle(It.Is<Message>(m => m.Text == "/help"))).Returns(true);
        helpCommandMock.Setup(c => c.CanHandle(It.Is<Message>(m => m.Text != "/help"))).Returns(false);

        var unknownCommandMock = new Mock<ITelegramCommand>();
        unknownCommandMock.Setup(c => c.CanHandle(It.IsAny<Message>())).Returns(true);

        _commands = new List<ITelegramCommand>
        {
            startCommandMock.Object,
            helpCommandMock.Object,
            unknownCommandMock.Object
        };


        _userStateRepoMock
            .Setup(r => r.GetOrCreateAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.FromResult(new UserState { ChatId = 123, State = UserStateType.None }));


        _userStateRepoMock
            .Setup(r => r.ResetAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        _handler = new UpdateHandler(_commands, _messageHandlerMock.Object, _userStateRepoMock.Object, NullLogger<UpdateHandler>.Instance);

        StartCommandMock = startCommandMock;
        HelpCommandMock = helpCommandMock;
        UnknownCommandMock = unknownCommandMock;
    }

    public Mock<ITelegramCommand> StartCommandMock { get; }
    public Mock<ITelegramCommand> HelpCommandMock { get; }
    public Mock<ITelegramCommand> UnknownCommandMock { get; }

    private static Message CreateMessage(long chatId, string? text = null)
    {
        return new Message
        {
            Chat = new Chat { Id = chatId },
            Text = text
        };
    }

    [Fact]
    public async Task HandleUpdateAsync_ShouldCallStartCommand_WhenMessageIsStart()
    {
        var update = new Update { Id = 1, Message = CreateMessage(123, "/start") };
        await _handler.HandleUpdateAsync(_botClientMock.Object, update, CancellationToken.None);
        StartCommandMock.Verify(c => c.HandleAsync(update.Message, It.IsAny<CancellationToken>()), Times.Once);
        HelpCommandMock.Verify(c => c.HandleAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
        UnknownCommandMock.Verify(c => c.HandleAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleUpdateAsync_ShouldCallHelpCommand_WhenMessageIsHelp()
    {
        var update = new Update { Id = 2, Message = CreateMessage(123, "/help") };
        await _handler.HandleUpdateAsync(_botClientMock.Object, update, CancellationToken.None);
        StartCommandMock.Verify(c => c.HandleAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
        HelpCommandMock.Verify(c => c.HandleAsync(update.Message, It.IsAny<CancellationToken>()), Times.Once);
        UnknownCommandMock.Verify(c => c.HandleAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleUpdateAsync_ShouldCallUnknownCommand_WhenMessageIsUnknown()
    {
        var update = new Update { Id = 3, Message = CreateMessage(123, "blabla") };
        await _handler.HandleUpdateAsync(_botClientMock.Object, update, CancellationToken.None);
        StartCommandMock.Verify(c => c.HandleAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
        HelpCommandMock.Verify(c => c.HandleAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
        UnknownCommandMock.Verify(c => c.HandleAsync(update.Message, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleUpdateAsync_ShouldIgnoreNonTextMessages()
    {
        var update = new Update
        {
            Id = 4,
            Message = new Message { Chat = new Chat { Id = 123 } }
        };
        await _handler.HandleUpdateAsync(_botClientMock.Object, update, CancellationToken.None);
        StartCommandMock.Verify(c => c.HandleAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
        HelpCommandMock.Verify(c => c.HandleAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
        UnknownCommandMock.Verify(c => c.HandleAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}