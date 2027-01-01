using OpenCvSharp;
using CatToolBox.Core.Photos;

namespace CatToolBox.Infrastructure.Photos;

/// <summary>
/// Variance of the Laplacian per block of an 8 × 8 grid; the score is the mean of the sharpest tenth, so a blurred
/// background (shallow depth of field) does not count against a sharp subject.
/// </summary>
public sealed class SharpnessScorer : ISharpnessScorer
{
    private const int LongSide = 1024;
    private const int Grid = 8;
    private const int TopBlocks = 7;   // the sharpest 10 % of 64

    public double? Score(string jpegPath)
    {
        try
        {
            // Read the bytes ourselves: Cv2.ImRead cannot open a path with Chinese characters on Windows.
            using var source = Cv2.ImDecode(File.ReadAllBytes(jpegPath), ImreadModes.Grayscale);
            if (source.Empty() || source.Width < Grid || source.Height < Grid)
                return null;

            var scale = Math.Min(1.0, (double)LongSide / Math.Max(source.Width, source.Height));
            using var small = new Mat();
            Cv2.Resize(source, small, new Size(), scale, scale, InterpolationFlags.Area);
            using var smooth = new Mat();
            Cv2.GaussianBlur(small, smooth, new Size(3, 3), 0);   // keeps high-ISO noise from counting as detail
            using var edges = new Mat();
            Cv2.Laplacian(smooth, edges, MatType.CV_64F);

            var variances = new List<double>(Grid * Grid);
            int width = edges.Width / Grid, height = edges.Height / Grid;
            if (width == 0 || height == 0)
                return null;
            for (var y = 0; y < Grid; y++)
            {
                for (var x = 0; x < Grid; x++)
                {
                    using var block = new Mat(edges, new Rect(x * width, y * height, width, height));
                    Cv2.MeanStdDev(block, out _, out var deviation);
                    variances.Add(deviation.Val0 * deviation.Val0);
                }
            }

            return variances.OrderByDescending(v => v).Take(TopBlocks).Average();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OpenCVException)
        {
            return null;
        }
    }
}
