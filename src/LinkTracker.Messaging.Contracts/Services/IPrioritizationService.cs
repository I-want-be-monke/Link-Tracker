namespace LinkTracker.Messaging.Contracts.Services;

using LinkTracker.Messaging.Contracts.Models;

public interface IPrioritizationService
{
    Priority CalculatePriority(string? content);
}
