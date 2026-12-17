using LinkTracker.Bot.Repositories;

namespace LinkTracker.Bot.Tests.Repositories;

public class InMemoryLinkRepositoryTests
{
    [Fact]
    public async Task AddAsync_StoresLink()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var chatId = 123L;
        var url = "https://github.com/user/repo";
        var tags = new[] { "work" };

        // Act
        await repo.AddAsync(chatId, url, tags);

        // Assert
        Assert.True(await repo.ExistsAsync(chatId, url));
    }

    [Fact]
    public async Task RemoveAsync_DeletesLink()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var chatId = 123L;
        var url = "https://github.com/user/repo";
        await repo.AddAsync(chatId, url, new[] { "work" });

        // Act
        var result = await repo.RemoveAsync(chatId, url);

        // Assert
        Assert.True(result);
        Assert.False(await repo.ExistsAsync(chatId, url));
    }

    [Fact]
    public async Task GetByChatIdAsync_ReturnsAllLinksForChat()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        await repo.AddAsync(123, "https://github.com/user/repo1", new[] { "work" });
        await repo.AddAsync(123, "https://github.com/user/repo2", new[] { "hobby" });
        await repo.AddAsync(456, "https://github.com/user/repo3", new[] { "work" });

        // Act
        var links = await repo.GetByChatIdAsync(123);

        // Assert
        Assert.Equal(2, links.Count);
        Assert.All(links, l => Assert.Equal(123, l.ChatId));
    }

    [Fact]
    public async Task GetByChatIdAsync_FiltersLinksWithTag()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        await repo.AddAsync(123, "https://github.com/user/repo1", new[] { "work" });
        await repo.AddAsync(123, "https://github.com/user/repo2", new[] { "work", "hobby" });
        await repo.AddAsync(123, "https://github.com/user/repo3", new[] { "hobby" });

        // Act
        var links = await repo.GetByChatIdAsync(123, "work");

        // Assert
        Assert.Equal(2, links.Count);
    }

    [Fact]
    public async Task ExistsAsync_ReturnsTrueForExistingLink()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        await repo.AddAsync(123, "https://github.com/user/repo", new[] { "work" });

        // Act
        var exists = await repo.ExistsAsync(123, "https://github.com/user/repo");

        // Assert
        Assert.True(exists);
    }

    [Fact]
    public async Task ExistsAsync_ReturnsFalseForNonExistingLink()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        var exists = await repo.ExistsAsync(123, "https://github.com/user/repo");

        // Assert
        Assert.False(exists);
    }
}
