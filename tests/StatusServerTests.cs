using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading.Tasks;
using Orphans;

internal static class StatusServerTests
{
    private static int FreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    internal static async Task RunAsync()
    {
        using var room = new Room("status-test");
        room.Create(IPAddress.Loopback, 1);
        int port = FreePort();
        using var server = new StatusServer(room, port);
        server.Start();
        using var http = new HttpClient();
        string health = await http.GetStringAsync($"http://127.0.0.1:{port}/health");
        if (!health.Contains("ok", StringComparison.Ordinal)) throw new Exception("health response failed");
        string json = await http.GetStringAsync($"http://127.0.0.1:{port}/api/status");
        if (!json.Contains("status-test", StringComparison.Ordinal) || !json.Contains("Local", StringComparison.Ordinal) ||
            !json.Contains("\"port\":38641", StringComparison.Ordinal) || !json.Contains("\"listening\":true", StringComparison.Ordinal))
            throw new Exception("status JSON is missing room data: " + json);
        string html = await http.GetStringAsync($"http://127.0.0.1:{port}/");
        if (!html.Contains("Orphans status", StringComparison.Ordinal)) throw new Exception("dashboard HTML failed");
        Console.WriteLine("PASS local status server and dashboard");
    }
}
