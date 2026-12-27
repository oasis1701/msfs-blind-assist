using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Microsoft.FlightSimulator.SimConnect;
using MSFSBlindAssist.Aircraft.A350.Display;
using Client = Microsoft.FlightSimulator.SimConnect.SimConnect;   // the app has a namespace of that name

namespace MSFSBlindAssist.Tools.A350Capture;

/// <summary>
/// What the displays ask of the simulator while they draw (engine N2, the baro settings, the position, the station idents), and the
/// L:vars the component checks its reading against, over a SimConnect client of its own that only asks for data: it holds no call
/// that sets, sends or maps anything (<c>A350CaptureToolTests</c> reads the source for that). The app's SimConnectManager is not used,
/// because connecting it writes (its calculator-path probe). Values come once a second, only while this object lives.
/// </summary>
internal sealed class SimAnswers : IDisposable
{
    private enum Id { }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct One { public double Value; }

    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Ansi)]
    private struct Idents
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Nav1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Nav2;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Adf1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Adf2;
    }

    private const int IdentsId = 1, FirstValueId = 100;

    private readonly ConcurrentDictionary<string, double> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<(int Id, string Key, string Name, string Units)> _toAsk = new();
    private readonly ConcurrentDictionary<string, int> _asked = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, string> _keys = new();   // the pump thread's own
    private readonly A350AVarAnswers _aVars;
    private readonly AutoResetEvent _signal = new(false);
    private readonly Thread _pump;
    private volatile bool _stop;
    private int _nextId = FirstValueId;

    public A350CalcStrings CalcStrings { get; } = new();

    /// <summary>Why there is no connection, or null.</summary>
    public string? Failure { get; private set; }

    public SimAnswers(Action<string> warn)
    {
        _aVars = new A350AVarAnswers(key => _values.TryGetValue(key, out double v) ? v : null,
            ask => warn("a display asked an A: var Blind Assist does not stream, so it read 0: " + ask));
        foreach (var a in A350AVars.All) Ask(a.Key, a.Name, a.Units);
        _pump = new Thread(Pump) { IsBackground = true, Name = "SimConnect", Priority = ThreadPriority.BelowNormal };
        _pump.Start();
    }

    public double? AVar(string ask) => _aVars.Answer(ask);

    /// <summary>An L:var's value by its name without "L:", asked for from now on; null until the first answer.</summary>
    public double? LVar(string name)
    {
        string key = "L:" + name;
        Ask(key, key, "number");
        return _values.TryGetValue(key, out double v) ? v : null;
    }

    private void Ask(string key, string name, string units)
    {
        if (!_asked.TryAdd(key, 0)) return;
        _toAsk.Enqueue((Interlocked.Increment(ref _nextId), key, name, units));
        _signal.Set();
    }

    /// <summary>Waits until everything asked for so far is answered, <paramref name="ms"/> at most.</summary>
    public bool WaitAnswered(int ms)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (Failure is null && clock.ElapsedMilliseconds < ms)
        {
            if (_asked.Keys.All(_values.ContainsKey)) return true;
            Thread.Sleep(50);
        }
        return false;
    }

    private void Pump()
    {
        Client? sim = null;
        while (!_stop)
        {
            try
            {
                if (sim is null)
                {
                    sim = new Client("A350Capture", IntPtr.Zero, 0, _signal, 0);
                    sim.OnRecvSimobjectData += (_, data) => Took(data);
                    sim.OnRecvQuit += (_, _) => Failure = "the simulator closed";
                    AskIdents(sim);
                    foreach (var (id, key) in _keys.ToList()) _toAsk.Enqueue((id, key, NameOf(key).Name, NameOf(key).Units));   // a new connection asks it all again
                    Failure = null;
                }
                while (_toAsk.TryDequeue(out var a))
                {
                    _keys[a.Id] = a.Key;
                    sim.AddToDataDefinition((Id)a.Id, a.Name, a.Units, SIMCONNECT_DATATYPE.FLOAT64, 0, Client.SIMCONNECT_UNUSED);
                    sim.RegisterDataDefineStruct<One>((Id)a.Id);
                    sim.RequestDataOnSimObject((Id)a.Id, (Id)a.Id, Client.SIMCONNECT_OBJECT_ID_USER, SIMCONNECT_PERIOD.SECOND,
                        SIMCONNECT_DATA_REQUEST_FLAG.CHANGED, 0, 0, 0);
                }
                _signal.WaitOne(500);
                sim.ReceiveMessage();
                if (Failure is null) continue;
            }
            catch (Exception ex) { Failure = "no SimConnect connection: " + ex.Message; }
            sim?.Dispose();
            sim = null;
            for (int n = 0; n < 20 && !_stop; n++) Thread.Sleep(250);   // the next try in 5 s
        }
        sim?.Dispose();
    }

    private static (string Name, string Units) NameOf(string key) =>
        A350AVars.All.FirstOrDefault(a => a.Key == key) is { } a ? (a.Name, a.Units) : (key, "number");

    private static void AskIdents(Client sim)
    {
        foreach (var name in new[] { "NAV IDENT:1", "NAV IDENT:2", "ADF IDENT:1", "ADF IDENT:2" })
            sim.AddToDataDefinition((Id)IdentsId, name, null, SIMCONNECT_DATATYPE.STRING256, 0, Client.SIMCONNECT_UNUSED);
        sim.RegisterDataDefineStruct<Idents>((Id)IdentsId);
        sim.RequestDataOnSimObject((Id)IdentsId, (Id)IdentsId, Client.SIMCONNECT_OBJECT_ID_USER, SIMCONNECT_PERIOD.SECOND,
            SIMCONNECT_DATA_REQUEST_FLAG.CHANGED, 0, 0, 0);
    }

    private void Took(SIMCONNECT_RECV_SIMOBJECT_DATA data)
    {
        if (data.dwData.Length == 0) return;
        if (data.dwData[0] is Idents i) CalcStrings.Update(i.Nav1 ?? "", i.Nav2 ?? "", i.Adf1 ?? "", i.Adf2 ?? "");
        else if (data.dwData[0] is One one && _keys.TryGetValue((int)data.dwRequestID, out var key)) _values[key] = one.Value;
    }

    public void Dispose()
    {
        _stop = true;
        _signal.Set();
        if (_pump.Join(2000)) _signal.Dispose();
    }
}
