using System.Windows;
using System.Windows.Threading;

namespace CatToolBox.App.Services;

public sealed class WpfDispatcher : IUiDispatcher
{
    // Current is null once the app has shut down; late messages are simply dropped.
    public void Post(Action action) => Application.Current?.Dispatcher.BeginInvoke(action);

    public IDisposable StartTimer(TimeSpan interval, Action tick)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background, Application.Current.Dispatcher) { Interval = interval };
        timer.Tick += (_, _) => tick();
        timer.Start();
        return new Stop(timer);
    }

    private sealed class Stop(DispatcherTimer timer) : IDisposable
    {
        public void Dispose() => timer.Stop();
    }
}
