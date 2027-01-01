using CommunityToolkit.Mvvm.Messaging;
using CatToolBox.App.Localization;
using CatToolBox.App.ViewModels.Riserbot;
using CatToolBox.Core.Riserbot;
using CatToolBox.Riserbot;
using CatToolBox.App.Tests.Apify;

namespace CatToolBox.App.Tests;

public sealed class RiserbotViewModelTests : IDisposable
{
    private readonly ApifyHarness _h = new(complete: false);
    private RiserbotHarness R => _h.Riserbot;

    public void Dispose() => _h.Dispose();

    [Theory]
    [InlineData(AgentState.Idle, null, "Riserbot.State.Disabled")]
    [InlineData(AgentState.Connecting, null, "Riserbot.State.Connecting")]
    [InlineData(AgentState.Connecting, "timeout", "Riserbot.State.Unreachable")]
    [InlineData(AgentState.Online, null, "Riserbot.State.Online")]
    [InlineData(AgentState.Idle, "auth_failed", "Riserbot.State.AuthFailed")]
    [InlineData(AgentState.Idle, "proto_mismatch", "Riserbot.State.ProtoMismatch")]
    [InlineData(AgentState.Idle, "too_large", "Riserbot.State.Rejected")]
    [InlineData(AgentState.Idle, "invalid_settings", "Riserbot.State.InvalidSettings")]
    public void State_keys(AgentState state, string? error, string key) => Assert.Equal(key, RiserbotViewModel.StateKey(state, error));

    [Fact]
    public void While_off_the_page_shows_dashes_and_the_off_text()
    {
        var vm = R.CreateStatus(new WeakReferenceMessenger());
        Assert.Equal(Translator.Instance.Get("Riserbot.State.Disabled"), vm.StatusText);
        Assert.Equal("—", vm.CpuText);
        Assert.False(vm.IsOnline);
    }

    [Fact]
    public void Enabling_with_a_bad_token_never_connects_and_says_so()
    {
        R.Settings.Update(new RiserbotSettings { Enabled = true });
        R.Service.Apply();
        Assert.Equal("invalid_settings", R.Service.Error);
        Assert.Equal(Translator.Instance.Get("Riserbot.State.InvalidSettings"), R.CreateStatus(new WeakReferenceMessenger()).StatusText);
    }

    [Fact]
    public void Settings_reject_a_bad_host_and_a_bad_token_without_storing_them()
    {
        var vm = R.CreateSettings();
        vm.Host = "bad host!";
        Assert.NotNull(vm.Error);
        Assert.Equal("riserbot.local", R.Settings.Current.Host);
        vm.SaveToken("short");
        Assert.NotNull(vm.Error);
        Assert.False(vm.HasToken);
        vm.SaveToken("123456789");
        Assert.Null(vm.Error);
        Assert.True(vm.HasToken);
        vm.Host = "192.168.1.5";
        vm.Port = 9000;
        Assert.Equal(("192.168.1.5", 9000), (R.Settings.Current.Host, R.Settings.Current.Port));
        Assert.False(R.Settings.Current.Enabled);
    }

    [Fact]
    public void The_swupdate_port_is_edited_and_stored_and_other_edits_keep_it()
    {
        var vm = R.CreateSettings();
        Assert.Equal(8080, vm.SwUpdatePort);
        vm.SwUpdatePort = 9090;
        Assert.Equal(9090, R.Settings.Current.SwUpdatePort);
        vm.Host = "192.168.1.9";   // a Persist() that forgot the swupdate port would reset it
        Assert.Equal(9090, R.Settings.Current.SwUpdatePort);
    }

    [Fact]
    public void Traffic_hides_status_until_asked_and_filters_without_losing_entries()
    {
        var vm = R.CreateTraffic();
        R.Traffic.Add(true, """{"type":"status","cpu":1}""");
        R.Traffic.Add(true, """{"type":"levels","volume":1}""");
        R.Traffic.Add(false, """{"type":"app.launch","id":"x"}""");
        Assert.Equal(["app.launch", "levels"], vm.Entries.Select(e => e.Type));
        vm.ShowStatus = true;
        Assert.Equal(3, vm.Entries.Count);
        vm.TypeFilter = "LAUNCH";
        Assert.Equal(["app.launch"], vm.Entries.Select(e => e.Type));
        vm.TypeFilter = "";
        vm.Direction = TrafficDirection.Sent;
        Assert.Equal(2, vm.Entries.Count);
    }

    [Fact]
    public void Traffic_keeps_only_the_newest_1000()
    {
        var vm = R.CreateTraffic();
        for (var i = 0; i < 1005; i++)
            R.Traffic.Add(true, $$"""{"type":"levels","volume":{{i}}}""");
        Assert.Equal(1000, vm.Entries.Count);
        Assert.Contains("1004", vm.Entries[0].Text);
    }

    [Fact]
    public void The_launcher_page_adds_moves_and_deletes_and_refuses_bad_entries()
    {
        var vm = R.CreateLauncher();
        vm.NewCommand.Execute(null);
        vm.Id = "calc"; vm.Name = "Calc"; vm.Path = "calc.exe";
        vm.SaveCommand.Execute(null);
        vm.NewCommand.Execute(null);
        vm.Id = "note"; vm.Name = "Notes"; vm.Path = "notepad.exe";
        vm.SaveCommand.Execute(null);
        Assert.Equal(["calc", "note"], vm.Items.Select(a => a.Id));
        vm.MoveUpCommand.Execute(null);
        Assert.Equal(["note", "calc"], R.Launcher.Apps.Select(a => a.Id));
        vm.NewCommand.Execute(null);
        vm.Id = "calc"; vm.Name = "Again"; vm.Path = "x";
        vm.SaveCommand.Execute(null);
        Assert.Equal(Translator.Instance.Get("Riserbot.Launcher.DuplicateId"), vm.Message);
        Assert.Equal(2, vm.Items.Count);
        vm.Selected = vm.Items[0];
        vm.DeleteCommand.Execute(null);
        Assert.Single(vm.Items);
    }

    [Fact]
    public void Dragging_a_card_onto_another_takes_its_place_and_is_saved()
    {
        var vm = R.CreateLauncher();
        foreach (var id in new[] { "a", "b", "c", "d" })
        {
            vm.NewCommand.Execute(null);
            vm.Id = id; vm.Name = id; vm.Path = id + ".exe";
            vm.SaveCommand.Execute(null);
        }

        vm.MoveTo(vm.Items[0], vm.Items[2]);
        Assert.Equal(["b", "c", "a", "d"], R.Launcher.Apps.Select(a => a.Id));
        Assert.Equal("a", vm.Selected?.Id);

        vm.MoveTo(vm.Items[3], vm.Items[0]);
        Assert.Equal(["d", "b", "c", "a"], R.Launcher.Apps.Select(a => a.Id));

        vm.MoveTo(vm.Items[1], vm.Items[1]);
        Assert.Equal(["d", "b", "c", "a"], vm.Items.Select(a => a.Id));
    }

    [Fact]
    public void Test_reports_a_missing_program_without_throwing()
    {
        var vm = R.CreateLauncher();
        vm.Path = "missing";
        vm.TestCommand.Execute(null);
        Assert.Equal(Translator.Instance.Get("Riserbot.Launcher.NotFound"), vm.Message);
    }
}
