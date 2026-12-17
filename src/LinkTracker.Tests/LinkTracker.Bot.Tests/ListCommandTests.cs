using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Models;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Commands;

public class ListCommandTests
{
    [Fact]
    public async Task HandleAsync_ShowsLinksWhenExists()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<ListCommand>.Instance;
        var command = new ListCommand(botClientMock.Object, linkRepoMock.Object, userStateRepoMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "/list"
        };

        var links = new List<Link>
        {
            new Link { Url = "https://github.com/user/repo1", Tags = new List<string> { "work" } },
            new Link { Url = "https://github.com/user/repo2", Tags = new List<string>() }
        };

        userStateRepoMock.Setup(r => r.ResetAsync(123, It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);
        linkRepoMock.Setup(r => r.GetByChatIdAsync(123, null, It.IsAny<CancellationToken>())).ReturnsAsync(links);

        // Act
        await command.HandleAsync(message, CancellationToken.None);

        // Assert
        Assert.Single(botClientMock.Invocations);
        linkRepoMock.Verify(r => r.GetByChatIdAsync(123, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleAsync_ShowsEmptyMessageWhenNoLinks()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<ListCommand>.Instance;
        var command = new ListCommand(botClientMock.Object, linkRepoMock.Object, userStateRepoMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "/list"
        };

        userStateRepoMock.Setup(r => r.ResetAsync(123, It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);
        linkRepoMock.Setup(r => r.GetByChatIdAsync(123, null, It.IsAny<CancellationToken>())).ReturnsAsync(new List<Link>());

        // Act
        await command.HandleAsync(message, CancellationToken.None);

        // Assert
        Assert.Single(botClientMock.Invocations);
    }

    [Fact]
    public async Task HandleAsync_FiltersByTagWhenProvided()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<ListCommand>.Instance;
        var command = new ListCommand(botClientMock.Object, linkRepoMock.Object, userStateRepoMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "/list work"
        };

        var links = new List<Link>
        {
            new Link { Url = "https://github.com/user/repo1", Tags = new List<string> { "work" } }
        };

        userStateRepoMock.Setup(r => r.ResetAsync(123, It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);
        linkRepoMock.Setup(r => r.GetByChatIdAsync(123, "work", It.IsAny<CancellationToken>())).ReturnsAsync(links);

        // Act
        await command.HandleAsync(message, CancellationToken.None);

        // Assert
        linkRepoMock.Verify(r => r.GetByChatIdAsync(123, "work", It.IsAny<CancellationToken>()), Times.Once);
    }
}
