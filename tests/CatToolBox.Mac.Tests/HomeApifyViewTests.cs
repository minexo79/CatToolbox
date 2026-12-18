using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CatToolBox.App.Apify;
using CatToolBox.App.Messages;
using CatToolBox.App.ViewModels;
using CatToolBox.App.ViewModels.Apify;
using CatToolBox.Core.Apify;
using CatToolBox.Core.Services;
using CatToolBox.Mac.Views;
using CatToolBox.Mac.Views.Apify;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace CatToolBox.Mac.Tests;

/// <summary>Home dashboard and the Apify matches page, through the real shell.</summary>
public sealed class HomeApifyViewTests
{
    [AvaloniaFact]
    public async Task Home_shows_open_todos_and_a_shortcut_opens_its_page()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var window = app.Services.GetRequiredService<MainWindow>();
        var main = app.Services.GetRequiredService<MainViewModel>();
        window.Show();
        main.CurrentPage = AppPage.Home;
        Dispatcher.UIThread.RunJobs();

        Assert.IsType<HomeView>(window.GetVisualDescendants().Single(v => v is HomeView));
        var todos = app.Services.GetRequiredService<TodoService>();
        await todos.CreateAsync(new NewTodo("Feed the cat"));
        app.Services.GetRequiredService<IMessenger>().Send(new TodoChanged());
        Dispatcher.UIThread.RunJobs();
        await main.Home.WhenIdle;
        Dispatcher.UIThread.RunJobs();

        var labels = Labels(window);
        Assert.Contains("Feed the cat", labels);
        Assert.Contains("1", labels);
        Assert.Contains("0", labels);
        Assert.DoesNotContain(CatToolBox.App.Localization.Translator.Instance.Get("Home.NoTodos"), labels);

        var go = Visible<Button>(window, "GoSerial");
        Assert.True(go.Focus());
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(AppPage.SerialMonitor, main.CurrentPage);
        Assert.Contains(window.GetVisualDescendants(), v => v.GetType() == ViewLocator.ViewTypeFor(main.CurrentViewModel.GetType()));
        Assert.True(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages.Distinct()));
    }

    [AvaloniaFact]
    public async Task Apify_lists_a_stored_match_and_clear_empties_it()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var store = app.Services.GetRequiredService<IPostStore>();
        store.AddMatch(new ApifyPost
        {
            Id = "m1",
            Owner = "lenscat",
            Caption = "Need a photographer this weekend",
            Url = "https://example.com/posts/m1",
            MatchedKeyword = "photographer",
            PostedAt = new DateTimeOffset(2026, 3, 4, 5, 6, 0, TimeSpan.Zero),
        });
        // The list reloads when the scheduler reports a change; stopping does not start a check.
        app.Services.GetRequiredService<ApifyScheduler>().Stop();
        Dispatcher.UIThread.RunJobs();

        var window = app.Services.GetRequiredService<MainWindow>();
        var main = app.Services.GetRequiredService<MainViewModel>();
        window.Show();
        main.CurrentPage = AppPage.Apify;
        Dispatcher.UIThread.RunJobs();

        Assert.IsType<MatchesView>(window.GetVisualDescendants().Single(v => v is MatchesView));
        var row = Assert.Single(main.Alerts.Items);
        Assert.Equal("photographer", row.Keyword);
        var labels = Labels(window).ToList();
        Assert.Contains("Need a photographer this weekend", labels);
        Assert.Contains("photographer", labels);

        var clear = Visible<Button>(window, "ClearList");
        Assert.True(clear.IsEnabled);
        Assert.True(clear.Focus());
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();

        Assert.Empty(main.Alerts.Items);
        Assert.Empty(store.Matches);
        Assert.DoesNotContain("Need a photographer this weekend", Labels(window));
        Assert.False(Visible<Button>(window, "ClearList").IsEffectivelyEnabled);
        Assert.True(errors.Messages.Count == 0, string.Join(Environment.NewLine, errors.Messages.Distinct()));
    }

    private static T Visible<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), c => c.IsEffectivelyVisible && c.Name == name);

    private static IEnumerable<string?> Labels(Window window) => window.GetVisualDescendants().OfType<TextBlock>()
        .Where(t => t.IsEffectivelyVisible).Select(t => t.Text);
}
