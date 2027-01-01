using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Shell;

namespace CatToolBox.UI.Windows;

/// <summary>
/// A window that draws its own title bar, so it follows the theme. Look: Themes/Controls/Window.xaml.
/// The bar holds the title and the minimize / maximize / close buttons; dragging it and snapping work as usual.
/// With <see cref="ShowTitleBar"/> off, the buttons float over the top right of the content instead.
/// </summary>
public class UiWindow : Window
{
    public const double CaptionHeight = 32;

    /// <summary>The strip that still drags a window without a title bar: no more than the empty margin above a page.</summary>
    public const double SlimCaptionHeight = 20;

    public static readonly DependencyProperty ShowTitleBarProperty = DependencyProperty.Register(
        nameof(ShowTitleBar), typeof(bool), typeof(UiWindow), new PropertyMetadata(true, OnShowTitleBarChanged));

    public bool ShowTitleBar
    {
        get => (bool)GetValue(ShowTitleBarProperty);
        set => SetValue(ShowTitleBarProperty, value);
    }

    private static void OnShowTitleBarChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // A WindowChrome is frozen once in use, so a changed copy replaces it.
        var chrome = (WindowChrome)WindowChrome.GetWindowChrome((Window)d).Clone();
        chrome.CaptionHeight = (bool)e.NewValue ? CaptionHeight : SlimCaptionHeight;
        WindowChrome.SetWindowChrome((Window)d, chrome);
    }

    /// <summary>How far a maximized window reaches past the screen.</summary>
    public static Thickness MaximizedPadding
    {
        get
        {
            var border = SystemParameters.WindowResizeBorderThickness;
            var extra = SystemParameters.FixedFrameVerticalBorderWidth;
            return new Thickness(border.Left + extra, border.Top + extra, border.Right + extra, border.Bottom + extra);
        }
    }

    private const int CornerPreferenceAttribute = 33, DoNotRound = 1;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    // Windows 11 rounds every top-level window unless asked not to; older versions ignore the request.
    private void SquareCorners()
    {
        var preference = DoNotRound;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, CornerPreferenceAttribute, ref preference, sizeof(int));
    }

    public UiWindow()
    {
        SetResourceReference(StyleProperty, typeof(UiWindow));
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = CaptionHeight,
            ResizeBorderThickness = SystemParameters.WindowResizeBorderThickness,
            GlassFrameThickness = new Thickness(0, 0, 0, 1),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        SourceInitialized += (_, _) =>
        {
            SquareCorners();
            // With a custom chrome, a window sized to its content keeps room for the system frame (an empty band): measure again.
            if (SizeToContent != SizeToContent.Manual) InvalidateMeasure();
        };
        CommandBindings.Add(new CommandBinding(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.MaximizeWindowCommand, (_, _) => SystemCommands.MaximizeWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.RestoreWindowCommand, (_, _) => SystemCommands.RestoreWindow(this)));
        CommandBindings.Add(new CommandBinding(SystemCommands.CloseWindowCommand, (_, _) => Close()));
    }
}
