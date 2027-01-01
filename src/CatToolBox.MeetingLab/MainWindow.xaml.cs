using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CatToolBox.MeetingLab;

public partial class MainWindow : CatToolBox.UI.Windows.UiWindow
{
    private readonly LabViewModel _model;
    private bool _closing;

    public MainWindow(LabViewModel model)
    {
        InitializeComponent();
        DataContext = _model = model;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) => _model.Refresh();
        timer.Start();
    }

    // A meeting that is still running is stopped and saved before the window goes.
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closing)
            return;
        e.Cancel = true;
        _closing = true;
        await _model.StopCommand.ExecuteAsync(null);
        Dispatcher.BeginInvoke(Close);
    }

    private void ScrollToEnd(object sender, TextChangedEventArgs e) => ((TextBox)sender).ScrollToEnd();

    private static string? Pick(string filter, string? folder = null)
    {
        var dialog = new OpenFileDialog { Filter = filter };
        if (folder is not null)
            dialog.InitialDirectory = folder;
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    private void PickMeFile(object sender, RoutedEventArgs e) => _model.MeFile = Pick("WAV|*.wav") ?? _model.MeFile;
    private void PickOthersFile(object sender, RoutedEventArgs e) => _model.OthersFile = Pick("WAV|*.wav") ?? _model.OthersFile;
    private void ClearMeFile(object sender, RoutedEventArgs e) => _model.MeFile = "";
    private void ClearOthersFile(object sender, RoutedEventArgs e) => _model.OthersFile = "";

    private void SaveKey(object sender, RoutedEventArgs e)
    {
        _model.SaveKey(Key.Password);
        Key.Clear();
    }

    private void DeleteKey(object sender, RoutedEventArgs e) => _model.DeleteKey();

    private async void Resummarize(object sender, RoutedEventArgs e)
    {
        if (Pick("Markdown|*.md", _model.MeetingsDirectory) is { } path)
            await _model.ResummarizeAsync(path);
    }
}
