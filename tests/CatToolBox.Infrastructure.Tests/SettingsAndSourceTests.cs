using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.TestSupport;

namespace CatToolBox.Infrastructure.Tests;

public sealed class SettingsTests : IDisposable
{
    private readonly TempRoot _root = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 10, 8, 0, 0, TimeSpan.Zero));

    public void Dispose() => _root.Dispose();

    private JsonSettingsService Create() => new(_root.Paths, _clock, NullLogger<JsonSettingsService>.Instance);

    [Fact]
    public void TC_INF_SET_01_Missing_file_gives_defaults()
    {
        var s = Create().Current;

        Assert.True(s.CloseToTray);
        Assert.True(File.Exists(_root.Paths.SettingsPath)); // the file is created at once, holding the defaults
        Assert.Equivalent(s, JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_root.Paths.SettingsPath)));
    }

    [Fact]
    public void TC_INF_SET_02_Saved_settings_are_loaded_again()
    {
        Create().Update(new AppSettings { TodoLayout = TodoLayout.Table, ToastSeconds = 10, CloseToTray = false });

        var s = Create().Current;

        Assert.Equal(10, s.ToastSeconds);
        Assert.Equal(TodoLayout.Table, s.TodoLayout);
        Assert.False(s.CloseToTray);
    }

    [Fact]
    public void TC_INF_SET_03_Corrupt_file_falls_back_to_defaults_and_keeps_a_copy()
    {
        _root.Paths.EnsureCreated();
        File.WriteAllText(_root.Paths.SettingsPath, "{ this is not json");

        var s = Create().Current;

        Assert.Equivalent(new AppSettings(), s);
        var copy = Assert.Single(Directory.GetFiles(_root.Paths.Root, "settings.json.corrupt-*"));
        Assert.Equal("{ this is not json", File.ReadAllText(copy));
        Assert.Equivalent(s, JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_root.Paths.SettingsPath))); // and a valid file is left behind
        Create();                                                                                         // so the next start does not copy the bad file again
        Assert.Single(Directory.GetFiles(_root.Paths.Root, "settings.json.corrupt-*"));
    }

    [Fact]
    public void TC_INF_SET_08_A_corrupt_file_that_cannot_be_copied_is_not_overwritten()
    {
        _root.Paths.EnsureCreated();
        File.WriteAllText(_root.Paths.SettingsPath, "{ this is not json");
        // A folder sits where the copy would go, so the copy fails.
        Directory.CreateDirectory(_root.Paths.SettingsPath + ".corrupt-20261110080000");

        var service = Create();
        service.Update(new AppSettings { ToastSeconds = 9 });

        Assert.Equal(9, service.Current.ToastSeconds);   // still usable, in memory only
        Assert.Equal("{ this is not json", File.ReadAllText(_root.Paths.SettingsPath));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1000, 60)]
    public void TC_INF_SET_04_Toast_seconds_are_clamped(int input, int expected)
    {
        var service = Create();
        service.Update(new AppSettings { ToastSeconds = input });
        Assert.Equal(expected, service.Current.ToastSeconds);
    }

    [Fact]
    public void TC_INF_SET_07_Saved_file_holds_every_field_and_no_temp_file_is_left()
    {
        var service = Create();

        service.Update(new AppSettings { Language = "en", TodoLayout = TodoLayout.Table, ToastSeconds = 9, CloseToTray = false });

        var json = File.ReadAllText(_root.Paths.SettingsPath);
        foreach (var field in new[] { "Language", "TodoLayout", "CatBreed", "ToastSeconds", "CloseToTray" })
            Assert.Contains(field, json);
        Assert.False(File.Exists(_root.Paths.SettingsPath + ".tmp"));
    }

    [Fact]
    public void TC_INF_SET_07_An_unwritable_folder_does_not_throw_and_the_settings_stay_in_memory()
    {
        // The "root" is an existing FILE, so no folder can be created under it.
        var blocker = Path.Combine(Path.GetTempPath(), "cattoolbox-blocker-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocker, "x");
        try
        {
            var service = new JsonSettingsService(new AppPaths(blocker), _clock, NullLogger<JsonSettingsService>.Instance);

            var ex = Record.Exception(() => service.Update(new AppSettings { ToastSeconds = 11 }));

            Assert.Null(ex);
            Assert.Equal(11, service.Current.ToastSeconds);
        }
        finally
        {
            File.Delete(blocker);
        }
    }

    [Fact]
    public void TC_INF_SET_06_Language_is_saved_and_reloaded()
    {
        Create().Update(new AppSettings { Language = "en" });

        Assert.Equal("en", Create().Current.Language);
    }

    [Fact]
    public void TC_INF_SET_06_Old_settings_file_without_language_loads_with_the_default()
    {
        _root.Paths.EnsureCreated();
        File.WriteAllText(_root.Paths.SettingsPath, "{ \"ToastSeconds\": 7 }");

        var s = Create().Current;

        Assert.Equal(7, s.ToastSeconds);
        Assert.Equal(AppLanguages.Default, s.Language);
    }

    [Fact]
    public void TC_INF_SET_06_Unsupported_language_in_the_file_is_corrected()
    {
        _root.Paths.EnsureCreated();
        File.WriteAllText(_root.Paths.SettingsPath, "{ \"Language\": \"fr\" }");

        Assert.Equal(AppLanguages.Default, Create().Current.Language);
    }

    [Fact]
    public void TC_INF_SET_05_Update_raises_Changed()
    {
        var service = Create();
        var raised = 0;
        service.Changed += (_, _) => raised++;

        service.Update(new AppSettings { ToastSeconds = 2 });

        Assert.Equal(1, raised);
    }
}

[Collection("EnvVar")]
public sealed class AppPathsEnvironmentTests
{
    [Fact]
    public void TC_INF_PATH_01_CATTOOLBOX_ROOT_overrides_the_root()
    {
        var folder = Path.Combine(Path.GetTempPath(), "cattoolbox-env-" + Guid.NewGuid().ToString("N"));
        var previous = Environment.GetEnvironmentVariable(AppPaths.RootOverrideVariable);
        try
        {
            Environment.SetEnvironmentVariable(AppPaths.RootOverrideVariable, folder);
            Assert.Equal(Path.GetFullPath(folder), AppPaths.CreateDefault().Root);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AppPaths.RootOverrideVariable, previous);
        }
    }
}

