using System.Net;
using System.Net.Sockets;

namespace CatToolBox.Riserbot.Tests;

/// <summary>An HttpListener on a free port of localhost, for the fake servers.</summary>
internal static class LocalHttp
{
    public static (HttpListener Listener, int Port) Start(Func<int>? pick = null)
    {
        // The probe only says the port was free a moment ago, and only for plain sockets: http.sys may still refuse it.
        for (var attempt = 1; ; attempt++)
        {
            var port = (pick ?? FreePort)();
            var listener = new HttpListener();   // a listener that failed to start cannot be used again
            listener.Prefixes.Add($"http://localhost:{port}/");
            try
            {
                listener.Start();
                return (listener, port);
            }
            catch (HttpListenerException) when (attempt < 10)
            {
                listener.Close();
            }
        }
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }
}
