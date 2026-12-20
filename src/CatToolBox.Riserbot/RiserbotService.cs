using CatToolBox.Core.Riserbot;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Riserbot;

/// <summary>
/// Owns the connection for the life of the app (it does not depend on any window, so it keeps reporting from the tray):
///   Start() / settings or token changed → close the old connection, then open a new one if enabled and the settings are valid
///   every second while Online          → sample, send status, controller.Poll()
/// Invalid settings (bad host, token not 8–63 printable ASCII) never connect; Error is "invalid_settings".
/// </summary>
public sealed class RiserbotService : IDisposable
{
    private readonly IRiserbotSettingsStore _settings;
    private readonly AgentClient _client;
    private readonly AgentController _controller;
    private readonly ISystemSampler _sampler;
    private readonly ILogger _log;
    private readonly CancellationTokenSource _stop = new();
    private readonly TimeSpan _interval;
    private readonly Lock _applyGate = new();   // settings changes and a resume can call Apply from different threads
    private bool _invalid;

    public RiserbotService(IRiserbotSettingsStore settings, AgentClient client, AgentController controller, ISystemSampler sampler,
        TrafficFeed traffic, ILogger<RiserbotService> log, TimeSpan? interval = null)
    {
        _settings = settings;
        _client = client;
        _controller = controller;
        _sampler = sampler;
        _log = log;
        _interval = interval ?? TimeSpan.FromSeconds(1);
        client.Traffic += traffic.Add;
        client.StateChanged += (_, _) => Updated?.Invoke(this, EventArgs.Empty);
        client.VersionsChanged += (_, _) => Updated?.Invoke(this, EventArgs.Empty);
        settings.Changed += (_, _) => Apply();
    }

    public AgentState State => _client.State;
    /// <summary>invalid_settings, or the client's error (auth_failed, proto_mismatch, unreachable, timeout, closed); null when none.</summary>
    public string? Error => _invalid ? "invalid_settings" : _client.Error;
    public PcSample? LastSample { get; private set; }
    public string BackendVersion => _client.BackendVersion;
    public string FrontendVersion => _client.FrontendVersion;
    public PcInfo? Info { get; private set; }
    public event EventHandler? Updated;

    public void Start()
    {
        _ = Task.Run(() => LoopAsync(_stop.Token));
        Apply();
    }

    public void Apply()
    {
        lock (_applyGate)
        {
            var s = _settings.Current;
            _client.Close();
            _invalid = false;
            if (!s.Enabled)
            {
                Updated?.Invoke(this, EventArgs.Empty);
                return;
            }
            if (s.AgentUri is not { } uri || !RiserbotSettings.IsValidToken(_settings.Token))
            {
                _invalid = true;
                _log.LogWarning("RiserBot: not connecting; the host or the token is not valid");
                Updated?.Invoke(this, EventArgs.Empty);
                return;
            }
            Info ??= SafeInfo();
            if (Info is not null)
                _client.SetPcInfo(Info);
            _log.LogInformation("RiserBot: connecting to {Host}:{Port}", s.Host, s.Port);
            _client.Open(uri, _settings.Token);
        }
    }

    /// <summary>
    /// The PC woke from sleep or hibernation. A link made before it went down can look Online while the Pi has long
    /// forgotten it, so drop it and connect afresh (a disabled or invalid setting still stays unconnected).
    /// </summary>
    public void OnResume()
    {
        _log.LogInformation("RiserBot: the PC resumed (link was {State}); reconnecting", _client.State);
        Apply();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _client.Dispose();
    }

    private PcInfo? SafeInfo()
    {
        try { return _sampler.Info(); }
        catch (Exception ex) { _log.LogWarning(ex, "RiserBot: the PC information could not be read"); return null; }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_interval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (_client.State != AgentState.Online)
                    continue;
                try
                {
                    LastSample = _sampler.Sample();
                    _client.SendStatus(LastSample);
                    _controller.Poll();
                    Updated?.Invoke(this, EventArgs.Empty);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogWarning(ex, "RiserBot: one report failed");
                }
            }
        }
        catch (OperationCanceledException) { }
    }
}
