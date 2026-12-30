using System.Net;
using System.Net.Sockets;

namespace LinguaBridge;

internal static class Loopback
{
    /// <summary>A port nobody uses right now. Another program could still take it, so whoever listens there has to prove itself.</summary>
    internal static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
