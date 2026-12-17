using Grpc.Net.Client;
using LinkTracker.Scrapper.Services.Grpc;
using Microsoft.Extensions.Logging.Abstractions;

namespace LinkTracker.Scrapper.Tests.Grpc;

public class GrpcIntegrationTests
{
    [Fact]
    public void LinkUpdateGrpcClient_InitializesWithChannel()
    {
        // Arrange
        var channel = GrpcChannel.ForAddress("https://localhost:7175");

        // Act
        var client = new LinkUpdateGrpcClient(
            channel,
            NullLogger<LinkUpdateGrpcClient>.Instance);

        // Assert
        Assert.NotNull(client);
    }

    [Fact]
    public void LinkUpdateGrpcClient_ThrowsOnNullChannel()
    {
        // Act & Assert
        Assert.Throws<ArgumentNullException>(() =>
            new LinkUpdateGrpcClient(null!, NullLogger<LinkUpdateGrpcClient>.Instance));
    }

    [Fact]
    public async Task LinkUpdateGrpcClient_HandleConnectionError_ReturnsFalseOnNotify()
    {
        // Arrange
        var channel = GrpcChannel.ForAddress("https://localhost:9999"); // Invalid port

        var client = new LinkUpdateGrpcClient(
            channel,
            NullLogger<LinkUpdateGrpcClient>.Instance);

        // Act
        var result = await client.NotifyLinkUpdateAsync(123L, "https://github.com/test/repo");

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task LinkUpdateGrpcClient_HandleConnectionError_ReturnsFalseWithCustomMessage()
    {
        // Arrange
        var channel = GrpcChannel.ForAddress("https://localhost:9999"); // Invalid port

        var client = new LinkUpdateGrpcClient(
            channel,
            NullLogger<LinkUpdateGrpcClient>.Instance);

        // Act
        var result = await client.NotifyLinkUpdateAsync(123L, "https://github.com/test/repo", "Custom message");

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task LinkUpdateGrpcClient_ThrowsOnInvalidChatId()
    {
        // Arrange
        var channel = GrpcChannel.ForAddress("https://localhost:7175");
        var client = new LinkUpdateGrpcClient(
            channel,
            NullLogger<LinkUpdateGrpcClient>.Instance);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.NotifyLinkUpdateAsync(0, "https://github.com/test/repo"));
    }

    [Fact]
    public async Task LinkUpdateGrpcClient_ThrowsOnNullUrl()
    {
        // Arrange
        var channel = GrpcChannel.ForAddress("https://localhost:7175");
        var client = new LinkUpdateGrpcClient(
            channel,
            NullLogger<LinkUpdateGrpcClient>.Instance);

        // Act & Assert
        await Assert.ThrowsAsync<ArgumentException>(() =>
            client.NotifyLinkUpdateAsync(123, null!));
    }
}
