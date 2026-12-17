namespace LinkTracker.Bot.Repositories
{
    public interface ITagRepository
    {
        Task AddAsync(string tagName, CancellationToken cancellationToken = default);
        Task<bool> RemoveAsync(string tagName, CancellationToken cancellationToken = default);
        Task<List<string>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<bool> ExistsAsync(string tagName, CancellationToken cancellationToken = default);
    }
}
