using System.Net;

namespace CatToolBox.Riserbot;

/// <summary>A file sent as an HTTP body in 80 KB pieces, never held in memory; reports the fraction sent (0–1) after each piece.</summary>
internal sealed class ProgressFileContent(string path, IProgress<double> progress) : HttpContent
{
    private const int Piece = 81920;

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        SerializeToStreamAsync(stream, context, CancellationToken.None);

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken ct)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, Piece, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var buffer = new byte[Piece];
        long sent = 0;
        int n;
        while ((n = await file.ReadAsync(buffer, ct)) > 0)
        {
            await stream.WriteAsync(buffer.AsMemory(0, n), ct);
            sent += n;
            progress.Report(file.Length == 0 ? 1 : (double)sent / file.Length);
        }
    }

    protected override bool TryComputeLength(out long length)
    {
        length = new FileInfo(path).Length;
        return true;
    }
}
