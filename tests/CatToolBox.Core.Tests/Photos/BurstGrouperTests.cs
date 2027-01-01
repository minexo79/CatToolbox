using CatToolBox.Core.Photos;

namespace CatToolBox.Core.Tests.Photos;

public sealed class BurstGrouperTests
{
    private static GroupInput Shot(string name, double seconds, double? sharpness = 100, string camera = "cam", bool uncertain = false) =>
        new(name, new DateTime(2026, 12, 25, 10, 0, 0).AddSeconds(seconds), uncertain, camera, sharpness);

    private static IReadOnlyList<PhotoGroup> Group(params GroupInput[] shots) => BurstGrouper.Group(shots, new PhotoSettings());

    [Fact]
    public void A_chain_of_shots_two_seconds_apart_is_one_burst_and_a_longer_pause_ends_it()
    {
        var group = Assert.Single(Group(Shot("a", 0), Shot("b", 2), Shot("c", 4), Shot("d", 6.1)));

        Assert.Equal(["a", "b", "c"], group.Paths);
    }

    [Fact]
    public void Cameras_are_grouped_apart_and_uncertain_times_not_at_all()
    {
        var groups = Group(Shot("a", 0, camera: "one"), Shot("b", 1, camera: "two"),
            Shot("c", 1.5, camera: "one"), Shot("d", 0.5, uncertain: true), Shot("e", 0.7, uncertain: true));

        Assert.Equal(["a", "c"], Assert.Single(groups).Paths);
    }

    [Fact]
    public void The_sharpest_is_suggested_and_those_below_forty_percent_of_it_are_blurry()
    {
        var group = Assert.Single(Group(Shot("a", 0, 39), Shot("b", 1, 100), Shot("c", 2, 40), Shot("d", 3, null)));

        Assert.Equal("b", group.Suggested);
        Assert.Equal(["a"], group.Blurry);
    }

    [Fact]
    public void Without_any_score_nothing_is_suggested()
    {
        var group = Assert.Single(Group(Shot("a", 0, null), Shot("b", 1, null)));

        Assert.Null(group.Suggested);
        Assert.Empty(group.Blurry);
    }
}
