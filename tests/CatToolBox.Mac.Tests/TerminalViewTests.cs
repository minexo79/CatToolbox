using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CatToolBox.App.Terminals;
using CatToolBox.App.ViewModels.Terminals;
using CatToolBox.Core.Terminals;
using CatToolBox.Mac.Views.Terminals;
using Microsoft.Extensions.DependencyInjection;

namespace CatToolBox.Mac.Tests;

/// <summary>Exercises the actual terminal pages and input pipeline, substituting only the device.</summary>
public sealed class TerminalViewTests
{
    [AvaloniaFact]
    public async Task Console_draws_styled_output_cursor_and_alternate_screen_then_restores_scrollback()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var device = new Device();
        await using var model = device.CreatePage<TextConsoleViewModel>(app);
        var window = new TerminalWindow { DataContext = model };
        window.Show();
        await model.ConnectCommand.ExecuteAsync(null);
        device.Receive("prompt\r\n\x1b[1;31mred\x1b[0m", model.Session);
        var output = Find<ItemsControl>(window, "Output");
        var line = Line(output, 1);
        var runs = line.Inlines!.OfType<Run>().ToArray();
        Assert.Equal("red", runs[0].Text);
        Assert.Equal(FontWeight.Bold, runs[0].FontWeight);
        Assert.Equal(Color.Parse("#CD3131"), Assert.IsAssignableFrom<ISolidColorBrush>(runs[0].Foreground).Color);
        Assert.Equal(" ", runs[1].Text);
        Assert.NotNull(runs[1].Background);

