using LinkTracker.Scrapper.Repositories;
using LinkTracker.Scrapper.Services;
using LinkTracker.Scrapper.Services.Checkers;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LinkTracker.Scrapper.Tests.Services;

public class LinkScrapingServiceTests
{
    [Fact]
    public async Task CheckLinksAsync_NotifiesAboutGitHubUpdates()
    {
        // Arrange
        var linkRepoMock = new Mock<ILinkRepository>();
        var updateCheckerMock = new Mock<IUpdateChecker>();
        var notificationServiceMock = new Mock<INotificationService>();
        var logger = NullLogger<LinkScrapingService>.Instance;

        var link = new LinkTracker.Scrapper.Models.Link
        {
            Id = 1,
            ChatId = 123,
            Url = "https://github.com/user/repo",
            Tags = new List<string> { "work" },
            AddedAt = DateTime.UtcNow,
            LastUpdatedAt = DateTime.UtcNow,
            LastKnownUpdate = null
        };

        linkRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LinkTracker.Scrapper.Models.Link> { link });

        updateCheckerMock.Setup(c => c.CheckForUpdateAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateCheckResult.Success(DateTime.UtcNow));

        notificationServiceMock.Setup(n => n.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var service = new LinkScrapingService(
            linkRepoMock.Object,
            updateCheckerMock.Object,
            notificationServiceMock.Object,
            logger);

        // Act
        await service.CheckLinksAsync(CancellationToken.None);

        // Assert
        linkRepoMock.Verify(r => r.UpdateLastCheckedAtAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        notificationServiceMock.Verify(n => n.NotifyLinkUpdateAsync(123, "https://github.com/user/repo", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CheckLinksAsync_HandlesClientErrors()
    {
        // Arrange
        var linkRepoMock = new Mock<ILinkRepository>();
        var updateCheckerMock = new Mock<IUpdateChecker>();
        var notificationServiceMock = new Mock<INotificationService>();
        var logger = NullLogger<LinkScrapingService>.Instance;

        var link = new LinkTracker.Scrapper.Models.Link
        {
            Id = 1,
            ChatId = 123,
            Url = "https://github.com/user/repo",
            Tags = [],
            AddedAt = DateTime.UtcNow,
            LastUpdatedAt = DateTime.UtcNow,
            LastKnownUpdate = null
        };

        linkRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<LinkTracker.Scrapper.Models.Link> { link });

        updateCheckerMock.Setup(c => c.CheckForUpdateAsync(It.IsAny<string>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(UpdateCheckResult.Success(null));

        var service = new LinkScrapingService(
            linkRepoMock.Object,
            updateCheckerMock.Object,
            notificationServiceMock.Object,
            logger);

        // Act
        await service.CheckLinksAsync(CancellationToken.None);

        // Assert
        notificationServiceMock.Verify(n => n.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
