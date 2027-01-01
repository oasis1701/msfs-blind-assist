using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// A client's Stop closes its debugger socket properly, so the sim lets the page go at once, but never
/// makes its caller wait: exit and an aircraft swap stop several clients on the UI thread, one after
/// another. Exit waits for all of them once, at its end.
/// </summary>
public class CoherentClientCloseTests
{
    // A socket whose close frame leaves when the test says, or never.
    private sealed class FakeSocket : WebSocket
    {
        private readonly object _gate = new();
        private WebSocketState _state = WebSocketState.Open;
        public readonly List<string> Calls = new();
        public readonly TaskCompletionSource CloseSent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly ManualResetEventSlim Aborted = new();

        public string Log { get { lock (_gate) return string.Join(",", Calls); } }
        private void Add(string call) { lock (_gate) Calls.Add(call); }

        public override WebSocketCloseStatus? CloseStatus => null;
        public override string? CloseStatusDescription => null;
        public override WebSocketState State => _state;
        public override string? SubProtocol => null;
        public override void Abort() { Add("abort"); _state = WebSocketState.Aborted; Aborted.Set(); }
        public override Task CloseAsync(WebSocketCloseStatus s, string? d, CancellationToken ct) => throw new NotSupportedException();
        public override async Task CloseOutputAsync(WebSocketCloseStatus s, string? d, CancellationToken ct)
        {
            Add("close");
            await CloseSent.Task.WaitAsync(ct);
            Add("sent");
        }
        public override void Dispose() { }
        public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> b, CancellationToken ct) => throw new NotSupportedException();
        public override Task SendAsync(ArraySegment<byte> b, WebSocketMessageType t, bool end, CancellationToken ct) => throw new NotSupportedException();
    }

    private static readonly FieldInfo Socket = typeof(CoherentPmdgEfbClient).GetField("_ws", BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static readonly FieldInfo Claim = typeof(CoherentPmdgEfbClient).GetField("_pageClaim", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static CoherentPmdgEfbClient Connected(FakeSocket socket)
    {
        var client = CoherentPmdgEfbClient.ForSimTablet();
        Socket.SetValue(client, socket);
        return client;
    }

    [Fact]
    public void Stop_NeverWaitsForTheClose_HoweverManyClientsStop()
    {
        var sockets = Enumerable.Range(0, 8).Select(_ => new FakeSocket()).ToList();
        var clients = sockets.Select(Connected).ToList();
        var clock = Stopwatch.StartNew();
        foreach (var c in clients) c.Dispose();
        // Eight closes that never go out took 2.4 s at 300 ms each on the caller's thread.
        Assert.True(clock.ElapsedMilliseconds < 1000, $"{clock.ElapsedMilliseconds} ms");
        // Exit's one wait: every socket is given up by its end.
        CoherentPmdgEfbClient.FinishCloses(10_000);
        Assert.All(sockets, s => Assert.Equal("close,abort", s.Log));
    }

    [Fact]
    public void TheCloseGoesOutBeforeTheSocketIsDropped_AndThePageIsHeldUntilThen()
    {
        const int page = 987_654;
        var socket = new FakeSocket();
        var client = Connected(socket);
        Claim.SetValue(client, CoherentPmdgEfbClient.PageClaims.TryClaim(page));
        client.Stop();
        Assert.Null(Socket.GetValue(client));
        socket.CloseSent.SetResult();
        Assert.True(socket.Aborted.Wait(10_000));
        CoherentPmdgEfbClient.FinishCloses(10_000);
        Assert.Equal("close,sent,abort", socket.Log);
        using var next = CoherentPmdgEfbClient.PageClaims.TryClaim(page);
        Assert.NotNull(next);
    }

    // .NET's own socket over a loopback connection, with the client's receive waiting on it as live: the sim's
    // side must hear the close, not only see the connection drop.
    [Fact]
    public async Task ARealSocketWithItsReceiveWaiting_SendsTheCloseFrame()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var near = new TcpClient();
        var accepting = listener.AcceptTcpClientAsync();
        await near.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        using var far = await accepting;
        var mine = WebSocket.CreateFromStream(near.GetStream(), new WebSocketCreationOptions { IsServer = false });
        using var sim = WebSocket.CreateFromStream(far.GetStream(), new WebSocketCreationOptions { IsServer = true });

        var client = CoherentPmdgEfbClient.ForSimTablet();
        Socket.SetValue(client, mine);
        var loop = (Task)typeof(CoherentPmdgEfbClient).GetMethod("ReceiveLoop", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(client, new object[] { mine })!;
        Assert.False(loop.IsCompleted);
        client.Dispose();

        using var limit = new CancellationTokenSource(10_000);
        var heard = await sim.ReceiveAsync(new ArraySegment<byte>(new byte[256]), limit.Token);
        Assert.Equal(WebSocketMessageType.Close, heard.MessageType);
        Assert.Equal(WebSocketCloseStatus.NormalClosure, heard.CloseStatus);
        await loop.WaitAsync(limit.Token);
    }

    [Fact]
    public void FinishCloses_WithNothingClosing_ReturnsAtOnce_AndNeverOutlastsItsLimit()
    {
        CoherentPmdgEfbClient.FinishCloses(10_000);
        var socket = new FakeSocket();
        Connected(socket).Stop();
        var clock = Stopwatch.StartNew();
        CoherentPmdgEfbClient.FinishCloses(0);
        Assert.True(clock.ElapsedMilliseconds < 1000, $"{clock.ElapsedMilliseconds} ms");
        CoherentPmdgEfbClient.FinishCloses(10_000);
    }

    [Fact]
    public void Exit_WaitsForTheCloses_AfterEveryClientIsStopped()
    {
        string main = File.ReadAllText(Path.Combine(ClaudeContextBudgetTests.RepoRoot(), "MSFSBlindAssist", "MainForm.cs"));
        int wait = main.IndexOf("CoherentPmdgEfbClient.FinishCloses()", StringComparison.Ordinal);
        Assert.True(wait > main.LastIndexOf("coherentSimToolbar?.Dispose()", StringComparison.Ordinal));
        Assert.True(wait > main.LastIndexOf("OnSwitchedAway()", StringComparison.Ordinal));
        Assert.True(wait < main.LastIndexOf("base.OnFormClosing(e)", StringComparison.Ordinal));
    }
}
