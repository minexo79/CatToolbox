using CatToolBox.Core.Apify;

namespace CatToolBox.App.Apify;

/// <summary>
/// Checks every <see cref="ApifySettings.PollIntervalMinutes"/> while running. It does not start while a required
/// setting is missing, and a changed interval restarts the countdown. <see cref="Changed"/> may be raised on a
/// background thread.
/// </summary>
public sealed class ApifyScheduler : IDisposable
{
    private readonly ApifyCoordinator _coordinator;
    private readonly IApifySettingsStore _settings;
    private readonly TimeProvider _clock;
    private ITimer? _timer;
    private TimeSpan _interval;

    public ApifyScheduler(ApifyCoordinator coordinator, IApifySettingsStore settings, TimeProvider clock)
    {
        _coordinator = coordinator;
        _settings = settings;
        _clock = clock;
        settings.Changed += OnSettingsChanged;
    }

    public bool IsRunning => _timer is not null;
    /// <summary>The configured interval, after clamping.</summary>
    public int IntervalMinutes => _settings.Current.Normalize().PollIntervalMinutes;
    public DateTimeOffset? NextCheckAt { get; private set; }
    public event EventHandler? Changed;

    /// <summary>False (and the status says why) when a required setting is missing.</summary>
    public bool Start()
    {
        var missing = _coordinator.Validate();
        if (missing != MissingField.None)
        {
            _coordinator.ReportMissing(missing);
            return false;
        }

        _timer?.Dispose();
        _interval = Interval;
        NextCheckAt = _clock.GetLocalNow() + _interval;
        _timer = _clock.CreateTimer(_ => Tick(), null, _interval, _interval);
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Called once when the app starts: says what is missing, or (when auto start is on) starts the schedule
    /// and checks right away.
    /// </summary>
    public void Launch()
    {
        var missing = _coordinator.Validate();
        if (missing != MissingField.None)
            _coordinator.ReportMissing(missing);
        else if (_settings.Current.AutoStartPolling && Start())
            _ = _coordinator.RunAsync();
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        NextCheckAt = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        _settings.Changed -= OnSettingsChanged;
        _timer?.Dispose();
    }

    private TimeSpan Interval => TimeSpan.FromMinutes(_settings.Current.Normalize().PollIntervalMinutes);

    private void Tick()
    {
        NextCheckAt = _clock.GetLocalNow() + _interval;
        Changed?.Invoke(this, EventArgs.Empty);
        _ = _coordinator.RunAsync();
    }

    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        if (_timer is not null && Interval != _interval)
            Start();
    }
}
