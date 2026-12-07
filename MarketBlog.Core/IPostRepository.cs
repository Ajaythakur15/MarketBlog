namespace MarketBlog;

/// <summary>
/// Persistence boundary for blog posts. The current adapter uses SQLite;
/// alternative database providers can implement this interface without changing routes.
/// </summary>
public interface IPostRepository
{
    Task<List<Post>> GetAllAsync(CancellationToken cancellationToken = default);

    Task SaveAllAsync(IReadOnlyCollection<Post> posts, CancellationToken cancellationToken = default);
}
