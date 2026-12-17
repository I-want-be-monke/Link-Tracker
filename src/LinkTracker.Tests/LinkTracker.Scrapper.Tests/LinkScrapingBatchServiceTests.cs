using LinkTracker.Scrapper.Clients.GitHub;
using LinkTracker.Scrapper.Clients.StackOverflow;
using LinkTracker.Scrapper.Models;
using LinkTracker.Scrapper.Repositories;
using LinkTracker.Scrapper.Services;
using LinkTracker.Scrapper.Services.Grpc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LinkTracker.Tests.LinkTracker.Scrapper.Tests
{
    /// <summary>
    /// Интеграционные тесты для LinkScrapingBatchService
    /// </summary>
    public class LinkScrapingBatchServiceTests
    {
        private readonly Mock<ILinkRepository> _linkRepositoryMock;
        private readonly Mock<IGitHubClient> _gitHubClientMock;
        private readonly Mock<IStackOverflowClient> _stackOverflowClientMock;
        private readonly Mock<IMessageSender> _messageSenderMock;
        private readonly Mock<ILinkUpdateGrpcClient> _grpcClientMock;
        private readonly IConfiguration _configuration;

        public LinkScrapingBatchServiceTests()
        {
            _linkRepositoryMock = new Mock<ILinkRepository>();
            _gitHubClientMock = new Mock<IGitHubClient>();
            _stackOverflowClientMock = new Mock<IStackOverflowClient>();
            _messageSenderMock = new Mock<IMessageSender>();
            _grpcClientMock = new Mock<ILinkUpdateGrpcClient>();

            // Конфигурация по умолчанию
            var configDict = new Dictionary<string, string?>
            {
                { "LinkProcessing:BatchSize", "10" },
                { "LinkProcessing:MaxParallelThreads", "1" },
                { "LinkProcessing:MaxLinkAgeInDays", "30" }
            };
            _configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(configDict)
                .Build();
        }

        [Fact]
        public async Task CheckLinksAsync_WithGitHubIssue_SendsUpdateMessage()
        {
            // Arrange
            var links = new List<Link>
            {
                new Link { Id = 1, ChatId = 123, Url = "https://github.com/user/repo", AddedAt = DateTime.UtcNow }
            };

            var gitHubIssues = new List<GitHubIssue>
            {
                new GitHubIssue
                {
                    Number = 1,
                    Title = "Test Issue",
                    Body = "This is a test issue",
                    User = new GitHubUser { Login = "testuser" },
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                }
            };

            _linkRepositoryMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(links);
            _gitHubClientMock.Setup(c => c.GetRecentIssuesAsync("user", "repo", CancellationToken.None))
                .ReturnsAsync(gitHubIssues);
            _messageSenderMock.Setup(m => m.SendUpdateMessageAsync(It.IsAny<long>(), It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var service = new LinkScrapingBatchService(
                _linkRepositoryMock.Object,
                _gitHubClientMock.Object,
                _stackOverflowClientMock.Object,
                _messageSenderMock.Object,
                _grpcClientMock.Object,
                NullLogger<LinkScrapingBatchService>.Instance,
                _configuration);

            // Act
            await service.CheckLinksAsync(CancellationToken.None);

            // Assert
            _gitHubClientMock.Verify(c => c.GetRecentIssuesAsync("user", "repo", CancellationToken.None), Times.Once);
            _messageSenderMock.Verify(
                m => m.SendUpdateMessageAsync(123, It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()),
                Times.Once);
            _linkRepositoryMock.Verify(r => r.UpdateLastCheckedAtAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CheckLinksAsync_WithStackOverflowAnswer_SendsUpdateMessage()
        {
            // Arrange
            var links = new List<Link>
            {
                new Link { Id = 1, ChatId = 123, Url = "https://stackoverflow.com/questions/12345/test-question", AddedAt = DateTime.UtcNow }
            };

            var soAnswers = new List<StackOverflowAnswer>
            {
                new StackOverflowAnswer
                {
                    AnswerId = 1,
                    Body = "This is a test answer",
                    Owner = new StackOverflowUser { DisplayName = "testuser" },
                    CreationDate = (long)DateTime.UtcNow.Subtract(new DateTime(1970, 1, 1)).TotalSeconds
                }
            };

            _linkRepositoryMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(links);
            _stackOverflowClientMock.Setup(c => c.GetRecentAnswersAsync(12345, CancellationToken.None))
                .ReturnsAsync(soAnswers);
            _messageSenderMock.Setup(m => m.SendUpdateMessageAsync(It.IsAny<long>(), It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var service = new LinkScrapingBatchService(
                _linkRepositoryMock.Object,
                _gitHubClientMock.Object,
                _stackOverflowClientMock.Object,
                _messageSenderMock.Object,
                _grpcClientMock.Object,
                NullLogger<LinkScrapingBatchService>.Instance,
                _configuration);

            // Act
            await service.CheckLinksAsync(CancellationToken.None);

            // Assert
            _stackOverflowClientMock.Verify(c => c.GetRecentAnswersAsync(12345, CancellationToken.None), Times.Once);
            _messageSenderMock.Verify(
                m => m.SendUpdateMessageAsync(123, It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()),
                Times.Once);
            _linkRepositoryMock.Verify(r => r.UpdateLastCheckedAtAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CheckLinksAsync_WithMultipleBatches_ProcessesAllLinks()
        {
            // Arrange
            var links = Enumerable.Range(1, 25)
                .Select(i => new Link
                {
                    Id = i,
                    ChatId = 123,
                    Url = $"https://github.com/user/repo{i}",
                    AddedAt = DateTime.UtcNow
                })
                .ToList();

            _linkRepositoryMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(links);
            _gitHubClientMock.Setup(c => c.GetRecentIssuesAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<GitHubIssue>());
            _messageSenderMock.Setup(m => m.SendUpdateMessageAsync(It.IsAny<long>(), It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var configDict = new Dictionary<string, string?>
            {
                { "LinkProcessing:BatchSize", "10" },
                { "LinkProcessing:MaxParallelThreads", "2" },
                { "LinkProcessing:MaxLinkAgeInDays", "30" }
            };
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(configDict)
                .Build();

            var service = new LinkScrapingBatchService(
                _linkRepositoryMock.Object,
                _gitHubClientMock.Object,
                _stackOverflowClientMock.Object,
                _messageSenderMock.Object,
                _grpcClientMock.Object,
                NullLogger<LinkScrapingBatchService>.Instance,
                config);

            // Act
            await service.CheckLinksAsync(CancellationToken.None);

            // Assert
            _linkRepositoryMock.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Once);
            // Все ссылки должны быть проверены, даже если обновлений нет
            _gitHubClientMock.Verify(c => c.GetRecentIssuesAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Exactly(25));
        }

        [Fact]
        public async Task CheckLinksAsync_WithError_ContinuesProcessing()
        {
            // Arrange
            var links = new List<Link>
            {
                new Link { Id = 1, ChatId = 123, Url = "https://github.com/user/repo1", AddedAt = DateTime.UtcNow },
                new Link { Id = 2, ChatId = 456, Url = "https://github.com/user/repo2", AddedAt = DateTime.UtcNow }
            };

            _linkRepositoryMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(links);
            _gitHubClientMock
                .SetupSequence(c => c.GetRecentIssuesAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new Exception("API Error"))
                .ReturnsAsync(new List<GitHubIssue>());

            var service = new LinkScrapingBatchService(
                _linkRepositoryMock.Object,
                _gitHubClientMock.Object,
                _stackOverflowClientMock.Object,
                _messageSenderMock.Object,
                _grpcClientMock.Object,
                NullLogger<LinkScrapingBatchService>.Instance,
                _configuration);

            // Act - Should not throw
            await service.CheckLinksAsync(CancellationToken.None);

            // Assert - Second link should still be processed
            _gitHubClientMock.Verify(c => c.GetRecentIssuesAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
                Times.Exactly(2));
        }

        [Fact]
        public async Task CheckLinksAsync_PreviewTruncation_MaximumTwoHundredCharacters()
        {
            // Arrange
            var longText = new string('a', 300);
            var links = new List<Link>
            {
                new Link { Id = 1, ChatId = 123, Url = "https://github.com/user/repo", AddedAt = DateTime.UtcNow }
            };

            var gitHubIssues = new List<GitHubIssue>
            {
                new GitHubIssue
                {
                    Number = 1,
                    Title = "Test Issue",
                    Body = longText,
                    User = new GitHubUser { Login = "testuser" },
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                }
            };

            _linkRepositoryMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(links);
            _gitHubClientMock.Setup(c => c.GetRecentIssuesAsync("user", "repo", CancellationToken.None))
                .ReturnsAsync(gitHubIssues);

            LinkUpdateMessage? capturedMessage = null;
            _messageSenderMock.Setup(m => m.SendUpdateMessageAsync(
                It.IsAny<long>(),
                It.IsAny<LinkUpdateMessage>(),
                It.IsAny<CancellationToken>()))
                .Callback<long, LinkUpdateMessage, CancellationToken>((cid, msg, ct) => capturedMessage = msg)
                .ReturnsAsync(true);

            var service = new LinkScrapingBatchService(
                _linkRepositoryMock.Object,
                _gitHubClientMock.Object,
                _stackOverflowClientMock.Object,
                _messageSenderMock.Object,
                _grpcClientMock.Object,
                NullLogger<LinkScrapingBatchService>.Instance,
                _configuration);

            // Act
            await service.CheckLinksAsync(CancellationToken.None);

            // Assert
            Assert.NotNull(capturedMessage);
            Assert.True(capturedMessage.Preview.Length <= 203); // 200 + "..."
        }

        [Fact]
        public async Task CheckLinksAsync_NoUpdates_DoesNotSendMessage()
        {
            // Arrange
            var links = new List<Link>
            {
                new Link { Id = 1, ChatId = 123, Url = "https://github.com/user/repo", AddedAt = DateTime.UtcNow }
            };

            _linkRepositoryMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(links);
            _gitHubClientMock.Setup(c => c.GetRecentIssuesAsync("user", "repo", CancellationToken.None))
                .ReturnsAsync(new List<GitHubIssue>());

            var service = new LinkScrapingBatchService(
                _linkRepositoryMock.Object,
                _gitHubClientMock.Object,
                _stackOverflowClientMock.Object,
                _messageSenderMock.Object,
                _grpcClientMock.Object,
                NullLogger<LinkScrapingBatchService>.Instance,
                _configuration);

            // Act
            await service.CheckLinksAsync(CancellationToken.None);

            // Assert
            _messageSenderMock.Verify(
                m => m.SendUpdateMessageAsync(It.IsAny<long>(), It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()),
                Times.Never);
            // UpdateLastCheckedAtAsync should still be called to track that we checked the link
            _linkRepositoryMock.Verify(r => r.UpdateLastCheckedAtAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
