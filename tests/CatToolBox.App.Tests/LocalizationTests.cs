using System.ComponentModel;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Data;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using CatToolBox.App.Converters;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Enums;
using CatToolBox.Infrastructure.Settings;
using CatToolBox.TestSupport;

namespace CatToolBox.App.Tests;

/// <summary>Small in-memory dictionaries so Translator behaviour can be tested without WPF resources.</summary>
internal static class TestDictionaries
{
    public static IReadOnlyDictionary<string, string> Load(string language) => language == "en"
        ? new Dictionary<string, string> { ["Nav.Todos"] = "Todos", ["Greeting"] = "Hello {0}", ["Err.TitleBlank"] = "EN: title is blank", ["EnOnly"] = "english only", ["Priority.High"] = "High" }
        : new Dictionary<string, string> { ["Nav.Todos"] = "待辦", ["Greeting"] = "哈囉 {0}", ["Err.TitleBlank"] = "ZH: 標題空白", ["Priority.High"] = "高" };
}

/// <summary>Finds the repository files the source-scanning tests read.</summary>
internal static class Repo
{
    public static string Root { get; } = FindRoot();

    public static string App => Path.Combine(Root, "src", "CatToolBox.App");

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CatToolBox.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("CatToolBox.slnx was not found above the test folder.");
    }

    /// <summary>Key → text of a WPF string ResourceDictionary (a duplicate key throws, which is also a failure we want).</summary>
    public static Dictionary<string, string> ReadDictionary(string fileName)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var doc = XDocument.Load(Path.Combine(App, "Localization", fileName));
        return doc.Root!.Elements().Where(e => e.Attribute(x + "Key") is not null)
            .ToDictionary(e => (string)e.Attribute(x + "Key")!, e => e.Value);
    }
}

[Collection("Translator")]
public sealed class LocalizationTests : IDisposable
{
    public LocalizationTests() => Translator.Instance.UseLoader(TestDictionaries.Load);

    public void Dispose() => Translator.Instance.UseLoader(null);

    private static void AssertNone(IEnumerable<string> offenders, string what)
    {
        var list = offenders.Order().ToList();
        Assert.True(list.Count == 0, $"{what}: {string.Join(", ", list)}");
    }

    // ---- the two XAML dictionaries ---------------------------------------------------------------

    [Fact]
    public void TC_APP_LOC_01_Both_dictionaries_have_exactly_the_same_keys_and_no_empty_text()
    {
        var zh = Repo.ReadDictionary("Strings.zh-TW.xaml");
        var en = Repo.ReadDictionary("Strings.en.xaml");

        AssertNone(zh.Keys.Except(en.Keys), "keys missing in English");
        AssertNone(en.Keys.Except(zh.Keys), "keys missing in Chinese");
        Assert.DoesNotContain(zh.Values.Concat(en.Values), string.IsNullOrWhiteSpace);

        var cn = Repo.ReadDictionary("Strings.zh-CN.xaml");
        AssertNone(en.Keys.Except(cn.Keys), "keys missing in Simplified Chinese");
        AssertNone(cn.Keys.Except(en.Keys), "keys only in Simplified Chinese");
        Assert.DoesNotContain(cn.Values, string.IsNullOrWhiteSpace);
    }

    [Fact]
    public void TC_APP_LOC_01_Format_placeholders_match_between_languages()
    {
        var zh = Repo.ReadDictionary("Strings.zh-TW.xaml");
        var en = Repo.ReadDictionary("Strings.en.xaml");

        static string Placeholders(string text) =>
            string.Join(",", Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Distinct().Order());

        foreach (var key in zh.Keys)
            Assert.True(Placeholders(zh[key]) == Placeholders(en[key]), $"placeholders of '{key}' differ between languages");

        var cn = Repo.ReadDictionary("Strings.zh-CN.xaml");
        foreach (var key in en.Keys)
            Assert.True(Placeholders(cn[key]) == Placeholders(en[key]), $"placeholders of '{key}' differ in Simplified Chinese");
    }

