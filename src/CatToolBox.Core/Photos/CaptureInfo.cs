namespace CatToolBox.Core.Photos;

/// <summary>When and with what a unit was taken. <paramref name="Uncertain"/>: the time is the file's creation time.</summary>
public sealed record CaptureInfo(DateTime Local, bool Uncertain, string Camera);

/// <summary>The shooting values of a picture as one line ("ISO 200   1/1600 s   f/5.6   17.4 mm"); empty when it has none.</summary>
public interface IExposureReader
{
    string Read(string path);
}

public interface IMediaDateReader
{
    CaptureInfo Read(PhotoUnit unit);
}
