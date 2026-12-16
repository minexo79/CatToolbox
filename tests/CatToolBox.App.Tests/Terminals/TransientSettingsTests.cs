using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class TransientSettingsTests
{
    private readonly FakeSettings _saved = new();

    private void Save(Func<TerminalSettings, TerminalSettings> change) =>
        _saved.Update(_saved.Current with { Terminals = change(_saved.Current.Terminals) });

    [Fact]
    public void Starts_from_the_defaults_whatever_connection_settings_are_in_the_file()
    {
        Save(t => t with { HexView = true, Serial = t.Serial with { PortName = "COM9" } });
        using var sut = new TransientSettings(_saved);
        Assert.Equal(new TerminalSettings().Normalize(), sut.Current.Terminals);
    }

    [Fact]
    public void Changes_stay_in_this_instance_and_are_not_saved()
    {
        using var a = new TransientSettings(_saved);
        using var b = new TransientSettings(_saved);

        a.Update(a.Current with { Terminals = a.Current.Terminals with { HexView = true } });

        Assert.True(a.Current.Terminals.HexView);
        Assert.False(b.Current.Terminals.HexView);
        Assert.False(_saved.Current.Terminals.HexView);
    }

    [Fact]
    public void Text_sizes_come_from_the_saved_settings_and_follow_them()
    {
        Save(t => t with { MonitorFontSize = 18 });
        using var sut = new TransientSettings(_saved);
        Assert.Equal(18, sut.Current.Terminals.MonitorFontSize);

        var raised = 0;
        sut.Changed += (_, _) => raised++;
        Save(t => t with { ConsoleFontSize = 22 });

        Assert.Equal(22, sut.Current.Terminals.ConsoleFontSize);
        Assert.Equal(1, raised);
    }

    [Fact]
    public void Saved_changes_that_are_not_a_text_size_are_not_announced()
    {
        using var sut = new TransientSettings(_saved);
        var raised = 0;
        sut.Changed += (_, _) => raised++;

        _saved.Update(_saved.Current with { ToastSeconds = 9 });

        Assert.Equal(0, raised);
    }

    [Fact]
    public void After_Dispose_it_no_longer_listens()
    {
        var sut = new TransientSettings(_saved);
        var raised = 0;
        sut.Changed += (_, _) => raised++;

        sut.Dispose();
        Save(t => t with { ConsoleFontSize = 30 });

        Assert.Equal(0, raised);
    }
}
