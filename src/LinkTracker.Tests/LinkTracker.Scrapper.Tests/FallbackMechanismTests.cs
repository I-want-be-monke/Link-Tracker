using LinkTracker.Scrapper.Clients.Bot;
using LinkTracker.Scrapper.Services;
using LinkTracker.Scrapper.Services.Grpc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace LinkTracker.Tests.LinkTracker.Scrapper.Tests;

/// <summary>
/// Tests for Fallback mechanism (FR-10)
/// </summary>
public class FallbackMechanismTests
{
    [Fact]
    public async Task TC_5_1_Fallback_GrpcToRest_WhenGrpcFails()
    {
        // Arrange
        var grpcClientMock = new Mock<ILinkUpdateGrpcClient>();
        grpcClientMock
            .Setup(x => x.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("gRPC connection failed"));

        var restClientMock = new Mock<IBotApiClient>();
        restClientMock
            .Setup(x => x.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var kafkaFallbackMock = new Mock<IMessageSender>();
        kafkaFallbackMock
            .Setup(x => x.SendUpdateMessageAsync(It.IsAny<long>(), It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var logger = NullLogger<NotificationService>.Instance;
        var notificationService = new NotificationService(
            grpcClientMock.Object,
            restClientMock.Object,
            kafkaFallbackMock.Object,
            logger);

        // Act
        var result = await notificationService.NotifyLinkUpdateAsync(123, "https://github.com/test/test");

        // Assert
        Assert.True(result);
        grpcClientMock.Verify(x => x.NotifyLinkUpdateAsync(123, "https://github.com/test/test", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        restClientMock.Verify(x => x.NotifyLinkUpdateAsync(123, "https://github.com/test/test", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TC_5_1_Fallback_RestToKafka_WhenRestFails()
    {
        // Arrange
        var grpcClientMock = new Mock<ILinkUpdateGrpcClient>();
        grpcClientMock
            .Setup(x => x.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var restClientMock = new Mock<IBotApiClient>();
        restClientMock
            .Setup(x => x.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("HTTP request failed"));

        var kafkaFallbackMock = new Mock<IMessageSender>();
        kafkaFallbackMock
            .Setup(x => x.SendUpdateMessageAsync(It.IsAny<long>(), It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var logger = NullLogger<NotificationService>.Instance;
        var notificationService = new NotificationService(
            grpcClientMock.Object,
            restClientMock.Object,
            kafkaFallbackMock.Object,
            logger);

        // Act
        var result = await notificationService.NotifyLinkUpdateAsync(123, "https://github.com/test/test");

        // Assert
        Assert.True(result);
        kafkaFallbackMock.Verify(x => x.SendUpdateMessageAsync(123, It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TC_5_1_Fallback_AllMethodsFail_ReturnsError()
    {
        // Arrange
        var grpcClientMock = new Mock<ILinkUpdateGrpcClient>();
        grpcClientMock
            .Setup(x => x.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new Exception("gRPC connection failed"));

        var restClientMock = new Mock<IBotApiClient>();
        restClientMock
            .Setup(x => x.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("HTTP request failed"));

        var kafkaFallbackMock = new Mock<IMessageSender>();
        kafkaFallbackMock
            .Setup(x => x.SendUpdateMessageAsync(It.IsAny<long>(), It.IsAny<LinkUpdateMessage>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var logger = NullLogger<NotificationService>.Instance;
        var notificationService = new NotificationService(
            grpcClientMock.Object,
            restClientMock.Object,
            kafkaFallbackMock.Object,
            logger);

        // Act
        var result = await notificationService.NotifyLinkUpdateAsync(123, "https://github.com/test/test");

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task TC_5_1_Fallback_GrpcSucceeds_NoFallbackAttempt()
    {
        // Arrange
        var grpcClientMock = new Mock<ILinkUpdateGrpcClient>();
        grpcClientMock
            .Setup(x => x.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var restClientMock = new Mock<IBotApiClient>();
        var kafkaFallbackMock = new Mock<IMessageSender>();

        var logger = NullLogger<NotificationService>.Instance;
        var notificationService = new NotificationService(
            grpcClientMock.Object,
            restClientMock.Object,
            kafkaFallbackMock.Object,
            logger);

        // Act
        var result = await notificationService.NotifyLinkUpdateAsync(123, "https://github.com/test/test");

        // Assert
        Assert.True(result);
        grpcClientMock.Verify(x => x.NotifyLinkUpdateAsync(123, "https://github.com/test/test", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        restClientMock.Verify(x => x.NotifyLinkUpdateAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
