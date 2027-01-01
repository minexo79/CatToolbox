using System.Security.Cryptography;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;
using ICSharpCode.SharpZipLib.BZip2;
using ICSharpCode.SharpZipLib.Tar;

namespace CatToolBox.Infrastructure.Meetings;

public sealed class SpeechModelStore(IAppPaths paths, HttpClient http, ModelPackage package) : ISpeechModelStore
{
    private const string PackageName = "sherpa-onnx-x-asr-480ms-streaming-zipformer-transducer-zh-en-punct-int8-2026-06-05";

    /// <summary>The X-ASR Chinese/English streaming model as sherpa-onnx packages it.</summary>
    public static ModelPackage Package { get; } = new(PackageName,
        new Uri($"https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/{PackageName}.tar.bz2"),
        133895136, "fa5f63d618e5a01526e275a358bb7772e403f84808a4769fba52cffd8160bf74",
        ["encoder.int8.onnx", "decoder.onnx", "joiner.int8.onnx", "tokens.txt"]);

    private readonly Lock _gate = new();
    private Task? _running;
    private CancellationTokenSource? _cancel;

    public string Directory => Path.Combine(paths.ModelsDirectory, package.Name);
    public long DownloadBytes => package.Bytes;
    public double Progress { get; private set; }

    public ModelState State =>
        _running is not null ? ModelState.Downloading
        : package.Files.All(f => File.Exists(Path.Combine(Directory, f))) ? ModelState.Ready
        : ModelState.Missing;

    public event EventHandler? Changed;

    public Task DownloadAsync(CancellationToken ct = default)
    {
        TaskCompletionSource done;
        CancellationTokenSource cancel;
        lock (_gate)
        {
            if (_running is not null)
                return _running;
            done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            cancel = _cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _running = done.Task;
            Progress = 0;
        }

        Raise();
        _ = RunAsync(done, cancel);
        return done.Task;
    }

    public void Cancel()
    {
        lock (_gate)
            _cancel?.Cancel();
    }

    public void Delete()
    {
        Cancel();
        if (System.IO.Directory.Exists(Directory))
            System.IO.Directory.Delete(Directory, recursive: true);
        Progress = 0;
        Raise();
    }

    private async Task RunAsync(TaskCompletionSource done, CancellationTokenSource cancel)
    {
        Exception? error = null;
        try
        {
            await Task.Run(() => FetchAsync(cancel.Token), cancel.Token);
        }
        catch (Exception ex)
        {
            error = ex;
        }

        lock (_gate)
        {
            _running = null;
            _cancel = null;
            cancel.Dispose();
        }

        Raise();
        if (error is null)
            done.SetResult();
        else if (error is OperationCanceledException)
            done.SetCanceled();
        else
            done.SetException(error);
    }

    private async Task FetchAsync(CancellationToken ct)
    {
        var part = Directory + ".tar.bz2.part";
        var temp = Directory + ".tmp";
        System.IO.Directory.CreateDirectory(paths.ModelsDirectory);
        try
        {
            await DownloadFileAsync(part, ct);
            Extract(part, temp, ct);
            if (System.IO.Directory.Exists(Directory))
                System.IO.Directory.Delete(Directory, recursive: true);
            await MoveDirectoryAsync(temp, Directory, ct);
            Progress = 1;
        }
        finally
        {
            File.Delete(part);
            if (System.IO.Directory.Exists(temp))
                System.IO.Directory.Delete(temp, recursive: true);
        }
    }

    // A virus scanner or the indexer can hold the files just written for a moment, and then the folder cannot be moved.
    internal static async Task MoveDirectoryAsync(string from, string to, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                System.IO.Directory.Move(from, to);
                return;
            }
            catch (Exception ex) when (attempt < 25 && ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(200, ct);
            }
        }
    }

    private async Task DownloadFileAsync(string part, CancellationToken ct)
    {
        using var response = await http.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var source = await response.Content.ReadAsStreamAsync(ct))
        await using (var file = File.Create(part))
        {
            var buffer = new byte[81920];
            long total = 0;
            var percent = 0;
            for (int read; (read = await source.ReadAsync(buffer, ct)) > 0;)
            {
                await file.WriteAsync(buffer.AsMemory(0, read), ct);
                hash.AppendData(buffer, 0, read);
                total += read;
                var now = (int)Math.Min(99, total * 100 / Math.Max(1, package.Bytes));
                if (now == percent)
                    continue;
                percent = now;
                Progress = percent / 100.0;
                Raise();
            }
        }

        if (!Convert.ToHexStringLower(hash.GetHashAndReset()).Equals(package.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The downloaded model does not match its checksum.");
    }

    // Only the listed file names are written, all into one folder: paths inside the archive are not trusted.
    private void Extract(string archive, string into, CancellationToken ct)
    {
        System.IO.Directory.CreateDirectory(into);
        using var tar = new TarInputStream(new BZip2InputStream(File.OpenRead(archive)), System.Text.Encoding.UTF8);
        while (tar.GetNextEntry() is { } entry)
        {
            ct.ThrowIfCancellationRequested();
            var name = Path.GetFileName(entry.Name);
            if (entry.IsDirectory || !package.Files.Contains(name))
                continue;
            using var file = File.Create(Path.Combine(into, name));
            tar.CopyEntryContents(file);
        }

        if (!package.Files.All(f => File.Exists(Path.Combine(into, f))))
            throw new InvalidDataException("The model archive is missing a file.");
    }

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);
}
