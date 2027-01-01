using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Meetings;
using CatToolBox.Infrastructure.Meetings;
using CatToolBox.MeetingLab.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NAudio.CoreAudioApi;

namespace CatToolBox.MeetingLab;

public sealed record ChannelRow(string Side, string Origin, int SampleRate, string State, string Seconds, long Packets,
    double Level, string Peak, string LastPacket);

public sealed record StreamRow(int Number, int SampleRate, string Audio, string Busy, string Factor, string Longest,
    long Calls, int Sentences, string LastText);

/// <summary>Everything the window shows, read from the session and the taps twice a second.</summary>
public sealed partial class LabViewModel : ObservableObject
{
    private static readonly Dictionary<string, string> Problems = new()
    {
        ["Meeting.Problem.NoModel"] = "沒有語音模型",
        ["Meeting.Problem.NoDevice"] = "沒有可用的音訊裝置",
        ["Meeting.Problem.Start"] = "無法開始（看記錄分頁）",
        ["Meeting.Problem.Device"] = "一邊的音訊裝置中斷",
        ["Meeting.Problem.AllDevices"] = "所有音訊裝置中斷",
        ["Meeting.Problem.DeviceChanged"] = "預設音訊裝置已改變",
        ["Meeting.Problem.Write"] = "寫檔失敗",
        ["Meeting.Problem.Summary"] = "總結失敗，下次再試",
        ["Meeting.Problem.SummaryFinal"] = "總結沒有完成，不會再試",
        ["Meeting.Problem.Recognize"] = "語音辨識失敗",
    };

    private readonly MeetingSession _session;
    private readonly ISpeechModelStore _models;
    private readonly TapAudioSources _audio;
    private readonly SherpaRecognizerFactory _sherpa;
    private readonly TapRecognizers _recognizers;
    private readonly TapLlms _llms;
    private readonly ISettingsService _settings;
    private readonly ISecretStore _secrets;
    private readonly LabPaths _paths;
    private readonly LogStore _log;
    private readonly Process _process = Process.GetCurrentProcess();
    private readonly Stopwatch _sinceCpu = Stopwatch.StartNew();
    private TimeSpan _cpu;
    private int _calls = -1, _logLines = -1, _lines = -1;

    public LabViewModel(MeetingSession session, ISpeechModelStore models, TapAudioSources audio, SherpaRecognizerFactory sherpa,
        TapRecognizers recognizers, TapLlms llms, ISettingsService settings, ISecretStore secrets, LabPaths paths, LogStore log)
    {
        (_session, _models, _audio, _sherpa, _recognizers, _llms) = (session, models, audio, sherpa, recognizers, llms);
        (_settings, _secrets, _paths, _log) = (settings, secrets, paths, log);
        _cpu = _process.TotalProcessorTime;

        var meeting = settings.Current.Meeting;
        _provider = meeting.Provider;
        _customUrl = meeting.CustomBaseUrl;
        _model = meeting.Models.GetValueOrDefault(meeting.Provider, "");
        _intervalMinutes = meeting.IntervalMinutes;
        _traditional = settings.Current.Language == AppLanguages.TraditionalChinese;
        session.Notice += key => log.Add($"{DateTime.Now:HH:mm:ss.fff} [Notice] {Text(key)}");
        RefreshDevices();
        Refresh();
    }

    // Meeting
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _problem = "";
    [ObservableProperty] private string _resources = "";
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _transcript = "";
    [ObservableProperty] private string _partials = "";
    [ObservableProperty] private string _message = "";

    // Audio
    [ObservableProperty] private IReadOnlyList<ChannelRow> _channels = [];
    [ObservableProperty] private string _devices = "";
    [ObservableProperty] private bool _muteMe;
    [ObservableProperty] private bool _muteOthers;
    [ObservableProperty] private bool _recordWav;
    [ObservableProperty] private string _meFile = "";
    [ObservableProperty] private string _othersFile = "";

    // Recognition
    [ObservableProperty] private int _threads = 1;
    [ObservableProperty] private float _silenceBeforeSpeech = 2.4f;
    [ObservableProperty] private float _silenceAfterSpeech = 0.8f;
    [ObservableProperty] private float _longestSentence = 20f;
    [ObservableProperty] private bool _traditional;
    [ObservableProperty] private string _modelState = "";
    [ObservableProperty] private IReadOnlyList<StreamRow> _streams = [];

