using NAudio.Wave;

namespace CatToolBox.Infrastructure.Meetings;

/// <summary>Turns the bytes a capture device delivers into mono samples.</summary>
public sealed class CaptureConverter
{
    private readonly BufferedWaveProvider _buffer;
    private readonly ISampleProvider _samples;

    public CaptureConverter(WaveFormat format)
    {
        _buffer = new BufferedWaveProvider(format) { ReadFully = false, DiscardOnBufferOverflow = true };
        _samples = _buffer.ToSampleProvider();
    }

    public float[] ToMono(byte[] data, int count)
    {
        // Loopback capture starts with an empty packet, and NAudio throws when asked to read nothing.
        if (count == 0)
            return [];
        var format = _buffer.WaveFormat;
        _buffer.AddSamples(data, 0, count);
        var chunk = new float[count / (format.BitsPerSample / 8)];
        var read = _samples.Read(chunk, 0, chunk.Length);
        return read > 0 ? AudioMath.ToMono(chunk.AsSpan(0, read), format.Channels) : [];
    }
}
