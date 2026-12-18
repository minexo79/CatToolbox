using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.App.Startup;

namespace CatToolBox.Mac.Platform;

/// <summary>
/// The three macOS menus, all built from the shared <see cref="AppMenu"/> and relabelled when the language changes:
///   menu bar item (the Windows tray): every entry; a click opens the menu (macOS has no double-click on it);
///   Dock menu (the Windows jump list): the entries that have a command-line switch; the Dock adds Show and Quit itself;
///   app menu (next to the Apple menu): About CatToolBox, Settings… (⌘,), Hide (⌘H), Hide Others (⌥⌘H), Show All,
///   Quit (⌘Q). Avalonia's own standard entries are English only, so Program turns them off and they are built here;
///   the Services submenu is left out because Avalonia keeps the flag that marks it internal. App.axaml declares that
///   menu: Avalonia exports the application's menu once at startup and never notices a replacement set later, so the
///   entries go into the declared menu.
/// </summary>
public static partial class MacMenus
{
    public static void Install(Application app, AppCommandRunner commands, IAppShell shell)
    {
        var labelled = new List<(NativeMenuItem Item, string Key)>();
        NativeMenuItem Item(string key, Action run, KeyGesture? gesture = null)
        {
            var item = new NativeMenuItem { Gesture = gesture };
            item.Click += (_, _) => run();
            labelled.Add((item, key));
            return item;
        }

        var barMenu = new NativeMenu();
        foreach (var (command, key, _) in AppMenu.Items)
        {
            if (command == AppCommand.Exit)
                barMenu.Add(new NativeMenuItemSeparator());
            barMenu.Add(Item(command == AppCommand.Exit ? "Mac.Quit" : key, () => commands.Run(command)));
        }
        var bar = new TrayIcon { Icon = MenuBarIcon(), Menu = barMenu, IsVisible = true };
        MacOSProperties.SetIsTemplateIcon(bar, true);   // drawn in black; macOS recolours it for light and dark menu bars
        TrayIcon.SetIcons(app, [bar]);

        var dockMenu = new NativeMenu();
        foreach (var (command, key, argument) in AppMenu.Items)
            if (argument is not null)
                dockMenu.Add(Item(key, () => commands.Run(command)));
        NativeDock.SetMenu(app, dockMenu);

        var appMenu = NativeMenu.GetMenu(app) ?? throw new InvalidOperationException("App.axaml declares the app menu.");
        appMenu.Add(Item("Mac.About", () => shell.ShowPage(AppPage.About)));
        appMenu.Add(Item("Mac.Settings", () => shell.ShowPage(AppPage.Settings), new KeyGesture(Key.OemComma, KeyModifiers.Meta)));
        appMenu.Add(new NativeMenuItemSeparator());
        appMenu.Add(Item("Mac.Menu.Hide", () => SendToApplication("hide:"), new KeyGesture(Key.H, KeyModifiers.Meta)));
        appMenu.Add(Item("Mac.Menu.HideOthers", () => SendToApplication("hideOtherApplications:"), new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt)));
        appMenu.Add(Item("Mac.Menu.ShowAll", () => SendToApplication("unhideAllApplications:")));
        appMenu.Add(new NativeMenuItemSeparator());
        appMenu.Add(Item("Mac.Quit", shell.Exit, new KeyGesture(Key.Q, KeyModifiers.Meta)));

        void Relabel()
        {
            foreach (var (item, key) in labelled)
                item.Header = Translator.Instance.Get(key);
            bar.ToolTipText = Translator.Instance.Get("App.Title");
        }
        Relabel();
        Translator.Instance.LanguageChanged += (_, _) => Relabel();
    }

    /// <summary>Sends an NSApplication action (hide:, hideOtherApplications:, unhideAllApplications:). Menu clicks arrive on the main thread.</summary>
    private static void SendToApplication(string action)
    {
        var application = MessageSend(GetClass("NSApplication"), RegisterSelector("sharedApplication"));
        MessageSend(application, RegisterSelector(action), IntPtr.Zero);
    }

    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr GetClass(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial IntPtr RegisterSelector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial IntPtr MessageSend(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void MessageSend(IntPtr receiver, IntPtr selector, IntPtr sender);

    /// <summary>The menu bar picture: the toolbox with the cat's head cut out, as an 18 pt template image (36 px for Retina).</summary>
    private static WindowIcon MenuBarIcon()
    {
        var body = new CombinedGeometry(GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(2, 6, 14, 10), 2.2, 2.2),
            Geometry.Parse("M 6 14.2 L 6 9 L 7.6 10.4 L 10.4 10.4 L 12 9 L 12 14.2 Z"));
        var handle = new RectangleGeometry(new Rect(6.2, 2.6, 5.6, 4.2), 1.4, 1.4);
        using var bitmap = new RenderTargetBitmap(new PixelSize(36, 36), new Vector(192, 192));
        using (var context = bitmap.CreateDrawingContext())
        {
            context.DrawGeometry(Brushes.Black, null, body);
            context.DrawGeometry(null, new Pen(Brushes.Black, 1.6), handle);
        }
        using var png = new MemoryStream();
        bitmap.Save(png, new PngBitmapEncoderOptions());
        png.Position = 0;
        return new WindowIcon(png);
    }
}
