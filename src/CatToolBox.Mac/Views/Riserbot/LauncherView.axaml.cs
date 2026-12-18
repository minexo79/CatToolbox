using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using CatToolBox.App.Localization;
using CatToolBox.App.ViewModels.Riserbot;

namespace CatToolBox.Mac.Views.Riserbot;

/// <summary>Edits the Pi's quick-launch catalog and picks local Mac targets and import files.</summary>
public partial class LauncherView : UserControl
{
    /// <summary>Initializes a new instance of the LauncherView class.</summary>
    public LauncherView() => InitializeComponent();

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LauncherViewModel vm && await PickAsync("Mac.Launcher.Path") is { } path)
            vm.Path = path;
    }

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        var json = new FilePickerFileType("launcher.json") { Patterns = ["*.json"], AppleUniformTypeIdentifiers = ["public.json"] };
        if (DataContext is LauncherViewModel vm && await PickAsync("Riserbot.Launcher.Import", json) is { } path)
            vm.ImportFrom(path);
    }

    // Leave the target picker unfiltered: macOS presents .app bundles as files, and executables often have no extension.
    // Cancelling either picker leaves the form and saved list alone.
    private async Task<string?> PickAsync(string titleKey, FilePickerFileType? type = null)
    {
        var storage = TopLevel.GetTopLevel(this)!.StorageProvider;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Translator.Instance.Get(titleKey),
            FileTypeFilter = type is null ? null : [type],
        });
        using var file = files.FirstOrDefault();
        return file?.TryGetLocalPath();
    }
}
