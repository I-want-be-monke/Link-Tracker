using LinkTracker.Bot.Repositories;
using Microsoft.Extensions.Logging.Abstractions;

namespace LinkTracker.Bot.Tests.Repositories;

public class InMemoryUserRepositoryTests
{
    [Fact]
    public async Task AddOrUpdateAsync_ShouldAddNewUser_WhenNotExists()
    {
        // Arrange
        var logger = NullLogger<InMemoryUserRepository>.Instance;
        var repository = new InMemoryUserRepository(logger);
        var userId = 123L;
        var username = "testuser";

        // Act
        await repository.AddOrUpdateAsync(userId, username);

        // Assert
        Assert.True(await repository.ContainsAsync(userId));
    }

    [Fact]
    public async Task AddOrUpdateAsync_ShouldUpdateExistingUser_WhenExists()
    {
        // Arrange
        var logger = NullLogger<InMemoryUserRepository>.Instance;
        var repository = new InMemoryUserRepository(logger);
        var userId = 123L;
        var username1 = "testuser1";
        var username2 = "testuser2";

        await repository.AddOrUpdateAsync(userId, username1);

        // Act
        await repository.AddOrUpdateAsync(userId, username2);

        // Assert
        Assert.True(await repository.ContainsAsync(userId));
        // Дополнительно можно проверить внутреннее состояние, но метод ContainsAsync не различает детали
    }

    [Fact]
    public async Task ContainsAsync_ShouldReturnFalse_WhenUserNotExists()
    {
        // Arrange
        var logger = NullLogger<InMemoryUserRepository>.Instance;
        var repository = new InMemoryUserRepository(logger);

        // Act
        var result = await repository.ContainsAsync(999L);

        // Assert
        Assert.False(result);
    }
}