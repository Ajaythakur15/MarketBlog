using MarketBlog;
using Microsoft.EntityFrameworkCore;

namespace MarketBlog.Infrastructure;

public sealed class MarketBlogDbContext(DbContextOptions<MarketBlogDbContext> options) : DbContext(options)
{
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<DatabaseImportMarker> ImportMarkers => Set<DatabaseImportMarker>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var post = modelBuilder.Entity<Post>();
        post.HasKey(item => item.Id);
        post.Property(item => item.Id).ValueGeneratedNever();
        post.Property(item => item.Title).HasMaxLength(120).IsRequired();
        post.Property(item => item.Content).HasMaxLength(50000).IsRequired();
        post.Property(item => item.Author).HasMaxLength(60).IsRequired();
        post.Property(item => item.Category).HasMaxLength(40).IsRequired();
        post.Property(item => item.Excerpt).HasMaxLength(220).IsRequired();
        post.Property(item => item.Slug).HasMaxLength(180).IsRequired();
        post.HasIndex(item => item.Slug);
        post.HasIndex(item => new { item.IsPublished, item.PublishedAt });

        var marker = modelBuilder.Entity<DatabaseImportMarker>();
        marker.HasKey(item => item.Key);
        marker.Property(item => item.Key).HasMaxLength(100);
    }
}

public sealed class DatabaseImportMarker
{
    public string Key { get; set; } = "";
    public DateTimeOffset CompletedAt { get; set; }
}
