using CatToolBox.Core.Terminals;
using CatToolBox.Infrastructure.Terminals;
using CatToolBox.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace CatToolBox.Infrastructure.Tests.Terminals;

public sealed class PredefinedCommandStoreTests : IDisposable
{
    private readonly TempRoot _root = new();

    public void Dispose() => _root.Dispose();

    private PredefinedCommandStore Create() => new(_root.Paths, new FakeTimeProvider(), NullLogger<PredefinedCommandStore>.Instance);

    private string File_ => Path.Combine(_root.Paths.TerminalsDirectory, "predefine_commands.json");

    [Fact]
    public void Starts_empty()
    {
        var sut = Create();
        Assert.Null(sut.Get(0));
    }

    [Fact]
    public void A_command_is_in_predefine_commands_json_and_survives_a_new_store()
    {
        Create().Set(3, new PredefinedCommand("Reset", "AA 55 01", true));
        Assert.True(File.Exists(File_));
        Assert.Equal(new PredefinedCommand("Reset", "AA 55 01", true), Create().Get(3));
    }

    [Fact]
    public void Clearing_a_slot_removes_it()
    {
        var sut = Create();
        sut.Set(0, new PredefinedCommand("a", "AT", false));
        sut.Set(0, null);
        Assert.Null(Create().Get(0));
    }

    [Fact]
    public void A_command_on_the_last_page_is_kept()
    {
        Create().Set(119, new PredefinedCommand("last", "AT", false));
        Assert.NotNull(Create().Get(119));
    }

    [Fact]
    public void Changes_are_announced()
    {
        var sut = Create();
        var raised = 0;
        sut.Changed += (_, _) => raised++;
        sut.Set(0, new PredefinedCommand("a", "AT", false));
        Assert.Equal(1, raised);
    }

    [Fact]
    public void Damaged_json_reads_as_empty_and_leaves_a_corrupt_copy()
    {
        Directory.CreateDirectory(_root.Paths.TerminalsDirectory);
        File.WriteAllText(File_, "{ not json");
        Assert.Null(Create().Get(0));
        Assert.Single(Directory.GetFiles(_root.Paths.TerminalsDirectory, "predefine_commands.json.corrupt-*"));
    }
}
