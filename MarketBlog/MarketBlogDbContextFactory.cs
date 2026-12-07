using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MarketBlog.Infrastructure;

public sealed class MarketBlogDbContextFactory : IDesignTimeDbContextFactory<MarketBlogDbContext>
{
    public MarketBlogDbContext CreateDbContext(string[] args)
    {
        var configuredPath = Environment.GetEnvironmentVariable("MARKETBLOG_DATABASE_PATH");
        var databasePath = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine("App_Data", "marketblog.db")
            : configuredPath);
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);

        var options = new DbContextOptionsBuilder<MarketBlogDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;
        return new MarketBlogDbContext(options);
    }
}
