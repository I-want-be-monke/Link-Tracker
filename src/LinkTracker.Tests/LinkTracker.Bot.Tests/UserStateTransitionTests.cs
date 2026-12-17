using LinkTracker.Bot.Models;
using LinkTracker.Bot.Repositories;
using Microsoft.Extensions.Logging;
using Moq;

namespace LinkTracker.Bot.Tests.Repositories;

public class InMemoryUserStateRepositoryExtendedTests
{
    private readonly ILogger<InMemoryUserStateRepository> _mockLogger;

    public InMemoryUserStateRepositoryExtendedTests()
    {
        _mockLogger = new Mock<ILogger<InMemoryUserStateRepository>>().Object;
    }

    [Fact]
    public void GetOrCreate_NewChatId_CreatesNewState()
    {
        // Arrange
        var repo = new InMemoryUserStateRepository(_mockLogger);
        const long chatId = 123;

        // Act
        var state = repo.GetOrCreate(chatId);

        // Assert
        Assert.NotNull(state);
        Assert.Equal(chatId, state.ChatId);
        Assert.Equal(UserStateType.None, state.State);
    }

    [Fact]
    public void GetOrCreate_ExistingChatId_ReturnsSameState()
    {
        // Arrange
        var repo = new InMemoryUserStateRepository(_mockLogger);
        const long chatId = 123;
        var firstCall = repo.GetOrCreate(chatId);
        firstCall.State = UserStateType.AwaitingLink;

        // Act
        var secondCall = repo.GetOrCreate(chatId);

        // Assert
        Assert.Equal(firstCall.State, secondCall.State);
    }

    [Fact]
    public void Update_ModifiesExistingState()
    {
        // Arrange
        var repo = new InMemoryUserStateRepository(_mockLogger);
        const long chatId = 123;
        var state = repo.GetOrCreate(chatId);
        state.State = UserStateType.AwaitingTags;

        // Act
        repo.Update(state);
        var retrieved = repo.GetOrCreate(chatId);

        // Assert
        Assert.Equal(UserStateType.AwaitingTags, retrieved.State);
    }

    [Fact]
    public void Reset_ClearsUserState()
    {
        // Arrange
        var repo = new InMemoryUserStateRepository(_mockLogger);
        const long chatId = 123;
        var state = repo.GetOrCreate(chatId);
        state.State = UserStateType.AwaitingLink;

        // Act
        repo.Reset(chatId);
        var retrieved = repo.GetOrCreate(chatId);

        // Assert
        Assert.Equal(UserStateType.None, retrieved.State);
    }

    [Fact]
    public void UserState_Transitions_FromNoneToAwaitingLink()
    {
        // Arrange
        var state = new UserState { ChatId = 123, State = UserStateType.None };

        // Act
        state.State = UserStateType.AwaitingLink;

        // Assert
        Assert.Equal(UserStateType.AwaitingLink, state.State);
    }

    [Fact]
    public void UserState_Transitions_FromAwaitingLinkToAwaitingTags()
    {
        // Arrange
        var state = new UserState { ChatId = 123, State = UserStateType.AwaitingLink };

        // Act
        state.State = UserStateType.AwaitingTags;

        // Assert
        Assert.Equal(UserStateType.AwaitingTags, state.State);
    }

    [Fact]
    public void UserState_Transitions_FromAwaitingTagsToNone()
    {
        // Arrange
        var state = new UserState { ChatId = 123, State = UserStateType.AwaitingTags };

        // Act
        state.State = UserStateType.None;

        // Assert
        Assert.Equal(UserStateType.None, state.State);
    }

    [Theory]
    [InlineData(UserStateType.None)]
    [InlineData(UserStateType.AwaitingLink)]
    [InlineData(UserStateType.AwaitingTags)]
    public void UserState_CanTransitionToAnyState(UserStateType targetState)
    {
        // Arrange
        var state = new UserState { ChatId = 123, State = UserStateType.None };

        // Act
        state.State = targetState;

        // Assert
        Assert.Equal(targetState, state.State);
    }
}
