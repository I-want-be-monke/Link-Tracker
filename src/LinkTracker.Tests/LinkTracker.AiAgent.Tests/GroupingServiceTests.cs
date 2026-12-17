namespace LinkTracker.AiAgent.Tests;

using LinkTracker.AiAgent.Services;
using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Models;
using Microsoft.Extensions.Options;
using Serilog;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

public class GroupingServiceTests
{
    private readonly GroupingService _service;
    private readonly GroupingSettings _settings;

    public GroupingServiceTests()
    {
        _settings = new GroupingSettings
        {
            Enabled = true,
            WindowMs = 1000,
            MaxBatchSize = 100
        };

        var options = Options.Create(_settings);
        _service = new GroupingService(options, Log.Logger);
    }

    private ProcessedUpdateMessage CreateTestMessage(long chatId, int messageIndex, Priority priority = Priority.Medium)
    {
        return new ProcessedUpdateMessage
        {
            Id = $"msg-{messageIndex}",
            LinkUrl = $"http://example.com/{messageIndex}",
            Title = $"Test Message {messageIndex}",
            OriginalContent = $"Content {messageIndex}",
            Author = "test-author",
            ChatId = chatId,
            UserId = 123,
            Priority = priority,
            WasFiltered = false,
            WasSummarized = false,
            ProcessingMetadata = new ProcessingMetadata
            {
                RawMessageId = $"raw-{messageIndex}",
                ContentLengthBefore = 50,
                ContentLengthAfter = 50
            }
        };
    }

    // TC-2.1: Группировка нескольких обновлений
    [Fact]
    public async Task AddMessageToGroup_WithMultipleMessages_CreatesGroupedMessage()
    {
        // Arrange
        var chatId = 111L;
        var msg1 = CreateTestMessage(chatId, 1, Priority.Low);
        var msg2 = CreateTestMessage(chatId, 2, Priority.High);
        var msg3 = CreateTestMessage(chatId, 3, Priority.Medium);

        var cts = new CancellationTokenSource();

        // Act
        await _service.AddMessageToGroup(msg1, cts.Token);
        await _service.AddMessageToGroup(msg2, cts.Token);
        await _service.AddMessageToGroup(msg3, cts.Token);

        // Wait for the grouping window to expire
        await Task.Delay(_settings.WindowMs + 100);

        var groupedMessage = await _service.TryGetGroupedMessage(chatId, cts.Token);

        // Assert
        Assert.NotNull(groupedMessage);
        Assert.True(groupedMessage.WasGrouped);
        Assert.Equal(Priority.High, groupedMessage.Priority); // Max priority
        Assert.Equal(3, groupedMessage.GroupedMessageIds.Count);
        Assert.Contains("1.", groupedMessage.OriginalContent); // Numbered list
        Assert.Contains("2.", groupedMessage.OriginalContent);
        Assert.Contains("3.", groupedMessage.OriginalContent);
    }

    [Fact]
    public async Task AddMessageToGroup_WithDifferentChatIds_DoesNotMixMessages()
    {
        // Arrange
        var chatId1 = 111L;
        var chatId2 = 222L;
        var msg1 = CreateTestMessage(chatId1, 1);
        var msg2 = CreateTestMessage(chatId2, 2);

        var cts = new CancellationTokenSource();

        // Act
        await _service.AddMessageToGroup(msg1, cts.Token);
        await _service.AddMessageToGroup(msg2, cts.Token);

        // Wait for the grouping window to expire
        await Task.Delay(_settings.WindowMs + 100);

        var grouped1 = await _service.TryGetGroupedMessage(chatId1, cts.Token);
        var grouped2 = await _service.TryGetGroupedMessage(chatId2, cts.Token);

        // Assert
        Assert.NotNull(grouped1);
        Assert.NotNull(grouped2);
        Assert.Single(grouped1.GroupedMessageIds);
        Assert.Single(grouped2.GroupedMessageIds);
        Assert.NotEqual(grouped1.Id, grouped2.Id);
    }

