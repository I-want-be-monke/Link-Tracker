namespace LinkTracker.Messaging.Contracts.Services;

using LinkTracker.Messaging.Contracts.Models;

public interface IFilteringService
{
    bool Filter(RawUpdateMessage message);
}
