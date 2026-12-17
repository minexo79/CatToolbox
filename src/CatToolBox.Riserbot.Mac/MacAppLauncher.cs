using System.Diagnostics;
using System.Runtime.Versioning;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot.Mac;

/// <summary>
/// Exists: a file or directory (an .app bundle is a directory), a program name on PATH, or a URI whose scheme
/// has a registered handler (LaunchServices LSCopyDefaultApplicationURLForURL). Open: URIs, bundles and other
/// documents through /usr/bin/open (bundle arguments after --args), executables through Process.Start with an
/// ArgumentList. Returns false when the process cannot be started.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacAppLauncher : IAppLauncher
{
    private const string OpenTool = "/usr/bin/open";

    public bool Exists(string path)
    {
        if (LauncherApp.IsUri(path))
            return HasHandler(path);
        if (File.Exists(path) || Directory.Exists(path))
            return true;
        if (Path.IsPathRooted(path) || path.Contains(Path.DirectorySeparatorChar))
            return false;
        return (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => File.Exists(Path.Combine(dir, path)));
    }

    public bool Open(string path, IReadOnlyList<string> args)
    {
        try
        {
            using var _ = Process.Start(StartInfo(path, args));
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException or ArgumentException)
        {
            return false;
        }
    }

    private static ProcessStartInfo StartInfo(string path, IReadOnlyList<string> args)
    {
        if (LauncherApp.IsUri(path) || Directory.Exists(path) || (File.Exists(path) && !IsExecutable(path)))
        {
            // LaunchServices opens URIs and bundles/documents; launch arguments only exist for .app bundles.
            var open = new ProcessStartInfo(OpenTool);
            open.ArgumentList.Add(path);
            if (args.Count > 0 && path.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            {
                open.ArgumentList.Add("--args");
                foreach (var a in args)
                    open.ArgumentList.Add(a);
            }
            return open;
        }
        var info = new ProcessStartInfo(path);
        foreach (var a in args)
            info.ArgumentList.Add(a);
        return info;
    }

    /// <summary>True when the file has any execute bit; a non-executable file is a document for /usr/bin/open.</summary>
    private static bool IsExecutable(string path)
    {
        try
        {
            const UnixFileMode exec = UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
            return (File.GetUnixFileMode(path) & exec) != 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>True when some app claims the URI's scheme.</summary>
    private static bool HasHandler(string uri)
    {
        var url = Cf.Url(uri);
        if (url == IntPtr.Zero)
            return false;
        try
        {
            var app = LaunchServices.LSCopyDefaultApplicationURLForURL(url, 0xffffffff, out var error);
            if (app != IntPtr.Zero)
                Cf.CFRelease(app);
            if (error != IntPtr.Zero)
                Cf.CFRelease(error);
            return app != IntPtr.Zero;
        }
        finally { Cf.CFRelease(url); }
    }
}
