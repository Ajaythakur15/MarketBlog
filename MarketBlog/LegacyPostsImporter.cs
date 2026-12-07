using System.Text.Json;
using MarketBlog;
using Microsoft.EntityFrameworkCore;

namespace MarketBlog.Infrastructure;

public static class LegacyPostsImporter
{
    private const string ImportMarkerKey = "legacy-posts-json-v1";

    public static async Task ImportIfNeededAsync(
        MarketBlogDbContext db,
        string legacyFilePath,
        CancellationToken cancellationToken = default)
    {
        if (await db.ImportMarkers.AnyAsync(marker => marker.Key == ImportMarkerKey, cancellationToken))
            return;

        if (File.Exists(legacyFilePath))
        {
            var json = await File.ReadAllTextAsync(legacyFilePath, cancellationToken);
            var legacyPosts = JsonSerializer.Deserialize<List<Post>>(json) ?? [];
            if (legacyPosts.Count > 0 && !await db.Posts.AnyAsync(cancellationToken))
                db.Posts.AddRange(legacyPosts);
        }

        db.ImportMarkers.Add(new DatabaseImportMarker
        {
            Key = ImportMarkerKey,
            CompletedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