    [Fact]
    public void TC_APP_LOC_02_Every_key_used_in_xaml_and_code_exists_in_the_dictionaries()
    {
        var known = Repo.ReadDictionary("Strings.en.xaml").Keys.ToHashSet();
        var used = new HashSet<string>();

        // {l:Tr Key} in every XAML file of the app (not the vendored theme, not the dictionaries themselves)
        foreach (var file in Directory.EnumerateFiles(Repo.App, "*.xaml", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Themes{Path.DirectorySeparatorChar}")
                              && !f.Contains($"{Path.DirectorySeparatorChar}Localization{Path.DirectorySeparatorChar}")
                              && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                              && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")))
            foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\{l:Tr\s+([A-Za-z0-9_.]+)\}"))
                used.Add(m.Groups[1].Value);

        // string literals that look like a key ("Err.TitleBlank", "Tray.Open", ...) in Core and App code
        var literal = new Regex("\"((?:App|Apify|Photo|Err|Priority|View|Status|Source|Filter|Lang|Toast|Tray|Sync|Nav|Field|Common|Todos|Inbox|Cat|Settings|Terminal)(?:\\.[A-Za-z0-9]+)+)\"");
        foreach (var file in new[] { "CatToolBox.Core", "CatToolBox.App" }
                     .SelectMany(p => Directory.EnumerateFiles(Path.Combine(Repo.Root, "src", p), "*.cs", SearchOption.AllDirectories))
                     .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                              && !f.Contains($"{Path.DirectorySeparatorChar}Themes{Path.DirectorySeparatorChar}")))
            foreach (Match m in literal.Matches(File.ReadAllText(file)))
                used.Add(m.Groups[1].Value);

        Assert.NotEmpty(used);
        AssertNone(used.Except(known), "keys used in XAML/code but not in the dictionaries");
    }

    [Fact]
    public void TC_APP_LOC_02_Every_choice_and_enum_value_has_a_label()
    {
        var known = Repo.ReadDictionary("Strings.en.xaml").Keys.ToHashSet();

        AssertNone(Choices.AllKeys().Where(k => !known.Contains(k)), "choice labels without a translation");
        foreach (var p in Enum.GetValues<Priority>())
            Assert.Contains($"Priority.{p}", known);
    }

    [Fact]
    public void TC_APP_LOC_02_No_choice_list_is_left_out_of_the_check()
    {
        var offered = typeof(Choices).GetProperties()
            .SelectMany(p => ((System.Collections.IEnumerable)p.GetValue(null)!).Cast<object>())
            .Select(option => (string)option.GetType().GetProperty("NameKey")!.GetValue(option)!);

        AssertNone(offered.Except(Choices.AllKeys()), "choice labels that AllKeys does not list");
    }

    [Fact]
    public void A_saved_meeting_knows_what_me_is_called_in_every_language()
    {
        foreach (var dictionary in new[] { "Strings.en.xaml", "Strings.zh-TW.xaml", "Strings.zh-CN.xaml" })
            Assert.Contains(Repo.ReadDictionary(dictionary)["Meeting.Doc.Me"], CatToolBox.Core.Meetings.SavedMeeting.MyLabels);
    }

    [Fact]
    public void Simplified_Chinese_uses_its_own_names_font_and_summary_language()
    {
        Assert.Equal(["客户需求", "客诉/问题", "报价/合约", "内部事务", "其他"],
            CatToolBox.Infrastructure.Persistence.DatabaseInitializer.DefaultCategoryNames("zh-CN"));
        Assert.Equal(["LINE", "电话", "Email", "其他"],
            CatToolBox.Infrastructure.Persistence.DatabaseInitializer.DefaultSourceNames("zh-CN"));
        Assert.Equal("简体中文", CatToolBox.App.ViewModels.Meetings.MeetingText.SummaryLanguage(new AppSettings { Language = "zh-CN" }));
        Assert.StartsWith("Microsoft YaHei", CatToolBox.App.Startup.AppFont.FamilyFor("zh-CN"));
        Assert.StartsWith("Microsoft JhengHei", CatToolBox.App.Startup.AppFont.FamilyFor("zh-TW"));
    }

    [Fact]
    public void TC_APP_LOC_06_The_app_name_is_translated()
    {
        Assert.Equal("貓貓工具箱", Repo.ReadDictionary("Strings.zh-TW.xaml")["App.Title"]);
        Assert.Equal("CatToolBox", Repo.ReadDictionary("Strings.en.xaml")["App.Title"]);
    }

    // ---- Translator behaviour --------------------------------------------------------------------

    [Fact]
    public void TC_APP_LOC_03_Switching_language_changes_the_text()
    {
        var t = Translator.Instance;

        t.SetLanguage("en");
        Assert.Equal("Todos", t["Nav.Todos"]);

        t.SetLanguage("zh-TW");
        Assert.Equal("待辦", t["Nav.Todos"]);
        Assert.Equal("zh-TW", t.Language);
    }

    [Fact]
    public void TC_APP_LOC_03_Missing_key_is_shown_as_the_key_and_arguments_are_formatted()
    {
        var t = Translator.Instance;
        t.SetLanguage("en");

        Assert.Equal("No.Such.Key", t.Get("No.Such.Key"));
        Assert.Equal("No.Such.Key 5", t.Get("No.Such.Key", 5));
        Assert.Equal("Hello Bob", t.Get("Greeting", "Bob"));
    }

    [Fact]
    public void TC_APP_LOC_03_A_key_missing_in_the_chosen_language_falls_back_to_English()
    {
        Translator.Instance.SetLanguage("zh-TW");

        Assert.Equal("english only", Translator.Instance["EnOnly"]);
    }

    [Fact]
    public void TC_APP_LOC_03_Switching_language_notifies_bindings_and_options()
    {
        var t = Translator.Instance;
        t.SetLanguage("en");
        var option = new Option<Priority>(Priority.High, "Priority.High");
        var changes = new List<string?>();
        var optionChanges = new List<string?>();
        t.PropertyChanged += (_, e) => changes.Add(e.PropertyName);
        ((INotifyPropertyChanged)option).PropertyChanged += (_, e) => optionChanges.Add(e.PropertyName);
        Assert.Equal("High", option.Name);

        t.SetLanguage("zh-TW");

        Assert.Contains("Item[]", changes);        // every {l:Tr} binding re-reads
        Assert.Contains(nameof(Option<Priority>.Name), optionChanges);
        Assert.Equal("高", option.Name);
    }

    [Fact]
    public void TC_APP_LOC_03_LanguageChanged_event_is_raised()
    {
        var raised = 0;
        Translator.Instance.LanguageChanged += (_, _) => raised++;

        Translator.Instance.SetLanguage("en");

        Assert.Equal(1, raised);
    }

    // ---- sidebar selection helper ----------------------------------------------------------------

}

[Collection("Translator")]
public sealed class ErrorTranslationTests : IAsyncLifetime
{
    private AppFixture _f = null!;

