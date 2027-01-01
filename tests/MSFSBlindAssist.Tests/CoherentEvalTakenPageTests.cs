using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The sim gives a page to one program at a time and resets every other connection to it (live 2026-12-25: a traffic
/// sound program held the toolbar page half of the time, and "Show the tablet in the sim" failed). A one-shot by page id
/// waits for the page, and its script goes out once at most.
/// </summary>
public class CoherentEvalTakenPageTests
{
    private const string Script = "press()";

    // A stand-in for the sim's debugger: refuses the first connections, at the handshake or at the first message.
    private sealed class Debugger : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly int _refused;
        private readonly bool _afterHandshake;
        public readonly string Base;
        public readonly List<string> Asked = new();
        public int Connections;
        public bool DropScript;

        public Debugger(int refused, bool afterHandshake)
        {
            _refused = refused; _afterHandshake = afterHandshake;
            var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
            Base = $"http://localhost:{port}";
            _listener.Prefixes.Add(Base + "/");
            _listener.Start();
            _ = Task.Run(RunAsync);
        }

        private async Task RunAsync()
        {
            try { while (true) { var c = await _listener.GetContextAsync(); _ = Task.Run(() => ServeAsync(c)); } }
            catch { /* disposed */ }
        }

        private async Task ServeAsync(HttpListenerContext c)
        {
            if (!c.Request.IsWebSocketRequest)
            {
                await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes("[{\"id\":10,\"title\":\"Toolbar\",\"url\":\"x\"}]"));
                c.Response.Close();
                return;
            }
            bool refuse = Interlocked.Increment(ref Connections) <= _refused;
            if (refuse && !_afterHandshake) { c.Response.Abort(); return; }
            var ws = (await c.AcceptWebSocketAsync(null)).WebSocket;
            var buf = new byte[65536];
            while (ws.State == WebSocketState.Open)
            {
                var got = await ws.ReceiveAsync(buf, CancellationToken.None);
                if (got.MessageType == WebSocketMessageType.Close) { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); return; }
                using var doc = JsonDocument.Parse(buf.AsMemory(0, got.Count));
                string js = doc.RootElement.GetProperty("params").GetProperty("expression").GetString()!;
                if (refuse || (DropScript && js == Script)) { if (!refuse) lock (Asked) Asked.Add(js); ws.Abort(); return; }
                lock (Asked) Asked.Add(js);
                string answer = $"{{\"id\":{doc.RootElement.GetProperty("id").GetInt32()},\"result\":{{\"result\":{{\"type\":\"string\",\"value\":\"done\"}}}}}}";
                await ws.SendAsync(Encoding.UTF8.GetBytes(answer), WebSocketMessageType.Text, true, CancellationToken.None);
            }
        }

        public int Presses { get { lock (Asked) return Asked.Count(a => a == Script); } }
        public void Dispose() => _listener.Close();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_taken_page_is_waited_for_and_the_script_goes_out_once(bool afterHandshake)
    {
        using var sim = new Debugger(refused: 2, afterHandshake);
        Assert.Equal("done", await CoherentEvalClient.EvalByPageIdAsync(sim.Base, 10, Script, 20000, CancellationToken.None));
        Assert.Equal(1, sim.Presses);
        Assert.Equal(3, sim.Connections);
    }

    [Fact]
    public async Task A_page_that_stays_taken_answers_empty_and_the_script_never_goes_out()
    {
        using var sim = new Debugger(refused: int.MaxValue, afterHandshake: true);
        Assert.Equal("", await CoherentEvalClient.EvalByPageIdAsync(sim.Base, 10, Script, 300, CancellationToken.None));
        Assert.Equal(0, sim.Presses);
        Assert.True(sim.Connections >= 2);
    }

    [Fact]
    public async Task A_socket_lost_after_the_script_went_out_is_never_tried_again()
    {
        using var sim = new Debugger(refused: 0, afterHandshake: false) { DropScript = true };
        Assert.Equal("", await CoherentEvalClient.EvalByPageIdAsync(sim.Base, 10, Script, 20000, CancellationToken.None));
        Assert.Equal(1, sim.Presses);
        Assert.Equal(1, sim.Connections);
    }
}
