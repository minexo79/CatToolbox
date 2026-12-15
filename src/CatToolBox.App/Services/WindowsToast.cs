using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;
using CatToolBox.Core.Abstractions;

namespace CatToolBox.App.Services;

/// <summary>Shows a short-lived notification; clicking it runs <c>onClick</c>. Safe to call from any thread.</summary>
public interface IToastService
{
    /// <param name="imageUrl">Optional picture (a post photo), shown large inside the notification.</param>
    void Show(string title, string message, Action onClick, string? imageUrl = null);
}

/// <summary>
/// A native Windows notification (Action Center toast). A post photo is downloaded to a temporary file first,
/// because an unpackaged desktop app cannot point a toast at an http(s) address. A notification that cannot be
/// shown is logged, without its text.
/// Windows 原生通知：可顯示貼文圖片，點擊後執行 onClick（App 需在執行中，通常常駐系統匣）。
/// </summary>
public sealed class WindowsToast(ISettingsService settings, IUiDispatcher ui, ILogger<WindowsToast> logger) : IToastService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly string ImageFolder = Path.Combine(Path.GetTempPath(), "CatToolBox", "toast");

    // A shown toast must stay referenced until it is activated or dismissed, or its click would be lost.
    private readonly HashSet<ToastNotification> _alive = [];

    public void Show(string title, string message, Action onClick, string? imageUrl = null) =>
        _ = Task.Run(async () =>
        {
            try
            {
                var imagePath = await DownloadImageAsync(imageUrl).ConfigureAwait(false);
                var xml = new XmlDocument();
                xml.LoadXml(BuildXml(title, message, imagePath));

                var toast = new ToastNotification(xml)
                {
                    ExpirationTime = DateTimeOffset.Now.AddSeconds(Math.Max(settings.Current.ToastSeconds, 2)),
                };
                toast.Activated += (_, _) => { Forget(toast); ui.Post(onClick); };
                toast.Dismissed += (_, _) => Forget(toast);
                toast.Failed += (_, e) => { Forget(toast); logger.LogError("Notification failed: {Error}", e.ErrorCode); };

                lock (_alive)
                    _alive.Add(toast);
                ToastNotificationManager.CreateToastNotifier(ToastIdentity.AppId).Show(toast);
            }
            catch (Exception ex)   // nothing above can handle it: this runs on its own
            {
                logger.LogError(ex, "Notification could not be shown");
            }
        });

    private void Forget(ToastNotification toast)
    {
        lock (_alive)
            _alive.Remove(toast);
    }

    private static string BuildXml(string title, string message, string? imagePath)
    {
        var binding = new XElement("binding", new XAttribute("template", "ToastGeneric"),
            new XElement("text", title),
            new XElement("text", message));
        if (imagePath is not null)
            binding.Add(new XElement("image", new XAttribute("placement", "hero"), new XAttribute("src", new Uri(imagePath).AbsoluteUri)));
        return new XElement("toast", new XElement("visual", binding)).ToString(SaveOptions.DisableFormatting);
    }

    // Null when there is no picture or it cannot be fetched: the notification is then shown without it.
    private async Task<string?> DownloadImageAsync(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return null;
        try
        {
            Directory.CreateDirectory(ImageFolder);
            var path = Path.Combine(ImageFolder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url!)))[..24] + ".jpg");
            if (!File.Exists(path))
                await File.WriteAllBytesAsync(path, await Http.GetByteArrayAsync(uri).ConfigureAwait(false)).ConfigureAwait(false);
            DeleteOldImages();
            return path;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Notification picture could not be fetched: {Reason}", ex.Message);
            return null;
        }
    }

    private static void DeleteOldImages()
    {
        try
        {
            foreach (var file in new DirectoryInfo(ImageFolder).EnumerateFiles().Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-2)))
                file.Delete();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
