using System.Net.Http;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using CatToolBox.App.Apify;
using CatToolBox.App.ViewModels.Meetings;
using CatToolBox.Core.Meetings;

namespace CatToolBox.App.Tests;

public sealed class MeetingSettingsViewModelTests : IDisposable
{
    private readonly MeetingHarness _h = new();
    private readonly IFolderOpener _folders = Substitute.For<IFolderOpener>();

    public void Dispose() => _h.Dispose();

    private MeetingSettingsViewModel Create() =>
        new(_h.Settings, _h.Secrets, _h.Llms, _h.Models, _h.Session, new ImmediateDispatcher(), _folders);

    [Fact]
    public void Each_provider_keeps_its_own_key_and_model()
    {
        var vm = Create();

        vm.Provider = LlmProvider.Groq;
        vm.Model = "llama";
        vm.SetKey("  groq-key ");
        vm.Provider = LlmProvider.Gemini;

        Assert.Equal("", vm.Model);
        Assert.False(vm.HasKey);
        vm.SetKey("");                       // blank keeps what is stored
        vm.Model = "flash";
        vm.Provider = LlmProvider.Groq;

        Assert.Equal("llama", vm.Model);
        Assert.True(vm.HasKey);
        _h.Secrets.Received(1).Set("llm-groq", "groq-key");
        Assert.Equal("flash", _h.Settings.Current.Meeting.Models[LlmProvider.Gemini]);
        Assert.Equal(LlmProvider.Groq, _h.Settings.Current.Meeting.Provider);
        Assert.Equal("https://api.groq.com/openai/v1", vm.BaseUrl);
        Assert.False(vm.CanEditBaseUrl);
    }

    [Fact]
    public void Cloud_providers_warn_and_local_ones_do_not()
    {
        var vm = Create();
        Assert.False(vm.SendsToCloud);

        vm.Provider = LlmProvider.OpenAi;
        Assert.True(vm.SendsToCloud);
        vm.Provider = LlmProvider.Ollama;
        Assert.False(vm.SendsToCloud);

        vm.Provider = LlmProvider.Custom;
        Assert.True(vm.CanEditBaseUrl);
        vm.BaseUrl = "http://localhost:8080/v1";
        Assert.False(vm.SendsToCloud);
        vm.BaseUrl = "https://llm.example.com/v1";
        Assert.True(vm.SendsToCloud);
        Assert.Equal("https://llm.example.com/v1", _h.Settings.Current.Meeting.CustomBaseUrl);
    }

    [Fact]
    public void Interval_is_stored_within_its_limits()
    {
        var vm = Create();
        vm.IntervalMinutes = 99;
        Assert.Equal(30, vm.IntervalMinutes);
        Assert.Equal(30, _h.Settings.Current.Meeting.IntervalMinutes);
    }

    [Fact]
    public async Task Delete_is_disabled_while_recording()
    {
        var vm = Create();
        Assert.True(vm.DeleteModelCommand.CanExecute(null));

        await _h.StartAsync();
        Assert.False(vm.DeleteModelCommand.CanExecute(null));
        await _h.Session.StopAsync();

        Assert.True(vm.DeleteModelCommand.CanExecute(null));
        vm.DeleteModelCommand.Execute(null);
        _h.Models.Received(1).Delete();
    }

    [Fact]
    public async Task Test_connection_fills_models_or_shows_the_error()
    {
        _h.Llms.CreateForListing(Arg.Any<MeetingSettings>()).Returns(_h.Llm);
        _h.Llm.ListModelsAsync(Arg.Any<CancellationToken>()).Returns(["a", "b"]);
        var vm = Create();
        vm.Provider = LlmProvider.Groq;
        vm.Model = "b";

        await vm.TestConnectionCommand.ExecuteAsync(null);
        Assert.Equal(["a", "b"], vm.AvailableModels);
        Assert.Equal("b", vm.Model);
        Assert.DoesNotContain("Meeting.Llm.PickModel", vm.TestResult);
        vm.Model = "";
        await vm.TestConnectionCommand.ExecuteAsync(null);
        Assert.Contains("Meeting.Llm.PickModel", vm.TestResult);

        _h.Llm.ListModelsAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new LlmException("HTTP 401"));
        await vm.TestConnectionCommand.ExecuteAsync(null);

        Assert.Contains("HTTP 401", vm.TestResult);
    }

    [Fact]
    public void Download_progress_follows_the_store()
    {
        _h.Models.State.Returns(ModelState.Missing);
        var vm = Create();
        Assert.True(vm.DownloadCommand.CanExecute(null));
        Assert.False(vm.IsDownloading);

        _h.Models.State.Returns(ModelState.Downloading);
        _h.Models.Progress.Returns(0.42);
        _h.Models.Changed += Raise.Event();

        Assert.True(vm.IsDownloading);
        Assert.Equal(42, vm.DownloadProgress);
        Assert.False(vm.DownloadCommand.CanExecute(null));
        vm.CancelDownloadCommand.Execute(null);
        _h.Models.Received(1).Cancel();
    }

    [Fact]
    public async Task A_failed_download_is_shown()
    {
        _h.Models.State.Returns(ModelState.Missing);
        _h.Models.DownloadAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new HttpRequestException("offline"));
        var vm = Create();

        await vm.DownloadCommand.ExecuteAsync(null);

        Assert.Contains("offline", vm.ModelError);
    }

    [Fact]
    public void Opens_the_models_folder()
    {
        Create().OpenModelFolderCommand.Execute(null);
        _folders.Received(1).Open(_h.Folder);
    }
}
