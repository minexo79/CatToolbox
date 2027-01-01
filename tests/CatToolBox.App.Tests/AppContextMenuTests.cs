using System.Windows;
using System.Windows.Controls;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.App.Startup;

namespace CatToolBox.App.Tests;

[Collection("Translator")]
public sealed class AppContextMenuTests
{
    private static void RunSta(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { body(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    [Fact]
    public void A_dynamic_entry_changes_its_text_and_can_be_disabled() => RunSta(() =>
    {
        (string, bool) state = ("Tray.MeetingStart", true);
        using var sut = new AppContextMenu(_ => { }, command => command == AppCommand.ToggleMeeting ? state : null);
        var item = sut.Menu.Items.Cast<MenuItem>().ElementAt(AppMenu.Items.ToList().FindIndex(i => i.Command == AppCommand.ToggleMeeting));
        Assert.Equal("Tray.MeetingStart", item.Header);
        Assert.True(item.IsEnabled);

        state = ("Tray.MeetingStop", false);
        sut.Refresh();

        Assert.Equal("Tray.MeetingStop", item.Header);
        Assert.False(item.IsEnabled);
    });

    [Fact]
    public void The_menu_has_every_AppMenu_entry_runs_it_and_follows_the_language() => RunSta(() =>
    {
        Translator.Instance.UseLoader(language => AppMenu.Items.ToDictionary(i => i.Key, i => $"{language} {i.Key}"));
        var run = new List<AppCommand>();
        Translator.Instance.SetLanguage("zh-TW");
        try
        {
            using var sut = new AppContextMenu(run.Add);
            var items = sut.Menu.Items.Cast<MenuItem>().ToList();

            Assert.Equal(AppMenu.Items.Select(i => Translator.Instance.Get(i.Key)), items.Select(i => (string)i.Header));
            foreach (var item in items)
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(AppMenu.Items.Select(i => i.Command), run);

            Translator.Instance.SetLanguage("en");
            Assert.Equal(AppMenu.Items.Select(i => Translator.Instance.Get(i.Key)), items.Select(i => (string)i.Header));
        }
        finally
        {
            Translator.Instance.UseLoader(null);
        }
    });
}
