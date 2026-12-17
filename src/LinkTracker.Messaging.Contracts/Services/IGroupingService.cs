namespace LinkTracker.Messaging.Contracts.Services;

using LinkTracker.Messaging.Contracts.Models;

public interface IGroupingService
{
    Task<ProcessedUpdateMessage?> TryGetGroupedMessage(long chatId, CancellationToken cancellationToken);
    Task AddMessageToGroup(ProcessedUpdateMessage message, CancellationToken cancellationToken);
    Task FlushPendingMessages(CancellationToken cancellationToken);
}
