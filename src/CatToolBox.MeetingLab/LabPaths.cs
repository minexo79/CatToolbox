using System.IO;
using System.Text.Json;
using CatToolBox.Core.Abstractions;
using CatToolBox.Infrastructure;

namespace CatToolBox.MeetingLab;

/// <summary>Everything lives in "meeting-lab" under CatToolBox's folder, so nothing of the main app is changed.
/// The speech model is the exception: it is large, so both use one copy.</summary>
public sealed class LabPaths(AppPaths main) : IAppPaths
{
    private readonly AppPaths _lab = new(Path.Combine(main.Root, "meeting-lab"));

    public string Root => _lab.Root;
    public string DataDirectory => _lab.DataDirectory;
    public string BackupDirectory => _lab.BackupDirectory;
    public string SecretsDirectory => _lab.SecretsDirectory;
    public string LogDirectory => _lab.LogDirectory;
    public string ApifyDirectory => _lab.ApifyDirectory;
    public string RiserbotDirectory => _lab.RiserbotDirectory;
    public string TerminalsDirectory => _lab.TerminalsDirectory;
    public string MeetingsDirectory => _lab.MeetingsDirectory;
    public string ModelsDirectory => main.ModelsDirectory;
    public string RecordingsDirectory => Path.Combine(Root, "recordings");
    public string DatabasePath => _lab.DatabasePath;
    public string PhotoDatabasePath => _lab.PhotoDatabasePath;
    public string SettingsPath => _lab.SettingsPath;

    public void EnsureCreated()
    {
        foreach (var folder in new[] { SecretsDirectory, LogDirectory, MeetingsDirectory, ModelsDirectory })
            Directory.CreateDirectory(folder);
    }

    /// <summary>On the first start: CatToolBox's meeting settings and encrypted LLM keys are copied.</summary>
    /// <returns>The settings to start with, or null when the lab already has its own.</returns>
    public AppSettings? Seed()
    {
        if (File.Exists(SettingsPath))
            return null;
        Directory.CreateDirectory(SecretsDirectory);
        if (Directory.Exists(main.SecretsDirectory))
        {
            foreach (var key in Directory.GetFiles(main.SecretsDirectory, "llm-*"))
                File.Copy(key, Path.Combine(SecretsDirectory, Path.GetFileName(key)), overwrite: true);
        }

        try
        {
            return File.Exists(main.SettingsPath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(main.SettingsPath),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })?.Normalize()
                : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }
}
