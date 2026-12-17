using LinkTracker.Scrapper.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Moq.Protected;
using System.Net;

namespace LinkTracker.Tests.LinkTracker.Scrapper.Tests
{
    /// <summary>
    /// Тесты для HttpMessageSender
    /// </summary>
    public class HttpMessageSenderTests
    {
        private HttpMessageSender CreateSender(HttpResponseMessage responseMessage)
        {
            var handlerMock = new Mock<HttpMessageHandler>();
            handlerMock
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(responseMessage);

            var httpClient = new HttpClient(handlerMock.Object);
            httpClient.BaseAddress = new Uri("http://localhost:5000");

            return new HttpMessageSender(httpClient, NullLogger<HttpMessageSender>.Instance);
        }

        [Fact]
        public async Task SendUpdateMessageAsync_WithValidMessage_ReturnsTrue()
        {
            // Arrange
            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK);
            var sender = CreateSender(responseMessage);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/user/repo",
                UpdateType = "GitHub Issue",
                Title = "Test Issue",
                Author = "testuser",
                CreatedAt = DateTime.UtcNow,
                Preview = "This is a test"
            };

            // Act
            var result = await sender.SendUpdateMessageAsync(123, message, CancellationToken.None);

            // Assert
            Assert.True(result);
        }

        [Fact]
        public async Task SendUpdateMessageAsync_WithServerError_ReturnsFalse()
        {
            // Arrange
            var responseMessage = new HttpResponseMessage(HttpStatusCode.InternalServerError);
            var sender = CreateSender(responseMessage);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/user/repo",
                UpdateType = "GitHub Issue",
                Title = "Test Issue",
                Author = "testuser",
                CreatedAt = DateTime.UtcNow,
                Preview = "This is a test"
            };

            // Act
            var result = await sender.SendUpdateMessageAsync(123, message, CancellationToken.None);

            // Assert
            Assert.False(result);
        }

        [Fact]
        public async Task SendUpdateMessageAsync_WithException_ReturnsFalse()
        {
            // Arrange
            var handlerMock = new Mock<HttpMessageHandler>();
            handlerMock
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.IsAny<HttpRequestMessage>(),
                    ItExpr.IsAny<CancellationToken>())
                .ThrowsAsync(new HttpRequestException("Network error"));

            var httpClient = new HttpClient(handlerMock.Object);
            httpClient.BaseAddress = new Uri("http://localhost:5000");

            var sender = new HttpMessageSender(httpClient, NullLogger<HttpMessageSender>.Instance);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/user/repo",
                UpdateType = "GitHub Issue",
                Title = "Test Issue",
                Author = "testuser",
                CreatedAt = DateTime.UtcNow,
                Preview = "This is a test"
            };

            // Act
            var result = await sender.SendUpdateMessageAsync(123, message, CancellationToken.None);

            // Assert
            Assert.False(result);
        }

        [Fact]
        public async Task SendUpdateMessageAsync_WithInvalidChatId_ThrowsArgumentOutOfRangeException()
        {
            // Arrange
            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK);
            var sender = CreateSender(responseMessage);

            var message = new LinkUpdateMessage
            {
                Url = "https://github.com/user/repo",
                UpdateType = "GitHub Issue",
                Title = "Test Issue",
                Author = "testuser",
                CreatedAt = DateTime.UtcNow,
                Preview = "This is a test"
            };

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => sender.SendUpdateMessageAsync(0, message, CancellationToken.None));
        }

        [Fact]
        public async Task SendUpdateMessageAsync_WithNullMessage_ThrowsArgumentNullException()
        {
            // Arrange
            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK);
            var sender = CreateSender(responseMessage);

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentNullException>(
                () => sender.SendUpdateMessageAsync(123, null!, CancellationToken.None));
        }

        [Fact]
        public async Task SendUpdateMessageAsync_WithEmptyUrl_ThrowsArgumentException()
        {
            // Arrange
            var responseMessage = new HttpResponseMessage(HttpStatusCode.OK);
            var sender = CreateSender(responseMessage);

            var message = new LinkUpdateMessage
            {
                Url = string.Empty,
                UpdateType = "GitHub Issue",
                Title = "Test Issue",
                Author = "testuser",
                CreatedAt = DateTime.UtcNow,
                Preview = "This is a test"
            };

            // Act & Assert
            await Assert.ThrowsAsync<ArgumentException>(
                () => sender.SendUpdateMessageAsync(123, message, CancellationToken.None));
        }
    }
}
