using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using CatToolBox.App.Diagnostics;
using CatToolBox.App.Logging;
using CatToolBox.App.Services;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Core.Terminals;
using CatToolBox.Riserbot;
using CatToolBox.Riserbot.Windows;

namespace CatToolBox.App.Startup;

/// <summary>
/// The Windows composition root: <see cref="AppServices"/> wires what both shells share, this adds the WPF windows,
/// tray, toasts, prompts and the Windows RiserBot agent.
///
/// Startup flow (called from App.OnStartup):
///   1. <see cref="AppServices.ConfigureLogging"/> - Serilog writes Documents\CatToolBox\logs
///   2. <see cref="Build"/>                        - register everything in the DI container
///   3. <see cref="PrepareAsync"/>                 - migrate/seed the database, load every page's data and (outside
///                                                    smoke runs) create the tray icon
///   4. host.StartAsync()                          - starts the host
/// 組合根（Windows）：共用部分在 AppServices，這裡只加 WPF 專屬的東西。
/// </summary>
public static class AppHost
{
    private static readonly ThirdPartyLibrary[] WindowsLibraries =
    [
        new("AdonisUI", "1.17.1", "WPF theme and window chrome", "https://www.nuget.org/packages/AdonisUI"),
        new("FontAwesome.Sharp", "6.6.0", "Icons", "https://www.nuget.org/packages/FontAwesome.Sharp"),
        new("Hardcodet.NotifyIcon.Wpf", "2.0.1", "Tray icon", "https://www.nuget.org/packages/Hardcodet.NotifyIcon.Wpf"),
        new("LibreHardwareMonitorLib", "0.9.6", "Hardware sensors", "https://www.nuget.org/packages/LibreHardwareMonitorLib"),
        new("NAudio.Wasapi", "2.2.1", "Audio", "https://www.nuget.org/packages/NAudio.Wasapi"),
    ];

    public static IHost Build(IAppPaths paths, LogFeed feed, bool smoke = false)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(Log.Logger, dispose: true);

        var s = builder.Services;
        s.AddCatToolBoxApp(paths, feed);

        s.AddSingleton<IUiDispatcher, WpfDispatcher>();
        s.AddSingleton(new AboutViewModel(WindowsLibraries));

        // RiserBot agent: this PC's sensors, audio, keys and power
        s.AddSingleton<ISystemSampler, WinSystemSampler>();
        s.AddSingleton<IPcControl, WinPcControl>();
        s.AddSingleton<IAppLauncher, WinAppLauncher>();

        // Terminals: the dialogs and the extra windows
        s.AddSingleton<IHostKeyPrompt, MessageBoxHostKeyPrompt>();
        s.AddSingleton<ISshLoginPrompt, WindowSshLoginPrompt>();
        s.AddSingleton<TerminalWindows>();

        s.AddSingleton<AppExit>();
        s.AddSingleton<MainWindowController>();
        s.AddSingleton<MainWindow>();
        s.AddSingleton<IAppShell, WpfShell>();
        s.AddSingleton<TrayService>();
        s.AddSingleton<IToastService, WindowsToast>();

        if (smoke)
        {
            // The last registration wins: no network, and the notifications are counted.
            s.AddSingleton<IApifyClient, FakeApifyClient>();
            s.AddSingleton<WindowsToast>();
            s.AddSingleton<RecordingToast>();
            s.AddSingleton<IToastService>(sp => sp.GetRequiredService<RecordingToast>());
        }

        return builder.Build();
    }

    public static async Task PrepareAsync(IHost host, bool withTray)
    {
        var sp = host.Services;
        ToastIdentity.Register();   // before the first notification
        await AppServices.LoadAsync(sp);
        // Create (but do not show) the main window now. WPF ends the app when the LAST window closes; if a toast
        // were the only window, closing it would quit the app.
        sp.GetRequiredService<MainWindow>();
        AppServices.StartBackground(sp);
        if (withTray)
            sp.GetRequiredService<TrayService>();
    }
}
