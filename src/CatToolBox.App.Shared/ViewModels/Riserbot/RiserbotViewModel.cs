using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.Messages;
using CatToolBox.App.Services;
using CatToolBox.Riserbot;
using CommunityToolkit.Mvvm.Messaging;

namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>
/// The RiserBot page and the status card on Home: the connection state in words, this PC's facts and the latest sample.
/// Updates come from <see cref="RiserbotService"/> on a background thread and are handed to the UI thread; a language
/// switch re-translates the state text.
/// </summary>
public sealed partial class RiserbotViewModel : ObservableObject
{
    private readonly RiserbotService _service;
    private readonly IUiDispatcher _ui;
    private readonly IMessenger _messenger;

    public RiserbotViewModel(RiserbotService service, IUiDispatcher ui, IMessenger messenger)
    {
        _service = service;
        _ui = ui;
        _messenger = messenger;
        service.Updated += (_, _) => ui.Post(Refresh);
        Translator.Instance.LanguageChanged += (_, _) => Refresh();
        Refresh();
    }

    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _isOnline;
    [ObservableProperty] private string _pcName = "—";
    [ObservableProperty] private string _pcCpu = "—";
    [ObservableProperty] private string _pcGpu = "—";
    [ObservableProperty] private string _pcOs = "—";
    [ObservableProperty] private string _cpuText = "—";
    [ObservableProperty] private string _gpuText = "—";
    [ObservableProperty] private string _ramText = "—";
    [ObservableProperty] private string _diskText = "—";
    [ObservableProperty] private string _downText = "—";
    [ObservableProperty] private string _upText = "—";
    [ObservableProperty] private string _backendVersionText = "—";
    [ObservableProperty] private string _frontendVersionText = "—";

    /// <summary>A version of the software on the Pi as shown: a dash while not connected, "not reported" when the Pi sent none.</summary>
    public static string VersionText(bool online, string version) =>
        !online ? "—" : version.Length == 0 ? Translator.Instance.Get("Riserbot.Version.Unknown") : version;

    [RelayCommand]
    private void OpenSettings() => _messenger.Send(new NavigateRequest(AppPage.Settings));

    /// <summary>The translation key of the state: what the user can do about it is in the text.</summary>
    public static string StateKey(AgentState state, string? error) => (state, error) switch
    {
        (AgentState.Online, _) => "Riserbot.State.Online",
        (_, "invalid_settings") => "Riserbot.State.InvalidSettings",
        (AgentState.Idle, "auth_failed") => "Riserbot.State.AuthFailed",
        (AgentState.Idle, "proto_mismatch") => "Riserbot.State.ProtoMismatch",
        (AgentState.Idle, not null) => "Riserbot.State.Rejected",
        (AgentState.Idle, null) => "Riserbot.State.Disabled",
        (_, null) => "Riserbot.State.Connecting",
        _ => "Riserbot.State.Unreachable",
    };

    public void Refresh()
    {
        var t = Translator.Instance;
        StatusText = t.Get(StateKey(_service.State, _service.Error));
        IsOnline = _service.State == AgentState.Online;
        BackendVersionText = VersionText(IsOnline, _service.BackendVersion);
        FrontendVersionText = VersionText(IsOnline, _service.FrontendVersion);
        if (_service.Info is { } info)
        {
            PcName = Or(info.Name);
            PcCpu = Or(info.Cpu);
            PcGpu = Or(info.Gpu);
            PcOs = Or(info.Os);
        }
        if (!IsOnline || _service.LastSample is not { } s)
        {
            CpuText = GpuText = RamText = DiskText = DownText = UpText = "—";
            return;
        }
        var c = CultureInfo.InvariantCulture;
        CpuText = Temp($"{s.Cpu.ToString("0", c)} %", s.CpuTemp);
        GpuText = Temp($"{s.Gpu.ToString("0", c)} %", s.GpuTemp);
        RamText = $"{s.RamUsedGB.ToString("0.0", c)} / {s.RamTotalGB.ToString("0.0", c)} GB";
        DiskText = $"{s.DiskUsedGB.ToString("0", c)} / {s.DiskTotalGB.ToString("0", c)} GB";
        DownText = $"{s.Down.ToString("0.0", c)} MB/s";
        UpText = $"{s.Up.ToString("0.0", c)} MB/s";
    }

    private static string Or(string text) => text.Length == 0 ? "—" : text;
    private static string Temp(string load, int? temp) => temp is { } t ? $"{load}  {t} °C" : load;
}
