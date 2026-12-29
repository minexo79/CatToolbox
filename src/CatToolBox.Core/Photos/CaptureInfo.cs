namespace CatToolBox.Core.Photos;

/// <summary>When and with what a unit was taken. <paramref name="Uncertain"/>: the time is the file's creation time.</summary>
public sealed record CaptureInfo(DateTime Local, bool Uncertain, string Camera);

public interface IMediaDateReader
{
    CaptureInfo Read(PhotoUnit unit);
}
