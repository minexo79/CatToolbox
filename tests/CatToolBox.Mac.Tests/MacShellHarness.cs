using System.Security.Cryptography;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Logging;
using CatToolBox.App.Startup;
using CatToolBox.Infrastructure;
using CatToolBox.Infrastructure.Secrets;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(CatToolBox.Mac.Tests.TestAppBuilder))]

namespace CatToolBox.Mac.Tests;

/// <summary>The real App (its theme, styles and view locator) on the headless platform. Startup does not run: there is no desktop lifetime.</summary>
public sealed class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// The macOS composition root over a throw-away data root: real services, real database, real view models, the same
/// startup steps as the app up to the main window (no menus, no notifications, nothing connects). Secrets are encrypted
/// with a test key: the app's protector keeps its key in the user's login Keychain, which tests must never touch.
/// </summary>
public sealed class MacShellHarness : IAsyncDisposable
{
    private static readonly byte[] SecretsKey = RandomNumberGenerator.GetBytes(32);

    private readonly AppPaths _paths = new(Path.Combine(Path.GetTempPath(), "cattoolbox-mac-tests-" + Guid.NewGuid().ToString("N")));
    private IHost? _host;

    public IServiceProvider Services => _host!.Services;

    public static async Task<MacShellHarness> StartAsync()
    {
        var harness = new MacShellHarness();
        harness._paths.EnsureCreated();
        harness._host = MacHost.Build(harness._paths, AppServices.ConfigureLogging(harness._paths),
            s => s.AddSingleton<ISecretProtector>(new AesGcmSecretProtector(() => SecretsKey)));
        await AppServices.LoadAsync(harness._host.Services);
        return harness;
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }
        Serilog.Log.CloseAndFlush();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_paths.Root))
            Directory.Delete(_paths.Root, recursive: true);
    }
}

/// <summary>Collects what Avalonia reports about bindings that could not be resolved (a misspelt path, a wrong type).</summary>
public sealed class BindingErrors : ILogSink, IDisposable
{
    private readonly ILogSink? _previous = Logger.Sink;
    private readonly List<string> _messages = [];

    public BindingErrors() => Logger.Sink = this;

    public IReadOnlyList<string> Messages => _messages;

    public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning && area == LogArea.Binding;

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
        _messages.Add($"{source?.GetType().Name}: {messageTemplate}");

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues) =>
        _messages.Add($"{source?.GetType().Name}: {messageTemplate} [{string.Join(", ", propertyValues)}]");

    public void Dispose() => Logger.Sink = _previous;
}
