using System.ComponentModel;
using System.Diagnostics;

namespace CatToolBox.App.Apify;

public interface IUrlOpener
{
    void Open(string? url);
}

/// <summary>
/// Opens a post in the browser. Post addresses come from scraped data, so only absolute http/https addresses
/// are handed to the shell: anything else (a file path, a custom protocol) could run a program.
/// 只開 http/https，避免抓回來的資料執行本機程式。
/// </summary>
public sealed class UrlOpener(Action<string> start) : IUrlOpener
{
    public UrlOpener() : this(Start) { }

    public void Open(string? url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            start(uri.AbsoluteUri);
    }

    private static void Start(string url)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Win32Exception ex)
        {
            Serilog.Log.Warning(ex, "No program could open a web address");
        }
    }
}
