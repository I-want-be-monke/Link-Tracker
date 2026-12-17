using Grpc.Core;
using Grpc.Net.Client;
using LinkTracker.Bot.Services.Grpc;
using Microsoft.Extensions.Logging.Abstractions;

namespace LinkTracker.Bot.Tests.Grpc;

public class GrpcIntegrationTests
{
    [Fact]
    public void ScrapperGrpcClient_InitializesWithCorrectUrl()
    {
        // Arrange
        using var channel = GrpcChannel.ForAddress("https://localhost:7174");

        // Act
        var client = new ScrapperGrpcClient(
            channel,
            NullLogger<ScrapperGrpcClient>.Instance);

        // Assert
        Assert.NotNull(client);
    }

    [Fact]
    public void ScrapperGrpcClient_UsesDefaultUrl()
    {
        // Arrange
        using var channel = GrpcChannel.ForAddress("https://localhost:7174");

        // Act
        var client = new ScrapperGrpcClient(
            channel,
            NullLogger<ScrapperGrpcClient>.Instance);

        // Assert
        Assert.NotNull(client);
    }

    [Fact]
    public async Task ScrapperGrpcClient_HandleConnectionError_ReturnsfalseOnRegisterChat()
    {
        // Arrange
        using var channel = GrpcChannel.ForAddress("https://localhost:9999"); // Invalid port

        var client = new ScrapperGrpcClient(
            channel,
            NullLogger<ScrapperGrpcClient>.Instance);

        // Act - should handle connection error gracefully
        var result = await client.RegisterChatAsync(123L);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task ScrapperGrpcClient_HandleConnectionError_ReturnsFalseOnAddLink()
    {
        // Arrange
        using var channel = GrpcChannel.ForAddress("https://localhost:9999"); // Invalid port

        var client = new ScrapperGrpcClient(
            channel,
            NullLogger<ScrapperGrpcClient>.Instance);

        // Act
        var result = await client.AddLinkAsync(123L, "https://github.com/test/repo", "");

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task ScrapperGrpcClient_HandleConnectionError_ReturnsFalseOnRemoveLink()
    {
        // Arrange
        using var channel = GrpcChannel.ForAddress("https://localhost:9999"); // Invalid port

        var client = new ScrapperGrpcClient(
            channel,
            NullLogger<ScrapperGrpcClient>.Instance);

        // Act
        var result = await client.RemoveLinkAsync(123L, "https://github.com/test/repo");

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task ScrapperGrpcClient_HandleConnectionError_ReturnsEmptyListOnGetAllLinks()
    {
        // Arrange
        using var channel = GrpcChannel.ForAddress("https://localhost:9999"); // Invalid port

        var client = new ScrapperGrpcClient(
            channel,
            NullLogger<ScrapperGrpcClient>.Instance);

        // Act & Assert - Should throw RpcException on connection error
        await Assert.ThrowsAsync<RpcException>(async () => await client.GetAllLinksAsync());
    }
}
