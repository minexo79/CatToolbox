using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace CatToolBox.Mac.Platform;

/// <summary>
/// macOS notifications through libCatNotify (UserNotifications). No app types: the host adapts this to its toast service.
/// </summary>
/// <remarks>
/// Steps: <see cref="Start"/> loads <c>libCatNotify.dylib</c> from the application directory, then registers the click
/// and authorization callbacks and asks for alert and sound permission. <see cref="Show"/> enqueues one banner; the
/// native library copies an image before attaching it, and still shows the banner when that copy fails.
/// Failure: <see cref="Start"/> returns false (and does not throw) when the library is missing, the process has no
/// bundle identifier, or the native start call fails. <see cref="Show"/> returns false when start has not succeeded
/// or the native call does not accept the request.
/// Threading: <see cref="Clicked"/> and <see cref="AuthorizationChanged"/> may run on any thread. The identifier
/// string is a managed copy and stays valid after the callback returns.
/// The project that compiles this file must set <c>AllowUnsafeBlocks</c>.
/// </remarks>
[SupportedOSPlatform("macos")]
public static partial class MacNotificationCenter
{
    /// <summary>Fires with the clicked notification's identifier. May run on any thread.</summary>
    public static event Action<string>? Clicked;

    /// <summary>Fires with the authorization result (<c>true</c> when alerts were granted). May run on any thread.</summary>
    public static event Action<bool>? AuthorizationChanged;

    private static bool _started;

    static MacNotificationCenter()
    {
        NativeLibrary.SetDllImportResolver(typeof(MacNotificationCenter).Assembly, Resolve);
    }

    /// <summary>
    /// Loads the native library and requests notification authorization.
    /// Returns false when this process is unbundled or libCatNotify.dylib is not next to the app. Never throws.
    /// </summary>
    public static unsafe bool Start()
    {
        if (_started)
            return true;
        try
        {
            var path = LibraryPath();
            if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out _))
                return false;
            if (cat_notify_start(&OnClick, &OnAuthorization) != 0)
                return false;
            _started = true;
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            // A missing or broken library means no notifications, not a failed start.
            return false;
        }
    }

    /// <summary>
    /// Enqueues a notification. <paramref name="imagePath"/> may be null. Returns false when the request is not submitted.
    /// </summary>
    public static bool Show(string id, string title, string body, string? imagePath)
    {
        return _started && cat_notify_show(id, title, body, imagePath) == 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnClick(IntPtr identifier)
    {
        var id = Marshal.PtrToStringUTF8(identifier);
        if (id is null)
            return;
        Clicked?.Invoke(id);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnAuthorization(int granted)
    {
        AuthorizationChanged?.Invoke(granted != 0);
    }

    private static IntPtr Resolve(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!libraryName.Equals("CatNotify", StringComparison.Ordinal))
            return IntPtr.Zero;
        return NativeLibrary.TryLoad(LibraryPath(), out var handle) ? handle : IntPtr.Zero;
    }

    private static string LibraryPath() => Path.Combine(AppContext.BaseDirectory, "libCatNotify.dylib");

    [LibraryImport("CatNotify")]
    private static unsafe partial int cat_notify_start(
        delegate* unmanaged[Cdecl]<IntPtr, void> onClick,
        delegate* unmanaged[Cdecl]<int, void> onAuthorization);

    [LibraryImport("CatNotify", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int cat_notify_show(string id, string title, string body, string? imagePath);
}
