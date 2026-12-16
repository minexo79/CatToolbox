using System.Windows.Threading;

namespace CatToolBox.App.Terminals;

/// <summary>
/// The ~50 ms heartbeat that moves received data from each session's background queue onto the screen.
/// It runs for the life of the app, not per page, so a connection keeps being drained while the user is on another page.
/// </summary>
public sealed class SessionPump
{
    private readonly List<TransportSession> _sessions = [];
    private readonly DispatcherTimer _timer;

    public SessionPump()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
        _timer.Tick += (_, _) =>
        {
            foreach (var session in _sessions) session.Flush();
        };
    }

    public void Unregister(TransportSession session) => _sessions.Remove(session);

    public void Register(TransportSession session)
    {
        _sessions.Add(session);
        _timer.Start();
    }
}
