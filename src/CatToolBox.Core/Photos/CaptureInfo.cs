namespace CatToolBox.Core.Photos;

/// <summary>When and with what a unit was taken. <paramref name="Uncertain"/>: the time is the file's creation time.</summary>
public sealed record CaptureInfo(DateTime Local, bool Uncertain, string Camera);

/// <summary>What is shown about the picture under review; a value the file does not carry is empty.</summary>
public sealed record PhotoInfo
{
    public string Taken { get; init; } = "";
    public string Camera { get; init; } = "";
    public string Lens { get; init; } = "";
    public string Iso { get; init; } = "";
    public string Shutter { get; init; } = "";
    public string Aperture { get; init; } = "";
    public string FocalLength { get; init; } = "";
    public string Compensation { get; init; } = "";
    public string Dimensions { get; init; } = "";
    public string Size { get; init; } = "";
}

public interface IPhotoInfoReader
{
    PhotoInfo Read(string path);
}

public interface IMediaDateReader
{
    CaptureInfo Read(PhotoUnit unit);
}
