using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Commands;

public class TrackCommandTests
{
    [Fact]
    public async Task HandleAsync_InitiatesTrackingDialog()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<TrackCommand>.Instance;
        var command = new TrackCommand(botClientMock.Object, userStateRepoMock.Object, linkRepoMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "/track"
        };

        var userState = new LinkTracker.Bot.Models.UserState { ChatId = 123 };
        userStateRepoMock.Setup(r => r.GetOrCreateAsync(123, It.IsAny<CancellationToken>())).ReturnsAsync(userState);
        userStateRepoMock.Setup(r => r.UpdateAsync(It.IsAny<LinkTracker.Bot.Models.UserState>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);

        // Act
        await command.HandleAsync(message, CancellationToken.None);

        // Assert
        Assert.Single(botClientMock.Invocations);
        userStateRepoMock.Verify(r => r.GetOrCreateAsync(123, It.IsAny<CancellationToken>()), Times.Once);
        userStateRepoMock.Verify(r => r.UpdateAsync(It.IsAny<LinkTracker.Bot.Models.UserState>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
