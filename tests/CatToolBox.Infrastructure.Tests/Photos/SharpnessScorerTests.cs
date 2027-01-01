using OpenCvSharp;
using CatToolBox.Infrastructure.Photos;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests.Photos;

public sealed class SharpnessScorerTests : IDisposable
{
    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private static Mat Checkerboard()
    {
        var image = new Mat(1200, 1600, MatType.CV_8UC1, Scalar.All(40));
        for (var y = 0; y < 1200; y += 50)
            for (var x = (y / 50 % 2) * 50; x < 1600; x += 100)
                Cv2.Rectangle(image, new Rect(x, y, 50, 50), Scalar.All(220), -1);
        return image;
    }

    // A Chinese folder name: Cv2.ImRead cannot open those on Windows.
    private string Save(string name, Mat image)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root.Paths.Root, "照片")).FullName;
        var path = Path.Combine(folder, name);
        Cv2.ImEncode(".jpg", image, out var bytes);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private double Score(string name, Mat image) => new SharpnessScorer().Score(Save(name, image))!.Value;

    [Fact]
    public void A_sharp_picture_scores_far_above_the_same_picture_blurred()
    {
        using var sharp = Checkerboard();
        using var blurred = new Mat();
        Cv2.GaussianBlur(sharp, blurred, new Size(31, 31), 0);

        Assert.True(Score("sharp.jpg", sharp) > Score("blurred.jpg", blurred) * 2.5);
    }

    [Fact]
    public void A_sharp_subject_in_front_of_a_blurred_background_is_not_scored_as_blurred()
    {
        using var sharp = Checkerboard();
        using var blurred = new Mat();
        Cv2.GaussianBlur(sharp, blurred, new Size(31, 31), 0);
        using var shallow = blurred.Clone();
        var centre = new Rect(500, 350, 600, 500);
        using (var from = new Mat(sharp, centre))
        using (var to = new Mat(shallow, centre))
            from.CopyTo(to);

        Assert.True(Score("shallow.jpg", shallow) > Score("sharp.jpg", sharp) * 0.4);
    }

    [Fact]
    public void Something_that_is_not_a_picture_has_no_score()
    {
        var path = Path.Combine(_root.Paths.Root, "bad.jpg");
        Directory.CreateDirectory(_root.Paths.Root);
        File.WriteAllBytes(path, [1, 2, 3]);

        Assert.Null(new SharpnessScorer().Score(path));
        Assert.Null(new SharpnessScorer().Score(path + ".missing"));
    }
}
