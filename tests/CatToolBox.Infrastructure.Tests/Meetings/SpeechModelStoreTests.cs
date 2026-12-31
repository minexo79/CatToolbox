using System.Net;
using System.Security.Cryptography;
using System.Text;
using CatToolBox.Core.Meetings;
using CatToolBox.Infrastructure.Meetings;
using ICSharpCode.SharpZipLib.BZip2;
using ICSharpCode.SharpZipLib.Tar;

namespace CatToolBox.Infrastructure.Tests.Meetings;

public sealed class SpeechModelStoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    private static readonly string[] Files = ["encoder.int8.onnx", "tokens.txt"];

    public void Dispose() => Directory.Delete(_root, true);

    private sealed class Server(Func<CancellationToken, Task<byte[]>> answer) : HttpMessageHandler
    {
        public int Requests;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Requests);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(await answer(ct)) };
        }
    }

    private static byte[] Archive(params string[] entries)
    {
        var bytes = new MemoryStream();
        using (var bz = new BZip2OutputStream(bytes) { IsStreamOwner = false })
        using (var tar = new TarOutputStream(bz, Encoding.UTF8) { IsStreamOwner = false })
            foreach (var name in entries)
            {
                var content = Encoding.UTF8.GetBytes("content of " + name);
                var entry = TarEntry.CreateTarEntry(name);
                entry.Size = content.Length;
                tar.PutNextEntry(entry);
                tar.Write(content);
                tar.CloseEntry();
            }
        return bytes.ToArray();
    }

    private SpeechModelStore Store(HttpMessageHandler server, byte[] archive, string? sha = null) =>
        new(new AppPaths(_root), new HttpClient(server), new ModelPackage("model", new Uri("http://test/model.tar.bz2"),
            archive.Length, sha ?? Convert.ToHexStringLower(SHA256.HashData(archive)), Files));

    private static Server Serving(byte[] archive) => new(_ => Task.FromResult(archive));

    private string Models => new AppPaths(_root).ModelsDirectory;

    private string[] Leftovers() => Directory.Exists(Models) ? Directory.GetFileSystemEntries(Models) : [];

    [Fact]
    public async Task Download_verifies_extracts_and_becomes_ready()
    {
        var archive = Archive("model/encoder.int8.onnx", "model/tokens.txt", "model/README.md");
        var store = Store(Serving(archive), archive);
        var states = new List<ModelState>();
        store.Changed += (_, _) => states.Add(store.State);
        Assert.Equal(ModelState.Missing, store.State);

        await store.DownloadAsync();

        Assert.Equal(ModelState.Ready, store.State);
        Assert.Contains(ModelState.Downloading, states);
        Assert.Equal(1, store.Progress);
        Assert.Equal(Path.Combine(Models, "model"), store.Directory);
        Assert.Equal(Files.Order(), Directory.GetFiles(store.Directory).Select(f => Path.GetFileName(f)!).Order());
        Assert.Equal([store.Directory], Leftovers());
    }

    [Fact]
    public async Task Wrong_hash_leaves_nothing_behind()
    {
        var archive = Archive("model/encoder.int8.onnx", "model/tokens.txt");
        var store = Store(Serving(archive), archive, new string('0', 64));

        await Assert.ThrowsAnyAsync<Exception>(() => store.DownloadAsync());

        Assert.Equal(ModelState.Missing, store.State);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task Cancel_leaves_nothing_behind_and_it_can_be_tried_again()
    {
        var archive = Archive("model/encoder.int8.onnx", "model/tokens.txt");
        var first = true;
        var arrived = new TaskCompletionSource();
        var server = new Server(async ct =>
        {
            if (first) { first = false; arrived.SetResult(); await Task.Delay(Timeout.Infinite, ct); }
            return archive;
        });
        var store = Store(server, archive);

        var download = store.DownloadAsync();
        await arrived.Task;
        store.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);
        Assert.Equal(ModelState.Missing, store.State);
        Assert.Empty(Leftovers());

        await store.DownloadAsync();
        Assert.Equal(ModelState.Ready, store.State);
    }

    [Fact]
    public async Task A_broken_connection_leaves_nothing_behind()
    {
        var store = Store(new Server(_ => throw new HttpRequestException("lost")), Archive("model/tokens.txt"));

        await Assert.ThrowsAsync<HttpRequestException>(() => store.DownloadAsync());

        Assert.Equal(ModelState.Missing, store.State);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task Archive_missing_a_file_is_not_ready()
    {
        var archive = Archive("model/tokens.txt");
        var store = Store(Serving(archive), archive);

        await Assert.ThrowsAsync<InvalidDataException>(() => store.DownloadAsync());

        Assert.Equal(ModelState.Missing, store.State);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public async Task Entries_with_parent_paths_are_not_written_outside()
    {
        var archive = Archive("../../encoder.int8.onnx", "model/tokens.txt", "../escape.txt");
        var store = Store(Serving(archive), archive);

        await store.DownloadAsync();

        Assert.False(File.Exists(Path.Combine(_root, "encoder.int8.onnx")));
        Assert.False(File.Exists(Path.Combine(_root, "escape.txt")));
        Assert.True(File.Exists(Path.Combine(store.Directory, "encoder.int8.onnx")));
    }

    [Fact]
    public async Task Two_calls_download_once()
    {
        var archive = Archive("model/encoder.int8.onnx", "model/tokens.txt");
        var gate = new TaskCompletionSource<byte[]>();
        var server = new Server(_ => gate.Task);
        var store = Store(server, archive);

        var one = store.DownloadAsync();
        var two = store.DownloadAsync();
        gate.SetResult(archive);
        await Task.WhenAll(one, two);

        Assert.Equal(1, server.Requests);
    }

    [Fact]
    public async Task A_folder_held_for_a_moment_is_still_moved()
    {
        var root = System.IO.Directory.CreateTempSubdirectory().FullName;
        var from = System.IO.Directory.CreateDirectory(Path.Combine(root, "model.tmp")).FullName;
        File.WriteAllText(Path.Combine(from, "tokens.txt"), "x");
        var scanner = new FileStream(Path.Combine(from, "tokens.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
        var letGo = Task.Delay(400).ContinueWith(_ => scanner.Dispose());

        await SpeechModelStore.MoveDirectoryAsync(from, Path.Combine(root, "model"), CancellationToken.None);

        await letGo;
        Assert.True(File.Exists(Path.Combine(root, "model", "tokens.txt")));
        System.IO.Directory.Delete(root, true);
    }

    [Fact]
    public async Task Delete_removes_the_model()
    {
        var archive = Archive("model/encoder.int8.onnx", "model/tokens.txt");
        var store = Store(Serving(archive), archive);
        await store.DownloadAsync();

        store.Delete();

        Assert.Equal(ModelState.Missing, store.State);
        Assert.Empty(Leftovers());
    }

    [Fact]
    public void The_shipped_package_is_the_pinned_one()
    {
        Assert.Equal("fa5f63d618e5a01526e275a358bb7772e403f84808a4769fba52cffd8160bf74", SpeechModelStore.Package.Sha256);
        Assert.Equal(133895136, SpeechModelStore.Package.Bytes);
        Assert.EndsWith(SpeechModelStore.Package.Name + ".tar.bz2", SpeechModelStore.Package.Url.ToString());
        Assert.Equal(["encoder.int8.onnx", "decoder.onnx", "joiner.int8.onnx", "tokens.txt"], SpeechModelStore.Package.Files);
    }
}
