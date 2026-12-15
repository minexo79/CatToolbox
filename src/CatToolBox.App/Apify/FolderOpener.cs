using System.Diagnostics;

namespace CatToolBox.App.Apify;

/// <summary>Opens one of the app's own folders in File Explorer.</summary>
public interface IFolderOpener
{
    void Open(string folder);
}

public sealed class FolderOpener : IFolderOpener
{
    public void Open(string folder) => Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
}
