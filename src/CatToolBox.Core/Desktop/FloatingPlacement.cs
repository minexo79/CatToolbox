namespace CatToolBox.Core.Desktop;

public enum ScreenEdge { Left, Top, Right, Bottom }

/// <summary>A rectangle in the pixels Windows reports; screens left of or above the primary one are negative.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

/// <summary>A monitor: its device name and the part of it not taken by the taskbar.</summary>
public sealed record ScreenArea(string Name, PixelRect Work, bool IsPrimary);

/// <summary>
/// Where the floating button was left: screen, edge, and how far along that edge (0 = top or left end, 1 = bottom or
/// right end). Relative, so it stays on screen when the resolution changes.
/// </summary>
public sealed record FloatingPosition(string Screen, ScreenEdge Edge, double Offset)
{
    /// <summary>Middle of the primary screen's right edge (an unknown screen name means "primary").</summary>
    public static FloatingPosition Default { get; } = new("", ScreenEdge.Right, 0.5);

    public FloatingPosition Normalize() => this with
    {
        Screen = Screen ?? "",
        Edge = Enum.IsDefined(Edge) ? Edge : ScreenEdge.Right,
        Offset = double.IsNaN(Offset) ? 0.5 : Math.Clamp(Offset, 0, 1),
    };
}

/// <summary>The floating button's geometry. No window here: the caller says where the screens and the button are.</summary>
public static class FloatingPlacement
{
    /// <summary>The position for a button let go at <paramref name="window"/>: the nearest edge of the screen under it.</summary>
    public static FloatingPosition Snap(PixelRect window, IReadOnlyList<ScreenArea> screens)
    {
        var x = window.X + window.Width / 2;
        var y = window.Y + window.Height / 2;
        var screen = screens.MinBy(s => DistanceSquared(s.Work, x, y))!;
        var work = screen.Work;

        var (edge, _) = new[]
        {
            (ScreenEdge.Left, x - work.X),
            (ScreenEdge.Right, work.Right - x),
            (ScreenEdge.Top, y - work.Y),
            (ScreenEdge.Bottom, work.Bottom - y),
        }.MinBy(candidate => candidate.Item2);

        // Along its edge the button is as long as its shorter side, whichever way round it was when it was dropped.
        var size = Math.Min(window.Width, window.Height);
        var offset = edge is ScreenEdge.Left or ScreenEdge.Right
            ? Ratio(y - size / 2 - work.Y, work.Height - size)
            : Ratio(x - size / 2 - work.X, work.Width - size);
        return new FloatingPosition(screen.Name, edge, offset);
    }

    /// <summary>The button's rectangle for a stored position; a screen that is gone means the primary one.</summary>
    public static PixelRect Place(FloatingPosition position, int width, int height, IReadOnlyList<ScreenArea> screens)
    {
        var work = (screens.FirstOrDefault(s => s.Name == position.Screen)
            ?? screens.FirstOrDefault(s => s.IsPrimary)
            ?? screens[0]).Work;
        var spanX = Math.Max(0, work.Width - width);
        var spanY = Math.Max(0, work.Height - height);
        var alongX = work.X + (int)Math.Round(position.Offset * spanX);
        var alongY = work.Y + (int)Math.Round(position.Offset * spanY);

        return position.Edge switch
        {
            ScreenEdge.Left => new PixelRect(work.X, alongY, width, height),
            ScreenEdge.Top => new PixelRect(alongX, work.Y, width, height),
            ScreenEdge.Bottom => new PixelRect(alongX, work.Y + spanY, width, height),
            _ => new PixelRect(work.X + spanX, alongY, width, height),
        };
    }

    public static bool IsDrag(int dx, int dy, int thresholdX, int thresholdY)
        => Math.Abs(dx) > thresholdX || Math.Abs(dy) > thresholdY;

    /// <summary>
    /// A window is full screen when it covers its whole monitor, taskbar included. A maximized window with a title bar
    /// does that too when the taskbar hides itself, and does not count.
    /// </summary>
    public static bool IsFullscreen(PixelRect window, PixelRect screenBounds, bool maximizedWithCaption)
        => !maximizedWithCaption
           && window.X <= screenBounds.X && window.Y <= screenBounds.Y
           && window.Right >= screenBounds.Right && window.Bottom >= screenBounds.Bottom;

    private static long DistanceSquared(PixelRect r, int x, int y)
    {
        long dx = Math.Max(Math.Max(r.X - x, 0), x - r.Right);
        long dy = Math.Max(Math.Max(r.Y - y, 0), y - r.Bottom);
        return dx * dx + dy * dy;
    }

    private static double Ratio(int distance, int span) => span <= 0 ? 0 : Math.Clamp((double)distance / span, 0, 1);
}
