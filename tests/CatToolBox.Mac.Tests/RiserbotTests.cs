using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Calendar;
using CatToolBox.Infrastructure.Calendar;
using CatToolBox.Infrastructure.Secrets;
using CatToolBox.Mac.Views;
using CatToolBox.Riserbot;
using Microsoft.Extensions.DependencyInjection;

namespace CatToolBox.Mac.Tests;

/// <summary>Exercises the RiserBot tabs through the real shell without connecting to a Pi or signing in.</summary>
public sealed class RiserbotTests
{
    [AvaloniaFact]
    public async Task Tabs_show_connection_state_account_errors_and_weather_without_binding_errors()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var tabs = OpenPage(app);
        var page = app.Services.GetRequiredService<RiserbotPageViewModel>();
        var text = XamlStringDictionary.Load(Translator.Instance.Language);
        var status = ShowTab(tabs, 0, page.Status);
        Assert.Contains(status.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == text["Riserbot.State.Disabled"]);
        Assert.Contains(status.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == text["Mac.Riserbot.Limits"]);

        ShowTab(tabs, 1, page.Launcher);
        var calendar = ShowTab(tabs, 2, page.Calendar);
        var links = calendar.GetVisualDescendants().OfType<Button>()
            .Where(b => b.IsEffectivelyVisible && Equals(b.Content, text["Calendar.Button.Connect"])).ToList();
        Assert.Equal(2, links.Count);
        foreach (var link in links)
            link.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, calendar.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text == text["Calendar.Error.MissingClient"]));

        var weather = ShowTab(tabs, 3, page.Weather);
        Assert.Contains(weather.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == text["Weather.State.Unauthorized"]);
        page.Weather.Places.Add(new GeoPlace("Taipei", "Taipei", "Taiwan", 25, 121));
        Dispatcher.UIThread.RunJobs();
        var result = Assert.Single(weather.GetVisualDescendants().OfType<Button>(), b => Equals(b.Content, "Taipei, Taiwan"));
        Assert.False(result.IsEffectivelyEnabled);
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task Weather_fields_commit_on_Enter_or_focus_loss_but_not_on_every_keystroke()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var tabs = OpenPage(app);
        var model = app.Services.GetRequiredService<WeatherViewModel>();
        var view = ShowTab(tabs, 3, model);
        // No token is configured: edits exercise the bindings but the client rejects writes before HTTP.
        model.IsConnected = true;
        model.City = "Taipei";
        var city = Assert.Single(view.GetVisualDescendants().OfType<TextBox>(), box => box.Text == "Taipei");
        city.Focus();
        city.Text = "Taichung";
        Assert.Equal("Taipei", model.City);
        app.Services.GetRequiredService<MainWindow>().KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "\r");
        Assert.Equal("Taichung", model.City);
        city.Text = "Tainan";
        var units = Assert.Single(view.GetVisualDescendants().OfType<ComboBox>(), box => box.SelectedItem is ComboBoxItem);
        units.Focus();
        Assert.Equal("Tainan", model.City);
        units.SelectedIndex = 1;
        Assert.Equal("imperial", model.Units);
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task Calendar_previews_cached_events_and_removes_them_on_disconnect()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var services = app.Services;
        // Seed a linked account in the temporary data root, without touching the login Keychain or requesting OAuth.
        var secrets = ActivatorUtilities.CreateInstance<FileSecretStore>(services, new AesGcmSecretProtector(() => new byte[32]));
        secrets.Set("google-account", "preview@example.org");
        var google = ActivatorUtilities.CreateInstance<GoogleCalendarSource>(services, secrets);
        var outlook = ActivatorUtilities.CreateInstance<OutlookCalendarSource>(services, secrets);
        var day = DateOnly.FromDateTime(DateTime.Today).AddDays(1);
        var entry = CalendarRules.AllDay("Team day", day, day.AddDays(1), google.Id, TimeZoneInfo.Local);
        var cache = services.GetRequiredService<ICalendarCache>();
        cache.Save(new CalendarCacheData(DateTimeOffset.Now, new() { [google.Id] = [entry] }));
        var sync = ActivatorUtilities.CreateInstance<CalendarSyncService>(services, new ICalendarSource[] { google, outlook }, (Func<string>)(() => "-"));
        var calendar = ActivatorUtilities.CreateInstance<CalendarViewModel>(services, sync, secrets);
        var window = new Window { Content = calendar, Width = 900, Height = 800 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var rows = window.GetVisualDescendants().OfType<TextBlock>();
        Assert.Contains(rows, t => t.Text == "Team day");
        Assert.Contains(rows, t => t.Text == $"{day:yyyy-MM-dd}");
        Assert.Contains(rows, t => t.IsEffectivelyVisible && t.Text == Translator.Instance.Get("Calendar.AllDay"));
        await calendar.Google.DisconnectCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(rows, t => t.Text == "Team day");
        Assert.Contains(rows, t => t.IsEffectivelyVisible && t.Text == Translator.Instance.Get("Calendar.NoEvents"));
        Assert.Empty(errors.Messages);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_saved_launcher_card_remains_selected_for_editing_and_deletion()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var tabs = OpenPage(app);
        var launcher = app.Services.GetRequiredService<LauncherViewModel>();
        var view = ShowTab(tabs, 1, launcher);
        launcher.NewCommand.Execute(null);
        launcher.Id = "test-app";
        launcher.Name = "Example";
        launcher.Path = "/Applications/Example.app";
        launcher.SaveCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var list = Assert.Single(view.GetVisualDescendants().OfType<ListBox>());
        Assert.Contains(list.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Example");
        Assert.Same(Assert.Single(launcher.Items), list.SelectedItem);
        var target = Assert.Single(view.GetVisualDescendants().OfType<TextBox>(), b => b.Text == "/Applications/Example.app");
        target.Text = "https://example.org";
        launcher.SaveCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("https://example.org", Assert.Single(launcher.Items).Path);
        Assert.Contains(list.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "https://example.org");
        launcher.DeleteCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(list.Items);

        var path = Path.Combine(app.Services.GetRequiredService<IAppPaths>().Root, "launcher.json");
        await File.WriteAllTextAsync(path, """[{"id":"editor","name":"Editor","path":"vim","icon":"note"}]""");
        launcher.ImportFrom(path);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(list.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Editor");
        Assert.Empty(errors.Messages);
    }

    private static TabControl OpenPage(MacShellHarness app)
    {
        var window = app.Services.GetRequiredService<MainWindow>();
        app.Services.GetRequiredService<MainViewModel>().CurrentPage = AppPage.Riserbot;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return Assert.Single(window.GetVisualDescendants().OfType<TabControl>());
    }

    private static UserControl ShowTab(TabControl tabs, int index, object model)
    {
        tabs.SelectedIndex = index;
        Dispatcher.UIThread.RunJobs();
        return Assert.Single(tabs.GetVisualDescendants().OfType<UserControl>(),
            view => view.IsEffectivelyVisible && ReferenceEquals(view.DataContext, model));
    }
}
