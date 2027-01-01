using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.G1000;
using MSFSBlindAssist.Aircraft.G1000.Window;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Forms.G1000;
using MSFSBlindAssist.SimConnect;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The G1000 window over a display that is a script: what the agent would answer is <see cref="Screen"/>,
/// and <see cref="OnAct"/> is what one action does to it. The form is never shown, so its controls have no
/// window handle and every wait is no time.
/// </summary>
internal sealed class G1000WindowRig : IDisposable
{
    public G1000Screen? Screen;
    /// <summary>What <c>winAct</c> answers: "" for done, else its why. Set the screen in it.</summary>
    public Func<int, string, string, string> OnAct = (_, _, _) => "";
    public string Typed = "", Pages = "";
    /// <summary>What <c>weather()</c> answers, by <see cref="Weather"/>.</summary>
    public Func<string> OnWeather = () => "";
    public int WeatherReads;
    public static string Weather(string airport, string metar = "", bool box = true) => JsonSerializer.Serialize(new { box, airport, metar });
    /// <summary>When set, every call answers nothing, as a dropped connection does.</summary>
    public bool Dead;
    /// <summary>When set, the next <c>winAct</c> waits for it.</summary>
    public TaskCompletionSource? Gate;
    public readonly List<string> Acts = new(), Calculated = new(), Owner = new();
    public readonly SpeechCapture Speech = new();
    public readonly G1000Window Window;
    public DateTime Clock = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    private static readonly Regex ActCall = new(@"\.winAct\((\d+), (""(?:[^""\\]|\\.)*""), (""(?:[^""\\]|\\.)*"")\)");
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    public G1000WindowRig(G1000Screen? screen, string side = "MFD", bool connected = true)
    {
        Screen = screen;
        Window = new G1000Window("G1000 " + side, "AS1000_" + side, side, new SimConnectManager(IntPtr.Zero), Speech, new FakeOwner(Owner))
        {
            Invoke = Answer,
            Wait = _ => Task.CompletedTask,
            Now = () => Clock,
            ShiftDown = () => false,   // never the real keyboard: somebody may be typing on it
            Connected = () => connected,
            Calculate = Calculated.Add,
        };
    }

    private async Task<string> Answer(string expression)
    {
        if (Dead) return "";
        if (expression.Contains(".winRead()", StringComparison.Ordinal)) return Screen == null ? "" : Json(Screen);
        if (expression.Contains(".typedResult()", StringComparison.Ordinal)) return Typed;
        if (expression.Contains(".pageList()", StringComparison.Ordinal)) return Pages;
        if (expression.Contains(".weather()", StringComparison.Ordinal))
        {
            WeatherReads++;
            return OnWeather();
        }
        if (Regex.Match(expression, @"\.goPage\(""(\w+)""\)") is { Success: true } go)
        {
            Acts.Add("goPage " + go.Groups[1].Value);
            OnAct(0, "goPage", go.Groups[1].Value);
            return "ok";
        }
        var m = ActCall.Match(expression);
        Assert.True(m.Success, "an expression the agent does not know: " + expression);
        int id = int.Parse(m.Groups[1].Value);
        string verb = JsonSerializer.Deserialize<string>(m.Groups[2].Value)!, text = JsonSerializer.Deserialize<string>(m.Groups[3].Value)!;
        Acts.Add($"{id} {verb} {text}".TrimEnd());
        if (Gate is { } gate) await gate.Task;
        string why = OnAct(id, verb, text);
        return why switch { "" => """{"ok":true}""", "dead" => "", _ => JsonSerializer.Serialize(new { ok = false, why }) };
    }

    public static string Json(G1000Screen s)
    {
        static object[] Lines(IEnumerable<G1000Line> lines) => lines.Select(l => (object)new
        {
            id = l.Id, kind = l.Kind.ToString().ToLowerInvariant(), text = l.Text, dim = l.Dim, cur = l.Current, state = l.State
        }).ToArray();
        return JsonSerializer.Serialize(new
        {
            ok = true, dark = s.Dark, startup = s.Startup, cursor = s.Cursor, side = s.Side, view = s.View, page = s.Page, title = s.Title,
            opening = s.Opening, over = s.Over, question = s.Question, lines = Lines(s.Lines), extra = Lines(s.Extra),
            softkeys = s.Softkeys.Select(k => k.Lit is bool lit
                ? (object)new { n = k.Number, label = k.Label, dim = k.Dim, lit } : new { n = k.Number, label = k.Label, dim = k.Dim })
        });
    }