    // Language model
    [ObservableProperty] private LlmProvider _provider;
    [ObservableProperty] private string _customUrl = "";
    [ObservableProperty] private string _model = "";
    [ObservableProperty] private IReadOnlyList<string> _modelNames = [];
    [ObservableProperty] private int _intervalMinutes;
    [ObservableProperty] private int _requestSeconds = 100;
    [ObservableProperty] private int _finalSeconds = 60;
    [ObservableProperty] private string _systemOverride = "";
    [ObservableProperty] private IReadOnlyList<LlmCall> _requests = [];
    [ObservableProperty] private LlmCall? _selected;
    [ObservableProperty] private string _detail = "";
    [ObservableProperty] private string _llmMessage = "";

    // Log
    [ObservableProperty] private string _logText = "";

    public string MeetingsDirectory => _paths.MeetingsDirectory;

    public IReadOnlyList<LlmProvider> Providers { get; } = Enum.GetValues<LlmProvider>();

    partial void OnMuteMeChanged(bool value) => _audio.MuteMe = value;
    partial void OnMuteOthersChanged(bool value) => _audio.MuteOthers = value;
    partial void OnSystemOverrideChanged(string value) => _llms.SystemOverride = value;
    partial void OnRequestSecondsChanged(int value) => _llms.Timeout = TimeSpan.FromSeconds(Math.Clamp(value, 1, 3600));
    partial void OnFinalSecondsChanged(int value) => _session.SummaryTimeout = TimeSpan.FromSeconds(Math.Clamp(value, 1, 3600));
    partial void OnSelectedChanged(LlmCall? value) => Detail = value is null ? "" :
        $"模型：{value.Model}\n花費：{value.Took.TotalSeconds:0.00} 秒\n錯誤：{value.Error}\n\n=== 指示 ===\n{value.System}\n\n=== 送出 ===\n{value.User}\n\n=== 原始回覆 ===\n{value.Reply}";

    partial void OnProviderChanged(LlmProvider value)
    {
        Model = _settings.Current.Meeting.Models.GetValueOrDefault(value, "");
        ModelNames = [];
    }

    private static string Text(string key) => key.Length == 0 ? "" : Problems.GetValueOrDefault(key, key);

    private static string Side(Speaker speaker) => speaker == Speaker.Me ? "我" : "其他人";

    private MeetingLabels Labels() => Traditional
        ? new("會議紀錄", "開始時間", "長度", "摘要", "逐字稿", "我", "其他人", "摘要未涵蓋此時間之後的內容：")
        : new("Meeting notes", "Started", "Duration", "Summary", "Transcript", "Me", "Others", "The summary does not cover what was said after");

    private string SummaryLanguage => Traditional ? "繁體中文（台灣用語）" : "English";

    private MeetingSettings Edited()
    {
        var meeting = _settings.Current.Meeting;
        var models = new Dictionary<LlmProvider, string>(meeting.Models);
        if (Provider != LlmProvider.None)
            models[Provider] = Model.Trim();
        return meeting with { Provider = Provider, CustomBaseUrl = CustomUrl.Trim(), Models = models, IntervalMinutes = IntervalMinutes };
    }

    [RelayCommand]
    private void Save() => SaveSettings();

    private void SaveSettings()
    {
        _settings.Update(_settings.Current with
        {
            Language = Traditional ? AppLanguages.TraditionalChinese : "en",
            Meeting = Edited(),
        });
    }

    /// <param name="key">Empty leaves the stored key as it is.</param>
    public void SaveKey(string key)
    {
        if (Provider == LlmProvider.None || key.Length == 0)
            return;
        _secrets.Set(LlmClientFactory.KeyName(Provider), key);
        LlmMessage = "金鑰已加密儲存";
    }

    public void DeleteKey()
    {
        if (Provider == LlmProvider.None)
            return;
        _secrets.Set(LlmClientFactory.KeyName(Provider), "");
        LlmMessage = "金鑰已刪除";
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        SaveSettings();
        Message = "啟動中…";
        _sherpa.Options = new(Math.Clamp(Threads, 1, 16), SilenceBeforeSpeech, SilenceAfterSpeech, LongestSentence);
        _audio.MeFile = MeFile;
        _audio.OthersFile = OthersFile;
        _audio.RecordTo = RecordWav ? _paths.RecordingsDirectory : "";
        var result = await _session.StartAsync(Title, Labels(), SummaryLanguage);
        Message = "開始：" + result;
        Refresh();
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        Message = "停止中，等待最後的總結…";
        var watch = Stopwatch.StartNew();
        if (await _session.StopAsync() is { } result)
            Message = $"{(result.Saved ? "已存檔" : "存檔失敗")}（{watch.Elapsed.TotalSeconds:0.0} 秒，總結{(result.SummaryComplete ? "完整" : "不完整")}）：{result.FilePath}";
        else
            Message = "目前沒有在錄製";
        Refresh();
    }

