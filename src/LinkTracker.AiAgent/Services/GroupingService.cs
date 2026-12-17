namespace LinkTracker.AiAgent.Services;

using LinkTracker.Messaging.Contracts.Configuration;
using LinkTracker.Messaging.Contracts.Models;
using LinkTracker.Messaging.Contracts.Services;
using Microsoft.Extensions.Options;
using Serilog;
using System.Collections.Concurrent;

public class GroupingService : IGroupingService, IDisposable
{
    private readonly GroupingSettings _settings;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<long, GroupedMessageBuffer> _buffers;
    private readonly ConcurrentDictionary<long, ProcessedUpdateMessage> _readyMessages;
    private readonly Timer _flushTimer;

    private class GroupedMessageBuffer
    {
        public DateTime CreatedAt { get; set; }
        public List<ProcessedUpdateMessage> Messages { get; set; } = new();
        public Priority MaxPriority { get; set; }
    }

    public GroupingService(IOptions<GroupingSettings> options, ILogger logger)
    {
        _settings = options.Value;
        _logger = logger;
        _buffers = new ConcurrentDictionary<long, GroupedMessageBuffer>();
        _readyMessages = new ConcurrentDictionary<long, ProcessedUpdateMessage>();

        // Start a timer to periodically flush expired buffers
        _flushTimer = new Timer(FlushExpiredBuffers, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    public Task<ProcessedUpdateMessage?> TryGetGroupedMessage(long chatId, CancellationToken cancellationToken)
    {
        if (!_settings.Enabled)
        {
            return Task.FromResult<ProcessedUpdateMessage?>(null);
        }

        // First, check if there's a ready message
        if (_readyMessages.TryRemove(chatId, out var readyMessage))
        {
            return Task.FromResult<ProcessedUpdateMessage?>(readyMessage);
        }

        if (!_buffers.TryGetValue(chatId, out var buffer))
        {
            return Task.FromResult<ProcessedUpdateMessage?>(null);
        }

        var now = DateTime.UtcNow;
        var elapsedMs = (now - buffer.CreatedAt).TotalMilliseconds;

        // If the buffer is still within the window, return null (wait for more messages)
        if (elapsedMs < _settings.WindowMs)
        {
            return Task.FromResult<ProcessedUpdateMessage?>(null);
        }

        // Buffer has exceeded the window, flush it
        if (_buffers.TryRemove(chatId, out var expiredBuffer))
        {
            var grouped = CreateGroupedMessage(chatId, expiredBuffer);
            _logger.Information("Flushed grouped message for chatId {ChatId} with {Count} messages",
                chatId, expiredBuffer.Messages.Count);
            return Task.FromResult<ProcessedUpdateMessage?>(grouped);
        }

        return Task.FromResult<ProcessedUpdateMessage?>(null);
    }

    public Task AddMessageToGroup(ProcessedUpdateMessage message, CancellationToken cancellationToken)
    {
        if (!_settings.Enabled)
        {
            return Task.CompletedTask;
        }

        var chatId = message.ChatId;
        var buffer = _buffers.GetOrAdd(chatId, _ => new GroupedMessageBuffer { CreatedAt = DateTime.UtcNow });

        // Update max priority
        if (message.Priority > buffer.MaxPriority)
        {
            buffer.MaxPriority = message.Priority;
        }

        // Add message to buffer
        buffer.Messages.Add(message);

        // If buffer exceeds max batch size, flush immediately
        if (buffer.Messages.Count >= _settings.MaxBatchSize)
        {
            if (_buffers.TryRemove(chatId, out var fullBuffer))
            {
                var grouped = CreateGroupedMessage(chatId, fullBuffer);
                _readyMessages.TryAdd(chatId, grouped);
                _logger.Information("Flushed grouped message for chatId {ChatId} due to batch size limit",
                    chatId);
            }
        }

        _logger.Debug("Added message to group for chatId {ChatId}. Buffer size: {Size}",
            chatId, buffer.Messages.Count);

        return Task.CompletedTask;
    }

    public Task FlushPendingMessages(CancellationToken cancellationToken)
    {
        if (!_settings.Enabled)
        {
            return Task.CompletedTask;
        }

        var chatIds = _buffers.Keys.ToList();
        foreach (var chatId in chatIds)
        {
            if (_buffers.TryRemove(chatId, out var buffer))
            {
                var grouped = CreateGroupedMessage(chatId, buffer);
                _logger.Information("Flushed pending grouped message for chatId {ChatId}",
                    chatId);
            }
        }

        return Task.CompletedTask;
    }

    private ProcessedUpdateMessage CreateGroupedMessage(long chatId, GroupedMessageBuffer buffer)
    {
        if (buffer.Messages.Count == 1)
        {
            // Single message, return as-is without marking as grouped, but set GroupedMessageIds
            var single = buffer.Messages[0];
            single.Priority = buffer.MaxPriority;
            single.GroupedMessageIds = new List<string> { single.Id };
            return single;
        }

        // Multiple messages, create a grouped message
        var descriptions = buffer.Messages
            .Select((msg, idx) => $"{idx + 1}. {msg.OriginalContent ?? msg.SummarizedContent ?? msg.Title}")
            .ToList();

        var groupedContent = string.Join("\n", descriptions);

        var groupedMessage = new ProcessedUpdateMessage
        {
            Id = Guid.NewGuid().ToString(),
            LinkUrl = buffer.Messages[0].LinkUrl,
            Title = $"Grouped Updates ({buffer.Messages.Count} items)",
            OriginalContent = groupedContent,
            SummarizedContent = null,
            Author = "grouped",
            ChatId = chatId,
            UserId = buffer.Messages[0].UserId,
            UpdatedAt = DateTime.UtcNow,
            Source = buffer.Messages[0].Source,
            Priority = buffer.MaxPriority,
            WasFiltered = false,
            WasSummarized = false,
            WasGrouped = true,
            GroupedMessageIds = buffer.Messages.Select(m => m.Id).ToList(),
            Metadata = buffer.Messages[0].Metadata,
            ProcessingMetadata = new ProcessingMetadata
            {
                RawMessageId = string.Join(",", buffer.Messages.Select(m => m.ProcessingMetadata.RawMessageId)),
                ProcessedAt = DateTime.UtcNow,
                ProcessedBy = "ai-agent-grouping",
                ContentLengthBefore = buffer.Messages.Sum(m => m.ProcessingMetadata.ContentLengthBefore),
                ContentLengthAfter = groupedContent.Length
            }
        };

        return groupedMessage;
    }

    private void FlushExpiredBuffers(object? state)
    {
        try
        {
            var now = DateTime.UtcNow;
            var expiredChatIds = _buffers
                .Where(kvp => (now - kvp.Value.CreatedAt).TotalMilliseconds >= _settings.WindowMs)
                .Select(kvp => kvp.Key)
                .ToList();

            foreach (var chatId in expiredChatIds)
            {
                if (_buffers.TryRemove(chatId, out var buffer))
                {
                    var grouped = CreateGroupedMessage(chatId, buffer);
                    _readyMessages.TryAdd(chatId, grouped);
                    _logger.Debug("Auto-flushed expired buffer for chatId {ChatId} with {Count} messages",
                        chatId, buffer.Messages.Count);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error flushing expired buffers");
        }
    }

    public void Dispose()
    {
        _flushTimer?.Dispose();
    }
}
