using System.Windows;

namespace CatToolBox.App.Services;

/// <summary>Runs an action on the UI thread. Messages from the background sync arrive on another thread.</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

public sealed class WpfDispatcher : IUiDispatcher
{
    // Current is null once the app has shut down; late messages are simply dropped.
    public void Post(Action action) => Application.Current?.Dispatcher.BeginInvoke(action);
}
