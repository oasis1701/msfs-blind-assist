using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// CoherentDisplayClient.SetActive(false) hands a view to another reader, and the simulator allows one
/// connection per view. Against a stand-in for its debugger: a connection being opened when the view is
/// handed over must not survive the handover.
/// </summary>
public class CoherentDisplayHandoverTests
{
    /// <summary>One page, "AS1000_PFD", whose page list and connection can each be held back.</summary>
    private sealed class FakeDebugger : IDisposable
    {
        private readonly HttpListener _http = new();
        private readonly ConcurrentDictionary<WebSocket, byte> _open = new();
        public readonly SemaphoreSlim PagesAsked = new(0), ConnectAsked = new(0);
        public Task HoldPages = Task.CompletedTask, HoldConnect = Task.CompletedTask;
        public string Base { get; }
        public int Open => _open.Count;

        public FakeDebugger()
        {
            var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Base = $"http://localhost:{port}";
            _http.Prefixes.Add(Base + "/");
            _http.Start();
            _ = Task.Run(async () =>
            {
                try { while (true) { var c = await _http.GetContextAsync(); _ = Task.Run(() => Serve(c)); } }
                catch { /* disposed */ }
            });
        }

        private async Task Serve(HttpListenerContext c)
        {
            try
            {
                if (!c.Request.IsWebSocketRequest)
                {
                    PagesAsked.Release();
                    await HoldPages;
                    await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("[{\"id\":7,\"title\":\"AS1000_PFD\"}]"));
                    c.Response.Close();
                    return;
                }
                ConnectAsked.Release();
                await HoldConnect;
                var ws = (await c.AcceptWebSocketAsync(null)).WebSocket;
                _open[ws] = 0;
                try
                {
                    var buffer = new byte[1 << 20];
                    while (ws.State == WebSocketState.Open)
                    {
                        using var message = new MemoryStream();
                        WebSocketReceiveResult r;
                        do { r = await ws.ReceiveAsync(buffer, CancellationToken.None); message.Write(buffer, 0, r.Count); }
                        while (!r.EndOfMessage);
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        using var asked = JsonDocument.Parse(message.ToArray());
                        int id = asked.RootElement.GetProperty("id").GetInt32();
                        string answer = $"{{\"id\":{id},\"result\":{{\"result\":{{\"value\":\"MSFSBA_DISP_INSTALLED\"}}}}}}";
                        await ws.SendAsync(Encoding.UTF8.GetBytes(answer), WebSocketMessageType.Text, true, CancellationToken.None);
                    }
                }
                finally { _open.TryRemove(ws, out _); }
            }
            catch { /* the client dropped it */ }
        }

        public void Dispose() => _http.Close();
    }

    private static async Task<bool> Within(int ms, Func<bool> met)
    {
        for (int waited = 0; waited < ms; waited += 25) { if (met()) return true; await Task.Delay(25); }
        return met();
    }

    private static CoherentDisplayClient ClientOf(FakeDebugger sim) =>
        new("AS1000_PFD", pollIntervalMs: 100) { DebuggerBase = sim.Base };

    [Theory]
    [InlineData(false)]   // handed over while the page list is being read
    [InlineData(true)]    // handed over while the connection is being accepted
    public async Task AConnectionBeingOpenedIsDroppedByTheHandover(bool atConnect)
    {
        using var sim = new FakeDebugger();
        var hold = new TaskCompletionSource();
        if (atConnect) sim.HoldConnect = hold.Task; else sim.HoldPages = hold.Task;
        using var client = ClientOf(sim);
        string error = "";
        client.Error += m => error = m;

        client.Start();
        Assert.True(await (atConnect ? sim.ConnectAsked : sim.PagesAsked).WaitAsync(5000));
        client.SetActive(false);
        hold.SetResult();

        // Long enough for the connection to have been made and kept.
        await Task.Delay(600);
        Assert.Equal(0, sim.Open);
        Assert.False(client.IsConnected);
        Assert.DoesNotContain("did not install", error);
    }

    [Fact]
    public async Task TakenBackItConnectsAgain()
    {
        using var sim = new FakeDebugger();
        using var client = ClientOf(sim);
        client.Start();
        Assert.True(await Within(5000, () => client.IsConnected));

        client.SetActive(false);
        Assert.True(await Within(2000, () => sim.Open == 0));
        client.SetActive(true);
        Assert.True(await Within(6000, () => client.IsConnected && sim.Open == 1));
    }

    /// <summary>The A380's SD and E/WD clients are inactive from the start and live on on-demand calls.</summary>
    [Fact]
    public async Task AnOnDemandCallStillConnectsWhileInactive()
    {
        using var sim = new FakeDebugger();
        using var client = ClientOf(sim);
        client.SetActive(false);
        client.Start();

        Assert.Equal("MSFSBA_DISP_INSTALLED", await client.InvokeAsync("1"));
        Assert.Equal(1, sim.Open);
    }
}
