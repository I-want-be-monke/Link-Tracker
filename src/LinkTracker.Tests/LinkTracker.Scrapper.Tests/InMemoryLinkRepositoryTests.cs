using LinkTracker.Scrapper.Repositories;

namespace LinkTracker.Scrapper.Tests.Repositories;

public class InMemoryLinkRepositoryTests
{
    [Fact]
    public async Task Add_StoresLink()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var chatId = 123L;
        var url = "https://github.com/user/repo";
        var tags = "work";

        // Act
        await repo.AddAsync(chatId, url, tags);

        // Assert
        Assert.True(await repo.ExistsAsync(chatId, url));
    }

    [Fact]
    public async Task Remove_DeletesLink()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var chatId = 123L;
        var url = "https://github.com/user/repo";
        await repo.AddAsync(chatId, url, "work");

        // Act
        await repo.RemoveAsync(chatId, url);

        // Assert
        Assert.False(await repo.ExistsAsync(chatId, url));
    }

    [Fact]
    public async Task GetAll_ReturnsAllLinks()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        await repo.AddAsync(123, "https://github.com/user/repo1", "work");
        await repo.AddAsync(456, "https://github.com/user/repo2", "hobby");

        // Act
        var links = await repo.GetAllAsync();

        // Assert
        Assert.Equal(2, links.Count);
    }

    [Fact]
    public async Task GetByChatId_ReturnsLinksForChatOnly()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        await repo.AddAsync(123, "https://github.com/user/repo1", "work");
        await repo.AddAsync(123, "https://github.com/user/repo2", "hobby");
        await repo.AddAsync(456, "https://github.com/user/repo3", "work");

        // Act
        var links = await repo.GetByChatIdAsync(123);

        // Assert
        Assert.Equal(2, links.Count);
        Assert.All(links, l => Assert.Equal(123, l.ChatId));
    }

    [Fact]
    public async Task Exists_ReturnsTrueForExistingLink()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        await repo.AddAsync(123, "https://github.com/user/repo", "work");

        // Act
        var exists = await repo.ExistsAsync(123, "https://github.com/user/repo");

        // Assert
        Assert.True(exists);
    }

    [Fact]
    public async Task Exists_ReturnsFalseForNonExistingLink()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        var exists = await repo.ExistsAsync(123, "https://github.com/user/repo");

        // Assert
        Assert.False(exists);
    }
}
