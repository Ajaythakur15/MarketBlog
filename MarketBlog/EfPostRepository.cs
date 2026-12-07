using MarketBlog;
using Microsoft.EntityFrameworkCore;

namespace MarketBlog.Infrastructure;

public sealed class EfPostRepository(IDbContextFactory<MarketBlogDbContext> dbFactory) : IPostRepository
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<List<Post>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            return await db.Posts.AsNoTracking().ToListAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAllAsync(IReadOnlyCollection<Post> posts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(posts);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var db = await dbFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Posts.ExecuteDeleteAsync(cancellationToken);
            db.Posts.AddRange(posts);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }
}
