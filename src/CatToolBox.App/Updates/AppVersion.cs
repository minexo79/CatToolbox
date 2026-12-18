using System.Reflection;

namespace CatToolBox.App.Updates;

/// <summary>The version of the running app (<c>0.3.2</c>), without the commit hash a local build appends.</summary>
public static class AppVersion
{
    public static string Current { get; } =
        (Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
         ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
         ?? "?").Split('+')[0];
}
