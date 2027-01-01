using CatToolBox.Core.Desktop;

namespace CatToolBox.Core.Tests;

public sealed class FloatingPlacementTests
{
    private static readonly ScreenArea Main = new("MAIN", new PixelRect(0, 0, 1920, 1040), IsPrimary: true);
    private static readonly ScreenArea Left = new("LEFT", new PixelRect(-1280, -200, 1280, 1024), IsPrimary: false);
    private static readonly ScreenArea[] Screens = [Main, Left];

    [Theory]
    [InlineData(10, 500, ScreenEdge.Left)]
    [InlineData(1800, 500, ScreenEdge.Right)]
    [InlineData(900, 20, ScreenEdge.Top)]
    [InlineData(900, 960, ScreenEdge.Bottom)]
    public void A_dropped_button_snaps_to_the_nearest_edge(int x, int y, ScreenEdge edge)
    {
        var position = FloatingPlacement.Snap(new PixelRect(x, y, 48, 48), Screens);

        Assert.Equal("MAIN", position.Screen);
        Assert.Equal(edge, position.Edge);
    }

    [Theory]
    [InlineData(ScreenEdge.Left, 0, 496)]
    [InlineData(ScreenEdge.Right, 1872, 496)]
    [InlineData(ScreenEdge.Top, 936, 0)]
    [InlineData(ScreenEdge.Bottom, 936, 992)]
    public void A_placed_button_touches_its_edge_inside_the_work_area(ScreenEdge edge, int x, int y)
    {
        var rect = FloatingPlacement.Place(new FloatingPosition("MAIN", edge, 0.5), 48, 48, Screens);

        Assert.Equal(new PixelRect(x, y, 48, 48), rect);
    }

    [Fact]
    public void Snap_then_place_keeps_the_place_along_the_edge()
    {
        var position = FloatingPlacement.Snap(new PixelRect(5, 300, 48, 48), Screens);

        Assert.Equal(new PixelRect(0, 300, 48, 48), FloatingPlacement.Place(position, 48, 48, Screens));
    }

    [Fact]
    public void A_screen_at_negative_coordinates_is_snapped_to_and_restored()
    {
        var position = FloatingPlacement.Snap(new PixelRect(-1270, 100, 48, 48), Screens);

        Assert.Equal(("LEFT", ScreenEdge.Left), (position.Screen, position.Edge));
        Assert.Equal(new PixelRect(-1280, 100, 48, 48), FloatingPlacement.Place(position, 48, 48, Screens));
    }

    [Fact]
    public void A_button_dropped_outside_every_screen_goes_to_the_closest_one()
    {
        var position = FloatingPlacement.Snap(new PixelRect(2500, 500, 48, 48), Screens);

        Assert.Equal(("MAIN", ScreenEdge.Right), (position.Screen, position.Edge));
    }

    // A bookmark is longer across its edge than along it, and turns when it changes edge.
    [Theory]
    [InlineData(876, 10, 88, 48, ScreenEdge.Top, 0.4786324786324786)]     // middle at x 920
    [InlineData(10, 450, 48, 88, ScreenEdge.Left, 0.4737903225806452)]    // middle at y 494
    public void The_place_along_the_new_edge_is_under_the_middle_of_the_dropped_button(
        int x, int y, int width, int height, ScreenEdge edge, double offset)
    {
        var position = FloatingPlacement.Snap(new PixelRect(x, y, width, height), [Main]);

        Assert.Equal(edge, position.Edge);
        Assert.Equal(offset, position.Offset, 6);
    }

    [Fact]
    public void Dragged_past_a_corner_the_offset_stays_within_the_edge()
    {
        var position = FloatingPlacement.Snap(new PixelRect(-20, 2000, 48, 48), [Main]);

        Assert.InRange(position.Offset, 0, 1);
    }

    [Fact]
    public void A_missing_screen_falls_back_to_the_primary_one()
    {
        var rect = FloatingPlacement.Place(new FloatingPosition("GONE", ScreenEdge.Right, 1), 48, 48, [Left, Main]);

        Assert.Equal(new PixelRect(1872, 992, 48, 48), rect);
    }

    [Fact]
    public void A_work_area_smaller_than_the_button_does_not_throw()
    {
        var tiny = new ScreenArea("T", new PixelRect(10, 10, 30, 30), IsPrimary: true);

        var position = FloatingPlacement.Snap(new PixelRect(0, 0, 48, 48), [tiny]);

        Assert.Equal(new PixelRect(10, 10, 48, 48), FloatingPlacement.Place(position with { Edge = ScreenEdge.Left }, 48, 48, [tiny]));
    }

    [Theory]
    [InlineData(7, ScreenEdge.Left, 1, ScreenEdge.Left)]
    [InlineData(-1, ScreenEdge.Top, 0, ScreenEdge.Top)]
    [InlineData(double.NaN, (ScreenEdge)99, 0.5, ScreenEdge.Right)]
    public void A_stored_position_is_normalised(double offset, ScreenEdge edge, double expectedOffset, ScreenEdge expectedEdge)
    {
        var position = new FloatingPosition(null!, edge, offset).Normalize();

        Assert.Equal(new FloatingPosition("", expectedEdge, expectedOffset), position);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(4, -4, false)]
    [InlineData(5, 0, true)]
    [InlineData(0, -5, true)]
    public void Only_a_move_beyond_the_threshold_is_a_drag(int dx, int dy, bool drag)
        => Assert.Equal(drag, FloatingPlacement.IsDrag(dx, dy, 4, 4));

    [Theory]
    [InlineData(0, 0, 1920, 1080, false, true)]
    [InlineData(0, 0, 1920, 1040, false, false)]
    [InlineData(-8, -8, 1936, 1096, true, false)]   // maximized window with a title bar, taskbar auto-hidden
    public void Full_screen_means_covering_the_whole_screen(int x, int y, int width, int height, bool maximized, bool expected)
        => Assert.Equal(expected, FloatingPlacement.IsFullscreen(new PixelRect(x, y, width, height), new PixelRect(0, 0, 1920, 1080), maximized));
}
