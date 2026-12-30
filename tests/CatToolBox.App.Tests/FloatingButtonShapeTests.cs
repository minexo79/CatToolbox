using CatToolBox.App.Views;
using CatToolBox.Core.Desktop;

namespace CatToolBox.App.Tests;

public sealed class FloatingButtonShapeTests
{
    // Flat against the screen edge, rounded towards the screen; the icon sits in the rounded end.
    [Theory]
    [InlineData(ScreenEdge.Right, 88, 48, "24,0,0,24", "1.5,1.5,0,1.5", "Left", "Center")]
    [InlineData(ScreenEdge.Left, 88, 48, "0,24,24,0", "0,1.5,1.5,1.5", "Right", "Center")]
    [InlineData(ScreenEdge.Top, 48, 88, "0,0,24,24", "1.5,0,1.5,1.5", "Center", "Bottom")]
    [InlineData(ScreenEdge.Bottom, 48, 88, "24,24,0,0", "1.5,1.5,1.5,0", "Center", "Top")]
    public void The_bookmark_is_flat_on_its_edge_and_round_towards_the_screen(
        ScreenEdge edge, double width, double height, string corners, string border, string horizontal, string vertical)
    {
        var shape = FloatingButtonShape.For(edge);

        Assert.Equal((width, height), (shape.Width, shape.Height));
        Assert.Equal(corners, $"{shape.Corners.TopLeft},{shape.Corners.TopRight},{shape.Corners.BottomRight},{shape.Corners.BottomLeft}");
        Assert.Equal(border, FormattableString.Invariant($"{shape.Border.Left},{shape.Border.Top},{shape.Border.Right},{shape.Border.Bottom}"));
        Assert.Equal((horizontal, vertical), (shape.IconHorizontal.ToString(), shape.IconVertical.ToString()));
    }
}
