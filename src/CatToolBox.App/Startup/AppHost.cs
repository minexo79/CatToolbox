using System.IO;
using System.Net.Http;
using CatToolBox.Core.Calendar;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using CatToolBox.App.Apify;
using CatToolBox.App.Diagnostics;
using CatToolBox.App.Localization;
using CatToolBox.App.Logging;
using CatToolBox.App.Services;
using CatToolBox.App.ViewModels;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Photos;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.App.Terminals;
using CatToolBox.App.Updates;
using CatToolBox.Core.Updates;
using CatToolBox.Infrastructure.Updates;
using CatToolBox.Core.Terminals;
using CatToolBox.Riserbot;
using CatToolBox.Riserbot.Windows;
using CatToolBox.App.Views;
using CatToolBox.App.Messages;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Infrastructure;
using CatToolBox.Infrastructure.Persistence;

namespace CatToolBox.App.Startup;

/// <summary>
/// Composition root: the ONLY place that wires classes together.
///
/// Startup flow (called from App.OnStartup):
///   1. <see cref="ConfigureLogging"/>  - Serilog writes Documents\CatToolBox\logs
///   2. <see cref="Build"/>             - register everything in the DI container
///   3. <see cref="PrepareAsync"/>      - migrate/seed the database, load every page's data and (outside
///                                         smoke runs) create the tray icon
///   4. host.StartAsync()               - starts the host
/// 組合根：唯一負責組裝類別的地方。
/// </summary>
public static class AppHost
{
    public static LogFeed ConfigureLogging(IAppPaths paths)
    {
        var feed = new LogFeed();
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            // EF Core logs every SQL command at Information; that is noise and a privacy risk.
            .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(paths.LogDirectory, "cattoolbox-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 30)
            .WriteTo.Sink(feed)
            .CreateLogger();
        return feed;
    }

    public static IHost Build(IAppPaths paths, LogFeed feed, bool smoke = false)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(Log.Logger, dispose: true);

        var s = builder.Services;
        s.AddCatToolBox(paths);
        s.AddSingleton(feed);

        s.AddSingleton<IMessenger>(WeakReferenceMessenger.Default);
        s.AddSingleton<IUiDispatcher, WpfDispatcher>();

        s.AddSingleton<CategoryCatalog>();
        s.AddSingleton<MessageSourceCatalog>();
        s.AddSingleton<QuickAddViewModel>();
        s.AddSingleton<TodoEditorViewModel>();
        s.AddSingleton<TodoListViewModel>();
        s.AddSingleton<CategoriesViewModel>();
        s.AddSingleton<MessageSourcesViewModel>();
        s.AddSingleton<SettingsViewModel>();
        s.AddSingleton<CatToolBox.App.Services.ThemeService>();

        // New-version check (GitHub releases): at start-up and once a day, plus a button on the About page
        s.AddSingleton<IReleaseSource>(_ => new GitHubReleaseSource(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }));
        s.AddSingleton(sp => new UpdateCheckService(sp.GetRequiredService<IReleaseSource>(), AppVersion.Current));
        s.AddSingleton<UpdateNotifier>();
        s.AddSingleton<UpdateScheduler>();
        s.AddSingleton<AboutViewModel>();

        // Post alerts
        s.AddSingleton<ActivityLog>();
        s.AddSingleton<IUrlOpener>(_ => new UrlOpener());
        s.AddSingleton<IFolderOpener, FolderOpener>();
        s.AddSingleton(sp => new ApifyNotifier(
            sp.GetRequiredService<IToastService>(), sp.GetRequiredService<IUrlOpener>(), sp.GetRequiredService<IApifySettingsStore>(),
            () => sp.GetRequiredService<MainWindowController>().ShowPage(AppPage.Apify)));
        s.AddSingleton<ApifyCoordinator>();
        s.AddSingleton<ApifyScheduler>();
        s.AddSingleton<MatchesViewModel>();
        s.AddSingleton<ApifySettingsViewModel>();
        s.AddSingleton<LogViewModel>();

        // RiserBot (the connection stays off until the user turns it on)
        s.AddSingleton<TrafficFeed>();
        s.AddSingleton<ISystemSampler, WinSystemSampler>();
        s.AddSingleton<IPcControl, WinPcControl>();
        s.AddSingleton<IAppLauncher, WinAppLauncher>();
        s.AddSingleton(sp => new AgentClient(version: typeof(AppHost).Assembly.GetName().Version?.ToString(3) ?? "",
            log: sp.GetRequiredService<ILogger<AgentClient>>()));
        s.AddSingleton<AgentController>();
        s.AddSingleton<RiserbotService>();
        s.AddSingleton<RiserbotViewModel>();
        s.AddSingleton<RiserbotSettingsViewModel>();
        s.AddSingleton<CatToolBox.App.ViewModels.Meetings.MeetingSettingsViewModel>();
        s.AddSingleton<CatToolBox.App.ViewModels.Meetings.MeetingPageViewModel>();
        s.AddSingleton<LauncherViewModel>();
        s.AddSingleton<TrafficViewModel>();

