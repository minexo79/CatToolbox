namespace CatToolBox.Core.Photos;

public interface ISharpnessScorer
{
    /// <summary>Higher is sharper; null when the picture cannot be read.</summary>
    double? Score(string jpegPath);
}