    [RelayCommand]
    private Task SummarizeNowAsync() => _session.SummarizeNowAsync();

    /// <summary>Makes the summary of a saved meeting again; the previous file is kept as ".bak".</summary>
    public async Task ResummarizeAsync(string path)
    {
        SaveSettings();
        if (_llms.Create(_settings.Current.Meeting) is not { } client)
        {
            LlmMessage = "請先選擇服務和模型";
            return;
        }

        try
        {
            var text = await File.ReadAllTextAsync(path);
            var lines = SavedMeeting.Lines(text);
            if (lines.Count == 0)
            {
                LlmMessage = "檔案裡沒有逐字稿";
                return;
            }

            LlmMessage = $"重新總結中（{lines.Count} 句）…";
            var labels = Labels();
            var progress = await new MeetingSummarizer(client, SummaryLanguage, labels).UpdateAsync("", lines, default);
            SavedMeeting.Overwrite(path, SavedMeeting.WithSummary(text, progress.Summary, labels));
            LlmMessage = "已更新總結，原檔保留為 .bak：" + path;
        }
        catch (Exception ex)
        {
            LlmMessage = "重新總結失敗，檔案沒有改動：" + ex.Message;
        }
    }

    [RelayCommand]
    private async Task ListModelsAsync()
    {
        LlmMessage = "連線中…";
        try
        {
            if (_llms.CreateForListing(Edited()) is not { } client)
            {
                LlmMessage = "請先選擇服務（自訂服務要填網址）";
                return;
            }

            var watch = Stopwatch.StartNew();
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var names = await client.ListModelsAsync(limit.Token);
            ModelNames = names;
            LlmMessage = $"連線成功，{names.Count} 個模型，{watch.ElapsedMilliseconds} ms";
        }
        catch (Exception ex)
        {
            LlmMessage = "連線失敗：" + ex.Message;
        }
    }

    [RelayCommand]
    private async Task DownloadModelAsync()
    {
        try
        {
            await _models.DownloadAsync();
        }
        catch (Exception ex)
        {
            _log.Add($"{DateTime.Now:HH:mm:ss.fff} [Error] 模型下載：{ex.Message}");
        }
    }

    [RelayCommand]
    private void CancelDownload() => _models.Cancel();

