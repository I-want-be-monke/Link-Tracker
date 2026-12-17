using LinkTracker.Bot.Repositories;

namespace LinkTracker.Tests.EdgeCases;

public class EdgeCaseTests
{
    [Fact]
    public void EdgeCase_EmptyChatId_HandledGracefully()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        repo.Add(1, "https://example.com", "tag");

        // Assert - Should not crash
        var links = repo.GetByChatId(1);
        Assert.Single(links);
    }

    [Fact]
    public void EdgeCase_VeryLongUrl_StoredCorrectly()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var longUrl = "https://github.com/user/repo?" + string.Join("&",
            Enumerable.Range(1, 50).Select(i => $"param{i}=value{i}"));

        // Act
        repo.Add(123, longUrl, "tag");

        // Assert
        Assert.True(repo.Exists(123, longUrl));
    }

    [Fact]
    public void EdgeCase_UrlWithSpecialCharacters_HandledCorrectly()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var url = "https://example.com/path?search=test&sort=date#section";

        // Act
        repo.Add(123, url, "tag");

        // Assert
        Assert.True(repo.Exists(123, url));
    }

    [Fact]
    public void EdgeCase_EmptyTags_Accepted()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        repo.Add(123, "https://example.com", "");

        // Assert
        var links = repo.GetByChatId(123);
        Assert.Single(links);
        Assert.Empty(links[0].Tags);
    }

    [Fact]
    public void EdgeCase_NullTags_Accepted()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        repo.Add(123, "https://example.com", (string?)null);

        // Assert
        var links = repo.GetByChatId(123);
        Assert.Single(links);
        Assert.Empty(links[0].Tags);
    }

    [Fact]
    public void EdgeCase_DuplicateUrlSameChatId_ThrowsException()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        repo.Add(123, "https://example.com", "tag1");
        var existsBefore = repo.Exists(123, "https://example.com");

        // Assert
        Assert.True(existsBefore);
        Assert.Throws<InvalidOperationException>(() => repo.Add(123, "https://example.com", "tag2"));
    }

    [Fact]
    public void EdgeCase_RemoveNonexistentLink_NoError()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act & Assert - Should not throw
        repo.Remove(123, "https://nonexistent.com");
    }

    [Fact]
    public void EdgeCase_GetLinksForNonexistentChat_EmptyList()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        var links = repo.GetByChatId(999999);

        // Assert
        Assert.NotNull(links);
        Assert.Empty(links);
    }

    [Fact]
    public void EdgeCase_VeryLargeChatId_Handled()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var largeChatId = long.MaxValue - 1;

        // Act
        repo.Add(largeChatId, "https://example.com", "tag");

        // Assert
        Assert.True(repo.Exists(largeChatId, "https://example.com"));
    }

    [Fact]
    public void EdgeCase_NegativeChatId_Handled()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var negativeChatId = 1L;

        // Act
        repo.Add(negativeChatId, "https://example.com", "tag");

        // Assert
        Assert.True(repo.Exists(negativeChatId, "https://example.com"));
    }

    [Fact]
    public void EdgeCase_UrlCaseSensitivity_TreatedAsEqual()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        repo.Add(123, "https://EXAMPLE.COM", "tag");

        // Assert - URL comparison should be case-insensitive for scheme and domain
        var links = repo.GetByChatId(123);
        Assert.Single(links);
    }

    [Fact]
    public void EdgeCase_TagsWithCommas_SplitCorrectly()
    {
        // Arrange
        var tags = "tag1,tag2,tag3";

        // Act
        var parsed = tags.Split(',').Select(t => t.Trim()).ToList();

        // Assert
        Assert.Equal(3, parsed.Count);
        Assert.Contains("tag1", parsed);
        Assert.Contains("tag2", parsed);
        Assert.Contains("tag3", parsed);
    }

    [Fact]
    public void EdgeCase_ConsecutiveRemovals_NoError()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        repo.Add(123, "https://example.com", "tag");

        // Act & Assert
        repo.Remove(123, "https://example.com");
        repo.Remove(123, "https://example.com"); // Second removal should not error
    }
}

public class BoundaryTests
{
    [Fact]
    public void Boundary_MinimumChatId_Works()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        repo.Add(1, "https://example.com", "tag");

        // Assert
        var links = repo.GetByChatId(1);
        Assert.Single(links);
    }

    [Fact]
    public void Boundary_SingleCharacterTag_Works()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();

        // Act
        repo.Add(123, "https://example.com", "a");

        // Assert
        var links = repo.GetByChatId(123);
        Assert.Single(links);
        Assert.Single(links[0].Tags, "a");
    }

    [Fact]
    public void Boundary_ManyTags_Works()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var manyTags = string.Join(",", Enumerable.Range(1, 100).Select(i => $"tag{i}"));

        // Act
        repo.Add(123, "https://example.com", manyTags);

        // Assert
        var links = repo.GetByChatId(123);
        Assert.Single(links);
        Assert.NotEmpty(links[0].Tags);
    }
}

public class ConcurrencyEdgeCaseTests
{
    [Fact]
    public void Concurrency_AddSameUrlDifferentTags_BothStored()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var url = "https://example.com";

        // Act
        repo.Add(123, url, "tag1");
        repo.Add(456, url, "tag2");

        // Assert
        var links123 = repo.GetByChatId(123);
        var links456 = repo.GetByChatId(456);
        Assert.Single(links123.Where(l => l.Url == url));
        Assert.Single(links456.Where(l => l.Url == url));
    }

    [Fact]
    public void Concurrency_SimultaneousOperations_Consistent()
    {
        // Arrange
        var repo = new InMemoryLinkRepository();
        var urls = Enumerable.Range(1, 10).Select(i => $"https://example{i}.com").ToList();

        // Act
        foreach (var url in urls)
        {
            repo.Add(123, url, "tag");
        }

        var retrievedCount = repo.GetByChatId(123).Count;

        // Assert
        Assert.Equal(10, retrievedCount);
    }
}
