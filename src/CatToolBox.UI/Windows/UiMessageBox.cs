using System.Windows;

namespace CatToolBox.UI.Windows;

public enum UiMessageKind { Question, Warning }

/// <summary>A themed yes / no dialog.</summary>
public static class UiMessageBox
{
    /// <returns>True only when the yes button was chosen; Esc and closing the window mean no.</returns>
    public static bool Confirm(Window? owner, string title, string message, string yesText, string noText, UiMessageKind kind, bool defaultYes)
    {
        var window = new MessageWindow(title, message, yesText, noText, kind, defaultYes);
        // Only a window that has been shown can own another.
        if (owner is not null && new System.Windows.Interop.WindowInteropHelper(owner).Handle != 0)
            window.Owner = owner;
        else
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return window.ShowDialog() == true;
    }
}