    // ---- screens

    public static G1000Line L(int id, G1000Kind kind, string text, string state = "", bool dim = false, bool cur = false) => new(id, kind, text, dim, cur, state);

    public static G1000Screen Page(string page, string title, params G1000Line[] lines) =>
        new("MFD", page, page, title, false, false, false, "", lines, Soft("Engine", "", "Activate*"), new[] { L(0, G1000Kind.Text, "Data bar: GS 0 KT") });

    public static G1000Screen Over(G1000Screen page, string view, string title, params G1000Line[] lines) =>
        page with { View = view, Title = title, Over = true, Lines = lines };

    /// <summary>A label ending in a star is dimmed.</summary>
    public static G1000Softkey[] Soft(params string[] labels) =>
        labels.Select((l, i) => new G1000Softkey(i + 1, l.TrimEnd('*'), l.EndsWith('*'))).ToArray();

    // ---- the pilot

    /// <summary>The display drew: the window's connection hands over the old rows, and the window reads.</summary>
    public void Drew(params string[] rows) => Window.OnRowsUpdated(rows.ToList());

    public DisplayListBox List => Window.PageList;
    public string Row => List.SelectedItem as string ?? "";

    public void Select(string startsWith) => SelectIn(List, startsWith);

    public void SelectIn(ListBox list, string startsWith)
    {
        int i = list.Items.Cast<string>().ToList().FindIndex(s => s.StartsWith(startsWith, StringComparison.Ordinal));
        Assert.True(i >= 0, startsWith + " in " + string.Join(" / ", list.Items.Cast<string>()));
        list.SelectedIndex = i;
        Window.ActiveControl = list;
    }

    public bool Press(Keys keys) =>
        (bool)typeof(G1000Window).GetMethod("ProcessCmdKey", Hidden)!.Invoke(Window, new object[] { new Message(), keys })!;

    public void Type(char c) => typeof(Control).GetMethod("OnKeyPress", Hidden)!.Invoke(Window.ActiveControl!, new object[] { new KeyPressEventArgs(c) });

    /// <summary>The pilot arrows to a page in the page box.</summary>
    public void Choose(int page)
    {
        Window.GoTo.SelectedIndex = page;
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", Hidden)!.Invoke(Window.GoTo, new object[] { EventArgs.Empty });
    }

    public void Enter(string typed = "")
    {
        Window.Scratchpad.Text = typed;
        Assert.True(Press(Keys.Enter));
    }

    public void Dispose() => Window.Dispose();

    private sealed class FakeOwner : IG1000DisplayOwner
    {
        private readonly List<string> _log;
        public FakeOwner(List<string> log) => _log = log;
        public void StartCasMonitor(ScreenReaderAnnouncer announcer) { }
        public void StopBackgroundWork() { }
        public void ProcessCasRows(List<string> rows) => _log.Add("cas " + rows.Count);
        public void SuspendCasMonitor(bool suspended, Func<string, Task<string>>? invokeWhileSuspended = null) => _log.Add("suspend " + suspended);
        public void NoteDisplayUnits(IEnumerable<string> rows) => _log.Add("units " + rows.Count());
        public void MarkRadioTunedByWindow(string varKey) => _log.Add("mark " + varKey);
        public void NotePfdSoftkeyPress() => _log.Add("softkey");
        public void SetStandby(bool com, int radio, double mhz, SimConnectManager sim, ScreenReaderAnnouncer announcer) =>
            _log.Add(FormattableString.Invariant($"standby {(com ? "COM" : "NAV")} {radio} {mhz}"));
        public void SwapRadio(bool com, int radio, SimConnectManager sim, ScreenReaderAnnouncer announcer) => _log.Add($"swap {(com ? "COM" : "NAV")} {radio}");
        public void SetMainAltimeter(double inHg, SimConnectManager sim, ScreenReaderAnnouncer announcer) => _log.Add(FormattableString.Invariant($"baro {inHg:0.00}"));
        public void SetTransponder(string code, SimConnectManager sim, ScreenReaderAnnouncer announcer) => _log.Add("squawk " + code);
    }
}
