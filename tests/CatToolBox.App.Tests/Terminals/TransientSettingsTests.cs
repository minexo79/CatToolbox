using CatToolBox.App.Terminals;
using CatToolBox.Core.Terminals;

namespace CatToolBox.App.Tests.Terminals;

public sealed class TransientSettingsTests
{
    private readonly FakeSettings _saved = new();

    private void Save(Func<TerminalSettings, TerminalSettings> change) =>
        _saved.Update(_saved.Current with { Terminals = change(_saved.Current.Terminals) });

    private TransientSettings Monitor() => new(_saved, TerminalWindowKind.SerialMonitor);

    private TransientSettings Console_() => new(_saved, TerminalWindowKind.TextConsole);

    private static void Edit(TransientSettings sut, Func<TerminalSettings, TerminalSettings> change) =>
        sut.Update(sut.Current with { Terminals = change(sut.Current.Terminals) });

    [Fact]
    public void A_monitor_starts_from_the_saved_monitor_settings()
    {
        Save(t => t with { HexView = true, NewLine = NewLineMode.Lf, Serial = t.Serial with { PortName = "COM9" } });
        using var sut = Monitor();
        Assert.True(sut.Current.Terminals.HexView);
        Assert.Equal(NewLineMode.Lf, sut.Current.Terminals.NewLine);
        Assert.Equal("COM9", sut.Current.Terminals.Serial.PortName);
    }

    [Fact]
    public void A_console_starts_from_the_saved_console_settings()
    {
        Save(t => t with
        {
            Serial = t.Serial with { PortName = "COM9" },
            ConsoleSerial = t.ConsoleSerial with { PortName = "COM4" },
            ConsoleNewLine = NewLineMode.Cr,
        });
        using var sut = Console_();
        Assert.Equal("COM4", sut.Current.Terminals.Serial.PortName);
        Assert.Equal(NewLineMode.Cr, sut.Current.Terminals.NewLine);
    }

    [Fact]
    public void Changes_stay_in_this_instance_until_they_are_saved()
    {
        using var a = Monitor();
        using var b = Monitor();

        Edit(a, t => t with { HexView = true });

        Assert.True(a.Current.Terminals.HexView);
        Assert.False(b.Current.Terminals.HexView);
        Assert.False(_saved.Current.Terminals.HexView);
    }

    [Fact]
    public void Saving_a_monitor_keeps_its_settings_for_the_next_one_and_leaves_the_console_ones_alone()
    {
        Save(t => t with { ConsoleSerial = t.ConsoleSerial with { PortName = "COM4" }, Ssh = t.Ssh with { Host = "pi" } });
        using var sut = Monitor();
        Edit(sut, t => t with
        {
            MonitorKind = TransportKind.Tcp,
            Serial = t.Serial with { PortName = "COM7" },
            Tcp = t.Tcp with { Host = "10.0.0.5", Port = 5000 },
            Udp = t.Udp with { LocalPort = 9000 },
            NewLine = NewLineMode.Lf, HexView = true, ShowTimestamp = false, AutoScroll = false,
        });

        sut.Save();

        using var next = Monitor();
        Assert.Equal(sut.Current.Terminals, next.Current.Terminals);
        Assert.Equal("COM4", _saved.Current.Terminals.ConsoleSerial.PortName);
        Assert.Equal("pi", _saved.Current.Terminals.Ssh.Host);
    }

    [Fact]
    public void Saving_a_console_keeps_its_settings_for_the_next_one_and_leaves_the_monitor_ones_alone()
    {
        Save(t => t with { Serial = t.Serial with { PortName = "COM9" }, NewLine = NewLineMode.Lf });
        using var sut = Console_();
        Edit(sut, t => t with
        {
            ConsoleKind = TransportKind.Ssh,
            Serial = t.Serial with { PortName = "COM4", BaudRate = 9600 },
            Ssh = t.Ssh with { Host = "192.168.1.10", User = "root" },
            NewLine = NewLineMode.Cr,
        });

        sut.Save();

        using var next = Console_();
        Assert.Equal(TransportKind.Ssh, next.Current.Terminals.ConsoleKind);
        Assert.Equal(9600, next.Current.Terminals.Serial.BaudRate);
        Assert.Equal("root", next.Current.Terminals.Ssh.User);
        Assert.Equal(NewLineMode.Cr, next.Current.Terminals.NewLine);
        Assert.Equal("COM9", _saved.Current.Terminals.Serial.PortName);
        Assert.Equal(NewLineMode.Lf, _saved.Current.Terminals.NewLine);
    }

    [Fact]
    public void Text_sizes_come_from_the_saved_settings_and_follow_them()
    {
        Save(t => t with { MonitorFontSize = 18 });
        using var sut = Monitor();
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
        using var sut = Monitor();
        var raised = 0;
        sut.Changed += (_, _) => raised++;

        _saved.Update(_saved.Current with { ToastSeconds = 9 });

        Assert.Equal(0, raised);
    }

    [Fact]
    public void After_Dispose_it_no_longer_listens()
    {
        var sut = Monitor();
        var raised = 0;
        sut.Changed += (_, _) => raised++;

        sut.Dispose();
        Save(t => t with { ConsoleFontSize = 30 });

        Assert.Equal(0, raised);
    }
}
