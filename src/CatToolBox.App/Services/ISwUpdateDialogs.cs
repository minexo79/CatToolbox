namespace CatToolBox.App.Services;

/// <summary>The two questions the firmware update tab asks the user: which file, and whether to really install it.</summary>
public interface ISwUpdateDialogs
{
    /// <summary>The chosen .swu file, or null when the user cancelled.</summary>
    string? PickFile();

    /// <summary>Whether to install <paramref name="fileName"/> (<paramref name="bytes"/> long) on the device at <paramref name="host"/>.</summary>
    Task<bool> ConfirmAsync(string host, string fileName, long bytes);
}
