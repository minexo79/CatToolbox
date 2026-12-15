using System.Windows;
using Microsoft.Extensions.Logging;
using Notifications.Wpf.Core;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.App.Services;

/// <summary>Shows a short-lived notification; clicking it runs <c>onClick</c>. Safe to call from any thread.</summary>
public interface IToastService
{
    void Show(string title, string message, Action onClick);
}

/// <summary>
/// The toast drawn by the Notifications.Wpf library (top-right of the screen, stacked, closes itself after
/// <see cref="AppSettings.ToastSeconds"/>). A notification that cannot be shown is logged, without its text.
/// Notifications.Wpf 提醒：右上角、自動關閉、可點擊。
/// </summary>
public sealed class NotificationsToast(
    NotificationManager manager, ISettingsService settings, IUiDispatcher ui, ILogger<NotificationsToast> logger) : IToastService
{
    public void Show(string title, string message, Action onClick) => ui.Post(async () =>
    {
        var content = new NotificationContent { Title = title, Message = message, Type = NotificationType.Information };
        try
        {
            var showing = manager.ShowAsync(content, expirationTime: TimeSpan.FromSeconds(settings.Current.ToastSeconds), onClick: onClick);
            DetachFromMainWindow();
            await showing;
        }
        catch (Exception ex)   // nothing above can handle it: this runs on its own on the UI thread
        {
            logger.LogError(ex, "Notification could not be shown");
        }
    });

    // The library makes its window a child of the main window, which would minimise the notification with it.
    private static void DetachFromMainWindow()
    {
        foreach (var window in Application.Current.Windows.OfType<Window>().Where(w => w.GetType().Assembly == typeof(NotificationManager).Assembly))
            window.Owner = null;
    }
}
