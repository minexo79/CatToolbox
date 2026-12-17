namespace CatToolBox.App.Startup;

public static class LaunchOptions
{
    /// <summary>Used by the "start with Windows" entry the installer writes; keep in sync with CatToolBox.nsi.</summary>
    public const string MinimizedArgument = "--minimized";

    public static bool StartMinimized(string[] args) => args.Contains(MinimizedArgument);
}
