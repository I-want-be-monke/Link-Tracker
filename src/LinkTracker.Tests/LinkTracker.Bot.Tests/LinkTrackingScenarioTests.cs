using LinkTracker.Bot.Models;
using LinkTracker.Bot.Repositories;
using Microsoft.Extensions.Logging;
using Moq;

namespace LinkTracker.Bot.Tests.Scenarios;

public class LinkTrackingScenarioTests
{
    private readonly ILogger<InMemoryUserStateRepository> _mockLogger;

    public LinkTrackingScenarioTests()
    {
        _mockLogger = new Mock<ILogger<InMemoryUserStateRepository>>().Object;
    }

    [Fact]
    public void Scenario_UserAddsLink_LinkIsStored()
    {
        // Arrange
        var linkRepo = new InMemoryLinkRepository();
        var userStateRepo = new InMemoryUserStateRepository(_mockLogger);

        const long chatId = 123;
        const string url = "https://github.com/user/repo";
        const string tags = "work";

        // Act
        linkRepo.Add(chatId, url, tags);

        // Assert
        Assert.True(linkRepo.Exists(chatId, url));
        var links = linkRepo.GetByChatId(chatId);
        Assert.Single(links);
        Assert.Equal(url, links[0].Url);
    }

    [Fact]
    public void Scenario_UserAddsThenRemovesLink_LinkNotFound()
    {
        // Arrange
        var linkRepo = new InMemoryLinkRepository();

        const long chatId = 123;
        const string url = "https://github.com/user/repo";

        // Act
        linkRepo.Add(chatId, url, "work");
        linkRepo.Remove(chatId, url);

        // Assert
        Assert.False(linkRepo.Exists(chatId, url));
        var links = linkRepo.GetByChatId(chatId);
        Assert.Empty(links);
    }

    [Fact]
    public void Scenario_MultipleUsersAddLinks_EachHasOwnLinks()
    {
        // Arrange
        var linkRepo = new InMemoryLinkRepository();

        const long user1 = 123;
        const long user2 = 456;
        const string url1 = "https://github.com/user/repo1";
        const string url2 = "https://github.com/user/repo2";

        // Act
        linkRepo.Add(user1, url1, "user1-tag");
        linkRepo.Add(user2, url2, "user2-tag");

        // Assert
        var user1Links = linkRepo.GetByChatId(user1);
        var user2Links = linkRepo.GetByChatId(user2);

        Assert.Single(user1Links);
        Assert.Single(user2Links);
        Assert.Equal(url1, user1Links[0].Url);
        Assert.Equal(url2, user2Links[0].Url);
    }

    [Fact]
    public void Scenario_UserAddsMultipleLinks_AllRetrieved()
    {
        // Arrange
        var linkRepo = new InMemoryLinkRepository();
        const long chatId = 123;
        var urls = new[]
        {
            "https://github.com/user/repo1",
            "https://github.com/user/repo2",
            "https://stackoverflow.com/questions/123"
        };

        // Act
        foreach (var url in urls)
        {
            linkRepo.Add(chatId, url, (string?)null);
        }

        // Assert
        var links = linkRepo.GetByChatId(chatId);
        Assert.Equal(3, links.Count);
    }

    [Fact]
    public void Scenario_UserFiltersLinksByTag_OnlyTaggedLinksReturned()
    {
        // Arrange
        var linkRepo = new InMemoryLinkRepository();
        const long chatId = 123;
        const string tag = "work";

        linkRepo.Add(chatId, "https://github.com/user/repo1", tag);
        linkRepo.Add(chatId, "https://github.com/user/repo2", "personal");
        linkRepo.Add(chatId, "https://github.com/user/repo3", tag);

        // Act
        var workLinks = linkRepo.GetByChatId(chatId, tag);

        // Assert
        Assert.Equal(2, workLinks.Count);
        Assert.All(workLinks, l => Assert.Contains(tag, l.Tags));
    }

    [Fact]
    public void Scenario_UserStartsTrackingFlow_StateProgresses()
    {
        // Arrange
        var stateRepo = new InMemoryUserStateRepository(_mockLogger);
        const long chatId = 123;

        var state = stateRepo.GetOrCreate(chatId);
        Assert.Equal(UserStateType.None, state.State);

        // Act - User starts tracking
        state.State = UserStateType.AwaitingLink;
        stateRepo.Update(state);

        // Assert
        var updated = stateRepo.GetOrCreate(chatId);
        Assert.Equal(UserStateType.AwaitingLink, updated.State);

        // Act - User provides link
        state.State = UserStateType.AwaitingTags;
        stateRepo.Update(state);

        // Assert
        updated = stateRepo.GetOrCreate(chatId);
        Assert.Equal(UserStateType.AwaitingTags, updated.State);

        // Act - User completes or cancels
        state.State = UserStateType.None;
        stateRepo.Update(state);

        // Assert
        updated = stateRepo.GetOrCreate(chatId);
        Assert.Equal(UserStateType.None, updated.State);
    }

    [Fact]
    public void Scenario_UserCancelsOperation_StateResets()
    {
        // Arrange
        var stateRepo = new InMemoryUserStateRepository(_mockLogger);
        const long chatId = 123;

        var state = stateRepo.GetOrCreate(chatId);
        state.State = UserStateType.AwaitingLink;
        stateRepo.Update(state);

        // Act
        stateRepo.Reset(chatId);

        // Assert
        var reset = stateRepo.GetOrCreate(chatId);
        Assert.Equal(UserStateType.None, reset.State);
    }

    [Fact]
    public void Scenario_MultipleUsersInteractSimultaneously()
    {
        // Arrange
        var linkRepo = new InMemoryLinkRepository();
        var stateRepo = new InMemoryUserStateRepository(_mockLogger);

        var users = new[] { 1L, 2L, 3L };

        // Act
        foreach (var userId in users)
        {
            var state = stateRepo.GetOrCreate(userId);
            state.State = UserStateType.AwaitingLink;
            stateRepo.Update(state);

            linkRepo.Add(userId, $"https://github.com/user/repo{userId}", (string?)null);
        }

        // Assert
        foreach (var userId in users)
        {
            var state = stateRepo.GetOrCreate(userId);
            Assert.Equal(UserStateType.AwaitingLink, state.State);

            var links = linkRepo.GetByChatId(userId);
            Assert.Single(links);
        }
    }
}
