using System.IO;
using Microsoft.Win32;

namespace CatToolBox.App.Services;

/// <summary>Asks the user for a folder; null = cancelled.</summary>
public interface IFolderPicker
{
    string? Pick(string current);
}

public sealed class WpfFolderPicker : IFolderPicker
{
    public string? Pick(string current)
    {
        var dialog = new OpenFolderDialog();
        if (Directory.Exists(current))
            dialog.InitialDirectory = current;
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }
}
