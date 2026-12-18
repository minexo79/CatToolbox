using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using CatToolBox.App.Localization;
using CatToolBox.App.Logging;
using CatToolBox.App.Services;
using CatToolBox.App.Startup;
using CatToolBox.Core.Abstractions;
using CatToolBox.Infrastructure;
using CatToolBox.Mac.Platform;
using CatToolBox.Mac.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace CatToolBox.Mac;

public partial class App : Application
{
    private IHost? _host;
    private Window? _startupError;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Startup flow (the same steps as the WPF shell, see AppServices):
    ///
    ///   data root (~/Library/Application Support/CatToolBox, or CATTOOLBOX_ROOT) → logging
    ///     |
    ///     v   everything below runs inside StartupGuard: an exception is logged, shown, and ends the app
    ///   MacHost.Build → AppServices.LoadAsync (language, database, pages) → main window (not shown)
    ///     |
    ///     v
    ///   RiserBot / calendar → host.StartAsync → menu bar item, Dock menu, app menu → notifications (asks permission once)
    ///     |
    ///     v
    ///   show the main window (not when started with --minimized) → post alerts
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Exit += (_, _) => Stop();
            Dispatcher.UIThread.Post(() => _ = StartAsync(desktop));   // once the lifetime is running
        }
        base.OnFrameworkInitializationCompleted();
    }

    private async Task StartAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        IAppPaths paths = AppPaths.CreateDefault();
        paths.EnsureCreated();
        var logFeed = AppServices.ConfigureLogging(paths);
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            Log.Error(args.Exception, "Unhandled UI exception");
            args.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, args) => Log.Error(args.Exception, "Unobserved task exception");

        await StartupGuard.RunAsync(() => RunAsync(desktop, paths, logFeed), paths.LogDirectory, ShowStartupError,
            code =>
            {
                // Leave the error on screen until it is read; quit once it is closed.
                if (_startupError is { } window) window.Closed += (_, _) => desktop.Shutdown(code);
                else desktop.Shutdown(code);
            });
    }

    private async Task RunAsync(IClassicDesktopStyleApplicationLifetime desktop, IAppPaths paths, LogFeed logFeed)
    {
        _host = MacHost.Build(paths, logFeed);
        var sp = _host.Services;
        await AppServices.LoadAsync(sp);
        var window = sp.GetRequiredService<MainWindow>();
        desktop.MainWindow = window;
        AppServices.StartBackground(sp);
        await _host.StartAsync();

        var shell = sp.GetRequiredService<MacShell>();
        // SIGTERM (kill, an updater) stops the host through its console lifetime: quit with it, or the windows would stay
        // up with every background service stopped. On a normal quit this fires inside Stop, after the UI loop has ended,
        // so the posted exit never runs.
        sp.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.Register(() => Dispatcher.UIThread.Post(shell.Exit));
        MacMenus.Install(this, sp.GetRequiredService<AppCommandRunner>(), shell);
        // The Dock icon clicked while no window is visible: show the main window again.
        if (this.TryGetFeature<IActivatableLifetime>() is { } activation)
            activation.Activated += (_, e) =>
            {
                if (e.Kind == ActivationKind.Reopen) shell.ShowMain();
            };
        sp.GetRequiredService<MacToast>().Start();

        if (!LaunchOptions.StartMinimized(desktop.Args ?? []))
            window.Show();
        AppServices.StartPostAlerts(sp);
        Log.Information("CatToolBox started. Root={Root}", paths.Root);
    }

    private void ShowStartupError(string message)
    {
        _startupError = new Window
        {
            Title = Translator.Instance.Get("App.Title"),
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            Content = new SelectableTextBlock { Text = message, Margin = new Thickness(24), MaxWidth = 520, TextWrapping = Avalonia.Media.TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center },
        };
        _startupError.Show();
    }

    // Not async: after the first await the process may already be gone, and the cleanup below would never run.
    private void Stop()
    {
        if (_host is not null)
        {
            Task.Run(() => _host.StopAsync(TimeSpan.FromSeconds(3))).GetAwaiter().GetResult();
            _host.Dispose();
        }
        Log.CloseAndFlush();
    }
}
