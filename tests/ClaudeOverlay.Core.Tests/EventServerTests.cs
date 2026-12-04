using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;

namespace ClaudeOverlay.Core.Tests;

public class EventServerTests
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static async Task<string> WaitFor(BlockingCollection<string> bodies) =>
        await Task.Run(() => bodies.TryTake(out var b, TimeSpan.FromSeconds(5)) ? b : throw new TimeoutException());

    [Fact]
    public async Task Post_event_delivers_body_and_returns_empty_204()
    {
        var port = FreePort();
        var bodies = new BlockingCollection<string>();
        using var server = new EventServer(port, (b, _) => bodies.Add(b));
        server.Start();

        var res = await Http.PostAsync($"http://localhost:{port}/event", new StringContent("""{"session_id":"x"}""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        Assert.Empty(await res.Content.ReadAsByteArrayAsync());
        Assert.Equal("""{"session_id":"x"}""", await WaitFor(bodies));
    }

    [Fact]
    public async Task Get_returns_404_and_does_not_call_handler()
    {
        var port = FreePort();
        var calls = 0;
        using var server = new EventServer(port, (_, _) => Interlocked.Increment(ref calls));
        server.Start();

        var res = await Http.GetAsync($"http://localhost:{port}/event");

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Empty(await res.Content.ReadAsByteArrayAsync());
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Handler_exception_does_not_stop_server()
    {
        var port = FreePort();
        var calls = 0;
        using var server = new EventServer(port, (_, _) =>
        {
            if (Interlocked.Increment(ref calls) == 1) throw new InvalidOperationException("boom");
        });
        server.Start();

        await Http.PostAsync($"http://localhost:{port}/event", new StringContent("a"));
        var res = await Http.PostAsync($"http://localhost:{port}/event", new StringContent("b"));

        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Oversized_body_is_ignored_and_server_survives()
    {
        var port = FreePort();
        var bodies = new BlockingCollection<string>();
        using var server = new EventServer(port, (b, _) => bodies.Add(b));
        server.Start();

        await Http.PostAsync($"http://localhost:{port}/event", new StringContent(new string('x', 2 * 1024 * 1024)));
        var res = await Http.PostAsync($"http://localhost:{port}/event", new StringContent("ok"));

        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        Assert.Equal("ok", await WaitFor(bodies));
        Assert.Empty(bodies);
    }

    [Fact]
    public async Task Browser_request_with_Origin_is_rejected()
    {
        var port = FreePort();
        var calls = 0;
        using var server = new EventServer(port, (_, _) => Interlocked.Increment(ref calls));
        server.Start();

        var req = new HttpRequestMessage(HttpMethod.Post, $"http://localhost:{port}/event")
        {
            Content = new StringContent("""{"session_id":"x"}"""),
        };
        req.Headers.Add("Origin", "https://evil.example");
        var res = await Http.SendAsync(req);

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void Second_server_on_same_port_throws()
    {
        var port = FreePort();
        using var first = new EventServer(port, (_, _) => { });
        first.Start();
        using var second = new EventServer(port, (_, _) => { });
        Assert.Throws<HttpListenerException>(second.Start);
    }

    [Fact]
    public async Task Pid_query_is_passed_when_valid_else_null()
    {
        var port = FreePort();
        var pids = new BlockingCollection<int?>();
        using var server = new EventServer(port, (_, pid) => pids.Add(pid));
        server.Start();

        await Http.PostAsync($"http://localhost:{port}/event?pid=1234", new StringContent("a"));
        await Http.PostAsync($"http://localhost:{port}/event?pid=abc", new StringContent("b"));
        await Http.PostAsync($"http://localhost:{port}/event?pid=-5", new StringContent("c"));
        await Http.PostAsync($"http://localhost:{port}/event", new StringContent("d"));

        Assert.True(pids.TryTake(out var p1, 5000)); Assert.Equal(1234, p1);
        Assert.True(pids.TryTake(out var p2, 5000)); Assert.Null(p2);
        Assert.True(pids.TryTake(out var p3, 5000)); Assert.Null(p3);
        Assert.True(pids.TryTake(out var p4, 5000)); Assert.Null(p4);
    }
}
