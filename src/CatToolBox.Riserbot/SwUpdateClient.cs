using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using CatToolBox.Core.Riserbot;

namespace CatToolBox.Riserbot;

public enum SwUpdateOutcome { Success, Failed, Rejected, Unreachable, ConnectionLost, Cancelled }

/// <summary>How an update ended. <see cref="Detail"/> is a technical text for the log (swupdate's last message, an HTTP status), not for translation.</summary>
public sealed record SwUpdateResult(SwUpdateOutcome Outcome, string Detail = "");

/// <summary>What the update tab needs from the client; the view model is tested against a fake of it.</summary>
public interface ISwUpdateClient
{
    Task<SwUpdateResult> UploadAsync(string path, IProgress<double> uploadFraction, IProgress<SwUpdateEvent> events, CancellationToken ct);
}

/// <summary>
/// Installs a .swu through swupdate's web server on the Pi (no authentication, no token):
///   1. open the websocket /ws (progress comes from there)
///   2. POST /upload as multipart/form-data, field "file", streamed from disk; the 200 only means the installer got the data
///   3. wait for status SUCCESS or FAILURE on the websocket
/// After SUCCESS the device runs its post-update command and reboots, so the socket closing then is still a success.
/// Never throws: every way it can end is an <see cref="SwUpdateOutcome"/>. The <see cref="HttpClient"/> must have no timeout.
/// </summary>
public sealed class SwUpdateClient(IRiserbotSettingsStore settings, HttpClient http, TimeSpan? finishTimeout = null) : ISwUpdateClient
{
    private static readonly TimeSpan DefaultFinishTimeout = TimeSpan.FromMinutes(10);

    public async Task<SwUpdateResult> UploadAsync(string path, IProgress<double> uploadFraction, IProgress<SwUpdateEvent> events, CancellationToken ct)
    {
        var s = settings.Current;
        if (Uri.CheckHostName(s.Host) == UriHostNameType.Unknown)
            return new(SwUpdateOutcome.Unreachable, "host");
        if (!File.Exists(path))
            return new(SwUpdateOutcome.Rejected, "file");

        using var ws = new ClientWebSocket();
        try
        {
            await ws.ConnectAsync(new UriBuilder("ws", s.Host, s.SwUpdatePort, "/ws").Uri, ct);
        }
        catch (Exception ex) when (ex is WebSocketException or HttpRequestException or IOException)
        {
            return new(SwUpdateOutcome.Unreachable, ex.Message);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return new(SwUpdateOutcome.Cancelled);
        }

        var result = new TaskCompletionSource<SwUpdateResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var upload = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var reading = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var reader = Task.Run(() => ReadAsync(ws, events, result, upload, reading.Token));
        try
        {
            var rejected = await PostAsync(s, path, uploadFraction, upload.Token);
            if (rejected is not null)
                return rejected;
            await result.Task.WaitAsync(finishTimeout ?? DefaultFinishTimeout, ct);
            return result.Task.Result;
        }
        catch (TimeoutException)
        {
            return new(SwUpdateOutcome.ConnectionLost, "timeout");
        }
        catch (OperationCanceledException)
        {
            // The user's cancel, or the socket was lost while uploading (the reader cancelled the upload and has the answer).
            return ct.IsCancellationRequested ? new(SwUpdateOutcome.Cancelled) : result.Task.Result;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            return result.Task.IsCompleted ? result.Task.Result : new(SwUpdateOutcome.Unreachable, ex.Message);
        }
        finally
        {
            reading.Cancel();
            ws.Abort();
            await reader;
        }
    }

    /// <summary>Null when the device took the file; otherwise why not.</summary>
    private async Task<SwUpdateResult?> PostAsync(RiserbotSettings s, string path, IProgress<double> fraction, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        var file = new ProgressFileContent(path, fraction);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        // swupdate only needs a file name; a fixed one avoids encoding a Chinese path. .NET leaves simple names unquoted
        // (name=file), while browsers and curl quote them, and swupdate's multipart parser was written against those: quote by hand.
        file.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = "\"file\"", FileName = "\"update.swu\"" };
        form.Add(file);
        using var request = new HttpRequestMessage(HttpMethod.Post, new UriBuilder("http", s.Host, s.SwUpdatePort, "/upload").Uri) { Content = form };
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            return response.IsSuccessStatusCode ? null : new(SwUpdateOutcome.Rejected, $"HTTP {(int)response.StatusCode}");
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            return new(SwUpdateOutcome.Rejected, "file");
        }
    }

    /// <summary>Reads the websocket until a result arrives or the socket ends; a socket lost during the upload also stops the upload.</summary>
    private static async Task ReadAsync(ClientWebSocket ws, IProgress<SwUpdateEvent> events,
        TaskCompletionSource<SwUpdateResult> result, CancellationTokenSource upload, CancellationToken ct)
    {
        var buffer = new byte[8192];
        var lastText = "";
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                using var all = new MemoryStream();
                WebSocketReceiveResult r;
                do
                {
                    r = await ws.ReceiveAsync(buffer, ct);
                    if (r.MessageType == WebSocketMessageType.Close)
                        throw new WebSocketException();
                    all.Write(buffer, 0, r.Count);
                } while (!r.EndOfMessage && all.Length < 65536);

                if (SwUpdateMessages.Parse(Encoding.UTF8.GetString(all.ToArray())) is not { } e)
                    continue;
                events.Report(e);
                if (e.Kind == SwUpdateKind.Message)
                    lastText = e.Text;
                else if (e.Kind == SwUpdateKind.Success)
                    result.TrySetResult(new(SwUpdateOutcome.Success));
                else if (e.Kind == SwUpdateKind.Failure)
                    result.TrySetResult(new(SwUpdateOutcome.Failed, lastText));
                if (result.Task.IsCompleted)
                    return;
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException)
        {
        }
        // Closed without a result: a rebooting device already said SUCCESS, so this one is a lost connection.
        if (result.TrySetResult(new(SwUpdateOutcome.ConnectionLost, "closed")) && !ct.IsCancellationRequested)
            upload.Cancel();
    }
}
