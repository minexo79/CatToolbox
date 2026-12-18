using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CatToolBox.App.Apify;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Apify;
using CatToolBox.Core.Riserbot;
using CatToolBox.Mac.Views;
using CatToolBox.Riserbot;
using Microsoft.Extensions.DependencyInjection;

namespace CatToolBox.Mac.Tests;

/// <summary>Settings, log and About through the real shell: labels, tokens, the log list and the library credits.</summary>
public sealed class SettingsLogAboutViewTests
{
    [AvaloniaFact]
    public async Task Changing_the_language_combo_relabels_the_settings_page()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var window = Show(app, AppPage.Settings);
        var language = Named<ComboBox>(window, "Language");
        var next = (string?)language.SelectedValue == AppLanguages.English
            ? AppLanguages.TraditionalChinese
            : AppLanguages.English;

        language.SelectedValue = next;
        Dispatcher.UIThread.RunJobs();

        var text = XamlStringDictionary.Load(next);
        Assert.Equal(next, app.Services.GetRequiredService<SettingsViewModel>().Language);
        Assert.Equal(text["Nav.Settings"], Named<TextBlock>(window, "PageTitle").Text);
        Assert.Equal(text["Mac.NotifyDuration"], Named<TextBlock>(window, "NotifyDuration").Text);
        Assert.Equal(text["Mac.TrayTitle"], Title(window, text["Mac.TrayTitle"]));
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task Toast_duration_is_a_note_and_the_seconds_card_is_absent()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var window = Show(app, AppPage.Settings);
        var text = XamlStringDictionary.Load(Translator.Instance.Language);
        var settings = Assert.Single(window.GetVisualDescendants().OfType<SettingsPageView>());

        Assert.Equal(text["Mac.NotifyDuration"], Named<TextBlock>(window, "NotifyDuration").Text);
        Assert.Contains(Labels(window), t => t == text["Mac.TokenHint"]);
        Assert.DoesNotContain(Labels(window), t => t == text["Apify.Settings.TokenHint"] || t == text["Settings.ToastSecondsTitle"] || t == text["Settings.ToastSecondsDesc"]);
        // Font sizes, poll interval, runs and the RiserBot port. The toast-seconds box is not one of them.
        Assert.Equal(5, settings.GetVisualDescendants().OfType<NumericUpDown>().Count());
        foreach (var expander in settings.GetVisualDescendants().OfType<Expander>())
            expander.IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task A_token_typed_then_left_is_saved_and_the_box_is_cleared()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var window = Show(app, AppPage.Settings);
        var store = app.Services.GetRequiredService<IApifySettingsStore>();
        var alerts = app.Services.GetRequiredService<MainViewModel>().SettingsPage.Alerts;
        var token = Named<TextBox>(window, "TokenBox");
        const string typed = "mac-settings-token";

        token.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("•", token.PasswordChar.ToString());
        Assert.True(token.Focus());
        window.KeyTextInput(typed);
        Assert.Equal(typed, token.Text);
        Assert.True(Named<ComboBox>(window, "Language").Focus());
        Dispatcher.UIThread.RunJobs();

        Assert.True(string.IsNullOrEmpty(token.Text));
        Assert.Equal(typed, store.Token);
        Assert.True(alerts.HasToken);

        // Leaving the box empty keeps the stored token.
        Assert.True(token.Focus());
        Assert.True(Named<ComboBox>(window, "Language").Focus());
        Assert.Equal(typed, store.Token);

        var riserbot = Named<TextBox>(window, "RiserbotTokenBox");
        riserbot.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Assert.True(riserbot.Focus());
        window.KeyTextInput("riserbot1");
        Assert.True(Named<ComboBox>(window, "Language").Focus());
        Dispatcher.UIThread.RunJobs();
        Assert.True(string.IsNullOrEmpty(riserbot.Text));
        Assert.Equal("riserbot1", app.Services.GetRequiredService<IRiserbotSettingsStore>().Token);
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task Log_page_lists_a_written_entry_and_clear_empties_traffic()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var window = Show(app, AppPage.Log);
        var text = XamlStringDictionary.Load(Translator.Instance.Language);
        var log = app.Services.GetRequiredService<LogViewModel>();
        var marker = "mac-log-" + Guid.NewGuid().ToString("N");

        app.Services.GetRequiredService<ActivityLog>().Add(marker);
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(log.Lines, line => line.Contains(marker, StringComparison.Ordinal));
        var row = Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains(marker, StringComparison.Ordinal) == true);
        Assert.Contains("Menlo", row.FontFamily.ToString(), StringComparison.Ordinal);
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, text["Log.Button.OpenFolder"]));

        var payload = """{"type":"probe","n":"mac-traffic"}""";
        app.Services.GetRequiredService<TrafficFeed>().Add(true, payload);
        Named<TabControl>(window, "LogTabs").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text?.Contains(payload, StringComparison.Ordinal) == true);
        var clear = Assert.Single(window.GetVisualDescendants().OfType<Button>(),
            b => b.IsEffectivelyVisible && Equals(b.Content, text["Log.Traffic.Clear"]));
        clear.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(log.Traffic.Entries);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && t.Text?.Contains(payload, StringComparison.Ordinal) == true);
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task About_lists_the_Avalonia_libraries_from_the_Mac_host()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var window = Show(app, AppPage.About);
        var about = app.Services.GetRequiredService<AboutViewModel>();
        var labels = Labels(window).ToList();
        var avalonia = Assert.Single(about.Libraries, library => library.Name == "Avalonia");

        var text = XamlStringDictionary.Load(Translator.Instance.Language);
        Assert.Contains(labels, t => t == text["Mac.AboutDescription"]);
        Assert.DoesNotContain(labels, t => t == text["About.Description"]);
        Assert.Contains(labels, t => t == "v" + about.Version);
        Assert.Contains(labels, t => t == avalonia.Purpose);
        Assert.Contains(labels, t => t == avalonia.Version);
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, avalonia.Name) && Equals(b.Tag, avalonia.Url));
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, about.Repository));
        foreach (var library in about.Libraries)
        {
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, library.Name));
            Assert.Contains(labels, t => t == library.Purpose);
            Assert.Contains(labels, t => t == library.Version);
        }
        Assert.Contains(labels, t => t == "minexo79");
        Assert.Contains(labels, t => t == "Paris @ Muse");
        Assert.Empty(errors.Messages);
    }

    private static MainWindow Show(MacShellHarness app, AppPage page)
    {
        var window = app.Services.GetRequiredService<MainWindow>();
        window.Show();
        app.Services.GetRequiredService<MainViewModel>().CurrentPage = page;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), c => c.Name == name);

    private static string? Title(Window window, string title) =>
        Assert.Single(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == title).Text;

    private static IEnumerable<string?> Labels(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text);
}
