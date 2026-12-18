using System.Reflection;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Logging;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Core.Calendar;
using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure;
using CatToolBox.Infrastructure.Persistence;
using CatToolBox.Riserbot;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;

namespace CatToolBox.App.Startup;

/// <summary>
/// The shared half of the composition root: everything both shells wire the same way. Each shell's own root
/// (WPF: <c>AppHost</c>; macOS: <c>MacHost</c>) calls these and registers what only it has:
///   IUiDispatcher, IAppShell, IToastService, IHostKeyPrompt, ISshLoginPrompt,
///   ISystemSampler, IPcControl, IAppLauncher (the RiserBot agent) and AboutViewModel (with its own packages).
///
/// Startup flow, the same in both shells:
///   1. <see cref="ConfigureLogging"/>  - Serilog writes the logs folder and feeds the Log page
///   2. <see cref="AddCatToolBoxApp"/>  - shared registrations, then the shell's own
///   3. <see cref="LoadAsync"/>         - language, database (backup → migrate → seed), every page's data
///   4. the shell creates its main window (not shown yet)
///   5. <see cref="StartBackground"/>   - RiserBot link and calendar sync (both idle until the user sets them up)
///   6. host.StartAsync, the shell shows the window, <see cref="StartPostAlerts"/>
/// 組合根的共用部分：兩個外殼都一樣的註冊與啟動步驟。
/// </summary>
public static class AppServices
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

    public static IServiceCollection AddCatToolBoxApp(this IServiceCollection s, IAppPaths paths, LogFeed feed)
    {
        s.AddCatToolBox(paths);
        s.AddSingleton(feed);

        // One messenger per container, not the process-wide Default: the headless UI tests build a host per test, and a
        // message from one must not reach the view models of another (they would reload into views that are gone).
        s.AddSingleton<IMessenger>(_ => new WeakReferenceMessenger());

        s.AddSingleton<CategoryCatalog>();
        s.AddSingleton<MessageSourceCatalog>();
        s.AddSingleton<QuickAddViewModel>();
        s.AddSingleton<TodoEditorViewModel>();
        s.AddSingleton<TodoListViewModel>();
        s.AddSingleton<CategoriesViewModel>();
        s.AddSingleton<MessageSourcesViewModel>();
        s.AddSingleton<SettingsViewModel>();

        // Post alerts
        s.AddSingleton<ActivityLog>();
        s.AddSingleton<IUrlOpener>(_ => new UrlOpener());
        s.AddSingleton<IFolderOpener, FolderOpener>();
        s.AddSingleton(sp => new ApifyNotifier(
            sp.GetRequiredService<IToastService>(), sp.GetRequiredService<IUrlOpener>(), sp.GetRequiredService<IApifySettingsStore>(),
            () => sp.GetRequiredService<IAppShell>().ShowPage(AppPage.Apify)));
        s.AddSingleton<ApifyCoordinator>();
        s.AddSingleton<ApifyScheduler>();
        s.AddSingleton<MatchesViewModel>();
        s.AddSingleton<ApifySettingsViewModel>();
        s.AddSingleton<LogViewModel>();

        // RiserBot (the connection stays off until the user turns it on)
        s.AddSingleton<TrafficFeed>();
        s.AddSingleton(_ => new AgentClient(version: Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? ""));
        s.AddSingleton<AgentController>();
        s.AddSingleton<RiserbotService>();
        s.AddSingleton<RiserbotViewModel>();
        s.AddSingleton<RiserbotSettingsViewModel>();
        s.AddSingleton<LauncherViewModel>();
        s.AddSingleton<TrafficViewModel>();

        // Calendar and weather on the RiserBot
        s.AddSingleton(sp => new CalendarSyncService(sp.GetServices<ICalendarSource>(), sp.GetRequiredService<ICalendarCache>(),
            () => Translator.Instance.Get("Calendar.NoTitle"), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<CalendarSyncService>>()));
        s.AddSingleton<ICalendarFeed>(sp => sp.GetRequiredService<CalendarSyncService>());
        s.AddSingleton(sp => new CalendarPusher(sp.GetRequiredService<AgentClient>(), sp.GetRequiredService<ICalendarFeed>(), sp.GetRequiredService<ILogger<CalendarPusher>>()));
        s.AddSingleton<CalendarScheduler>();
        s.AddSingleton<CalendarViewModel>();
        s.AddSingleton(sp =>
        {
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            return new WeatherViewModel(new PiWeatherClient(sp.GetRequiredService<Core.Riserbot.IRiserbotSettingsStore>(), http),
                new GeocodingClient(http));
        });
        s.AddSingleton<RiserbotPageViewModel>();

        // Serial monitor and text console: one session (connection + rows) per page, drained by one 50 ms pump
        s.AddSingleton<SessionPump>();
        s.AddSingleton<SerialMonitorViewModel>(sp =>
        {
            var own = new TransientSettings(sp.GetRequiredService<ISettingsService>(), TerminalWindowKind.SerialMonitor);
            return new SerialMonitorViewModel(NewSession(sp), own, sp.GetRequiredService<ISerialPortCatalog>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<IPredefinedCommandStore>())
            {
                SaveSettings = own.Save,
                OpenNewWindow = () => sp.GetRequiredService<IAppShell>().OpenTerminal(TerminalWindowKind.SerialMonitor),
            };
        });
        s.AddSingleton<TextConsoleViewModel>(sp =>
        {
            var own = new TransientSettings(sp.GetRequiredService<ISettingsService>(), TerminalWindowKind.TextConsole);
            return new TextConsoleViewModel(NewSession(sp), own, sp.GetRequiredService<ISerialPortCatalog>(),
                sp.GetRequiredService<ISshLoginPrompt>(), sp.GetRequiredService<IUiDispatcher>())
            {
                SaveSettings = own.Save,
                OpenNewWindow = () => sp.GetRequiredService<IAppShell>().OpenTerminal(TerminalWindowKind.TextConsole),
            };
        });

        s.AddSingleton<HomeViewModel>();
        s.AddSingleton<MainViewModel>();
        s.AddSingleton<AppCommandRunner>();
        return s;
    }

    /// <summary>A terminal session registered with the pump; extra terminal windows use this too.</summary>
    public static TransportSession NewSession(IServiceProvider sp)
    {
        var session = new TransportSession(sp.GetRequiredService<ITransportFactory>(), sp.GetRequiredService<IUiDispatcher>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<TransportSession>>());
        sp.GetRequiredService<SessionPump>().Register(session);
        return session;
    }

    /// <summary>Language first (before any window exists, so no text is ever shown untranslated), then the database and every page's data.</summary>
    public static async Task LoadAsync(IServiceProvider sp)
    {
        var language = sp.GetRequiredService<ISettingsService>().Current.Language;
        Translator.Instance.SetLanguage(language);
        await sp.GetRequiredService<DatabaseInitializer>().InitializeAsync(language);
        await sp.GetRequiredService<MainViewModel>().InitializeAsync();
    }

    /// <summary>Creates the RiserBot agent and calendar pieces; they connect or fetch only once the user has set them up.</summary>
    public static void StartBackground(IServiceProvider sp)
    {
        sp.GetRequiredService<AgentController>();
        sp.GetRequiredService<CalendarPusher>();
        sp.GetRequiredService<CalendarScheduler>().Start();   // fetches only while an account is linked
        sp.GetRequiredService<RiserbotService>().Start();     // connects only when the user enabled it
    }

    /// <summary>Notes the stored matches in the log and starts the scheduled checks (which wait until the settings are complete).</summary>
    public static void StartPostAlerts(IServiceProvider sp)
    {
        var matches = sp.GetRequiredService<IPostStore>().Matches.Count;
        sp.GetRequiredService<ActivityLog>().Add(Translator.Instance.Get("Apify.Log.Startup", matches));
        sp.GetRequiredService<ApifyScheduler>().Launch();
    }
}
