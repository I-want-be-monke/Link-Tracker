using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Grpc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Commands;

public class StartCommandTests
{
    [Fact]
    public async Task HandleAsync_SendsWelcomeMessage()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userRepoMock = new Mock<IUserRepository>();
        var scrapperGrpcMock = new Mock<IScrapperGrpcClient>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<StartCommand>.Instance;
        var command = new StartCommand(botClientMock.Object, userRepoMock.Object, scrapperGrpcMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            From = new User { Id = 456, Username = "testuser" },
            Text = "/start"
        };

        userRepoMock.Setup(r => r.AddOrUpdateAsync(123, "testuser", It.IsAny<CancellationToken>())).Returns(new ValueTask());
        scrapperGrpcMock.Setup(c => c.RegisterChatAsync(123, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        await command.HandleAsync(message, System.Threading.CancellationToken.None);

        // Assert
        Assert.Single(botClientMock.Invocations);

        // Also verify user repository was called
        userRepoMock.Verify(r => r.AddOrUpdateAsync(123, "testuser", It.IsAny<CancellationToken>()), Times.Once);
    }
}