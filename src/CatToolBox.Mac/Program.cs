using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;

namespace CatToolBox.Mac;

internal static partial class Program
{
    /// <summary>
    /// Entry point. The app keeps running with no window open (menu bar item, Dock icon, scheduled checks); only Quit
    /// in a menu or ⌘Q ends it, so the lifetime shuts down explicitly. Startup itself is in <see cref="App"/>.
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        WaitForDisplay();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    // Also used by the Avalonia designer and the headless tests.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Avalonia's Hide / Quit entries are English only; MacMenus adds them in the app's language.
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
            .LogToTrace();

    /// <summary>
    /// Avalonia's macOS renderer creates a display link at startup, which fails while every display sleeps (screen asleep
    /// or locked, lid closed) and the app would crash ("not able to start the RenderTimer", -6661). A launch at such a
    /// moment waits until a display is active; once running, a sleeping display only pauses drawing.
    /// </summary>
    private static void WaitForDisplay()
    {
        while (CGGetActiveDisplayList(0, IntPtr.Zero, out var count) == 0 && count == 0)
            Thread.Sleep(TimeSpan.FromSeconds(2));
    }

    [LibraryImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static partial int CGGetActiveDisplayList(uint maxDisplays, IntPtr activeDisplays, out uint displayCount);
}
