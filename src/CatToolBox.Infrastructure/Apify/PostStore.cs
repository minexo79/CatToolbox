using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Apify;

/// <summary>apify\store.json: the ids already seen and the matching posts (newest first, at most <see cref="MaxMatches"/>).</summary>
public sealed class PostStore : IPostStore
{
    public const int MaxMatches = 500;

    private sealed record StoreData
    {
        public List<string?>? Seen { get; init; }
        public List<ApifyPost?>? Matches { get; init; }
    }

    private readonly ILogger<PostStore> _logger;
    private readonly string _path;
    private readonly bool _canWrite;
    private readonly HashSet<string> _seen;
    private readonly List<ApifyPost> _matches;
    private readonly Lock _lock = new();

    public PostStore(IAppPaths paths, TimeProvider clock, ILogger<PostStore> logger)
    {
        _logger = logger;
        _path = Path.Combine(paths.ApifyDirectory, "store.json");
        var data = JsonFile.Read<StoreData>(_path, clock, logger, out _canWrite);
        _seen = new HashSet<string>((data?.Seen ?? []).OfType<string>(), StringComparer.Ordinal);
        _matches = [.. (data?.Matches ?? []).OfType<ApifyPost>()
            .Select(p => p with { Id = p.Id ?? "", Owner = p.Owner ?? "", Caption = p.Caption ?? "" })];
    }

    public bool IsEmpty { get { lock (_lock) return _seen.Count == 0; } }

    public IReadOnlyList<ApifyPost> Matches { get { lock (_lock) return [.. _matches]; } }

    public bool MarkSeen(string id) { lock (_lock) return _seen.Add(id); }

    public void AddMatch(ApifyPost post)
    {
        lock (_lock)
        {
            _matches.Insert(0, post);
            if (_matches.Count > MaxMatches)
                _matches.RemoveRange(MaxMatches, _matches.Count - MaxMatches);
        }
    }

    public void ClearMatches() { lock (_lock) _matches.Clear(); }

    public void ClearSeen() { lock (_lock) _seen.Clear(); }

    public void Save()
    {
        lock (_lock)
        {
            if (_canWrite)
                JsonFile.Write(_path, new StoreData { Seen = [.. _seen], Matches = [.. _matches] }, _logger);
        }
    }
}
