using System.Diagnostics;
using Microsoft.Win32;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot.Windows;

/// <summary>Starts a program, .lnk shortcut or URI through the shell. A URI exists when its scheme has a "URL Protocol" handler.</summary>
public sealed class WinAppLauncher : IAppLauncher
{
    public bool Exists(string path)
    {
        if (LauncherApp.IsUri(path))
        {
            using var key = Registry.ClassesRoot.OpenSubKey(path[..path.IndexOf(':')]);
            return key?.GetValue("URL Protocol") is not null;
        }
        if (File.Exists(path))
            return true;
        if (Path.IsPathRooted(path))
            return false;
        var names = Path.HasExtension(path) ? new[] { path } : new[] { path + ".exe", path + ".bat", path + ".cmd" };
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => names.Any(n => File.Exists(Path.Combine(dir, n))));
    }

    public bool Open(string path, IReadOnlyList<string> args)
    {
        try
        {
            var info = new ProcessStartInfo(path) { UseShellExecute = true };
            if (!LauncherApp.IsUri(path) && !path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                foreach (var a in args)
                    info.ArgumentList.Add(a);
            using var _ = Process.Start(info);
            return true;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return false;
        }
    }
}
