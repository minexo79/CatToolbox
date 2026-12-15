using System.Text.Json;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Riserbot;
using CatToolBox.Infrastructure.Apify;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Infrastructure.Riserbot;

/// <summary>
/// riserbot\launcher.json, the same format as riserbot-desktop: [{"id","name","icon","path","args"}].
/// Invalid entries are skipped when reading; an unreadable file is copied aside (see <see cref="JsonFile"/>) and not overwritten
/// unless the copy succeeded. Save() is all-or-nothing.
/// </summary>
public sealed class LauncherStore : ILauncherStore
{
    private sealed record Row(string? Id, string? Name, string? Icon, string? Path, string[]? Args);

    private readonly string _file;
    private readonly TimeProvider _clock;
    private readonly ILogger<LauncherStore> _logger;
    private readonly bool _canWrite;
    private IReadOnlyList<LauncherApp> _apps;

    public LauncherStore(IAppPaths paths, TimeProvider clock, ILogger<LauncherStore> logger)
    {
        _file = Path.Combine(paths.RiserbotDirectory, "launcher.json");
        _clock = clock;
        _logger = logger;
        var rows = JsonFile.Read<Row[]>(_file, clock, logger, out _canWrite);
        _apps = Clean(rows);
    }

    public IReadOnlyList<LauncherApp> Apps => _apps;
    public event EventHandler? Changed;

    public bool Save(IReadOnlyList<LauncherApp> apps)
    {
        if (!LauncherApp.IsValidList(apps) || !_canWrite)
            return false;
        var rows = apps.Select(a => new Row(a.Id, a.Name, a.Icon, a.Path, a.Args?.ToArray() ?? []));
        if (!JsonFile.Write(_file, rows.ToArray(), _logger))
            return false;
        _apps = [.. apps];
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public int ImportFrom(string path)
    {
        var imported = Clean(JsonFile.Read<Row[]>(path, _clock, _logger, out _));
        var merged = _apps.ToList();
        var added = 0;
        foreach (var app in imported)
        {
            if (merged.Count >= LauncherApp.MaxApps)
                break;
            if (merged.Any(a => a.Id == app.Id))
                continue;
            merged.Add(app);
            added++;
        }
        return added > 0 && Save(merged) ? added : 0;
    }

    private static IReadOnlyList<LauncherApp> Clean(Row[]? rows)
    {
        var list = new List<LauncherApp>();
        foreach (var r in rows ?? [])
        {
            var app = new LauncherApp(r.Id ?? "", r.Name ?? "", r.Icon ?? "", r.Path ?? "", r.Args);
            if (app.IsValid && list.Count < LauncherApp.MaxApps && list.All(a => a.Id != app.Id))
                list.Add(app);
        }
        return list;
    }
}
