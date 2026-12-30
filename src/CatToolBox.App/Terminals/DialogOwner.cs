using System.Windows;

namespace CatToolBox.App.Terminals;

public static class DialogOwner
{
    /// <summary>The window a popup belongs to: the one the user is working in (it may be an extra terminal window), else the main window.</summary>
    public static Window? Current =>
        Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w is not Views.FloatingButtonWindow) ?? Application.Current.MainWindow;
}
