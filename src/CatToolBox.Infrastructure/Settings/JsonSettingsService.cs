using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.Infrastructure.Settings;

/// <summary>
/// Reads/writes Documents\CatToolBox\settings.json: every setting of the app, the post-alert ones included.
///
/// Flow:
///   load   : file missing → defaults, and the defaults are written out at once so the file is always there to see;
///            file unreadable/corrupt → copy it to settings.json.corrupt-&lt;time&gt;, use defaults, keep running;
///            if it cannot even be copied, it is left as it is and nothing is saved until the next start (see JsonFile).
///   update : normalise (clamp ranges) → publish new <see cref="Current"/> → write to a temp file → atomically
///            replace settings.json → raise <see cref="Changed"/>. A write that fails (folder missing/locked/read-only)
///            is logged and swallowed: the new settings stay in memory, the app keeps working.
/// Every setting change is saved right away (the settings page has no Save button).
///
/// Flowchart, load (constructor):
///
///   settings.json exists? -- no --> defaults --> write them out now
///     | yes
///     v
///   parses OK? -- no --> copy to settings.json.corrupt-&lt;time&gt; --> defaults (copy failed: never overwrite)
///     | yes
///     v
///   Normalize() --> Current
///
/// Flowchart, update:
///
///   Update(settings)
///     |
///     v
///   Normalize() --> Current = new
///     |
///     v
///   write settings.json.tmp, then atomic move onto settings.json
///     |-- IO error --> log warning only (new values stay in memory)
///     |
///     v
///   raise Changed
///
/// 設定檔：不存在 → 預設並立即寫出檔案；損毀 → 另存壞檔並回退預設；寫入採「暫存檔 + 原子取代」；寫入失敗只記錄，不中斷程式。
/// </summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // keywords stay readable in the file
    };

    private readonly IAppPaths _paths;
    private readonly ILogger<JsonSettingsService> _logger;
    private readonly object _lock = new();
    private readonly bool _canWrite;

    public JsonSettingsService(IAppPaths paths, TimeProvider clock, ILogger<JsonSettingsService> logger)
    {
        _paths = paths;
        _logger = logger;
        var loaded = JsonFile.Read<AppSettings>(paths.SettingsPath, clock, logger, out _canWrite);
        Current = (loaded ?? new AppSettings()).Normalize();
        if (loaded is null)
            Write(Current);   // first start (or after a corrupt file): leave a valid settings.json with the defaults
    }

    public AppSettings Current { get; private set; }

    public event EventHandler? Changed;

    public void Update(AppSettings settings)
    {
        lock (_lock)
        {
            Current = settings.Normalize();
            Write(Current);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    // JsonFile gives the temp file + atomic replace, and the rule that a file which could not be kept is not replaced.
    private void Write(AppSettings settings)
    {
        if (_canWrite && JsonFile.WriteText(_paths.SettingsPath, JsonSerializer.Serialize(settings, Json), _logger))
            _logger.LogInformation("Settings saved to {Path}", _paths.SettingsPath);
    }
}
