using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.Mac.Views;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace CatToolBox.Mac.Tests;

public sealed class ShellTests
{
    [AvaloniaFact]
    public async Task Every_page_shows_its_own_view_without_binding_errors()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var window = app.Services.GetRequiredService<MainWindow>();
        var main = app.Services.GetRequiredService<MainViewModel>();
        window.Show();

        var missing = new List<string>();
        foreach (var page in Enum.GetValues<AppPage>())
        {
            main.CurrentPage = page;
            Dispatcher.UIThread.RunJobs();
            var viewType = ViewLocator.ViewTypeFor(main.CurrentViewModel.GetType());
            if (viewType is null || !window.GetVisualDescendants().Any(v => v.GetType() == viewType))
                missing.Add($"{page} ({main.CurrentViewModel.GetType().Name})");
        }

        Assert.True(missing.Count == 0, "pages without a view: " + string.Join(", ", missing));
        Assert.True(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages));
    }

    [AvaloniaFact]
    public async Task Switching_the_language_in_settings_relabels_the_open_window_at_once()
    {
        await using var app = await MacShellHarness.StartAsync();
        var window = app.Services.GetRequiredService<MainWindow>();
        var settings = app.Services.GetRequiredService<SettingsViewModel>();
        window.Show();
        settings.Language = "en";
        Dispatcher.UIThread.RunJobs();
        var home = window.FindControl<ListBox>("Nav")!.Items.OfType<ListBoxItem>().First();
        Assert.Equal(XamlStringDictionary.Load("en")["Nav.Home"], home.Content);

        settings.Language = "zh-TW";
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(XamlStringDictionary.Load("zh-TW")["Nav.Home"], home.Content);
        Assert.Equal(XamlStringDictionary.Load("zh-TW")["App.Title"], window.Title);
    }

    [AvaloniaFact]
    public async Task A_navigation_request_selects_the_page_in_the_sidebar()
    {
        await using var app = await MacShellHarness.StartAsync();
        var window = app.Services.GetRequiredService<MainWindow>();
        window.Show();

        app.Services.GetRequiredService<IMessenger>().Send(new NavigateRequest(AppPage.Settings));
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(AppPage.Settings, app.Services.GetRequiredService<MainViewModel>().CurrentPage);
        Assert.Equal("Settings", (window.FindControl<ListBox>("Nav")!.SelectedItem as ListBoxItem)?.Tag);
    }
}
