namespace CatToolBox.Core.Meetings;

/// <summary>What the meeting page shows about the audio devices, and the switch that leaves one side out.</summary>
public interface IAudioMonitor
{
    /// <summary>The device a meeting would record now; null when there is none.</summary>
    string? DeviceName(Speaker speaker);

    /// <summary>How loud the last packet was, 0..1 on a decibel scale; 0 while nothing is recorded.</summary>
    double Level(Speaker speaker);

    bool IsMuted(Speaker speaker);
    void SetMuted(Speaker speaker, bool muted);
}
