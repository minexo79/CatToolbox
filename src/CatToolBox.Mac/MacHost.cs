using System.Runtime.Versioning;
using CatToolBox.App.Logging;
using CatToolBox.App.Services;
using CatToolBox.App.Startup;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Terminals;
using CatToolBox.Mac.Platform;
using CatToolBox.Mac.Views;
using CatToolBox.Riserbot;
using CatToolBox.Riserbot.Mac;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;

namespace CatToolBox.Mac;

/// <summary>
/// The macOS composition root: <see cref="AppServices"/> wires what both shells share, this adds the Avalonia windows,
/// the menu bar / Dock shell, notifications, SSH dialogs and the macOS RiserBot agent.
/// </summary>
[SupportedOSPlatform("macos")]
public static class MacHost
{
    private static readonly ThirdPartyLibrary[] MacLibraries =
    [
        new("Avalonia", "12.2.2", "Cross-platform UI (the macOS shell)", "https://www.nuget.org/packages/Avalonia"),
        new("Microsoft.Identity.Client.Extensions.Msal", "4.93.0", "Keychain access (secrets key, Outlook token cache)", "https://www.nuget.org/packages/Microsoft.Identity.Client.Extensions.Msal"),
    ];

    /// <param name="replace">Registrations that replace the app's own (the headless tests swap the Keychain-backed secret protector).</param>
    public static IHost Build(IAppPaths paths, LogFeed feed, Action<IServiceCollection>? replace = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddSerilog(Log.Logger, dispose: true);

        var s = builder.Services;
        s.AddCatToolBoxApp(paths, feed);

        s.AddSingleton<IUiDispatcher, AvaloniaDispatcher>();
        s.AddSingleton(new AboutViewModel(MacLibraries));

        // RiserBot agent: this Mac's sensors, audio and app launch (remote keys and power are refused)
        s.AddSingleton<ISystemSampler, MacSystemSampler>();
        s.AddSingleton<IPcControl, MacPcControl>();
        s.AddSingleton<IAppLauncher, MacAppLauncher>();

        // Terminals: the SSH dialogs and the extra windows
        s.AddSingleton<IHostKeyPrompt, MacHostKeyPrompt>();
        s.AddSingleton<ISshLoginPrompt, MacSshLoginPrompt>();
        s.AddSingleton<MacTerminalWindows>();

        s.AddSingleton<MacShell>();
        s.AddSingleton<IAppShell>(sp => sp.GetRequiredService<MacShell>());
        s.AddSingleton<MainWindow>();
        s.AddSingleton<MacToast>();
        s.AddSingleton<IToastService>(sp => sp.GetRequiredService<MacToast>());

        replace?.Invoke(s);
        return builder.Build();
    }
}
