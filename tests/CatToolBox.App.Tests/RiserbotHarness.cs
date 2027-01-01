using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Riserbot;
using CatToolBox.Infrastructure.Riserbot;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.Riserbot;
using CatToolBox.App.Services;

namespace CatToolBox.App.Tests;

/// <summary>The RiserBot objects over a temp folder, with a fake PC (nothing is read from or done to the real one) and no network.</summary>
internal sealed class RiserbotHarness
{
    public sealed class FakeSampler : ISystemSampler
    {
        public PcSample Sample() => new(12, 3, 8, 32, 100, 500, 1.5, 0.25, 55, null);
        public PcInfo Info() => new("PC", "CPU", "GPU", "OS");
    }

    public sealed class FakeControl : IPcControl
    {
        public List<string> Calls { get; } = [];
        public Levels Levels() => new(10, 20, false, 30, false);
        public void SetVolume(int percent) => Calls.Add($"volume {percent}");
        public void SetBrightness(int percent) => Calls.Add($"brightness {percent}");
        public void SetMic(int percent) => Calls.Add($"mic {percent}");
        public void SetMicMuted(bool muted) => Calls.Add($"micMute {muted}");
        public void SendKeys(IReadOnlyList<string> keys) => Calls.Add("keys " + string.Join('+', keys));
        public void Power(PowerAction action) => Calls.Add($"power {action}");
    }

    public sealed class FakeMediaControl : IMediaControl
    {
        public Task<bool> ControlAsync(MediaAction action) => Task.FromResult(true);
    }

    public sealed class FakeAppLauncher : IAppLauncher
    {
        public bool Exists(string path) => path != "missing";
        public bool Open(string path, IReadOnlyList<string> args) => path != "broken";
    }

    private readonly IAppPaths _paths;

    public RiserbotHarness(IAppPaths paths)
    {
        _paths = paths;
        Settings = new RiserbotSettingsStore(
            new JsonSettingsService(paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance),
            new CatToolBox.Infrastructure.Calendar.DpapiSecretStore(paths, NullLogger<CatToolBox.Infrastructure.Calendar.DpapiSecretStore>.Instance));
        Launcher = new LauncherStore(paths, TimeProvider.System, NullLogger<LauncherStore>.Instance);
        Client = new AgentClient();
        Traffic = new TrafficFeed();
        Controller = new AgentController(Client, Control, Launcher, new FakeAppLauncher(), new FakeMediaControl(), NullLogger<AgentController>.Instance);
        Service = new RiserbotService(Settings, Client, Controller, new FakeSampler(), Traffic, NullLogger<RiserbotService>.Instance);
    }

    public RiserbotSettingsStore Settings { get; }
    public LauncherStore Launcher { get; }
    public AgentClient Client { get; }
    public TrafficFeed Traffic { get; }
    public FakeControl Control { get; } = new();
    public AgentController Controller { get; }
    public RiserbotService Service { get; }

    public RiserbotViewModel CreateStatus(CommunityToolkit.Mvvm.Messaging.IMessenger messenger) => new(Service, new ImmediateDispatcher(), messenger);
    public RiserbotPageViewModel CreatePage(CommunityToolkit.Mvvm.Messaging.IMessenger messenger)
    {
        var secrets = new CatToolBox.Infrastructure.Calendar.DpapiSecretStore(_paths, NullLogger<CatToolBox.Infrastructure.Calendar.DpapiSecretStore>.Instance);
        var settings = new JsonSettingsService(_paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);
        var sync = new CatToolBox.Core.Calendar.CalendarSyncService(
            [new CatToolBox.Infrastructure.Calendar.GoogleCalendarSource(settings, secrets), new CatToolBox.Infrastructure.Calendar.OutlookCalendarSource(settings, secrets, _paths)],
            new CatToolBox.Infrastructure.Calendar.CalendarCache(_paths, TimeProvider.System, NullLogger<CatToolBox.Infrastructure.Calendar.CalendarCache>.Instance),
            () => "-", TimeProvider.System, NullLogger<CatToolBox.Core.Calendar.CalendarSyncService>.Instance);
        var http = new System.Net.Http.HttpClient();
        return new(CreateStatus(messenger), CreateLauncher(),
            new CalendarViewModel(sync, settings, secrets, new ImmediateDispatcher(), NullLogger<CalendarViewModel>.Instance),
            new SwUpdateViewModel(new SwUpdateClient(Settings, http), Settings, new WpfSwUpdateDialogs(), new ImmediateDispatcher()));
    }

    public WeatherViewModel CreateWeather()
    {
        var http = new System.Net.Http.HttpClient();
        return new(new PiWeatherClient(Settings, http), new GeocodingClient(http),
            new JsonSettingsService(_paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance));
    }

    public RiserbotSettingsViewModel CreateSettings() => new(Settings);
    public LauncherViewModel CreateLauncher() => new(Launcher, new FakeAppLauncher(), new ImmediateDispatcher());
    public TrafficViewModel CreateTraffic() => new(Traffic, new ImmediateDispatcher());
}
