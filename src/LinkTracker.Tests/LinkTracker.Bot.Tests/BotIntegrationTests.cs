using LinkTracker.Bot.Commands;
using LinkTracker.Bot.Repositories;
using LinkTracker.Bot.Services;
using LinkTracker.Bot.Services.Grpc;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace LinkTracker.Bot.Tests.Integration;

public class BotIntegrationTests
{
    private readonly ILogger<InMemoryUserStateRepository> _mockLogger;

    public BotIntegrationTests()
    {
        _mockLogger = new Mock<ILogger<InMemoryUserStateRepository>>().Object;
    }

    [Fact]
    public async Task TrackCommand_CompletesFullDialog()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userRepoMock = new Mock<IUserRepository>();
        var linkRepoMock = new Mock<ILinkRepository>();
        var grpcClientMock = new Mock<IScrapperGrpcClient>();
        var userStateRepo = new InMemoryUserStateRepository(_mockLogger);
        var keyboardProviderMock = new Mock<IKeyboardProvider>();
        var messageHandler = new DialogMessageHandler(
            botClientMock.Object,
            userStateRepo,
            linkRepoMock.Object,
            grpcClientMock.Object,
            keyboardProviderMock.Object,
            NullLogger<DialogMessageHandler>.Instance);

        var trackCommand = new TrackCommand(
            botClientMock.Object,
            userStateRepo,
            linkRepoMock.Object,
            keyboardProviderMock.Object,
            NullLogger<TrackCommand>.Instance);

        var chatId = 123L;

        // Step 1: User sends /track command
        var trackMessage = new Message
        {
            Chat = new Chat { Id = chatId },
            From = new User { Id = 456 },
            Text = "/track"
        };

        await trackCommand.HandleAsync(trackMessage, CancellationToken.None);
        var stateAfterTrack = userStateRepo.GetOrCreate(chatId);
        Assert.Equal(LinkTracker.Bot.Models.UserStateType.AwaitingLink, stateAfterTrack.State);

        // Step 2: User sends URL
        botClientMock.Reset();
        linkRepoMock.Setup(r => r.ExistsAsync(chatId, "https://github.com/user/repo", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        grpcClientMock.Setup(c => c.AddLinkAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var urlMessage = new Message
        {
            Chat = new Chat { Id = chatId },
            Text = "https://github.com/user/repo"
        };

        await messageHandler.HandleMessageAsync(urlMessage, CancellationToken.None);
        var stateAfterUrl = userStateRepo.GetOrCreate(chatId);
        Assert.Equal(LinkTracker.Bot.Models.UserStateType.AwaitingTags, stateAfterUrl.State);
        Assert.Equal("https://github.com/user/repo", stateAfterUrl.PendingLink);

        // Step 3: User sends tags
        botClientMock.Reset();
        var tagsMessage = new Message
        {
            Chat = new Chat { Id = chatId },
            Text = "work, important"
        };

        await messageHandler.HandleMessageAsync(tagsMessage, CancellationToken.None);
        var stateAfterTags = userStateRepo.GetOrCreate(chatId);
        Assert.Equal(LinkTracker.Bot.Models.UserStateType.None, stateAfterTags.State);

        // Verify link was added
        linkRepoMock.Verify(r => r.AddAsync(chatId, "https://github.com/user/repo", It.Is<IEnumerable<string>>(tags => tags.SequenceEqual(new[] { "work", "important" })), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ListCommand_ShowsAllLinks()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userStateRepo = new InMemoryUserStateRepository(_mockLogger);
        var linkRepo = new InMemoryLinkRepository();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();

        var listCommand = new ListCommand(
            botClientMock.Object,
            linkRepo,
            userStateRepo,
            keyboardProviderMock.Object,
            NullLogger<ListCommand>.Instance);

        var chatId = 123L;
        linkRepo.Add(chatId, "https://github.com/user/repo1", new[] { "work" });
        linkRepo.Add(chatId, "https://github.com/user/repo2", new[] { "hobby" });

        // Act
        var message = new Message
        {
            Chat = new Chat { Id = chatId },
            Text = "/list"
        };

        await listCommand.HandleAsync(message, CancellationToken.None);

        // Assert
        Assert.Single(botClientMock.Invocations);
    }

    [Fact]
    public async Task UntrackCommand_RemovesLink()
    {
        // Arrange
        var botClientMock = new Mock<ITelegramBotClient>();
        var userStateRepo = new InMemoryUserStateRepository(_mockLogger);
        var linkRepo = new InMemoryLinkRepository();
        var grpcClientMock = new Mock<IScrapperGrpcClient>();
        var keyboardProviderMock = new Mock<IKeyboardProvider>();

        var untrackCommand = new UntrackCommand(
            botClientMock.Object,
            linkRepo,
            userStateRepo,
            grpcClientMock.Object,
            keyboardProviderMock.Object,
            NullLogger<UntrackCommand>.Instance);

        var chatId = 123L;
        var url = "https://github.com/user/repo";
        linkRepo.Add(chatId, url, "work");
        grpcClientMock.Setup(c => c.RemoveLinkAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // Act
        var message = new Message
        {
            Chat = new Chat { Id = chatId },
            Text = $"/untrack {url}"
        };

        await untrackCommand.HandleAsync(message, CancellationToken.None);

        // Assert
        Assert.False(linkRepo.Exists(chatId, url));
        Assert.Single(botClientMock.Invocations);
    }
}
