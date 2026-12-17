using LinkTracker.Bot.Models;
using LinkTracker.Bot.Repositories;
using Microsoft.Extensions.Logging;
using Moq;

namespace LinkTracker.Bot.Tests.Repositories;

public class InMemoryUserStateRepositoryTests
{
    private readonly ILogger<InMemoryUserStateRepository> _mockLogger;

    public InMemoryUserStateRepositoryTests()
    {
        _mockLogger = new Mock<ILogger<InMemoryUserStateRepository>>().Object;
    }

    [Fact]
    public void GetOrCreate_CreatesNewStateIfNotExists()
    {
        // Arrange
        var repo = new InMemoryUserStateRepository(_mockLogger);
        var chatId = 123L;

        // Act
        var state = repo.GetOrCreate(chatId);

        // Assert
        Assert.Equal(chatId, state.ChatId);
        Assert.Equal(UserStateType.None, state.State);
    }

    [Fact]
    public void GetOrCreate_ReturnsExistingState()
    {
        // Arrange
        var repo = new InMemoryUserStateRepository(_mockLogger);
        var chatId = 123L;
        var initialState = repo.GetOrCreate(chatId);
        initialState.State = UserStateType.AwaitingLink;
        repo.Update(initialState);

        // Act
        var retrievedState = repo.GetOrCreate(chatId);

        // Assert
        Assert.Equal(UserStateType.AwaitingLink, retrievedState.State);
    }

    [Fact]
    public void Update_ModifiesState()
    {
        // Arrange
        var repo = new InMemoryUserStateRepository(_mockLogger);
        var chatId = 123L;
        var state = repo.GetOrCreate(chatId);
        state.State = UserStateType.AwaitingLink;
        state.PendingLink = "https://example.com";

        // Act
        repo.Update(state);
        var updated = repo.GetOrCreate(chatId);

        // Assert
        Assert.Equal(UserStateType.AwaitingLink, updated.State);
        Assert.Equal("https://example.com", updated.PendingLink);
    }

    [Fact]
    public void Reset_ClearsState()
    {
        // Arrange
        var repo = new InMemoryUserStateRepository(_mockLogger);
        var chatId = 123L;
        var state = repo.GetOrCreate(chatId);
        state.State = UserStateType.AwaitingLink;
        repo.Update(state);

        // Act
        repo.Reset(chatId);
        var reset = repo.GetOrCreate(chatId);

        // Assert
        Assert.Equal(UserStateType.None, reset.State);
        Assert.Null(reset.PendingLink);
    }
}
