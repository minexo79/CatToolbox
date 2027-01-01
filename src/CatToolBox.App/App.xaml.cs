using System.IO;
using System.Windows;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using CatToolBox.UI.Theming;
using CatToolBox.App.Apify;
using CatToolBox.App.Diagnostics;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.Startup;
using CatToolBox.App.Terminals;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Infrastructure;

namespace CatToolBox.App;

public partial class App : Application
{
    // Per-session names: "Local\" keeps the instance check to the current user session.
    private const string SingleInstanceMutexName = @"Local\CatToolBox.App.SingleInstance";
    private const string ActivateEventName = @"Local\CatToolBox.App.Activate";
    // The installer signals this to make the app exit; must match APP_EXIT_EVENT in CatToolBox.nsi.
    private const string ExitEventName = @"Local\CatToolBox.App.Exit";

    private IHost? _host;
    private IAppPaths? _smokePaths;
    private Mutex? _singleInstanceMutex;
    private EventWaitHandle[]? _events;   // show main window, one per taskbar menu item, then exit (installer)
    private AppCommand? _launchCommand;
    private bool _startMinimized;

    /// <summary>
    /// Startup flow:
    ///
    ///   OnStartup
    ///     |
    ///     v
    ///   smoke file given? -- yes --> isolated temp folder (automated test mode)
    ///     | no                                |
    ///     v                                   |
    ///   TryBecomePrimaryInstance?             |
    ///     | no --> wake running copy, Shutdown|
    ///     | yes                               |
    ///     v                                   v
    ///   real paths, logging, AppHost.Build, AppHost.PrepareAsync
    ///     |
    ///     v
    ///   smoke? -- yes --> SmokeRunner, Shutdown(exit code 0 or 1)
    ///     | no
    ///     v
    ///   host.StartAsync, show MainWindow, start the post alerts, start activation listener
    ///
    /// Everything from AppHost.Build on runs inside StartupGuard: an exception is logged, shown, and ends the app.
    /// </summary>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // "--smoke <file>" = automated end-to-end check in a throw-away folder (see VERIFY.md).
        var smokeFile = SmokeRunner.ParseArgs(e.Args);

        // A second launch must not start another copy: wake the running one and exit.
        _launchCommand = AppMenu.Parse(e.Args);
        _startMinimized = LaunchOptions.StartMinimized(e.Args);
        if (smokeFile is null && !TryBecomePrimaryInstance())
        {
            Shutdown();
            return;
        }

        IAppPaths paths = smokeFile is null ? AppPaths.CreateDefault() : (_smokePaths = SmokeRunner.CreateIsolatedPaths());
        paths.EnsureCreated();

