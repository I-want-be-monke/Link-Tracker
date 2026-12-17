using LinkTracker.Bot.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Commands;

public class HelpCommandTests
{
    private readonly Mock<ITelegramBotClient> _botClientMock;
    private readonly Mock<IKeyboardProvider> _keyboardProviderMock;
    private readonly Mock<IHelpTextProvider> _helpTextProviderMock;
    private readonly HelpCommand _command;

    public HelpCommandTests()
    {
        _botClientMock = new Mock<ITelegramBotClient>();
        _keyboardProviderMock = new Mock<IKeyboardProvider>();
        _helpTextProviderMock = new Mock<IHelpTextProvider>();
        _helpTextProviderMock.Setup(h => h.GetHelpText()).Returns("Test help text");
        _command = new HelpCommand(_botClientMock.Object, NullLogger<HelpCommand>.Instance, _keyboardProviderMock.Object, _helpTextProviderMock.Object);
    }

    [Fact]
    public void CanHandle_ShouldReturnTrue_WhenMessageIsHelpCommand()
    {
        // Arrange
        var message = new Message { Text = "/help" };

        // Act
        var result = _command.CanHandle(message);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void CanHandle_ShouldReturnFalse_WhenMessageIsNotHelpCommand()
    {
        // Arrange
        var message = new Message { Text = "/start" };

        // Act
        var result = _command.CanHandle(message);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task HandleAsync_ShouldSendHelpMessage()
    {
        // Arrange
        var chatId = 123L;
        var message = new Message
        {
            Chat = new Chat { Id = chatId },
            Text = "/help"
        };

        // Act
        await _command.HandleAsync(message, CancellationToken.None);

        // Assert
        Assert.Single(_botClientMock.Invocations);
    }
}