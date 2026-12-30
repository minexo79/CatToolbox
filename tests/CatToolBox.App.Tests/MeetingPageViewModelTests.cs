using System.Collections.Specialized;
using System.IO;
using System.Net.Http;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using CatToolBox.App.Apify;
using CatToolBox.App.ViewModels.Meetings;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.Tests;

public sealed class MeetingPageViewModelTests : IDisposable
{
    private readonly MeetingHarness _h = new();
    private readonly IFolderOpener _folders = Substitute.For<IFolderOpener>();

    public void Dispose() => _h.Dispose();

    private MeetingPageViewModel Create() =>
        new(_h.Session, _h.Models, new ImmediateDispatcher(), _folders, _h.Paths, _h.Settings);

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition());
    }

    [Fact]
    public void Missing_model_shows_the_download_offer()
    {
        _h.Models.State.Returns(ModelState.Missing);
        var vm = Create();

        Assert.True(vm.NeedsModel);
        Assert.True(vm.DownloadCommand.CanExecute(null));
        Assert.False(vm.StartCommand.CanExecute(null));

        _h.Models.State.Returns(ModelState.Ready);
        _h.Models.Changed += Raise.Event();

        Assert.False(vm.NeedsModel);
        Assert.True(vm.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_failed_download_is_shown()
    {
        _h.Models.State.Returns(ModelState.Missing);
        _h.Models.DownloadAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var vm = Create();

        await vm.DownloadCommand.ExecuteAsync(null);

        Assert.Contains("offline", vm.ProblemText);
    }

    [Fact]
    public async Task New_sentences_are_appended_not_rebuilt()
    {
        var vm = Create();
        var changes = new List<NotifyCollectionChangedAction>();
        vm.Lines.CollectionChanged += (_, e) => changes.Add(e.Action);
        await vm.StartCommand.ExecuteAsync(null);

        _h.Say("打字中", final: false);
        await Until(() => vm.PartialText.Contains("打字中"));
        _h.Say("第一句");
        await Until(() => vm.Lines.Count == 1);
        _h.Say("第二句");
        await Until(() => vm.Lines.Count == 2);

        Assert.Equal([NotifyCollectionChangedAction.Add, NotifyCollectionChangedAction.Add], changes);
        Assert.Contains("第二句", vm.Lines[1]);
        Assert.Equal("", vm.PartialText);
    }

    [Fact]
    public async Task Start_and_stop_follow_the_session_and_a_new_meeting_starts_empty()
    {
        var vm = Create();
        vm.Title = "週會";
        Assert.False(vm.StopCommand.CanExecute(null));

        await vm.StartCommand.ExecuteAsync(null);
        Assert.True(vm.IsRecording);
        Assert.False(vm.StartCommand.CanExecute(null));
        Assert.True(vm.StopCommand.CanExecute(null));
        _h.Say("上一場");
        await Until(() => vm.Lines.Count == 1);
        await vm.StopCommand.ExecuteAsync(null);

        Assert.False(vm.IsRecording);
        Assert.Contains("週會.md", vm.SavedText);
        Assert.Single(vm.Lines);

        await vm.StartCommand.ExecuteAsync(null);
        Assert.Empty(vm.Lines);
        Assert.Equal("", vm.SavedText);
    }

    [Fact]
    public async Task Start_is_disabled_while_busy()
    {
        var vm = Create();
        var whileStarting = true;
        _h.Session.Changed += (_, _) =>
        {
            if (_h.Session.State is MeetingState.Starting or MeetingState.Stopping)
                whileStarting &= !vm.StartCommand.CanExecute(null) && !vm.StopCommand.CanExecute(null);
        };

        await vm.StartCommand.ExecuteAsync(null);
        await vm.StopCommand.ExecuteAsync(null);

        Assert.True(whileStarting);
        Assert.True(vm.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task Problem_keys_are_translated()
    {
        _h.Microphone.When(m => m.Start()).Do(_ => throw new InvalidOperationException("busy"));
        var vm = Create();

        await vm.StartCommand.ExecuteAsync(null);

        // No dictionary is loaded in unit tests, so the translator shows the key it was asked for.
        Assert.Equal("Meeting.Problem.NoDevice", vm.ProblemText);
        Assert.False(vm.IsRecording);
    }

    [Fact]
    public void A_service_without_a_model_says_that_nothing_will_be_summarised()
    {
        var vm = Create();
        Assert.Equal("Meeting.NoSummaryService", vm.SummaryHint);

        _h.Settings.Update(_h.Settings.Current with { Meeting = new MeetingSettings { Provider = LlmProvider.Gemini } });
        _h.Settings.Changed += Raise.Event();
        Assert.Equal("Meeting.NoSummaryModel", vm.SummaryHint);

        _h.Settings.Update(_h.Settings.Current with
        {
            Meeting = new MeetingSettings { Provider = LlmProvider.Gemini, Models = new Dictionary<LlmProvider, string> { [LlmProvider.Gemini] = "flash" } },
        });
        _h.Settings.Changed += Raise.Event();
        Assert.Equal("", vm.SummaryHint);
    }

    [Fact]
    public async Task A_failed_save_is_not_announced_as_saved()
    {
        var vm = Create();
        await vm.StartCommand.ExecuteAsync(null);
        Directory.CreateDirectory(Directory.GetFiles(_h.Folder).Single() + ".tmp");

        await vm.StopCommand.ExecuteAsync(null);

        Assert.Contains("Meeting.SaveFailed", vm.SavedText);
    }

    [Fact]
    public async Task Waiting_is_shown_while_starting_summarising_and_stopping()
    {
        var answer = new TaskCompletionSource<string>();
        _h.Llms.Create(Arg.Any<MeetingSettings>()).Returns(_h.Llm);
        _h.Llm.CompleteAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(answer.Task);
        var vm = Create();
        var texts = new List<string>();
        vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(vm.WaitingText)) texts.Add(vm.WaitingText); };
        Assert.False(vm.IsWaiting);

        await vm.StartCommand.ExecuteAsync(null);
        Assert.Contains("Meeting.Waiting.Starting", texts);
        Assert.False(vm.IsWaiting);
        _h.Say("一句");
        await Until(() => vm.Lines.Count == 1);
        var summarizing = vm.SummarizeNowCommand.ExecuteAsync(null);
        await Until(() => vm.WaitingText == "Meeting.Waiting.Summarizing");
        var stop = vm.StopCommand.ExecuteAsync(null);
        Assert.True(vm.IsWaiting);
        Assert.Equal("Meeting.Waiting.Stopping", vm.WaitingText);

        answer.SetResult("總結");
        await stop;
        await summarizing;

        Assert.False(vm.IsWaiting);
        Assert.Equal("", vm.WaitingText);
    }

    [Fact]
    public void Opens_the_meetings_folder()
    {
        Create().OpenFolderCommand.Execute(null);
        _folders.Received(1).Open(_h.Folder);
    }
}
