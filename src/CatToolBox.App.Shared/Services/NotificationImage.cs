using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace CatToolBox.App.Services;

/// <summary>
/// The picture of a post notification. Notifications on both systems need a local file, so the picture is downloaded
/// once into a temp folder (named by a hash of its address) and files older than two days are removed.
/// Null when there is no picture or it cannot be fetched: the notification is then shown without it.
/// </summary>
public static class NotificationImage
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "CatToolBox", "toast");

    public static async Task<string?> DownloadAsync(string? url, ILogger logger)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
            return null;
        try
        {
            Directory.CreateDirectory(Folder);
            var path = Path.Combine(Folder, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url!)))[..24] + ".jpg");
            if (!File.Exists(path))
                await File.WriteAllBytesAsync(path, await Http.GetByteArrayAsync(uri).ConfigureAwait(false)).ConfigureAwait(false);
            DeleteOld();
            return path;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Notification picture could not be fetched: {Reason}", ex.Message);
            return null;
        }
    }

    private static void DeleteOld()
    {
        try
        {
            foreach (var file in new DirectoryInfo(Folder).EnumerateFiles().Where(f => f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-2)))
                file.Delete();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