        device.Receive("\x1b[?1049h\x1b[2;4HCPU", model.Session);
        Assert.Equal(TextWrapping.NoWrap, Line(output, 1).TextWrapping);
        Assert.StartsWith("   CPU", Line(output, 1).Inlines!.Text);
        device.Receive("\x1b[?1049l", model.Session);
        Assert.Equal("prompt", Line(output, 0).Inlines!.Text);
        Assert.Equal(TextWrapping.Wrap, Line(output, 1).TextWrapping);
        var screen = Find<Border>(window, "Screen");
        screen.ContextMenu!.Open(screen);
        Dispatcher.UIThread.RunJobs();
        var select = Assert.IsType<MenuItem>(screen.ContextMenu.Items[2]);
        select.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal($"prompt{Environment.NewLine}red", model.Document.SelectedText());
        var clear = Assert.IsType<MenuItem>(screen.ContextMenu.Items[4]);
        clear.Command!.Execute(null);
        screen.ContextMenu.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("", model.ScreenText());
        window.Close();
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task Clicking_console_routes_keys_and_committed_text_but_command_C_and_V_use_the_clipboard()
    {
        await using var app = await MacShellHarness.StartAsync();
        var device = new Device();
        await using var model = device.CreatePage<TextConsoleViewModel>(app);
        var window = new TerminalWindow { DataContext = model };
        window.Show();
        model.NewLine = NewLineMode.Cr;
        await model.ConnectCommand.ExecuteAsync(null);
        device.Receive("hello", model.Session);
        var line = Line(Find<ItemsControl>(window, "Output"), 0);
        var start = line.TranslatePoint(new Point(0, 5), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(100, 0), RawInputModifiers.LeftMouseButton);
        window.MouseUp(start + new Point(100, 0), MouseButton.Left);
        Assert.Equal("hello", model.Document.SelectedText());
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Meta);
        Assert.Equal("hello", await window.Clipboard!.TryGetTextAsync());
        await window.Clipboard!.SetTextAsync("a\nb");
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Meta);
        window.KeyPressQwerty(PhysicalKey.V, RawInputModifiers.Meta);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        model.Document.SelectAll();
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Control);
        window.KeyPressQwerty(PhysicalKey.E, RawInputModifiers.Alt);
        window.KeyTextInput("é漢");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Encoding.UTF8.GetBytes("a\rb\r\x1b[A\u0003é漢"), device.Written.ToArray());
        window.Close();
    }

    [AvaloniaFact]
    public async Task Monitor_filters_and_reformats_existing_rows_and_copies_in_display_order()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var device = new Device();
        await using var model = device.CreatePage<SerialMonitorViewModel>(app);
        var window = new TerminalWindow { DataContext = model };
        window.Show();
        await model.ConnectCommand.ExecuteAsync(null);
        model.ShowTimestamp = false;
        device.Receive("one", model.Session);
        device.Receive("two", model.Session);
        var rows = Find<ListBox>(window, "Rows");
        Assert.Equal(2, rows.ItemCount);
        var filter = Find<TextBox>(window, "Filter");
        filter.Text = "two";
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, rows.ItemCount);
        Assert.Contains("two", Line(rows, 0).Inlines!.Text);
        filter.Text = "";
        Find<CheckBox>(window, "Hex").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(model.FontSize, Line(rows, 0).FontSize);
        Assert.Equal("[← Rx] 6F 6E 65", Line(rows, 0).Inlines!.Text);
        rows.SelectedItems!.Add(rows.Items[1]);
        rows.SelectedItems.Add(rows.Items[0]);
        Assert.True(rows.ContainerFromIndex(0)!.Focus());
        window.KeyPressQwerty(PhysicalKey.C, RawInputModifiers.Meta);
        Assert.Equal($"[Rx] 6F 6E 65{Environment.NewLine}[Rx] 74 77 6F", await window.Clipboard!.TryGetTextAsync());
        rows.ContextMenu!.Open(rows);
        Dispatcher.UIThread.RunJobs();
        var copy = Assert.IsType<MenuItem>(rows.ContextMenu.Items[0]);
        Assert.True(copy.IsEnabled);
        rows.ContextMenu.Close();
        window.Close();
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task Monitor_shortcuts_use_the_current_page_and_keep_hex_when_copying_to_the_send_box()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var device = new Device();
        await using var model = device.CreatePage<SerialMonitorViewModel>(app);
        var window = new TerminalWindow { DataContext = model };
        window.Show();
        await model.ConnectCommand.ExecuteAsync(null);
        model.Predefined.Page = 2;
        Dispatcher.UIThread.RunJobs();
        var buttons = window.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is CommandSlot).ToArray();
        Assert.Equal(12, buttons.Length);
        var point = buttons[^1].TranslatePoint(new Point(10, 10), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(model.Predefined.IsEditing);
        Find<TextBox>(window, "EditData").Text = "41 42";
        Find<CheckBox>(window, "EditHex").IsChecked = true;
        model.Predefined.SaveEditCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var send = Find<TextBox>(window, "SendBox");
        send.Focus();
        window.KeyPressQwerty(PhysicalKey.F12, RawInputModifiers.Alt | RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.F12, RawInputModifiers.Alt | RawInputModifiers.Shift);
        Assert.Equal("41 42", send.Text);
        Assert.True(model.SendAsHex);
        Assert.Equal(0, device.Written.Length);
        window.KeyPressQwerty(PhysicalKey.F12, RawInputModifiers.Shift);
        window.KeyPressQwerty(PhysicalKey.F12, RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.F12, RawInputModifiers.Shift);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.Equal("ABAB"u8.ToArray(), device.Written.ToArray());
        Dispatcher.UIThread.RunJobs();
        var last = window.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is CommandSlot { Index: 23 });
        last.ContextMenu!.Open(last);
        Dispatcher.UIThread.RunJobs();
        var copy = Assert.IsType<MenuItem>(last.ContextMenu.Items[2]);
        Assert.True(copy.IsEnabled);
        copy.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal("41 42", await window.Clipboard!.TryGetTextAsync());
        last.ContextMenu.Close();
        window.Close();
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task Console_follows_output_bursts_and_resizes_the_remote_grid()
    {
        await using var app = await MacShellHarness.StartAsync();
        var device = new Device();
        await using var model = device.CreatePage<TextConsoleViewModel>(app);
        var window = new TerminalWindow { DataContext = model };
        window.Show();
        await model.ConnectCommand.ExecuteAsync(null);
        var initial = (model.Document.ScreenColumns, model.Document.ScreenRows);
        window.Width = 800;
        window.Height = 500;
        Dispatcher.UIThread.RunJobs();
        Assert.True(device.Size.Columns > 0 && device.Size.Columns < initial.ScreenColumns);
        Assert.True(device.Size.Rows > 0 && device.Size.Rows < initial.ScreenRows);
        device.Receive(string.Join("\r\n", Enumerable.Range(1, 150)), model.Session);
        var output = Find<ItemsControl>(window, "Output");
        Assert.StartsWith("150", Line(output, 149).Inlines!.Text);
        var scroll = Find<ScrollViewer>(window, "Scroller");
        scroll.ScrollToHome();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("1", Line(output, 0).Inlines!.Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Monitor_only_follows_new_bursts_when_auto_scroll_is_checked()
    {
        await using var app = await MacShellHarness.StartAsync();
        var model = app.Services.GetRequiredService<SerialMonitorViewModel>();
        var window = new TerminalWindow { DataContext = model };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var rows = Find<ListBox>(window, "Rows");
        model.AutoScroll = true;
        for (var i = 0; i < 150; i++)
            model.Session.Rows.Add(new TerminalRow(DateTime.UnixEpoch, RowDirection.Tx, i.ToString(), []));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("→ Tx", Line(rows, 149).Inlines!.Text);
        model.AutoScroll = false;
        rows.ScrollIntoView(0);
        Dispatcher.UIThread.RunJobs();
        model.Session.Rows.Add(new TerminalRow(DateTime.UnixEpoch, RowDirection.Rx, "last packet", []));
        Dispatcher.UIThread.RunJobs();
        Assert.NotNull(rows.ContainerFromIndex(0));
        Assert.Null(rows.ContainerFromIndex(150));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Connection_bar_switches_transports_and_edits_serial_settings_in_the_flyout()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var model = app.Services.GetRequiredService<SerialMonitorViewModel>();
        var window = new TerminalWindow { DataContext = model };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var bar = Assert.Single(window.GetVisualDescendants().OfType<TransportSettingsView>());
        var editable = bar.GetVisualDescendants().OfType<ComboBox>().Where(box => box.IsEditable).ToArray();
        var port = Assert.Single(editable[0].GetVisualDescendants().OfType<TextBox>());
        var baud = Assert.Single(editable[1].GetVisualDescendants().OfType<TextBox>());
        port.Focus();
        port.SelectAll();
        window.KeyTextInput("/dev/cu.test");
        baud.Focus();
        baud.SelectAll();
        window.KeyTextInput("38400");
        port.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("/dev/cu.test", model.Settings.PortName);
        Assert.Equal(38400, model.Settings.BaudRate);
        var more = bar.GetVisualDescendants().OfType<Button>().Single(b => b.Flyout != null);
        var flyout = Assert.IsType<Flyout>(more.Flyout);
        flyout.ShowAt(more);
        Dispatcher.UIThread.RunJobs();
        var dataBits = Assert.IsType<Grid>(flyout.Content).Children.OfType<ComboBox>().First();
        dataBits.SelectedItem = 7;
        Assert.Equal(7, model.Settings.DataBits);
        flyout.Hide();
        var kind = bar.GetVisualDescendants().OfType<ComboBox>().First();
        kind.SelectedValue = TransportKind.Udp;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(TransportKind.Udp, model.Settings.Kind);
        var ports = bar.GetVisualDescendants().OfType<NumericUpDown>().Where(n => n.IsEffectivelyVisible).ToList();
        Assert.Equal(2, ports.Count);
        ports[1].Value = 5555;
        Assert.Equal(5555, model.Settings.UdpRemotePort);
        window.Close();
        Assert.Empty(errors.Messages);
    }

    [AvaloniaFact]
    public async Task Sends_and_reconnects_that_finish_on_another_thread_update_the_page_on_the_UI_thread()
    {
        await using var app = await MacShellHarness.StartAsync();
        using var errors = new BindingErrors();
        var device = new Device { Delay = TimeSpan.FromMilliseconds(20) };
        await using var model = device.CreatePage<SerialMonitorViewModel>(app);
        var window = new TerminalWindow { DataContext = model };
        window.Show();
        await model.ConnectCommand.ExecuteAsync(null);
        var rowThreads = new List<bool>();
        var errorThreads = new List<bool>();
        model.Session.Rows.CollectionChanged += (_, _) => rowThreads.Add(Dispatcher.UIThread.CheckAccess());
        model.Session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TransportSession.ErrorKey)) errorThreads.Add(Dispatcher.UIThread.CheckAccess());
        };

        await model.Session.SendAsync("ping"u8.ToArray());
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([true], rowThreads);
        Assert.Equal("ping", Assert.Single(model.Session.Rows).Text);
        Assert.Single(Find<ListBox>(window, "Rows").GetRealizedContainers());

        await device.Fail("Terminal.Error.Closed");
        await model.ConnectCommand.ExecuteAsync(null);

        Assert.Equal([true, true], errorThreads);
        Assert.Null(model.Session.ErrorKey);
        window.Close();
        Assert.Empty(errors.Messages);
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        Assert.Single(window.GetVisualDescendants().OfType<T>(), control => control.Name == name);

    private static TextBlock Line(ItemsControl output, int index) =>
        Assert.Single(output.ContainerFromIndex(index)!.GetVisualDescendants().OfType<TextBlock>());

    private sealed class Device : ITransportFactory, ITransport
    {
        public MemoryStream Written { get; } = new();

        /// <summary>Makes sends and closing finish later on a pool thread, as TCP does once the socket buffer is full.</summary>
        public TimeSpan Delay { get; init; }
        public (int Columns, int Rows) Size { get; private set; }

        public Task ResizeAsync(int columns, int rows)
        {
            Size = (columns, rows);
            return Task.CompletedTask;
        }
        public TransportState State { get; private set; } = TransportState.Disconnected;
        public event Action<ReadOnlyMemory<byte>>? DataReceived;
        public event Action<TransportStateChange>? StateChanged;

        public T CreatePage<T>(MacShellHarness app) => ActivatorUtilities.CreateInstance<T>(app.Services,
            ActivatorUtilities.CreateInstance<TransportSession>(app.Services, this));

        public ITransport Create(TransportOptions options, SshCredentials? credentials) => this;

        public void Receive(string text, TransportSession session)
        {
            DataReceived?.Invoke(Encoding.UTF8.GetBytes(text));
            session.Flush();
            Dispatcher.UIThread.RunJobs();
        }

        public Task ConnectAsync(CancellationToken ct) => Change(TransportState.Connected);
        public Task DisconnectAsync() => Change(TransportState.Disconnected);
        public Task Fail(string errorKey) => Change(TransportState.Failed, errorKey);

        private Task Change(TransportState state, string? errorKey = null)
        {
            State = state;
            StateChanged?.Invoke(new TransportStateChange(state, errorKey));
            Dispatcher.UIThread.RunJobs();
            return Task.CompletedTask;
        }

        public async Task SendAsync(ReadOnlyMemory<byte> data, CancellationToken ct)
        {
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct).ConfigureAwait(false);
            await Written.WriteAsync(data, ct).ConfigureAwait(false);
        }

        public async ValueTask DisposeAsync()
        {
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay).ConfigureAwait(false);
            await Written.DisposeAsync().ConfigureAwait(false);
        }
    }
}
