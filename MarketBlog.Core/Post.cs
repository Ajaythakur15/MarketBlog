namespace MarketBlog;

public sealed class Post
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string Content { get; set; } = "";
    public string Author { get; set; } = "";
    public string Category { get; set; } = "";
    public string Excerpt { get; set; } = "";
    public string Slug { get; set; } = "";
    public bool IsPublished { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset PublishedAt { get; set; } = DateTimeOffset.UtcNow;
}
