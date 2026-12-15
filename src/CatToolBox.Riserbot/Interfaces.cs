namespace CatToolBox.Riserbot;

/// <summary>Reads this PC's state. Rates are "since the previous call"; the first call returns 0 for them.</summary>
public interface ISystemSampler
{
    PcSample Sample();
    PcInfo Info();
}

/// <summary>Volume, microphone, brightness, keys and power of this PC.</summary>
public interface IPcControl
{
    Levels Levels();
    void SetVolume(int percent);
    void SetBrightness(int percent);
    void SetMic(int percent);
    void SetMicMuted(bool muted);
    /// <summary>Presses a combination already checked by <see cref="Core.Riserbot.KeyCombo"/>.</summary>
    void SendKeys(IReadOnlyList<string> keys);
    void Power(PowerAction action);
}

public interface IAppLauncher
{
    /// <summary>The file or a program on PATH exists; for a URI, its scheme has a registered handler.</summary>
    bool Exists(string path);
    bool Open(string path, IReadOnlyList<string> args);
}
