using System.Net;
using System.Text;

namespace ClaudeOverlay.Core;

/// <summary>
/// Local HTTP endpoint the Claude Code hooks POST to. Every response has an empty body,
/// because a UserPromptSubmit hook's stdout is added to Claude's context.
/// </summary>
public sealed class EventServer(int port, Action<string, int?> onBody) : IDisposable
{
    private const int MaxBodyBytes = 1024 * 1024;

    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();

    /// <summary>Throws <see cref="HttpListenerException"/> if the port is already in use.</summary>
    public void Start()
    {
        _listener.Prefixes.Add($"http://localhost:{port}/");
        _listener.Start();
        _ = Task.Run(LoopAsync);
    }

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await _listener.GetContextAsync();
            }
            catch (Exception) when (_cts.IsCancellationRequested || !_listener.IsListening)
            {
                return;
            }
            catch (HttpListenerException)
            {
                continue;
            }

            _ = Task.Run(() => Handle(ctx));
        }
    }

    // onBody (body, Claude pid from ?pid=) runs before the response is sent: a hook's curl only returns after its event
    // was handed over, so events from one session reach onBody in the order Claude fired them.
    private void Handle(HttpListenerContext ctx)
    {
        try
        {
            var req = ctx.Request;
            // Only hooks on this machine: no other hosts, and no web pages (browsers send Origin).
            var isEvent = req.HttpMethod == "POST" && req.Url?.AbsolutePath == "/event"
                && IPAddress.IsLoopback(req.RemoteEndPoint.Address)
                && req.Headers["Origin"] is null;
            if (isEvent && ReadBody(req.InputStream) is { } body)
            {
                try { onBody(body, ParsePid(req.Url)); } catch (Exception) { /* a bad event must never stop the server */ }
            }
            ctx.Response.StatusCode = isEvent ? 204 : 404;
            ctx.Response.ContentLength64 = 0;
            ctx.Response.Close();
        }
        catch (Exception)
        {
            try { ctx.Response.Abort(); } catch (Exception) { }
        }
    }

    private static int? ParsePid(Uri? url)
    {
        foreach (var part in (url?.Query ?? "").TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq > 0 && part[..eq] == "pid") return int.TryParse(part[(eq + 1)..], out var pid) && pid > 0 ? pid : null;
        }
        return null;
    }

    /// <summary>Returns null when the body exceeds <see cref="MaxBodyBytes"/>; the rest is drained.</summary>
    private static string? ReadBody(Stream input)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = input.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                input.CopyTo(Stream.Null);
                return null;
            }
            buffer.Write(chunk, 0, read);
        }
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    public void Dispose()
    {
        _cts.Cancel();
        try { _listener.Close(); } catch (ObjectDisposedException) { }
        _cts.Dispose();
    }
}