        AppFont.Apply(this, CatToolBox.Core.Abstractions.AppLanguages.Default);
        Translator.Instance.LanguageChanged += (_, _) => AppFont.Apply(this, Translator.Instance.Language);
        ThemeManager.Apply(this, UiTheme.Light, AccentPalette.DefaultKey);
        var logFeed = AppHost.ConfigureLogging(paths);
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error(args.Exception, "Unhandled UI exception");
            args.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, args) => Log.Error(args.Exception, "Unobserved task exception");

        // A smoke run has nobody to close a message box; its exit code is the report.
        Action<string> showError = smokeFile is null
            ? message => MessageBox.Show(message, Translator.Instance.Get("App.Title"), MessageBoxButton.OK, MessageBoxImage.Error)
            : _ => { };
        await StartupGuard.RunAsync(() => StartAsync(paths, logFeed, smokeFile), paths.LogDirectory, showError, Shutdown);
    }

    private async Task StartAsync(IAppPaths paths, Logging.LogFeed logFeed, string? smokeFile)
    {
        _host = AppHost.Build(paths, logFeed, smoke: smokeFile is not null);
        // The smoke checks read colours and take pictures, so they do not follow this PC's theme.
        var appSettings = _host.Services.GetRequiredService<CatToolBox.Core.Abstractions.ISettingsService>();
        if (smokeFile is not null)
            appSettings.Update(appSettings.Current with { Theme = CatToolBox.Core.Abstractions.AppTheme.Dark });
        _host.Services.GetRequiredService<CatToolBox.App.Services.ThemeService>().Start(this);
        await AppHost.PrepareAsync(_host, withTray: smokeFile is null);

        if (smokeFile is not null)
        {
            var passed = await new SmokeRunner(_host.Services, paths).RunAsync(smokeFile);
            Shutdown(passed ? 0 : 1);
            return;
        }

        await _host.StartAsync();
        var window = _host.Services.GetRequiredService<MainWindow>();
        // Started by Windows: stay in the tray. The handle is still needed, dialogs use this window as their owner.
        if (_startMinimized)
            new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle();
        else
            window.Show();
        StartPostAlerts(_host.Services);
        _host.Services.GetRequiredService<CatToolBox.App.Updates.UpdateScheduler>().Launch();
        TerminalJumpList.Register(this);
        var commands = _host.Services.GetRequiredService<AppCommandRunner>();
        if (_launchCommand is { } command)
            commands.Run(command);
        if (_events is not null)
            StartActivationListener(commands);
        Log.Information("CatToolBox started. Root={Root}", paths.Root);
    }

    private static void StartPostAlerts(IServiceProvider services)
    {
        var matches = services.GetRequiredService<IPostStore>().Matches.Count;
        services.GetRequiredService<ActivityLog>().Add(Translator.Instance.Get("Apify.Log.Startup", matches));
        services.GetRequiredService<ApifyScheduler>().Launch();
    }

    /// <summary>
    /// Returns true if this process is the only running instance. Otherwise signals the existing instance
    /// (which shows its window) and returns false.
    /// </summary>
    private bool TryBecomePrimaryInstance()
    {
        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (createdNew)
        {
            // AutoReset: the signal stays pending until the running instance's listener picks it up,
            // so a launch during its startup is not lost.
            _events = [.. LaunchableCommands.Select(EventName).Append(ExitEventName)
                .Select(name => new EventWaitHandle(initialState: false, EventResetMode.AutoReset, name))];
            return true;
        }

        // Started by Windows at sign-in while a copy already runs: leave that copy's window alone.
        if (_startMinimized)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            return false;
        }

        try
        {
            AllowSetForegroundWindow(-1);   // this process was just clicked; let the running one bring its window to the front
            using var existing = EventWaitHandle.OpenExisting(EventName(_launchCommand ?? AppCommand.Open));
            existing.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // The first instance is still starting and has not created the event yet; nothing to wake.
        }

        _singleInstanceMutex.Dispose();
        _singleInstanceMutex = null;
        return false;
    }

    // What another launch can ask of the running instance: show the window, or one of the taskbar menu's items.
    private static AppCommand[] LaunchableCommands =>
        [AppCommand.Open, .. AppMenu.Items.Where(item => item.Argument is not null).Select(item => item.Command)];

    private static string EventName(AppCommand command) =>
        command == AppCommand.Open ? ActivateEventName : $@"Local\CatToolBox.App.{command}";

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    private void StartActivationListener(AppCommandRunner commands)
    {
        var events = _events!;
        var exit = _host!.Services.GetRequiredService<AppExit>();
        Action[] actions = [.. LaunchableCommands.Select(command => (Action)(() => commands.Run(command))), exit.Exit];
        // Dedicated thread: a blocking WaitOne on the thread pool would tie up a worker for the app's lifetime.
        // IsBackground lets the process exit without waiting for it.
        var listener = new Thread(() =>
        {
            while (true)
            {
                Dispatcher.BeginInvoke(actions[WaitHandle.WaitAny(events)]);
            }
        }) { IsBackground = true, Name = "SingleInstanceActivation" };
        listener.Start();
    }

    // Not async: after the first await the process may already be gone, and the cleanup below would never run.
    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            Task.Run(() => _host.StopAsync(TimeSpan.FromSeconds(3))).GetAwaiter().GetResult();
            _host.Dispose();
        }

        // _events are left undisposed on purpose: the listener thread may still be blocked on it.
        _singleInstanceMutex?.Dispose();
        Log.CloseAndFlush();
        if (_smokePaths is not null && Directory.Exists(_smokePaths.Root))
        {
            SqliteConnection.ClearAllPools(); // the pool keeps cattoolbox.db open, which would block the delete
            try { Directory.Delete(_smokePaths.Root, recursive: true); } catch (IOException) { /* temp folder, best effort */ }
        }
        base.OnExit(e);
    }
}
