namespace CatToolBox.App.Services;

/// <summary>
/// The UI thread, as the shell provides it (WPF or Avalonia). Messages from the background sync arrive on another thread,
/// and the terminal pages drain their connections on a UI timer.
/// </summary>
public interface IUiDispatcher
{
    /// <summary>Queues <paramref name="action"/> on the UI thread; dropped once the app has shut down.</summary>
    void Post(Action action);

    /// <summary>
    /// Calls <paramref name="tick"/> on the UI thread every <paramref name="interval"/>, at background priority (after input
    /// and rendering), until the result is disposed.
    /// </summary>
    IDisposable StartTimer(TimeSpan interval, Action tick);
}