    [RelayCommand]
    private void RefreshDevices()
    {
        try
        {
            using var all = new MMDeviceEnumerator();
            var text = new StringBuilder();
            foreach (var (name, flow, role) in new[] { ("我（麥克風）", DataFlow.Capture, Role.Console), ("其他人（系統聲音）", DataFlow.Render, Role.Multimedia) })
            {
                using var device = all.HasDefaultAudioEndpoint(flow, role) ? all.GetDefaultAudioEndpoint(flow, role) : null;
                text.AppendLine($"{name}使用預設裝置：{device?.FriendlyName ?? "（沒有）"}");
            }

            foreach (var device in all.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active))
            {
                using (device)
                    text.AppendLine($"  [{(device.DataFlow == DataFlow.Capture ? "輸入" : "輸出")}] {device.FriendlyName}");
            }

            Devices = text.ToString();
        }
        catch (Exception ex)
        {
            Devices = "讀不到音訊裝置：" + ex.Message;
        }
    }

    [RelayCommand]
    private void OpenFolder()
    {
        Directory.CreateDirectory(_paths.Root);
        using var _ = Process.Start(new ProcessStartInfo(_paths.Root) { UseShellExecute = true });
    }

    [RelayCommand]
    private void CopyDiagnostics()
    {
        Clipboard.SetText(Diagnostics());
        Message = "診斷資訊已複製（不含金鑰、逐字稿和總結內容）";
    }

    /// <summary>A report to paste into a bug report: no keys, no words that were said.</summary>
    public string Diagnostics()
    {
        var text = new StringBuilder();
        text.AppendLine($"CatToolBox MeetingLab {typeof(LabViewModel).Assembly.GetName().Version}");
        text.AppendLine($"{Environment.OSVersion}，{Environment.ProcessorCount} 執行緒，.NET {Environment.Version}");
        text.AppendLine(Status).AppendLine(Resources).AppendLine($"問題：{Problem}");
        text.AppendLine($"模型：{ModelState}");
        text.AppendLine($"辨識設定：{_sherpa.Options}");
        text.AppendLine($"服務：{Provider} {Model}，請求上限 {RequestSeconds}s，停止時上限 {FinalSeconds}s");
        text.AppendLine(Devices);
        foreach (var c in Channels)
            text.AppendLine($"聲道 {c.Side}：{c.Origin} {c.SampleRate}Hz {c.State} {c.Seconds}s {c.Packets} 包 峰值 {c.Peak}");
        foreach (var s in Streams)
            text.AppendLine($"串流 {s.Number}：音訊 {s.Audio}s 耗時 {s.Busy} 倍率 {s.Factor} 最久 {s.Longest}ms {s.Sentences} 句");
        foreach (var call in _llms.Calls)
            text.AppendLine($"LLM {call.At:HH:mm:ss} {call.Model} {call.Took.TotalSeconds:0.0}s {call.Error}");
        text.AppendLine("--- 記錄（最後 100 行）---");
        foreach (var line in _log.Lines.TakeLast(100))
            text.AppendLine(line);
        return text.ToString();
    }

    public void Refresh()
    {
        var elapsed = _session.Elapsed;
        var lines = _session.Lines;
        Status = $"狀態 {_session.State}　時間 {elapsed:hh\\:mm\\:ss}　{lines.Count} 句（總結涵蓋 {_session.CoveredLines}）{(_session.IsSummarizing ? "　⏳ 等待 LLM" : "")}";
        Problem = Text(_session.Problem);
        Summary = _session.Summary;
        if (lines.Count != _lines)
        {
            _lines = lines.Count;
            Transcript = string.Join(Environment.NewLine, lines.Select(l => $"{l.At:hh\\:mm\\:ss}  {Side(l.Speaker)}：{l.Text}"));
        }

        Partials = string.Join(Environment.NewLine, _session.Partials.OrderBy(p => p.Key).Select(p => $"{Side(p.Key)}：{p.Value}"));

        Channels = [.. _audio.Channels.Select(c => new ChannelRow(Side(c.Speaker), c.Origin, c.SampleRate, c.State,
            $"{(double)c.Samples / c.SampleRate:0.0}", c.Packets,
            // -60 dB..0 dB shown as 0..100.
            Math.Clamp((20 * Math.Log10(Math.Max(c.Rms, 1e-6)) + 60) / 60 * 100, 0, 100), $"{c.Peak:0.000}",
            c.LastPacket is { } at ? $"{(DateTime.Now - at).TotalSeconds:0.0} 秒前" : "從未"))];

        Streams = [.. _recognizers.Streams.Select(s => new StreamRow(s.Number, s.SampleRate, $"{s.AudioSeconds:0.0}",
            $"{s.Busy.TotalSeconds:0.00}", $"{s.RealTimeFactor:0.000}", $"{s.LongestMs:0}", s.Calls, s.Sentences, s.LastText))];
        ModelState = _models.State switch
        {
            Core.Meetings.ModelState.Ready => $"已下載（載入 {_recognizers.LoadTime.TotalSeconds:0.0} 秒）：{_models.Directory}",
            Core.Meetings.ModelState.Downloading => $"下載中 {_models.Progress:P0}",
            _ => $"尚未下載（{_models.DownloadBytes / 1_000_000} MB）",
        };

        if (_llms.Calls.Count != _calls)
        {
            var calls = _llms.Calls;
            _calls = calls.Count;
            Requests = calls;
            Selected = calls.LastOrDefault();
        }

        if (_log.Lines.Count != _logLines)
        {
            var log = _log.Lines;
            _logLines = log.Count;
            LogText = string.Join(Environment.NewLine, log.TakeLast(2000));
        }

        if (_sinceCpu.Elapsed >= TimeSpan.FromSeconds(1))
        {
            _process.Refresh();
            var now = _process.TotalProcessorTime;
            var cores = (now - _cpu).TotalSeconds / _sinceCpu.Elapsed.TotalSeconds;
            _cpu = now;
            _sinceCpu.Restart();
            Resources = $"CPU {cores:0.00} 核（整台 {cores / Environment.ProcessorCount:P1}）　記憶體 {_process.WorkingSet64 / 1_048_576} MB　執行緒 {_process.Threads.Count}";
        }
    }
}
