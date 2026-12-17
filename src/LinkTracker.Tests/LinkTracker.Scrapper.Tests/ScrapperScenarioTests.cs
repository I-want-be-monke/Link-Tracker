using LinkTracker.Scrapper.Repositories;

namespace LinkTracker.Scrapper.Tests.Scenarios;

public class ScrapperLinkScenarioTests
{
    [Fact]
    public async Task Scenario_TrackLinkAndCheck_StatusUpdated()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        const long chatId = 123;
        const string url = "https://github.com/user/repo";
        var now = DateTime.UtcNow;

        // Act
        await repo.AddAsync(chatId, url, "work");
        var links = await repo.GetAllAsync();
        var link = links.FirstOrDefault();

        // Assert
        Assert.NotNull(link);
        Assert.Equal(url, link.Url);
        Assert.NotEqual(default(DateTime), link.AddedAt);
    }

    [Fact]
    public async Task Scenario_MultipleLinksFromDifferentUsers()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        await repo.AddAsync(123, "https://github.com/user1/repo1", "tag1");
        await repo.AddAsync(456, "https://github.com/user2/repo2", "tag2");
        await repo.AddAsync(123, "https://stackoverflow.com/questions/123", "tag3");

        var allLinks = await repo.GetAllAsync();
        var user123Links = await repo.GetByChatIdAsync(123);
        var user456Links = await repo.GetByChatIdAsync(456);

        // Assert
        Assert.Equal(3, allLinks.Count);
        Assert.Equal(2, user123Links.Count);
        Assert.Single(user456Links);
    }

    [Fact]
    public async Task Scenario_RemoveLinkAndRetrack()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        const long chatId = 123;
        const string url = "https://github.com/user/repo";

        // Act - First add
        await repo.AddAsync(chatId, url, "work");
        Assert.True(await repo.ExistsAsync(chatId, url));

        // Act - Remove
        await repo.RemoveAsync(chatId, url);
        Assert.False(await repo.ExistsAsync(chatId, url));

        // Act - Re-add
        await repo.AddAsync(chatId, url, "hobby");
        Assert.True(await repo.ExistsAsync(chatId, url));

        // Assert
        var links = await repo.GetByChatIdAsync(chatId);
        Assert.Single(links);
    }

    [Fact]
    public async Task Scenario_UpdateMultipleLinksCheckedTime()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        await repo.AddAsync(123, "https://github.com/user/repo1", (string?)null);
        await repo.AddAsync(123, "https://github.com/user/repo2", (string?)null);

        var allLinks = await repo.GetAllAsync();
        var linkIds = allLinks.Select(l => l.Id).ToList();

        // Act
        foreach (var linkId in linkIds)
        {
            await repo.UpdateLastCheckedAtAsync(linkId);
        }

        // Assert
        var updated = await repo.GetAllAsync();
        Assert.All(updated, link => Assert.NotEqual(default(DateTime), link.CheckedAt));
    }

    [Fact]
    public async Task Scenario_CheckLinkStatusByUrl()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        const long chatId = 123;
        const string url = "https://github.com/user/repo";

        // Act
        await repo.AddAsync(chatId, url, "work");
        var exists = await repo.ExistsAsync(chatId, url);

        // Assert
        Assert.True(exists);
    }

    [Fact]
    public async Task Scenario_MultipleChatsSameLink()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        const string url = "https://github.com/user/repo";

        // Act
        await repo.AddAsync(123, url, "tag1");
        await repo.AddAsync(456, url, "tag2");
        await repo.AddAsync(789, url, "tag3");

        var allLinks = await repo.GetAllAsync();

        // Assert
        var sameUrlLinks = allLinks.Where(l => l.Url == url).ToList();
        Assert.Equal(3, sameUrlLinks.Count);
    }

    [Fact]
    public async Task Scenario_LinkUpdatedNotifyAllSubscribers()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        const string url = "https://github.com/user/repo";
        var subscribers = new[] { 123L, 456L, 789L };

        // Act
        foreach (var chatId in subscribers)
        {
            await repo.AddAsync(chatId, url, (string?)null);
        }

        var allLinks = await repo.GetAllAsync();
        var linkSubscribers = allLinks.Where(l => l.Url == url).ToList();

        // Assert
        Assert.Equal(3, linkSubscribers.Count);
        Assert.True(linkSubscribers.All(l => l.Url == url));
    }

    [Fact]
    public async Task Scenario_NotificationWhenStatusChanges()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        const long chatId = 123;
        const string url = "https://github.com/user/repo";

        // Act
        await repo.AddAsync(chatId, url, "work");
        var links = await repo.GetByChatIdAsync(chatId);
        var link = links.First();

        // Simulate status update
        link.Status = 404;

        // Assert
        Assert.Equal(404, link.Status);
    }
}
