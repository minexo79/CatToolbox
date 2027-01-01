using System.IO;
using System.Windows;
using System.Windows.Controls;
using NSubstitute;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.App.Startup;
using CatToolBox.App.Views;
using CatToolBox.Core.Desktop;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.Tests;

[Collection("Translator")]
public sealed class MeetingCommandTests : IDisposable
{
    private readonly MeetingHarness _h = new();
    private readonly IToastService _toasts = Substitute.For<IToastService>();
    private readonly List<AppPage> _pages = [];

    public void Dispose() => _h.Dispose();

    private MeetingCommands Create() => new(_h.Session, _toasts, _pages.Add, _h.Settings);

    [Fact]
    public async Task Start_from_menu_toasts_without_opening_the_window()
    {
        var sut = Create();
        _h.Settings.Update(_h.Settings.Current with { Meeting = new MeetingSettings { Provider = LlmProvider.Groq } });

        await sut.ToggleAsync();

        Assert.Equal(MeetingState.Recording, _h.Session.State);
        _toasts.Received(1).Show(Arg.Any<string>(), Arg.Is<string>(m => m.Contains("Meeting.Toast.Started")), Arg.Any<Action>(), null);
        Assert.Empty(_pages);
        Assert.Equal(("Tray.MeetingStop", true), sut.MenuEntry());

        await sut.ToggleAsync();

        Assert.Equal(MeetingState.Idle, _h.Session.State);
        _toasts.Received(1).Show(Arg.Any<string>(), Arg.Is<string>(m => m.Contains("Meeting.Waiting.Stopping")), Arg.Any<Action>(), null);
        _toasts.Received(1).Show(Arg.Any<string>(), Arg.Is<string>(m => m.Contains(".md")), Arg.Any<Action>(), null);
    }

    [Fact]
    public async Task A_meeting_started_from_the_menu_is_told_about_lost_audio()
    {
        var sut = Create();
        await sut.ToggleAsync();

        _h.Microphone.Failed += Raise.Event<Action<string>>("gone");

        _toasts.Received(1).Show(Arg.Any<string>(), Arg.Is<string>(m => m.Contains("Meeting.Problem.AllDevices")), Arg.Any<Action>(), null);
        await sut.ToggleAsync();
    }

    [Fact]
    public async Task A_failed_save_from_the_menu_says_so()
    {
        var sut = Create();
        await sut.ToggleAsync();
        Directory.CreateDirectory(Directory.GetFiles(_h.Folder).Single() + ".tmp");

        await sut.ToggleAsync();

        _toasts.Received(1).Show(Arg.Any<string>(), Arg.Is<string>(m => m.Contains("Meeting.SaveFailed")), Arg.Any<Action>(), null);
    }

    [Fact]
    public async Task Start_without_model_opens_the_meeting_page()
    {
        _h.Models.State.Returns(ModelState.Missing);

        await Create().ToggleAsync();

        Assert.Equal([AppPage.Meeting], _pages);
        _toasts.DidNotReceiveWithAnyArgs().Show(default!, default!, default!, default);
    }

    [Fact]
    public async Task Meeting_item_switches_text_and_disables_while_stopping()
    {
        var sut = Create();
        var seen = new List<(MeetingState, (string Key, bool Enabled))>();
        _h.Session.Changed += (_, _) => seen.Add((_h.Session.State, sut.MenuEntry()));
        Assert.Equal(("Tray.MeetingStart", true), sut.MenuEntry());

        await sut.ToggleAsync();
        await sut.ToggleAsync();

        Assert.Contains((MeetingState.Starting, ("Tray.MeetingStart", false)), seen);
        Assert.Contains((MeetingState.Stopping, ("Tray.MeetingStop", false)), seen);
    }

    [Fact]
    public async Task Exit_while_recording_saves_first()
    {
        var shutdowns = 0;
        var filesAtShutdown = "";
        var exit = new AppExit(_h.Session, () =>
        {
            filesAtShutdown = File.ReadAllText(Directory.GetFiles(_h.Folder).Single());
            shutdowns++;
        });
        await _h.StartAsync();
        _h.Say("結束前的一句");
        for (var i = 0; i < 500 && _h.Session.Lines.Count == 0; i++)
            await Task.Delay(10);

        exit.Exit();
        exit.Exit();
        for (var i = 0; i < 500 && shutdowns == 0; i++)
            await Task.Delay(10);

        Assert.Equal(1, shutdowns);
        Assert.Contains("長度", filesAtShutdown);      // the finished file, not the one written line by line
        Assert.Contains("結束前的一句", filesAtShutdown);
        Assert.False(exit.IsSaving);
    }

    [Fact]
    public async Task Exit_during_a_stop_waits_for_the_file()
    {
        var answer = new TaskCompletionSource<string>();
        _h.Llms.Create(Arg.Any<MeetingSettings>()).Returns(_h.Llm);
        _h.Llm.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
        var shutdowns = 0;
        var exit = new AppExit(_h.Session, () => shutdowns++);
        await _h.StartAsync();
        _h.Say("一句");
        for (var i = 0; i < 500 && _h.Session.Lines.Count == 0; i++)
            await Task.Delay(10);
        var stop = _h.Session.StopAsync();

        exit.Exit();
        await Task.Delay(200);
        Assert.Equal(0, shutdowns);
        Assert.True(exit.IsSaving);
        answer.SetResult("總結");
        await stop;
        for (var i = 0; i < 500 && shutdowns == 0; i++)
            await Task.Delay(10);

        Assert.Equal(1, shutdowns);
    }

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
    public void Floating_button_shows_the_dot_while_recording_and_stopping() => RunSta(() =>
    {
        var button = new FloatingButtonWindow(new ContextMenu(), FloatingPosition.Default);
        var size = (button.Width, button.Height);
        Assert.Equal(Visibility.Collapsed, button.RecordingDot.Visibility);

        button.SetRecording(true);
        Assert.Equal(Visibility.Visible, button.RecordingDot.Visibility);
        Assert.Equal(size, (button.Width, button.Height));

        button.SetRecording(false);
        Assert.Equal(Visibility.Collapsed, button.RecordingDot.Visibility);

        button.SetWaiting(true);
        Assert.Equal(Visibility.Visible, button.WaitingRing.Visibility);
        Assert.Equal(size, (button.Width, button.Height));
        button.SetWaiting(false);
        Assert.Equal(Visibility.Collapsed, button.WaitingRing.Visibility);

        Assert.True(FloatingButtonService.ShowsWaiting(MeetingState.Starting));
        Assert.True(FloatingButtonService.ShowsWaiting(MeetingState.Stopping));
        Assert.False(FloatingButtonService.ShowsWaiting(MeetingState.Recording));
        Assert.True(FloatingButtonService.ShowsRecording(MeetingState.Recording));
        Assert.True(FloatingButtonService.ShowsRecording(MeetingState.Stopping));
        Assert.False(FloatingButtonService.ShowsRecording(MeetingState.Starting));
        Assert.False(FloatingButtonService.ShowsRecording(MeetingState.Idle));
    });
}