    // TC-2.2: Одиночное обновление
    [Fact]
    public async Task AddMessageToGroup_WithSingleMessage_ReturnsSameMessage()
    {
        // Arrange
        var chatId = 333L;
        var msg = CreateTestMessage(chatId, 1, Priority.High);

        var cts = new CancellationTokenSource();

        // Act
        await _service.AddMessageToGroup(msg, cts.Token);

        // Wait for the grouping window to expire
        await Task.Delay(_settings.WindowMs + 100);

        var result = await _service.TryGetGroupedMessage(chatId, cts.Token);

        // Assert
        Assert.NotNull(result);
        Assert.False(result.WasGrouped);
        Assert.Equal(msg.Priority, result.Priority);
    }

    [Fact]
    public async Task TryGetGroupedMessage_WithinWindow_ReturnsNull()
    {
        // Arrange
        var chatId = 444L;
        var msg1 = CreateTestMessage(chatId, 1);
        var msg2 = CreateTestMessage(chatId, 2);

        var cts = new CancellationTokenSource();

        // Act
        await _service.AddMessageToGroup(msg1, cts.Token);
        await _service.AddMessageToGroup(msg2, cts.Token);

        // Try to get grouped message before window expires
        var result = await _service.TryGetGroupedMessage(chatId, cts.Token);

        // Assert - should be null because window hasn't expired yet
        Assert.Null(result);
    }

    [Fact]
    public async Task AddMessageToGroup_MaxBatchSize_FlushesImmediately()
    {
        // Arrange
        var chatId = 555L;
        var settings = new GroupingSettings
        {
            Enabled = true,
            WindowMs = 30000, // Long window
            MaxBatchSize = 3
        };
        var options = Options.Create(settings);
        var service = new GroupingService(options, Log.Logger);

        var cts = new CancellationTokenSource();

        // Act
        await service.AddMessageToGroup(CreateTestMessage(chatId, 1), cts.Token);
        await service.AddMessageToGroup(CreateTestMessage(chatId, 2), cts.Token);
        await service.AddMessageToGroup(CreateTestMessage(chatId, 3), cts.Token); // This should trigger flush

        // Try to get immediately (should get something because batch size limit was hit)
        var result = await service.TryGetGroupedMessage(chatId, cts.Token);

        // Assert
        Assert.NotNull(result);
        Assert.True(result.WasGrouped);
        Assert.Equal(3, result.GroupedMessageIds.Count);
    }

    [Fact]
    public async Task FlushPendingMessages_RemovesAllBufferedMessages()
    {
        // Arrange
        var chatId1 = 666L;
        var chatId2 = 777L;
        var cts = new CancellationTokenSource();

        await _service.AddMessageToGroup(CreateTestMessage(chatId1, 1), cts.Token);
        await _service.AddMessageToGroup(CreateTestMessage(chatId1, 2), cts.Token);
        await _service.AddMessageToGroup(CreateTestMessage(chatId2, 3), cts.Token);

        // Act
        await _service.FlushPendingMessages(cts.Token);

        // Try to get messages (should be null because they were flushed)
        var result1 = await _service.TryGetGroupedMessage(chatId1, cts.Token);
        var result2 = await _service.TryGetGroupedMessage(chatId2, cts.Token);

        // Assert
        Assert.Null(result1);
        Assert.Null(result2);
    }

    [Fact]
    public async Task AddMessageToGroup_WithHighestPriority_SetsMaxPriority()
    {
        // Arrange
        var chatId = 888L;
        var cts = new CancellationTokenSource();

        await _service.AddMessageToGroup(CreateTestMessage(chatId, 1, Priority.Low), cts.Token);
        await _service.AddMessageToGroup(CreateTestMessage(chatId, 2, Priority.Medium), cts.Token);
        await _service.AddMessageToGroup(CreateTestMessage(chatId, 3, Priority.High), cts.Token);

        // Wait for window to expire
        await Task.Delay(_settings.WindowMs + 100);

        var result = await _service.TryGetGroupedMessage(chatId, cts.Token);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(Priority.High, result.Priority);
    }

    [Fact]
    public async Task GroupingService_WhenDisabled_DoesNotGroup()
    {
        // Arrange
        var settings = new GroupingSettings
        {
            Enabled = false,
            WindowMs = 1000,
            MaxBatchSize = 100
        };
        var options = Options.Create(settings);
        var service = new GroupingService(options, Log.Logger);
        var cts = new CancellationTokenSource();

        // Act
        var msg = CreateTestMessage(111L, 1);
        await service.AddMessageToGroup(msg, cts.Token);
        var result = await service.TryGetGroupedMessage(111L, cts.Token);

        // Assert
        Assert.Null(result);
    }
}
