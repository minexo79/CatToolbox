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
///   app menu (next to the Apple menu): About and Settings… (⌘,).
/// </summary>
public static class MacMenus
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

        var appMenu = new NativeMenu
        {
            Item("Nav.About", () => shell.ShowPage(AppPage.About)),
            Item("Nav.Settings", () => shell.ShowPage(AppPage.Settings), new KeyGesture(Key.OemComma, KeyModifiers.Meta)),
        };
        NativeMenu.SetMenu(app, appMenu);

        void Relabel()
        {
            foreach (var (item, key) in labelled)
                item.Header = Translator.Instance.Get(key);
            bar.ToolTipText = Translator.Instance.Get("App.Title");
        }
        Relabel();
        Translator.Instance.LanguageChanged += (_, _) => Relabel();
    }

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
