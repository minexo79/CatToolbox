using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Desktop;

namespace CatToolBox.App.Views;

/// <summary>
/// The bookmark-shaped button on a screen edge. Press and move beyond the system drag distance = drag, let go = snap to the nearest
/// edge; otherwise the click opens the menu. Once a second it hides for a full-screen window on its monitor, and puts
/// itself back where it belongs (resolution, scaling, monitor or taskbar changes) and on top.
/// </summary>
public partial class FloatingButtonWindow : Window
{
    private readonly ContextMenu _menu;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private nint _handle;
    private (int X, int Y)? _pressed;   // cursor at mouse down, while a button is held
    private PixelRect _start;           // window at mouse down
    private bool _dragging;

    public FloatingButtonWindow(ContextMenu menu, FloatingPosition position)
    {
        InitializeComponent();
        _menu = menu;
        Position = position;
        ApplyShape();
        Picture.Source = LargestFrame("pack://application:,,,/CatToolBox.App;component/Assets/app.ico");
        Face.MouseLeftButtonDown += OnPress;
        Face.MouseMove += OnMove;
        Face.MouseLeftButtonUp += OnRelease;
        Face.LostMouseCapture += (_, _) => _pressed = null;
        Face.MouseRightButtonUp += (_, e) => { e.Handled = true; OpenMenu(); };
        _timer.Tick += (_, _) => Refresh();
        Closed += (_, _) => { _timer.Stop(); _menu.IsOpen = false; };
    }

    /// <summary>Where the button belongs.</summary>
    public FloatingPosition Position { get; private set; }

    /// <summary>Raised when the user has dragged the button somewhere else.</summary>
    public event Action<FloatingPosition>? Moved;

    public void SetRecording(bool recording)
    {
        RecordingDot.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        Face.SetBinding(ToolTipProperty, new System.Windows.Data.Binding($"[{(recording ? "Tray.Recording" : "App.Title")}]")
        {
            Source = Translator.Instance,
            Mode = System.Windows.Data.BindingMode.OneWay,
        });
    }

    public void SetWaiting(bool waiting) => WaitingRing.Visibility = waiting ? Visibility.Visible : Visibility.Collapsed;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        NativeScreens.MakeToolWindow(_handle);
        ApplyPosition();
        _timer.Start();
    }

    private static BitmapSource LargestFrame(string uri)
        => BitmapDecoder.Create(new Uri(uri), BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
            .Frames.MaxBy(f => f.PixelWidth)!;

    private void ApplyShape()
    {
        var shape = FloatingButtonShape.For(Position.Edge);
        (Width, Height) = (shape.Width, shape.Height);
        Face.CornerRadius = shape.Corners;
        Face.BorderThickness = shape.Border;
        Badge.Width = Badge.Height = FloatingButtonShape.Badge;
        Badge.HorizontalAlignment = shape.IconHorizontal;
        Badge.VerticalAlignment = shape.IconVertical;
    }

    private void ApplyPosition()
    {
        var screens = NativeScreens.All();
        if (screens.Count == 0)
            return;
        var now = NativeScreens.WindowRect(_handle);
        var wanted = FloatingPlacement.Place(Position, now.Width, now.Height, screens);
        if (wanted != now)
            NativeScreens.Move(_handle, wanted.X, wanted.Y);
    }

    private void Refresh()
    {
        if (_pressed is not null || _menu.IsOpen)
            return;
        var hide = NativeScreens.FullscreenOver(_handle);
        Visibility = hide ? Visibility.Hidden : Visibility.Visible;
        if (hide)
            return;
        ApplyPosition();
        NativeScreens.BringToTop(_handle);
    }

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        _pressed = NativeScreens.Cursor();
        _start = NativeScreens.WindowRect(_handle);
        _dragging = false;
        Face.CaptureMouse();
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } from)
            return;
        var (x, y) = NativeScreens.Cursor();
        var (dx, dy) = (x - from.X, y - from.Y);
        var (tx, ty) = NativeScreens.DragThreshold();
        _dragging |= FloatingPlacement.IsDrag(dx, dy, tx, ty);
        if (_dragging)
            NativeScreens.Move(_handle, _start.X + dx, _start.Y + dy);
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        if (_pressed is null)
            return;
        var dragged = _dragging;
        _pressed = null;
        Face.ReleaseMouseCapture();
        if (!dragged)
        {
            OpenMenu();
            return;
        }

        var screens = NativeScreens.All();
        if (screens.Count == 0)
            return;
        Position = FloatingPlacement.Snap(NativeScreens.WindowRect(_handle), screens);
        ApplyShape();
        ApplyPosition();
        ApplyPosition();   // a monitor with another scale can resize the window on arrival: place it again
        Moved?.Invoke(Position);
    }

    private void OpenMenu()
    {
        NativeScreens.TakeForeground(_handle);
        _menu.PlacementTarget = Face;
        _menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        _menu.IsOpen = true;
    }
}
