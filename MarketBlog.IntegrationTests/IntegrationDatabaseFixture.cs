using MarketBlog.Infrastructure;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace MarketBlog.IntegrationTests;

[SetUpFixture]
public sealed class IntegrationDatabaseFixture
{
    private static readonly string TestRoot = Path.Combine(
        Path.GetTempPath(), "MarketBlogIntegrationTests", Guid.NewGuid().ToString("N"));

    public static string DataDirectory { get; } = Path.Combine(TestRoot, "data");
    public static string DatabasePath { get; } = Path.Combine(TestRoot, "marketblog-tests.db");

    [OneTimeSetUp]
    public async Task InitializeDatabaseOnceForThisTestProject()
    {
        Directory.CreateDirectory(DataDirectory);
        await using var db = CreateContext();
        await db.Database.MigrateAsync();
    }

    [OneTimeTearDown]
    public void RemoveTemporaryDatabase()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(TestRoot)) Directory.Delete(TestRoot, recursive: true);
    }

    public static async Task ResetPostsAsync()
    {
        await using var db = CreateContext();
        await db.Posts.ExecuteDeleteAsync();
    }

    public static async Task<List<MarketBlog.Post>> ReadPostsAsync()
    {
        await using var db = CreateContext();
        return await db.Posts.AsNoTracking().ToListAsync();
    }

    private static MarketBlogDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<MarketBlogDbContext>()
            .UseSqlite($"Data Source={DatabasePath}")
            .Options;
        return new MarketBlogDbContext(options);
    }
}