    public async Task InitializeAsync()
    {
        _f = await AppFixture.CreateAsync();
        Translator.Instance.UseLoader(TestDictionaries.Load);
    }

    public async Task DisposeAsync()
    {
        Translator.Instance.UseLoader(null);
        await _f.DisposeAsync();
    }

    private async Task OpenEditorWithBlankTitleAndSave()
    {
        _f.QuickAdd.Title = "valid";
        await _f.QuickAdd.AddCommand.ExecuteAsync(null);
        await _f.List.WhenIdle;
        _f.List.Selected = _f.List.Items[0];
        _f.Editor.Title = " ";
        await _f.Editor.SaveCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task TC_APP_LOC_04_Validation_error_is_shown_in_the_current_language()
    {
        Translator.Instance.SetLanguage("en");
        await OpenEditorWithBlankTitleAndSave();
        Assert.Equal("EN: title is blank", _f.Editor.ErrorMessage);

        Translator.Instance.SetLanguage("zh-TW");
        await _f.Editor.SaveCommand.ExecuteAsync(null);
        Assert.Equal("ZH: 標題空白", _f.Editor.ErrorMessage);
    }

    [Fact]
    public async Task TC_APP_LOC_05_Switching_language_keeps_the_open_editor_and_what_was_typed()
    {
        Translator.Instance.SetLanguage("en");
        await OpenEditorWithBlankTitleAndSave();
        _f.Editor.Title = "typed but not saved yet";

        Translator.Instance.SetLanguage("zh-TW");

        Assert.True(_f.Editor.IsOpen);
        Assert.Equal("typed but not saved yet", _f.Editor.Title);
        Assert.NotNull(_f.List.Selected);
    }

    [Fact]
    public async Task TC_APP_LOC_04_Without_a_translation_the_english_exception_message_is_used()
    {
        Translator.Instance.UseLoader(_ => new Dictionary<string, string>()); // nothing translated at all
        Translator.Instance.SetLanguage("en");

        await OpenEditorWithBlankTitleAndSave();

        Assert.Equal("Title must not be empty.", _f.Editor.ErrorMessage);
    }
}

[Collection("Translator")]
public sealed class LanguageSettingTests : IAsyncLifetime
{
    private AppFixture _f = null!;
    private readonly TempRoot _root = new();
    private JsonSettingsService _settings = null!;
    private SettingsViewModel _sut = null!;

