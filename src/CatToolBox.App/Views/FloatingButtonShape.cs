using System.Windows;
using CatToolBox.Core.Desktop;

namespace CatToolBox.App.Views;

/// <summary>
/// The floating button as a bookmark: flat against its screen edge, round towards the screen, with the icon in the
/// round end. Sizes are logical pixels.
/// </summary>
public sealed record FloatingButtonShape(
    double Width, double Height, CornerRadius Corners, Thickness Border,
    HorizontalAlignment IconHorizontal, VerticalAlignment IconVertical)
{
    /// <summary>Across the edge it sits on.</summary>
    public const double Length = 88;

    /// <summary>Along the edge; also the side of the icon's square.</summary>
    public const double Depth = 48;

    private const double Round = Depth / 2, Line = 1.5;

    public static FloatingButtonShape For(ScreenEdge edge) => edge switch
    {
        ScreenEdge.Left => new(Length, Depth, new(0, Round, Round, 0), new(0, Line, Line, Line),
            HorizontalAlignment.Right, VerticalAlignment.Center),
        ScreenEdge.Top => new(Depth, Length, new(0, 0, Round, Round), new(Line, 0, Line, Line),
            HorizontalAlignment.Center, VerticalAlignment.Bottom),
        ScreenEdge.Bottom => new(Depth, Length, new(Round, Round, 0, 0), new(Line, Line, Line, 0),
            HorizontalAlignment.Center, VerticalAlignment.Top),
        _ => new(Length, Depth, new(Round, 0, 0, Round), new(Line, Line, 0, Line),
            HorizontalAlignment.Left, VerticalAlignment.Center),
    };
}
