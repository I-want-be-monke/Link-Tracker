using LinkTracker.Bot.Models;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Grpc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Services;

public class DialogMessageHandlerTests
{
    [Fact]
    public async Task HandleMessageAsync_ValidUrlMovesToTagsState()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var grpcClientMock = new Mock<IScrapperGrpcClient>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<DialogMessageHandler>.Instance;
        var handler = new DialogMessageHandler(botClientMock.Object, userStateRepoMock.Object, linkRepoMock.Object, grpcClientMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "https://github.com/user/repo"
        };

        var userState = new UserState { ChatId = 123, State = UserStateType.AwaitingLink };
        userStateRepoMock.Setup(r => r.GetOrCreateAsync(123, It.IsAny<CancellationToken>())).ReturnsAsync(userState);
        linkRepoMock.Setup(r => r.ExistsAsync(123, "https://github.com/user/repo", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        userStateRepoMock.Setup(r => r.UpdateAsync(It.IsAny<UserState>(), It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);

        // Act
        await handler.HandleMessageAsync(message, CancellationToken.None);

        // Assert
        userStateRepoMock.Verify(r => r.UpdateAsync(It.Is<UserState>(s => s.State == UserStateType.AwaitingTags), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleMessageAsync_InvalidUrlShowsError()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var grpcClientMock = new Mock<IScrapperGrpcClient>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<DialogMessageHandler>.Instance;
        var handler = new DialogMessageHandler(botClientMock.Object, userStateRepoMock.Object, linkRepoMock.Object, grpcClientMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "not a valid url"
        };

        var userState = new UserState { ChatId = 123, State = UserStateType.AwaitingLink };
        userStateRepoMock.Setup(r => r.GetOrCreateAsync(123, It.IsAny<CancellationToken>())).ReturnsAsync(userState);

        // Act
        await handler.HandleMessageAsync(message, CancellationToken.None);

        // Assert
        Assert.Single(botClientMock.Invocations);
        linkRepoMock.Verify(r => r.ExistsAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleMessageAsync_DuplicateLinkShowsError()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var grpcClientMock = new Mock<IScrapperGrpcClient>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<DialogMessageHandler>.Instance;
        var handler = new DialogMessageHandler(botClientMock.Object, userStateRepoMock.Object, linkRepoMock.Object, grpcClientMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "https://github.com/user/repo"
        };

        var userState = new UserState { ChatId = 123, State = UserStateType.AwaitingLink };
        userStateRepoMock.Setup(r => r.GetOrCreateAsync(123, It.IsAny<CancellationToken>())).ReturnsAsync(userState);
        linkRepoMock.Setup(r => r.ExistsAsync(123, "https://github.com/user/repo", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        userStateRepoMock.Setup(r => r.ResetAsync(123, It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);

        // Act
        await handler.HandleMessageAsync(message, CancellationToken.None);

        // Assert
        userStateRepoMock.Verify(r => r.ResetAsync(123, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleMessageAsync_AddsLinkWithTags()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var grpcClientMock = new Mock<IScrapperGrpcClient>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<DialogMessageHandler>.Instance;
        var handler = new DialogMessageHandler(
            botClientMock.Object,
            userStateRepoMock.Object,
            linkRepoMock.Object,
            grpcClientMock.Object,
            keyboardProviderMock.Object,
            logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "work, hobby"
        };

        var userState = new UserState
        {
            ChatId = 123,
            State = UserStateType.AwaitingTags,
            PendingLink = "https://github.com/user/repo"
        };

        userStateRepoMock.Setup(r => r.GetOrCreateAsync(123, It.IsAny<CancellationToken>()))
            .ReturnsAsync(userState);

        userStateRepoMock.Setup(r => r.UpdateAsync(It.IsAny<UserState>(), It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        linkRepoMock.Setup(r => r.AddAsync(123, "https://github.com/user/repo", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        // Исправлено: третий параметр — строка, а не IEnumerable<string>
        grpcClientMock.Setup(c => c.AddLinkAsync(123, "https://github.com/user/repo", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        userStateRepoMock.Setup(r => r.ResetAsync(123, It.IsAny<CancellationToken>()))
            .Returns(ValueTask.CompletedTask);

        // Act
        await handler.HandleMessageAsync(message, CancellationToken.None);

        // Assert
        linkRepoMock.Verify(r => r.AddAsync(123, "https://github.com/user/repo", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);
        userStateRepoMock.Verify(r => r.ResetAsync(123, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleMessageAsync_CancelCommand()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userStateRepoMock = new Mock<IUserStateRepository>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var grpcClientMock = new Mock<IScrapperGrpcClient>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var logger = NullLogger<DialogMessageHandler>.Instance;
        var handler = new DialogMessageHandler(botClientMock.Object, userStateRepoMock.Object, linkRepoMock.Object, grpcClientMock.Object, keyboardProviderMock.Object, logger);

        var message = new Message
        {
            Chat = new Chat { Id = 123 },
            Text = "/cancel"
        };

        var userState = new UserState { ChatId = 123, State = UserStateType.AwaitingLink };
        userStateRepoMock.Setup(r => r.GetOrCreateAsync(123, It.IsAny<CancellationToken>())).ReturnsAsync(userState);
        userStateRepoMock.Setup(r => r.ResetAsync(123, It.IsAny<CancellationToken>())).Returns(ValueTask.CompletedTask);

        // Act
        await handler.HandleMessageAsync(message, CancellationToken.None);

        // Assert
        userStateRepoMock.Verify(r => r.ResetAsync(123, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Single(botClientMock.Invocations);
    }
}