        // Calendar and weather on the RiserBot
        s.AddSingleton(sp => new CalendarSyncService(sp.GetServices<ICalendarSource>(), sp.GetRequiredService<ICalendarCache>(),
            () => Translator.Instance.Get("Calendar.NoTitle"), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<CalendarSyncService>>()));
        s.AddSingleton<ICalendarFeed>(sp => sp.GetRequiredService<CalendarSyncService>());
        s.AddSingleton(sp => new CalendarPusher(sp.GetRequiredService<AgentClient>(), sp.GetRequiredService<ICalendarFeed>(), sp.GetRequiredService<ILogger<CalendarPusher>>()));
        s.AddSingleton<TodoFeed>();
        s.AddSingleton<CatToolBox.Core.Riserbot.ITodoFeed>(sp => sp.GetRequiredService<TodoFeed>());
        s.AddSingleton(sp => new TodoPusher(sp.GetRequiredService<AgentClient>(), sp.GetRequiredService<CatToolBox.Core.Riserbot.ITodoFeed>(), sp.GetRequiredService<ILogger<TodoPusher>>()));
        s.AddSingleton<WindowsMediaSource>();
        s.AddSingleton<CatToolBox.Core.Riserbot.IMediaSource>(sp => sp.GetRequiredService<WindowsMediaSource>());
        s.AddSingleton<CatToolBox.Core.Riserbot.IMediaControl>(sp => sp.GetRequiredService<WindowsMediaSource>());
        s.AddSingleton<MediaFeed>();
        s.AddSingleton<CatToolBox.Core.Riserbot.IMediaFeed>(sp => sp.GetRequiredService<MediaFeed>());
        s.AddSingleton(sp => new MediaPusher(sp.GetRequiredService<AgentClient>(), sp.GetRequiredService<CatToolBox.Core.Riserbot.IMediaFeed>(), sp.GetRequiredService<ILogger<MediaPusher>>()));
        s.AddSingleton<CalendarScheduler>();
        s.AddSingleton<CalendarViewModel>();
        s.AddSingleton(sp =>
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            return new WeatherViewModel(new PiWeatherClient(sp.GetRequiredService<CatToolBox.Core.Riserbot.IRiserbotSettingsStore>(), http),
                new GeocodingClient(http), sp.GetRequiredService<ISettingsService>());
        });
        // Firmware update: its own HttpClient, because an upload of a system image takes far longer than any timeout
        s.AddSingleton<ISwUpdateDialogs, WpfSwUpdateDialogs>();
        s.AddSingleton<ISwUpdateClient>(sp => new SwUpdateClient(sp.GetRequiredService<CatToolBox.Core.Riserbot.IRiserbotSettingsStore>(),
            new HttpClient { Timeout = Timeout.InfiniteTimeSpan }));
        s.AddSingleton<SwUpdateViewModel>();
        s.AddSingleton<RiserbotPageViewModel>();

        // Serial monitor and text console: one session (connection + rows) per page, drained by one 50 ms pump
        s.AddSingleton<IHostKeyPrompt, MessageBoxHostKeyPrompt>();
        s.AddSingleton<ISshLoginPrompt, WindowSshLoginPrompt>();
        s.AddSingleton<SessionPump>();
        s.AddSingleton<TerminalWindows>();
        s.AddSingleton<SerialMonitorViewModel>(sp =>
        {
            var own = new TransientSettings(sp.GetRequiredService<ISettingsService>(), TerminalWindowKind.SerialMonitor);
            return new SerialMonitorViewModel(NewSession(sp), own, sp.GetRequiredService<ISerialPortCatalog>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<IPredefinedCommandStore>())
            {
                SaveSettings = own.Save,
                OpenNewWindow = () => sp.GetRequiredService<TerminalWindows>().Open(TerminalWindowKind.SerialMonitor),
            };
        });

        s.AddSingleton<TextConsoleViewModel>(sp =>
        {
            var own = new TransientSettings(sp.GetRequiredService<ISettingsService>(), TerminalWindowKind.TextConsole);
            return new TextConsoleViewModel(NewSession(sp), own, sp.GetRequiredService<ISerialPortCatalog>(),
                sp.GetRequiredService<ISshLoginPrompt>(), sp.GetRequiredService<IUiDispatcher>())
            {
                SaveSettings = own.Save,
                OpenNewWindow = () => sp.GetRequiredService<TerminalWindows>().Open(TerminalWindowKind.TextConsole),
            };
        });

        // Photo organizer
        s.AddSingleton<IFolderPicker, WpfFolderPicker>();
        s.AddSingleton<PhotoSettingsViewModel>();
        s.AddSingleton<CatToolBox.Core.Photos.IPhotoInfoReader, CatToolBox.Infrastructure.Photos.PhotoInfoReader>();
        s.AddSingleton<ReviewViewModel>();
        s.AddSingleton<PhotosViewModel>();

        s.AddSingleton(sp => new WeatherCardViewModel(new ForecastClient(new HttpClient { Timeout = TimeSpan.FromSeconds(10) }),
            sp.GetRequiredService<ISettingsService>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<IMessenger>()));
        s.AddSingleton<HomeViewModel>();
        s.AddSingleton<MainViewModel>();

        s.AddSingleton<AppExit>();
        s.AddSingleton<MainWindowController>();
        s.AddSingleton<MainWindow>();
        s.AddSingleton<AppCommandRunner>();
        s.AddSingleton(sp => new MeetingCommands(sp.GetRequiredService<CatToolBox.Core.Meetings.MeetingSession>(),
            sp.GetRequiredService<IToastService>(), page => sp.GetRequiredService<MainWindowController>().ShowPage(page),
            sp.GetRequiredService<ISettingsService>()));
        s.AddSingleton<TrayService>();
        s.AddSingleton<FloatingButtonService>();
        s.AddSingleton<IToastService, WindowsToast>();

        if (smoke)
        {
            // The last registration wins: no network, and the notifications are counted.
            s.AddSingleton<IApifyClient, FakeApifyClient>();
            s.AddSingleton<FakeMeeting>();
            s.AddSingleton<CatToolBox.Core.Meetings.ISpeechModelStore>(sp => sp.GetRequiredService<FakeMeeting>());
            s.AddSingleton(sp => new CatToolBox.Infrastructure.Meetings.MonitoredAudioSources(
                sp.GetRequiredService<FakeMeeting>(), speaker => speaker == CatToolBox.Core.Meetings.Speaker.Me ? "Smoke microphone" : null));
            s.AddSingleton<CatToolBox.Core.Meetings.IAudioSourceFactory>(sp => sp.GetRequiredService<CatToolBox.Infrastructure.Meetings.MonitoredAudioSources>());
            s.AddSingleton<CatToolBox.Core.Meetings.IAudioMonitor>(sp => sp.GetRequiredService<CatToolBox.Infrastructure.Meetings.MonitoredAudioSources>());
            s.AddSingleton<CatToolBox.Core.Meetings.ISpeechRecognizerFactory>(sp => sp.GetRequiredService<FakeMeeting>());
            s.AddSingleton<WindowsToast>();
            s.AddSingleton<RecordingToast>();
            s.AddSingleton<IToastService>(sp => sp.GetRequiredService<RecordingToast>());
        }

        return builder.Build();
    }

    private static TransportSession NewSession(IServiceProvider sp)
    {
        var session = new TransportSession(sp.GetRequiredService<ITransportFactory>(), sp.GetRequiredService<IUiDispatcher>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<TransportSession>>());
        sp.GetRequiredService<SessionPump>().Register(session);
        return session;
    }

    public static async Task PrepareAsync(IHost host, bool withTray)
    {
        var sp = host.Services;
        ToastIdentity.Register();   // before the first notification
        var language = sp.GetRequiredService<ISettingsService>().Current.Language;
        Translator.Instance.SetLanguage(language);   // before any window exists, so no text is ever shown untranslated
        await sp.GetRequiredService<DatabaseInitializer>().InitializeAsync(language);
        await sp.GetRequiredService<CatToolBox.Infrastructure.Photos.PhotoDatabaseInitializer>().InitializeAsync();
        await sp.GetRequiredService<MainViewModel>().InitializeAsync();
        // Create (but do not show) the main window now. WPF ends the app when the LAST window closes; if a toast
        // were the only window, closing it would quit the app.
        sp.GetRequiredService<MainWindow>();
        sp.GetRequiredService<AgentController>();
        sp.GetRequiredService<CalendarPusher>();
        sp.GetRequiredService<TodoPusher>();
        sp.GetRequiredService<TodoFeed>().Start();   // the open todos go to the Pi like the calendar does
        sp.GetRequiredService<MediaPusher>();
        sp.GetRequiredService<MediaFeed>().Start();   // what is playing goes to the Pi too
        sp.GetRequiredService<CalendarScheduler>().Start();   // fetches only while an account is linked
        var riserbot = sp.GetRequiredService<RiserbotService>();
        riserbot.Start();   // connects only when the user enabled it
        // The weather settings are the app's: what was changed while the Pi was away is sent when it is back.
        var weather = sp.GetRequiredService<CatToolBox.App.ViewModels.Riserbot.WeatherViewModel>();
        var wasOnline = false;
        riserbot.Updated += (_, _) => System.Windows.Application.Current?.Dispatcher.InvokeAsync(async () =>
        {
            var online = riserbot.State == CatToolBox.Riserbot.AgentState.Online;
            if (online && !wasOnline)
            {
                wasOnline = true;
                await weather.LoadAsync();
                await weather.FlushPendingAsync();
            }
            wasOnline = online;
        });
        if (withTray && riserbot.State != CatToolBox.Riserbot.AgentState.Online)
            _ = weather.LoadAsync();   // not in smoke runs: they stay off the network
        // After sleep/hibernation the old link may be dead without anyone noticing; connect afresh on resume.
        // Static event, never unsubscribed: the service lives as long as the process.
        Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Resume)
                riserbot.OnResume();
        };
        if (withTray)
        {
            sp.GetRequiredService<WeatherCardViewModel>().Start();   // not in smoke runs: they stay off the network
            sp.GetRequiredService<TrayService>();
            sp.GetRequiredService<FloatingButtonService>().Start();
        }
    }
}

