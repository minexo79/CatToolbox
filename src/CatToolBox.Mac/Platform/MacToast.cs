using System.Runtime.Versioning;
using CatToolBox.App.Services;
using Microsoft.Extensions.Logging;

namespace CatToolBox.Mac.Platform;

/// <summary>
/// A native macOS notification (UserNotifications, through <see cref="MacNotificationCenter"/>). A post photo is
/// downloaded first and attached; a click runs <c>onClick</c> on the UI thread.
///
/// Notifications need the app bundle and the user's permission: <see cref="Start"/> asks once at startup (macOS shows
/// the question itself). Without either — e.g. a plain <c>dotnet run</c> — every notification is logged as not shown;
/// the rest of the app works. A click on a notification of an earlier run (unknown id) shows the main window.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacToast : IToastService
{
    private const int RememberedClicks = 50;

    private readonly ILogger<MacToast> _logger;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Action> _clicks = [];
    private readonly Queue<string> _order = new();
    private bool _available;

    public MacToast(IUiDispatcher ui, IAppShell shell, ILogger<MacToast> logger)
    {
        _logger = logger;
        // Both callbacks come from the native side on any thread and must not throw: they only hand over to the UI thread.
        MacNotificationCenter.Clicked += id => ui.Post(Take(id) ?? shell.ShowMain);
        MacNotificationCenter.AuthorizationChanged += granted => _logger.LogInformation("Notifications allowed by the user: {Granted}", granted);
    }

    /// <summary>Loads the native helper and asks for permission. False when notifications are unavailable (logged).</summary>
    public bool Start()
    {
        _available = MacNotificationCenter.Start();
        if (!_available)
            _logger.LogWarning("Notifications are unavailable: run the app from CatToolBox.app (libCatNotify.dylib and a bundle id are needed)");
        return _available;
    }

    public void Show(string title, string message, Action onClick, string? imageUrl = null) =>
        _ = Task.Run(async () =>
        {
            if (!_available)
            {
                _logger.LogWarning("Notification not shown: notifications are unavailable");
                return;
            }
            var image = await NotificationImage.DownloadAsync(imageUrl, _logger).ConfigureAwait(false);
            var id = Guid.NewGuid().ToString("N");
            Remember(id, onClick);
            if (!MacNotificationCenter.Show(id, title, message, image))
            {
                Take(id);
                _logger.LogWarning("Notification could not be shown");
            }
        });

    private void Remember(string id, Action onClick)
    {
        lock (_gate)
        {
            _clicks[id] = onClick;
            _order.Enqueue(id);
            while (_order.Count > RememberedClicks)
                _clicks.Remove(_order.Dequeue());
        }
    }

    private Action? Take(string id)
    {
        lock (_gate)
            return _clicks.Remove(id, out var onClick) ? onClick : null;
    }
}
