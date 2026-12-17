using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Grpc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Commands;

public class UntrackCommandTests
{
    [Fact]
    public async Task HandleAsync_RemovesLinkWhenExists()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var grpcClientMock = new Mock<IScrapperGrpcClient>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<UntrackCommand>.Instance;
        var command = new UntrackCommand(botClientMock.Object, linkRepoMock.Object, userStateRepoMock.Object, grpcClientMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "/untrack https://github.com/user/repo"
        };

        linkRepoMock.Setup(r => r.ExistsAsync(123, "https://github.com/user/repo", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        linkRepoMock.Setup(r => r.RemoveAsync(123, "https://github.com/user/repo", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        userStateRepoMock.Setup(r => r.ResetAsync(123, It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);
        grpcClientMock.Setup(c => c.RemoveLinkAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        await command.HandleAsync(message, CancellationToken.None);

        // Assert
        linkRepoMock.Verify(r => r.RemoveAsync(123, "https://github.com/user/repo", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Single(botClientMock.Invocations);
    }

    [Fact]
    public async Task HandleAsync_ShowsErrorWhenLinkNotFound()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var grpcClientMock = new Mock<IScrapperGrpcClient>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<UntrackCommand>.Instance;
        var command = new UntrackCommand(botClientMock.Object, linkRepoMock.Object, userStateRepoMock.Object, grpcClientMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "/untrack https://github.com/user/repo"
        };

        linkRepoMock.Setup(r => r.ExistsAsync(123, "https://github.com/user/repo", It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        await command.HandleAsync(message, CancellationToken.None);

        // Assert
        linkRepoMock.Verify(r => r.RemoveAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Single(botClientMock.Invocations);
    }
}
