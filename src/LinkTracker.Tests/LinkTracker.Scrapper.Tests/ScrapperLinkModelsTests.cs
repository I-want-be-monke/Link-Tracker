using LinkTracker.Scrapper.Models;

namespace LinkTracker.Scrapper.Tests.Models;

public class ScrapperLinkTests
{
    [Fact]
    public void Link_CanBeCreatedWithAllProperties()
    {
        // Arrange
        var now = DateTime.UtcNow;
        const int id = 1;
        const long chatId = 123456;
        const string url = "https://github.com/user/repo";
        const string tags = "important";
        const int status = 200;

        // Act
        var tagsList = new List<string> { tags };
        var link = new Link
        {
            Id = id,
            ChatId = chatId,
            Url = url,
            Tags = tagsList,
            AddedAt = now,
            LastUpdatedAt = now,
            CheckedAt = now,
            Status = status
        };

        // Assert
        Assert.Equal(id, link.Id);
        Assert.Equal(chatId, link.ChatId);
        Assert.Equal(url, link.Url);
        Assert.Single(link.Tags, tags);
        Assert.Equal(now, link.AddedAt);
        Assert.Equal(now, link.LastUpdatedAt);
        Assert.Equal(now, link.CheckedAt);
        Assert.Equal(status, link.Status);
    }

    [Fact]
    public void Link_CheckedAtCanBeNull()
    {
        // Act
        var link = new Link
        {
            Id = 1,
            ChatId = 123,
            Url = "https://example.com",
            CheckedAt = null
        };

        // Assert
        Assert.Null(link.CheckedAt);
    }

    [Fact]
    public void Link_StatusCanBeSet()
    {
        // Arrange
        var link = new Link { Id = 1 };

        // Act
        link.Status = 404;

        // Assert
        Assert.Equal(404, link.Status);
    }

    [Fact]
    public void Link_UrlDefaultsToEmptyString()
    {
        // Act
        var link = new Link();

        // Assert
        Assert.Equal(string.Empty, link.Url);
    }
}

public class ScrapperLinksResponseTests
{
    [Fact]
    public void LinksResponse_CanBeCreatedWithLinksList()
    {
        // Arrange
        var links = new List<Link>
        {
            new Link { Id = 1, Url = "https://example1.com" },
            new Link { Id = 2, Url = "https://example2.com" }
        };

        // Act
        var response = new LinksResponse { Links = links };

        // Assert
        Assert.Equal(2, response.Links.Count);
        Assert.Equal("https://example1.com", response.Links[0].Url);
        Assert.Equal("https://example2.com", response.Links[1].Url);
    }

    [Fact]
    public void LinksResponse_EmptyLinks_Works()
    {
        // Act
        var response = new LinksResponse { Links = new List<Link>() };

        // Assert
        Assert.NotNull(response.Links);
        Assert.Empty(response.Links);
    }
}

public class ScrapperLinkUpdateRequestTests
{
    [Fact]
    public void LinkUpdateRequest_CanBeCreated()
    {
        // Arrange
        var request = new LinkUpdateRequest();

        // Act & Assert
        Assert.NotNull(request);
    }
}
