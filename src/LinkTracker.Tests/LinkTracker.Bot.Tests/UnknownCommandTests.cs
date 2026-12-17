using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Commands;

public class UnknownCommandTests
{
    private readonly Mock<ITelegramBotClient> _botClientMock;
    private readonly Mock<IKeyboardProvider> _keyboardProviderMock;
    private readonly UnknownCommand _command;

    public UnknownCommandTests()
    {
        _botClientMock = new Mock<ITelegramBotClient>();
        _keyboardProviderMock = new Mock<IKeyboardProvider>();
        _command = new UnknownCommand(_botClientMock.Object, _keyboardProviderMock.Object, NullLogger<UnknownCommand>.Instance);
    }

    [Fact]
    public void CanHandle_ShouldAlwaysReturnTrue()
    {
        // Arrange
        var message1 = new Message { Text = "random text" };
        var message2 = new Message { Text = "/start" };
        var message3 = new Message { Text = "" };

        // Act & Assert
        Assert.True(_command.CanHandle(message1));
        Assert.True(_command.CanHandle(message2));
        Assert.True(_command.CanHandle(message3));
    }

    [Fact]
    public async Task HandleAsync_ShouldSendErrorMessage()
    {
        // Arrange
        var chatId = 123L;
        var message = new Message
        {
            Chat = new Chat { Id = chatId },
            Text = "unknown command"
        };

        // Act
        await _command.HandleAsync(message, CancellationToken.None);

        // Assert
        Assert.Single(_botClientMock.Invocations);
    }
}