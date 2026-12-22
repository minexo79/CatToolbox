using System.Text;
using System.Text.Json.Nodes;
using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// Handles what riserbotd sends and reports levels and the launcher catalog:
///   Online            → send levels and launcher.catalog (info is sent by the client)
///   Poll() (each 1 s) → levels changed → send levels
///   launcher changed  → send launcher.catalog (the oldest entries first if it would exceed 4096 bytes)
///   volume / brightness / mic / micMute / keys / power → check the arguments, act, report levels at once
///   media.control     → playPause / next / previous on the current player (the new state goes out as media.now)
///   app.launch        → unknown_id / not_found / spawn_failed / ok → app.launch.result
/// A message with an unknown type or bad arguments is ignored (and logged). Messages are only handled while Online.
/// </summary>
public sealed class AgentController
{
    private readonly AgentClient _client;
    private readonly IPcControl _control;
    private readonly ILauncherStore _launcher;
    private readonly IAppLauncher _appLauncher;
    private readonly IMediaControl _media;
    private readonly ILogger _log;
    private Levels? _last;

    public AgentController(AgentClient client, IPcControl control, ILauncherStore launcher, IAppLauncher appLauncher, IMediaControl media, ILogger<AgentController> log)
    {
        _client = client;
        _control = control;
        _launcher = launcher;
        _appLauncher = appLauncher;
        _media = media;
        _log = log;
        client.StateChanged += (_, _) => { if (client.State == AgentState.Online) { _last = null; SendLevels(); SendCatalog(); } };
        client.MessageReceived += OnMessage;
        client.ErrorReceived += code => _log.LogWarning("RiserBot: the Pi answered with error {Code}", code);
        launcher.Changed += (_, _) => SendCatalog();
    }

    public void Poll() => SendLevels();

    private void SendLevels()
    {
        if (_client.State != AgentState.Online)
            return;
        var now = _control.Levels();
        if (now == _last)
            return;
        _last = now;
        _client.Send(AgentMessages.LevelsMessage(now));
    }

    private void SendCatalog()
    {
        if (_client.State != AgentState.Online)
            return;
        var apps = _launcher.Apps.ToList();
        var message = AgentMessages.Catalog(apps);
        while (apps.Count > 0 && Encoding.UTF8.GetByteCount(WireJson.ToWire(message)) > AgentMessages.MaxBytes)
        {
            apps.RemoveAt(apps.Count - 1);
            message = AgentMessages.Catalog(apps);
        }
        if (apps.Count < _launcher.Apps.Count)
            _log.LogWarning("RiserBot: the launcher list is too long for one message; only the first {Count} entries are sent", apps.Count);
        var queued = _client.Send(message);
        _log.LogInformation("RiserBot: launcher.catalog with {Count} app(s) {Result}", apps.Count, queued ? "queued" : "NOT queued");
    }

    internal void OnMessage(JsonObject msg)
    {
        if (_client.State != AgentState.Online)
            return;
        var type = (string?)msg["type"];
        switch (type)
        {
            case "volume" when Percent(msg["value"]) is { } v: _control.SetVolume(v); break;
            case "brightness" when Percent(msg["value"]) is { } v: _control.SetBrightness(v); break;
            case "mic" when Percent(msg["value"]) is { } v: _control.SetMic(v); break;
            case "micMute" when msg["muted"] is JsonValue m && m.TryGetValue<bool>(out var muted): _control.SetMicMuted(muted); break;
            case "keys" when KeyCombo.TryParse(Text(msg["keys"]), out var keys): _control.SendKeys(keys); break;
            case "power" when PowerOf(Text(msg["action"])) is { } action:
                _log.LogInformation("RiserBot: power action from the Pi: {Action}", action);
                _control.Power(action);
                break;
            case "media.control" when MediaActionOf(Text(msg["action"])) is { } media:
                _ = ControlMediaAsync(media);
                return;
            case "app.launch":
                Launch(Text(msg["id"]) ?? "");
                return;
            default:
                _log.LogWarning("RiserBot: ignored a message of type {Type}", type);
                return;
        }
        SendLevels();
    }

    private void Launch(string id)
    {
        var app = _launcher.Apps.FirstOrDefault(a => a.Id == id);
        var error = app is null ? "unknown_id"
            : !_appLauncher.Exists(app.Path) ? "not_found"
            : !_appLauncher.Open(app.Path, app.Args ?? []) ? "spawn_failed"
            : null;
        _client.Send(AgentMessages.LaunchResult(id, error));
    }

    private async Task ControlMediaAsync(MediaAction action)
    {
        try
        {
            if (!await _media.ControlAsync(action))
                _log.LogWarning("RiserBot: no player took the media action {Action}", action);
        }
        catch (Exception ex)
        {
            _log.LogWarning("RiserBot: the media action {Action} failed ({Error})", action, ex.GetType().Name);
        }
    }

    private static MediaAction? MediaActionOf(string? name) => name switch
    {
        "playPause" => MediaAction.PlayPause, "next" => MediaAction.Next, "previous" => MediaAction.Previous, _ => null,
    };

    private static PowerAction? PowerOf(string? name) => name switch
    {
        "shutdown" => PowerAction.Shutdown, "sleep" => PowerAction.Sleep, "reboot" => PowerAction.Reboot,
        "logout" => PowerAction.Logout, "lock" => PowerAction.Lock, _ => null,
    };

    private static string? Text(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>An integer 0–100; "5", 1.5 and 101 are not accepted.</summary>
    private static int? Percent(JsonNode? n) =>
        n is JsonValue v && v.TryGetValue<double>(out var d) && d is >= 0 and <= 100 && d == Math.Floor(d) ? (int)d : null;
}
