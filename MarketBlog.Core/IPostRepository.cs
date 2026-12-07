namespace MarketBlog;

/// <summary>
/// Persistence boundary for blog posts. The current adapter uses JSON files;
/// a future database adapter can implement this interface without changing routes.
/// </summary>
public interface IPostRepository
{
    Task<List<Post>> GetAllAsync(CancellationToken cancellationToken = default);

    Task SaveAllAsync(IReadOnlyCollection<Post> posts, CancellationToken cancellationToken = default);
}
