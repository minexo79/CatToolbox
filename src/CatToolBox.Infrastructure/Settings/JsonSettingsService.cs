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
///            file unreadable/corrupt → copy it to settings.json.corrupt-&lt;time&gt;, use defaults, keep running.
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
///   parses OK? -- no --> copy to settings.json.corrupt-&lt;time&gt; --> defaults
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
    private readonly TimeProvider _clock;
    private readonly ILogger<JsonSettingsService> _logger;
    private readonly object _lock = new();

    public JsonSettingsService(IAppPaths paths, TimeProvider clock, ILogger<JsonSettingsService> logger)
    {
        _paths = paths;
        _clock = clock;
        _logger = logger;
        Current = Load(out var usedDefaults);
        if (usedDefaults)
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

    // Temp file + atomic replace, so a crash or power loss never leaves a half-written settings.json.
    private void Write(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(_paths.Root);
            var temp = _paths.SettingsPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Json));
            File.Move(temp, _paths.SettingsPath, overwrite: true);
            _logger.LogInformation("Settings saved to {Path}", _paths.SettingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Settings could not be saved to {Path}; keeping them in memory", _paths.SettingsPath);
        }
    }

    private AppSettings Load(out bool usedDefaults)
    {
        usedDefaults = false;
        if (!File.Exists(_paths.SettingsPath))
        {
            usedDefaults = true;
            return new AppSettings();
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_paths.SettingsPath), Json);
            return (loaded ?? new AppSettings()).Normalize();
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            var bad = $"{_paths.SettingsPath}.corrupt-{_clock.GetUtcNow():yyyyMMddHHmmss}";
            try { File.Copy(_paths.SettingsPath, bad, overwrite: true); } catch (IOException) { /* best effort */ }
            _logger.LogWarning(ex, "settings.json was unreadable; defaults are used (copy kept at {Copy})", bad);
            usedDefaults = true;
            return new AppSettings();
        }
    }
}
