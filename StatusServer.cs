using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Orphans;

// Local-only status endpoint. It deliberately exposes slot names and state,
// never peer IP addresses or network endpoints.
internal sealed class StatusServer : IDisposable
{
    private readonly Room room;
    private readonly int port;
    private readonly HttpListener listener = new();
    private readonly CancellationTokenSource stop = new();
    private Task loop;

    internal StatusServer(Room room, int port = 38640)
    {
        this.room = room;
        this.port = port;
    }

    internal void Start()
    {
        if (loop != null) return;
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        loop = Task.Run(Listen);
    }

    private async Task Listen()
    {
        while (!stop.IsCancellationRequested)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception) when (stop.IsCancellationRequested || !listener.IsListening) { break; }
            catch (HttpListenerException) { break; }
            catch (ObjectDisposedException) { break; }
            try { Handle(context); }
            catch (Exception) { TryRespond(context, 500, "text/plain; charset=utf-8", "error"); }
        }
    }

    private void Handle(HttpListenerContext context)
    {
        // A web page can point its own host name at this computer. Only answer to the local names.
        string host = context.Request.UserHostName;
        if (host != "127.0.0.1:" + port && host != "localhost:" + port)
        {
            TryRespond(context, 403, "text/plain; charset=utf-8", "forbidden");
            return;
        }
        if (context.Request.HttpMethod != "GET")
        {
            TryRespond(context, 405, "text/plain; charset=utf-8", "method not allowed");
            return;
        }
        string path = context.Request.Url?.AbsolutePath ?? "/";
        if (path == "/health")
        {
            TryRespond(context, 200, "application/json; charset=utf-8", "{\"status\":\"ok\"}");
            return;
        }
        if (path == "/api/status")
        {
            var json = JsonSerializer.Serialize(room.GetStatus(), new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            TryRespond(context, 200, "application/json; charset=utf-8", json);
            return;
        }
        if (path == "/" || path == "/index.html")
        {
            TryRespond(context, 200, "text/html; charset=utf-8", Page);
            return;
        }
        if (path == "/favicon.ico") { context.Response.StatusCode = 204; context.Response.Close(); return; }
        TryRespond(context, 404, "text/plain; charset=utf-8", "not found");
    }

    private static void TryRespond(HttpListenerContext context, int status, string contentType, string body)
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            context.Response.StatusCode = status;
            context.Response.ContentType = contentType;
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.Headers["X-Content-Type-Options"] = "nosniff";
            context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; base-uri 'none'; form-action 'none'";
            context.Response.ContentLength64 = bytes.Length;
            context.Response.OutputStream.Write(bytes, 0, bytes.Length);
            context.Response.Close();
        }
        catch (Exception) { try { context.Response.Abort(); } catch { } }
    }

    private const string Page = """
        <!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
        <title>Orphans status</title><style>
        body{background:#171616;color:#eeeae4;font:16px system-ui,sans-serif;max-width:52rem;margin:8vh auto;padding:0 1.25rem}
        h1{color:#f4ae84}table{width:100%;border-collapse:collapse;margin-top:1.5rem}th,td{text-align:left;padding:.65rem;border-bottom:1px solid #444}
        .muted{color:#bbb}#error{color:#ff9b9b;white-space:pre-wrap}code{color:#f4ae84}
        </style></head><body><main><h1>Orphans status</h1><p id="summary" class="muted">Loading…</p>
        <table><thead><tr><th>Slot</th><th>Player</th><th>State</th></tr></thead><tbody id="players"></tbody></table><p id="error"></p>
        </main><script>
        const summary=document.getElementById('summary'),players=document.getElementById('players'),error=document.getElementById('error');
        async function refresh(){try{const response=await fetch('/api/status',{cache:'no-store'});const s=await response.json();
        summary.textContent=`${s.transport} · port ${s.port||'—'} · ${s.stage} · ${s.count}/${s.capacity} · ${s.healthy?'healthy':'not ready'}`;
        players.replaceChildren();for(const p of s.players){const row=players.insertRow();row.insertCell().textContent=p.slot;row.insertCell().textContent=p.name+(p.local?' (you)':'');row.insertCell().textContent=p.ready?'ready':'connecting';}
        error.textContent=s.error||'';}catch(e){summary.textContent='Status unavailable';error.textContent=String(e);}}
        refresh();setInterval(refresh,2000);
        </script></body></html>
        """;

    public void Dispose()
    {
        stop.Cancel();
        try { listener.Stop(); } catch { }
        try { listener.Close(); } catch { }
        try { loop?.Wait(1000); } catch { }
        stop.Dispose();
    }
}
