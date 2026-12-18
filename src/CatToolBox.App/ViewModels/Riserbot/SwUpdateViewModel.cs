using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CatToolBox.App.Localization;
using CatToolBox.App.Services;
using CatToolBox.Core.Riserbot;
using CatToolBox.Riserbot;

namespace CatToolBox.App.ViewModels.Riserbot;

/// <summary>
/// The firmware update tab: install a .swu on the Pi through swupdate's web server.
///   Start  → check the file (exists, .swu, not empty) → ask the user to confirm → upload; the device installs while the
///            upload is done, and reports on its websocket → the result
///   Cancel → only while uploading; once the device is installing there is no safe way back
/// Progress comes from background threads and is posted to the UI thread.
/// </summary>
public sealed partial class SwUpdateViewModel : ObservableObject
{
    private const int MaxLogLines = 200;

    private readonly ISwUpdateClient _client;
    private readonly IRiserbotSettingsStore _settings;
    private readonly ISwUpdateDialogs _dialogs;
    private readonly IUiDispatcher _ui;
    private CancellationTokenSource? _cts;
    private string? _stateKey;
    private string _stateDetail = "";
    private string _lastStep = "";

    public SwUpdateViewModel(ISwUpdateClient client, IRiserbotSettingsStore settings, ISwUpdateDialogs dialogs, IUiDispatcher ui)
    {
        _client = client;
        _settings = settings;
        _dialogs = dialogs;
        _ui = ui;
        Translator.Instance.LanguageChanged += (_, _) => OnPropertyChanged(nameof(StatusText));
    }

    public ObservableCollection<string> Log { get; } = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(FileName))] private string _filePath = "";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(StartCommand)), NotifyPropertyChangedFor(nameof(IsIdle))] private bool _isBusy;
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(CancelCommand))] private bool _canCancel;
    /// <summary>0–100.</summary>
    [ObservableProperty] private double _uploadPercent;
    /// <summary>0–100 of the step the device is on; -1 until the install begins (the bar is hidden).</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasInstall))] private int _installPercent = -1;

    public bool IsIdle => !IsBusy;
    public bool HasInstall => InstallPercent >= 0;
    public string FileName => Path.GetFileName(FilePath);
    public string StatusText => _stateKey is null ? "" : Translator.Instance.Get(_stateKey, _stateDetail);

    [RelayCommand]
    private void Browse()
    {
        if (_dialogs.PickFile() is { } path)
        {
            FilePath = path;
            State(null);
        }
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task Start()
    {
        if (IsBusy)
            return;
        if (!Check(out var bytes))
            return;
        if (!await _dialogs.ConfirmAsync(_settings.Current.Host, FileName, bytes))
        {
            State(null);
            return;
        }

        IsBusy = true;
        CanCancel = true;
        UploadPercent = 0;
        InstallPercent = -1;
        Log.Clear();
        _lastStep = "";
        State("SwUpdate.State.Uploading");
        using var cts = _cts = new CancellationTokenSource();
        try
        {
            var result = await _client.UploadAsync(FilePath, new Callback<double>(OnUploaded), new Callback<SwUpdateEvent>(OnEvent), cts.Token);
            Finish(result);
        }
        finally
        {
            _cts = null;
            CanCancel = false;
            IsBusy = false;
        }
    }

    private bool CanStart() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cts?.Cancel();

    /// <summary>The file is there, is a .swu and has content; otherwise says what is wrong.</summary>
    private bool Check(out long bytes)
    {
        bytes = 0;
        if (FilePath.Length == 0 || !File.Exists(FilePath))
            return State("SwUpdate.State.NoFile");
        if (!string.Equals(Path.GetExtension(FilePath), ".swu", StringComparison.OrdinalIgnoreCase))
            return State("SwUpdate.State.NotSwu");
        bytes = new FileInfo(FilePath).Length;
        return bytes > 0 || State("SwUpdate.State.Empty");
    }

    private void OnUploaded(double fraction) => _ui.Post(() =>
    {
        UploadPercent = Math.Clamp(fraction, 0, 1) * 100;
        if (fraction >= 1)
            Installing();
    });

    private void OnEvent(SwUpdateEvent e) => _ui.Post(() =>
    {
        switch (e.Kind)
        {
            case SwUpdateKind.Progress:
                Installing();
                InstallPercent = e.Percent;
                if (e.Text != _lastStep)
                    AddLog(_lastStep = e.Text);
                break;
            case SwUpdateKind.Message:
                AddLog(e.Text);
                break;
        }
    });

    /// <summary>The whole file is at the device (or it said it is installing): from here on it cannot be cancelled.</summary>
    private void Installing()
    {
        CanCancel = false;
        if (IsBusy && _stateKey == "SwUpdate.State.Uploading")
            State("SwUpdate.State.Installing");
    }

    private void Finish(SwUpdateResult result)
    {
        if (result.Detail.Length > 0)
            AddLog(result.Detail);
        if (result.Outcome == SwUpdateOutcome.Success)
        {
            UploadPercent = 100;
            InstallPercent = 100;
        }
        State(result.Outcome switch
        {
            SwUpdateOutcome.Success => "SwUpdate.State.Success",
            SwUpdateOutcome.Failed => "SwUpdate.State.Failed",
            SwUpdateOutcome.Rejected => "SwUpdate.State.Rejected",
            SwUpdateOutcome.Unreachable => "SwUpdate.State.Unreachable",
            SwUpdateOutcome.ConnectionLost => "SwUpdate.State.ConnectionLost",
            _ => "SwUpdate.State.Cancelled",
        }, result.Detail);
    }

    private void AddLog(string line)
    {
        Log.Add(line);
        while (Log.Count > MaxLogLines)
            Log.RemoveAt(0);
    }

    /// <summary>Shows the state; always false, so a failed check can <c>return State(...)</c>.</summary>
    private bool State(string? key, string detail = "")
    {
        _stateKey = key;
        _stateDetail = detail;
        OnPropertyChanged(nameof(StatusText));
        return false;
    }

    /// <summary>An <see cref="IProgress{T}"/> that calls on the reporting thread (the posting to the UI is done by the handler).</summary>
    private sealed class Callback<T>(Action<T> action) : IProgress<T>
    {
        public void Report(T value) => action(value);
    }
}
