using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CatToolBox.Core.Riserbot;
using CatToolBox.Riserbot;
using Windows.Media.Control;

namespace CatToolBox.App.Services;

/// <summary>
/// What the PC is playing, from the Windows media session (the same one the volume flyout shows: Spotify, browsers, players).
/// Follows whichever session Windows calls current. Playing and paused count; stopped or closed is "nothing playing".
/// The cover is scaled to at most <see cref="CoverSize"/> px and re-encoded as JPEG so it fits the Pi's message size.
/// </summary>
public sealed class WindowsMediaSource : IMediaSource, IMediaControl, IDisposable
{
    public const int CoverSize = 96;

    private readonly object _gate = new();
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;

    public event EventHandler? Changed;

    public void Dispose()
    {
        lock (_gate)
        {
            if (_manager is not null)
                _manager.CurrentSessionChanged -= OnCurrentSessionChanged;
            Detach();
        }
    }

    public async Task<MediaNow?> ReadAsync(CancellationToken ct)
    {
        var manager = await EnsureManagerAsync(ct);
        var session = manager.GetCurrentSession();
        if (session is null)
            return null;

        var playback = session.GetPlaybackInfo();
        var status = playback.PlaybackStatus;
        if (status is not (GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing or GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused))
            return null;
        var playing = status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

        var props = await session.TryGetMediaPropertiesAsync().AsTask(ct);
        var timeline = session.GetTimelineProperties();
        var duration = (long)(timeline.EndTime - timeline.StartTime).TotalMilliseconds;
        var position = (long)timeline.Position.TotalMilliseconds;
        if (playing && timeline.LastUpdatedTime > DateTimeOffset.MinValue)   // the player reports the position as of its last update
            position += Math.Max(0, (long)(DateTimeOffset.UtcNow - timeline.LastUpdatedTime).TotalMilliseconds);

        return new MediaNow(
            AppName(session.SourceAppUserModelId), props.Title ?? "", props.Artist ?? "", props.AlbumTitle ?? "",
            playing, duration > 0 ? duration : null, duration > 0 ? position : null, await CoverAsync(props, ct));
    }

    public async Task<bool> ControlAsync(MediaAction action)
    {
        var session = (await EnsureManagerAsync(CancellationToken.None)).GetCurrentSession();
        if (session is null)
            return false;
        return action switch
        {
            MediaAction.PlayPause => await session.TryTogglePlayPauseAsync(),
            MediaAction.Next => await session.TrySkipNextAsync(),
            MediaAction.Previous => await session.TrySkipPreviousAsync(),
            _ => false,
        };
    }

    private async Task<GlobalSystemMediaTransportControlsSessionManager> EnsureManagerAsync(CancellationToken ct)
    {
        lock (_gate)
        {
            if (_manager is not null)
                return _manager;
        }
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(ct);
        lock (_gate)
        {
            if (_manager is not null)
                return _manager;
            _manager = manager;
            manager.CurrentSessionChanged += OnCurrentSessionChanged;
            Attach();
            return manager;
        }
    }

    private void OnCurrentSessionChanged(GlobalSystemMediaTransportControlsSessionManager sender, CurrentSessionChangedEventArgs args)
    {
        lock (_gate)
        {
            Detach();
            Attach();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Attach()
    {
        _session = _manager?.GetCurrentSession();
        if (_session is null)
            return;
        _session.MediaPropertiesChanged += OnSessionChanged;
        _session.PlaybackInfoChanged += OnSessionChanged;
        _session.TimelinePropertiesChanged += OnSessionChanged;
    }

    private void Detach()
    {
        if (_session is null)
            return;
        _session.MediaPropertiesChanged -= OnSessionChanged;
        _session.PlaybackInfoChanged -= OnSessionChanged;
        _session.TimelinePropertiesChanged -= OnSessionChanged;
        _session = null;
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args) => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>"Spotify.exe" → "Spotify"; a packaged app's id ("Foo.Bar_8wekyb3d8bbwe!App") is shown as its last readable part.</summary>
    public static string AppName(string? appUserModelId)
    {
        var id = appUserModelId ?? "";
        var bang = id.IndexOf('!');
        if (bang > 0)
            id = id[..bang];
        var underscore = id.IndexOf('_');
        if (underscore > 0)
            id = id[..underscore];
        if (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            id = id[..^4];
        var dot = id.LastIndexOf('.');
        return dot >= 0 && dot < id.Length - 1 ? id[(dot + 1)..] : id;
    }

    private static async Task<byte[]?> CoverAsync(GlobalSystemMediaTransportControlsSessionMediaProperties props, CancellationToken ct)
    {
        try
        {
            if (props.Thumbnail is not { } reference)
                return null;
            using var winrt = await reference.OpenReadAsync().AsTask(ct);
            using var raw = new MemoryStream();
            await winrt.AsStreamForRead().CopyToAsync(raw, ct);
            raw.Position = 0;
            return Encode(raw);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;   // a cover that cannot be read is no cover; the track is still shown
        }
    }

    /// <summary>Scales to at most <see cref="CoverSize"/> px on the longer side and writes a JPEG, lowering the quality until it fits.</summary>
    public static byte[]? Encode(Stream image)
    {
        var frame = BitmapDecoder.Create(image, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        var scale = Math.Min(1.0, CoverSize / (double)Math.Max(frame.PixelWidth, frame.PixelHeight));
        BitmapSource source = scale < 1 ? new TransformedBitmap(frame, new ScaleTransform(scale, scale)) : frame;
        source = new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0);   // JPEG has no alpha
        source.Freeze();
        foreach (var quality in new[] { 80, 60, 40 })
        {
            var encoder = new JpegBitmapEncoder { QualityLevel = quality };
            encoder.Frames.Add(BitmapFrame.Create(source));
            using var output = new MemoryStream();
            encoder.Save(output);
            if (output.Length <= MediaFrames.MaxArtBytes)
                return output.ToArray();
        }
        return null;
    }
}
