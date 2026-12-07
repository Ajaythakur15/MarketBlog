using System.Text.Json;
using MarketBlog;

namespace MarketBlog.Infrastructure;

/// <summary>
/// File-backed implementation used by the current app. Replace this adapter
/// with a database-backed implementation when a database is introduced.
/// </summary>
public sealed class JsonPostRepository : IPostRepository
{
    private readonly string _dataFile;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

    public JsonPostRepository(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        Directory.CreateDirectory(dataDirectory);
        _dataFile = Path.Combine(dataDirectory, "posts.json");
    }

    public async Task<List<Post>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_dataFile)) return [];

            var json = await File.ReadAllTextAsync(_dataFile, cancellationToken);
            return JsonSerializer.Deserialize<List<Post>>(json) ?? [];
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
            var temporaryFile = _dataFile + ".tmp";
            await using (var stream = File.Create(temporaryFile))
            {
                await JsonSerializer.SerializeAsync(stream, posts, _jsonOptions, cancellationToken);
            }

            File.Move(temporaryFile, _dataFile, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }
}
