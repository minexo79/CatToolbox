using CatToolBox.App.Services;

namespace CatToolBox.App.Terminals;

/// <summary>
/// The ~50 ms heartbeat that moves received data from each session's background queue onto the screen.
/// It runs for the life of the app, not per page, so a connection keeps being drained while the user is on another page.
/// The timer starts with the first session, so an app that never opens a terminal never wakes up for it.
/// </summary>
public sealed class SessionPump(IUiDispatcher ui)
{
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(50);

    private readonly List<TransportSession> _sessions = [];
    private IDisposable? _timer;

    public void Unregister(TransportSession session) => _sessions.Remove(session);

    public void Register(TransportSession session)
    {
        _sessions.Add(session);
        _timer ??= ui.StartTimer(Interval, () =>
        {
            foreach (var s in _sessions) s.Flush();
        });
    }
}