    public async Task InitializeAsync()
    {
        Translator.Instance.UseLoader(TestDictionaries.Load);
        _f = await AppFixture.CreateAsync();
        _settings = new JsonSettingsService(_root.Paths, TimeProvider.System, NullLogger<JsonSettingsService>.Instance);
        _settings.Update(new AppSettings { Language = "en" });
        Translator.Instance.SetLanguage("en");
        _sut = new SettingsViewModel(_settings);
        _sut.Load();
    }

    public async Task DisposeAsync()
    {
        Translator.Instance.UseLoader(null);
        await _f.DisposeAsync();
        _root.Dispose();
    }

    [Fact]
    public void TC_APP_SET_04_Loading_the_screen_does_not_switch_language_by_itself()
    {
        Assert.Equal("en", _sut.Language);
        Assert.Equal("en", Translator.Instance.Language);
    }

    [Fact]
    public void TC_APP_SET_04_Picking_a_language_applies_it_at_once_and_saves_it()
    {
        _sut.Language = "zh-TW";

        Assert.Equal("zh-TW", Translator.Instance.Language);
        Assert.Equal("待辦", Translator.Instance["Nav.Todos"]);
        Assert.Equal("zh-TW", _settings.Current.Language);
        Assert.Contains("zh-TW", File.ReadAllText(_root.Paths.SettingsPath));
    }

    [Fact]
    public void TC_APP_SET_04_Changing_other_settings_keeps_the_language_and_the_language_keeps_them()
    {
        _sut.ToastSeconds = 9;
        _sut.Language = "zh-TW";
        _sut.CloseToTray = false;

        Assert.Equal("zh-TW", _settings.Current.Language);
        Assert.Equal(9, _settings.Current.ToastSeconds);
        Assert.False(_settings.Current.CloseToTray);
    }

    [Fact]
    public void TC_APP_SET_06_Loading_the_screen_writes_nothing_and_does_not_switch_language()
    {
        var writes = 0;
        _settings.Changed += (_, _) => writes++;
        var fresh = new SettingsViewModel(_settings);

        fresh.Load();

        Assert.Equal(0, writes);
        Assert.Equal("en", Translator.Instance.Language);
    }

    [Fact]
    public void TC_APP_SET_06_A_real_change_writes_exactly_once()
    {
        var writes = 0;
        _settings.Changed += (_, _) => writes++;

        _sut.ToastSeconds = 9;

        Assert.Equal(1, writes);
    }

    [Theory]
    [InlineData("Strings.zh-TW.xaml")]
    [InlineData("Strings.zh-CN.xaml")]
    [InlineData("Strings.en.xaml")]
    public void Every_placeholder_the_notification_hint_names_is_filled_in(string file)
    {
        var hint = Repo.ReadDictionary(file)["Apify.Settings.NotifyHint"];
        var names = Regex.Matches(hint, @"\{[^{}]+\}").Select(m => m.Value).ToList();
        Assert.NotEmpty(names);
        var post = new Core.Apify.ApifyPost { Caption = "text", MatchedKeyword = "word" };
        Assert.DoesNotContain(names, n => Core.Apify.NotificationTemplate.Render(n, "", "owner", post) == n);
    }
}
