using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A350;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// iniBuilds A350 Airliner (Community package <c>inibuilds-aircraft-a350</c>, MSFS 2024; the A350-900, -900 ULR and
/// -1000 share one cockpit and one set of systems). Full notes: docs/inibuilds-a350.md.
/// <list type="bullet">
/// <item>Every clickable control comes from the generated map (<c>Resources/a350_control_map.json</c>, built by
/// <c>tools/a350-gen</c> from the aircraft's own compiled cockpit behaviour and tooltips); <see cref="A350PanelLayout"/>
/// places them on panels in the manual's cockpit layout, with spoken names. Regenerate the map after an iniBuilds
/// update; never hand-edit it.</item>
/// <item>A write fires the control's OWN B: event, <c>value (&gt;B:AIRLINER_…_Set)</c>, through the calculator path,
/// unique-ified so a repeat is never coalesced (<see cref="A350WritePlan"/>). A push button's event FLIPS it whatever
/// value it is given, so a write is planned from the position the switch is in now.</item>
/// <item>Switch positions ride the continuous batches. A change made elsewhere is spoken by MainForm's generic path, one
/// Ctrl+M row each (the A380's convention); the pilot's own pick is the echo the screen reader already said.</item>
/// </list>
/// </summary>
public partial class IniBuildsA350Definition : BaseAircraftDefinition, IDisposable
{
    public const string Code = "INI_A350";

    public override string AircraftName => "iniBuilds Airbus A350";
    public override string AircraftCode => Code;

    /// <summary>The sections offered: a section joins once its panels, names and positions are curated and live-tested
    /// (all six are).</summary>
    public static readonly IReadOnlyList<string> CuratedSections = new[] { "Overhead", "Glareshield", "Instrument", "Pedestal", "Cockpit", "Exterior" };

    private readonly A350Placement _placement;

    /// <summary>The sections this instance offers: <see cref="CuratedSections"/>, or a harness's own list.</summary>
    private readonly IReadOnlyList<string> _sections;

    /// <summary>The cockpit lights the curated panels show (<see cref="A350PanelLamps"/>), by key.</summary>
    private readonly Dictionary<string, A350Lamp> _lamps = new(StringComparer.Ordinal);

    /// <summary>Every key a light is made of: the lights' own, their rules' other variables, the two bus powers.</summary>
    private readonly HashSet<string> _lampInputKeys = new(StringComparer.Ordinal);

    private readonly Dictionary<string, List<string>> _panelDisplays;

    /// <summary>A button row's own lights: the row reads them, as a sighted pilot sees the button lit
    /// (<see cref="A350ButtonStates.LegendState"/>).</summary>
    private readonly Dictionary<string, List<A350Lamp>> _buttonLamps = new(StringComparer.Ordinal);

    /// <summary>A button row with no light whose state the cockpit shows elsewhere (<see cref="A350ButtonStates"/>).</summary>
    private readonly Dictionary<string, A350ButtonState> _buttonStates = new(StringComparer.Ordinal);

    /// <summary>A button row the pilot presses and holds: the L:var the cockpit holds at 1 while it is held down
    /// (<see cref="A350WritePlan.HeldVarFor"/>).</summary>
    private readonly Dictionary<string, string> _held = new(StringComparer.Ordinal);

    /// <summary>The status lines beside offered rows (<see cref="A350StatusLines"/>), by key.</summary>
    private readonly Dictionary<string, A350StatusLine> _statusLines = new(StringComparer.Ordinal);

    /// <summary>The status display lines that name the lit ones of a group of lights (<see cref="A350LightSummary"/>: each RMP
    /// audio panel's two [A350-48], the ECAM Control Panel's page keys' [A350-49]), by the line's key: the lights each names
    /// while lit and the word for each, in the panel's order.</summary>
    private readonly Dictionary<string, (A350LightSummary.Line Line, List<(A350Lamp Lamp, string Word)> Lights)> _lightSummaries = new(StringComparer.Ordinal);

    private readonly A350RudderTrimCallout _rudderTrim = new();

    /// <summary>The doors shown and said (<see cref="A350Doors"/>), and whether each was last open (absent until delivered
    /// or seeded).</summary>
    private readonly Dictionary<string, A350Doors.Door> _doors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _doorOpen = new(StringComparer.Ordinal);

    /// <summary>The FMS's flight phase by name (<see cref="A350FlightPhase"/>), null until it is read: said as it changes, and the
    /// main window's title (MainForm reads it after every delivery this definition handles).</summary>
    private string? _fmsPhase;
    public override string? CurrentFlightPhase => _fmsPhase;

    /// <summary>The VHF frequencies and the squawk last seen (<see cref="A350RadioCallouts"/>), and the squawk the RMP window
    /// set and said itself, or -1.</summary>
    private readonly Dictionary<string, double> _radios = new(StringComparer.Ordinal);
    private int _windowSquawk = -1;

    /// <summary>How long a squawk the RMP window set may take to arrive: longer than the window waits for it itself
    /// (<see cref="Forms.A350.A350RmpWindow.SquawkWaitMs"/>); a later change to that code is somebody else's, and is said.</summary>
    internal const long WindowSquawkMs = 5000;

    private long _windowSquawkUntil;

    /// <summary>The RMP window set this squawk (BCO16) and says it: its delivery, within <see cref="WindowSquawkMs"/>, is not said again.
    /// The code the transponder has already brings no delivery, so nothing is remembered for it.</summary>
    public void NoteWindowSquawk(int bcd)
    {
        _windowSquawk = _radios.TryGetValue(A350RadioCallouts.SquawkKey, out double now) && (int)Math.Round(now) == bcd ? -1 : bcd;
        _windowSquawkUntil = Clock() + WindowSquawkMs;
    }

    /// <summary>The FCU's windows, while its panel is offered (<see cref="A350FcuWindows"/>).</summary>
    private readonly Dictionary<string, A350FcuWindow> _fcuWindows = new(StringComparer.Ordinal);

    /// <summary>The panel's status display's own symbol hold for the SD page (the SD window keeps its own, <c>_sdWindowSymbols</c>).</summary>
    private readonly A350.Display.A350SymbolHold _statusDisplaySymbols = new();

    /// <summary>Each encoder's value line (<see cref="A350Readouts"/>) by key: its control and its name.</summary>
    private readonly Dictionary<string, (A350Control Control, string Name)> _values = new(StringComparer.Ordinal);

    /// <summary>Variable key → the panel row it drives (every operable row).</summary>
    private readonly Dictionary<string, A350PlacedRow> _rows = new(StringComparer.Ordinal);

    /// <summary>The typed rows offered (<see cref="A350TypedEntry"/>), by key.</summary>
    private readonly Dictionary<string, A350TypedField> _typed = new(StringComparer.Ordinal);

    /// <summary>The key each streamed variable is read under, by its name (L:var names are case-insensitive).</summary>
    private readonly Dictionary<string, string> _keyByName = new(StringComparer.OrdinalIgnoreCase);

    private SimConnectManager? _sim;
    private bool _disposed;

    /// <summary>The clock the commanded-position hold reads; tests replace it.</summary>
    internal Func<long> Clock { get; set; } = () => Environment.TickCount64;

    /// <summary>Whether a write can reach the aircraft (<see cref="SimConnectManager.CalcWriteCanLand"/>); tests replace it.</summary>
    internal Func<SimConnectManager, bool> CanLand { get; set; } = sim => sim.CalcWriteCanLand;

    /// <summary>Asks for a row's value again so the next delivery puts its combo back; tests replace it.</summary>
    internal Action<string, SimConnectManager> ReRead { get; set; } = (key, sim) =>
    {
        if (sim.IsConnected)
            sim.RequestVariable(key, forceUpdate: true);
    };

    /// <summary>Reads a key from the SimConnect cache; tests replace it.</summary>
    internal Func<SimConnectManager, string, double?> Cached { get; set; } = (sim, key) => sim.GetCachedVariableValue(key);

    /// <summary>Reads a key fresh (<see cref="SimConnectManager.ReadFreshAsync"/>); tests replace it.</summary>
    internal Func<SimConnectManager, string, int, Task<double?>> ReadFresh { get; set; } =
        (sim, key, timeoutMs) => sim.ReadFreshAsync(key, timeoutMs);

    /// <summary>Sends one calculator string; tests replace it.</summary>
    internal Action<SimConnectManager, string> Send { get; set; } = (sim, rpn) => sim.ExecuteCalculatorCodeUnique(rpn);

    /// <summary>The waits inside a plan (a hold, a spring) and before a read-back; tests replace it.</summary>
    internal Func<int, Task> Delay { get; set; } = Task.Delay;

    public IniBuildsA350Definition() : this(CuratedSections) { }

    /// <summary>Offers <paramref name="sections"/>: a developer tool can drive a section still being curated.</summary>
    protected IniBuildsA350Definition(IReadOnlyList<string> sections)
    {
        _sections = sections;
        var map = A350ControlMap.Load();
        _placement = A350PanelLayout.Place(map);
        foreach (var section in _sections)
            foreach (var panel in _placement.Structure[section])
                foreach (var row in _placement.RowsByPanel[panel])
                    _rows[row.Key] = row;

        _panelDisplays = new Dictionary<string, List<string>>();
        foreach (var row in _rows.Values)
        {
            if (row.Control is not { } control)
                continue;
            string panel = _placement.RowsByPanel.First(p => p.Value.Contains(row)).Key;
            if (A350Options.For(control.Id) is { } option)
                AddDisplay(panel, option.Key);
            if (row.Action == A350RowAction.Typed && A350TypedEntry.ForControl(control.Id) is { } typed)
                _typed[row.Key] = typed;
            if (row.Action is A350RowAction.Increase or A350RowAction.Typed && A350Readouts.HasValueLine(control))
            {
                string key = A350Readouts.KeyFor(control);
                _values[key] = (control, LineName(row.Name));
                AddDisplay(panel, key);
            }
        }
        // Each RMP's tuning panel shows VHF 1's and VHF 2's frequencies first, the stock mirrors A350RadioCallouts streams, then its lights.
        for (int rmp = 1; rmp <= 3; rmp++)
            if (_rows.ContainsKey(A350RmpTuning.StandbyKey(rmp, 1)))
                foreach (var (key, _, _, _) in A350RadioCallouts.Rows.Where(r => r.Key != A350RadioCallouts.SquawkKey))
                    AddDisplay(A350RmpTuning.TuningPanel(rmp), key);
        var summaries = new List<(string Panel, string Key)>();
        var lamps = A350PanelLamps.Resolve(map, _placement, _sections).ToList();
        foreach (var lamp in lamps)
        {
            _lamps[lamp.Key] = lamp;
            _lampInputKeys.UnionWith(lamp.InputKeys);
        }
        FindEchoLamps();   // before the lines: a light both pilots' keys share is listed once ([A350-50])
        foreach (var lamp in lamps)
        {
            // An RMP audio panel's 22 lights are two lines that name the lit ones ([A350-48]), the ECAM Control Panel's 14 page
            // keys' lights one ([A350-49]): a line for each said again what its key's or its reception row's label says. The
            // light itself stays, for its key's label and its own sentence.
            if (A350LightSummary.For(lamp) is { } summed)
            {
                if (!_lightSummaries.TryGetValue(summed.Line.Key, out var group))
                {
                    _lightSummaries[summed.Line.Key] = group = (summed.Line, new List<(A350Lamp, string)>());
                    _lampInputKeys.Add(summed.Line.Key);   // consumed silently: shown, never spoken
                    summaries.Add((lamp.Panel, summed.Line.Key));
                }
                group.Lights.Add((lamp, summed.Word));
            }
            // The first officer's lamp of a light both pilots' keys share has no line: the captain's is the light's one line.
            else if (!_unlistedTwins.Contains(lamp.Key))
                AddDisplay(lamp.Panel, lamp.Key);
        }
        // A summary line stands after its panel's lights that keep a line: on the ECAM Control Panel right above the SD page.
        foreach (var (panel, key) in summaries)
            AddDisplay(panel, key);
        FindSetTwins();

        var offeredPanels = _sections.SelectMany(s => _placement.Structure[s]).ToHashSet(StringComparer.Ordinal);
        foreach (var window in A350FcuWindows.All)
            if (offeredPanels.Contains(window.Panel))
            {
                _fcuWindows[window.Key] = window;
                _lampInputKeys.Add(window.Key);
                _lampInputKeys.UnionWith(window.StreamedInputs.Skip(1).Select(A350PanelLamps.InputKey));
                AddDisplay(window.Panel, window.Key);
            }
        FindSpeakingWindows();

        foreach (var line in A350StatusLines.All)
            if (_rows.ContainsKey(line.Beside))
            {
                _statusLines[line.Key] = line;
                _lampInputKeys.Add(line.Key);   // consumed silently: shown, never spoken
                AddDisplay(_placement.RowsByPanel.First(p => p.Value.Any(r => r.Key == line.Beside)).Key, line.Key);
            }

        // The doors on the Doors and Hatches panel (A350Doors), each said as it opens and closes.
        if (_rows.ContainsKey(A350Doors.PanelRow))
            foreach (var door in A350Doors.All)
            {
                _doors[door.Key] = door;
                AddDisplay(_placement.RowsByPanel.First(p => p.Value.Any(r => r.Key == A350Doors.PanelRow)).Key, door.Key);
            }

        // The ECAM Control Panel's status display reads the SD page shown (A350SdText), as the A380's does:
        // the page row's line carries the page's name and content.
        if (_rows.ContainsKey(SdPageKey))
            AddDisplay(_placement.RowsByPanel.First(p => p.Value.Any(r => r.Key == SdPageKey)).Key, SdPageKey);
        foreach (var d in DisplayPanels)
            AddDisplay(d.Panel, d.Key);

        _lampBoard = new A350LampBoard(_lamps.Values);
        ArmSeed();   // a first connection seeds too, once its deliveries settle

        // A display key's only light, the panel's integral lighting, is no light offered (A350PanelLamps.Resolve): the key has no state of its own.
        foreach (var group in _lamps.Values.Where(l => l.ControlId != null).GroupBy(l => l.ControlId!))
            foreach (var row in _rows.Values.Where(r => r.Action == A350RowAction.Press && r.Control?.Id == group.Key))
                _buttonLamps[row.Key] = group.OrderBy(l => l.Key, StringComparer.Ordinal).ToList();
        foreach (var (rowKey, state) in A350ButtonStates.ByRow)
            if (_rows.ContainsKey(rowKey) && !_buttonLamps.ContainsKey(rowKey))
                _buttonStates[rowKey] = state;
        foreach (var (rowKey, state) in A350ButtonStates.OverLamps)
            if (_rows.ContainsKey(rowKey))
                _buttonStates[rowKey] = state;   // read before its light, which says less
        foreach (var row in _rows.Values)
            if (row.Action == A350RowAction.Press && row.Control is { } held && A350WritePlan.HeldVarFor(held) is { } heldVar)
                _held[row.Key] = heldVar;

        void AddDisplay(string panel, string key)
        {
            if (!_panelDisplays.TryGetValue(panel, out var lines))
                _panelDisplays[panel] = lines = new List<string>();
            if (!lines.Contains(key))
                lines.Add(key);
        }
    }

    /// <summary>A value line's name from its row's: "Cabin altitude target increase" and "Cabin altitude target
    /// (feet)" both read "Cabin altitude target".</summary>
    private static string LineName(string rowName)
    {
        if (rowName.EndsWith(" increase", StringComparison.Ordinal))
            return rowName[..^" increase".Length];
        int unit = rowName.IndexOf(" (", StringComparison.Ordinal);
        return unit > 0 ? rowName[..unit] : rowName;
    }

    /// <summary>The colour the cockpit shows a pack in on COND (<see cref="A350.Display.A350CondPacks"/>).</summary>
    private string? PackColour(int pack) => A350.Display.A350CondPacks.Colour(pack, Streamed);

    /// <summary>One of the aircraft's variables as the sim streams it, by its own name; null while it is not read.</summary>
    private double? Streamed(string name) => _sim is { } sim ? Cached(sim, KeyForInput(name)) : null;

    /// <summary>The key a streamed variable is read under: the row, light, window or value line that streams it.</summary>
    internal string KeyForInput(string name)
    {
        _ = GetVariables();   // the keys are known once the variables are built
        return _keyByName.TryGetValue(name, out var key) ? key : A350PanelLamps.InputKey(name);
    }

    /// <summary>The SimConnect manager the definition writes through; MainForm calls this when the A350 is selected,
    /// and every write path refreshes it.</summary>
    public void Attach(SimConnectManager sim) => _sim = sim;

    // The A350 has no stock COM radio: COM AVAILABLE:1 reads 0 and COM_STBY_RADIO_SET_HZ left COM 1 at 0 (live,
    // 2026-10-26), so the surroundings window's Enter tunes VHF 1 on the captain's RMP, as a pilot does, and reads its screen back.
    public override Task<double?>? TuneCom1Own(SimConnectManager sim, int frequencyHz, bool active) => TuneVhf1(sim, frequencyHz, active);

    /// <summary>While a tuning panel tunes, on any RMP, the Surroundings window's tune is refused, as the other way round
    /// (<see cref="_surroundingsTuneRun"/>): the two would load one shared standby. So is one that cannot be written (review of PR
    /// 392).</summary>
    public override string? OwnComTuningRefusal(SimConnectManager sim) =>
        _panelTuneBusy ? TuningInProgress : CanLand(sim) ? null : "COM 1 unavailable";

    /// <summary>The latest tune: an older one stops at its next key, or two runs of keys would mix their digits on the RMP.</summary>
    private int _tuneRun;

    /// <summary>A tune from a tuning panel or the Surroundings window is starting on this RMP (1 to 3): its CLR presses empty the
    /// RMP's entry, so an open RMP window drops its record of what it had typed there (deferred 14). Raised on the caller's thread.</summary>
    internal event Action<int>? RmpTuned;

    private Task<double?> TuneVhf1(SimConnectManager sim, int frequencyHz, bool active)
    {
        int run = ++_tuneRun;
        _surroundingsTuneRun = run;
        return SurroundingsTuneAsync(sim, frequencyHz, active, run);
    }

    /// <summary>The Surroundings window's tune running (its run, 0 for none): a tuning panel's tune on any RMP waits for it (deferred
    /// 11: the radios are shared, so a tune of VHF 1 from RMP 2 could replace the standby this one is about to swap in).</summary>
    private int _surroundingsTuneRun;

    /// <summary>Why the Surroundings window's last tune ended before the radio had it: the aircraft did not take one of its keys [A350-68],
    /// where "did not report back" would sound as if it had.</summary>
    public override string? OwnComTuningFailure => _comTuningFailure;

    private string? _comTuningFailure;

    private async Task<double?> SurroundingsTuneAsync(SimConnectManager sim, int frequencyHz, bool active, int run)
    {
        _comTuningFailure = null;
        try
        {
            return await PressRmpKeysAsync(sim, 1, 1, A350Rmp.ComTuningKeys(frequencyHz, active), active,
                read => Services.Com1Tuning.Holds(read, frequencyHz), () => run != _tuneRun || _disposed,
                notTaken: () => { if (run == _tuneRun) _comTuningFailure = A350RmpTuning.KeysNotTaken(1, frequencyHz); });
        }
        finally
        {
            if (_surroundingsTuneRun == run)
                _surroundingsTuneRun = 0;
        }
    }

    /// <summary>Presses <paramref name="keys"/> on RMP <paramref name="rmp"/>, each once the aircraft took the one before, then reads VHF
    /// <paramref name="line"/>'s slot off its screen until <paramref name="done"/> holds or the reads run out; null when stopped (checked
    /// before each key), never read or a key was not taken, which <paramref name="notTaken"/> is told. Lines 1 and 2's stock mirrors are its
    /// echo throughout (<see cref="NoteOwnTune"/>). <paramref name="seen"/> is given each screen read.</summary>
    private async Task<double?> PressRmpKeysAsync(SimConnectManager sim, int rmp, int line, IReadOnlyList<string> keys, bool active,
        Func<double?, bool> done, Func<bool> stopped, Action<IReadOnlyList<A350.Display.RmpLine>>? seen = null, Action? notTaken = null)
    {
        RmpTuned?.Invoke(rmp);   // before the first key: its CLR presses empty the RMP's entry
        Func<int, string, Task<bool?>>? ask = (r, k) =>
        {
            NoteOwnTune(line);   // at each ask: the keys, each waiting for the last, outlast one echo window
            return RmpKeyTaken(sim, r, k);
        };
        bool answered = false;
        foreach (string key in keys)
        {
            if (stopped())
                return null;
            NoteOwnTune(line);
            Send(sim, A350Rmp.Press(rmp, key));
            bool? taken = await A350Rmp.TakenAsync(ask, rmp, key, Delay, answered);
            answered |= taken != null;
            if (taken == false)
            {
                notTaken?.Invoke();   // the rest would load an entry short of a digit
                return null;
            }
            if (taken == null)
                ask = null;
        }
        NoteOwnTune(line);
        if (stopped())
            return null;
        double? read = null;
        for (int attempt = 0; attempt < RmpReadAttempts && !done(read); attempt++)
        {
            await Delay(RmpReadGapMs);
            if (await ReadRmpScreenAsync(rmp) is { } lines)
            {
                read = A350.Display.A350RmpPage.VhfHz(lines, line, active);
                seen?.Invoke(lines);
            }
        }
        NoteOwnTune(line);
        return read;
    }

    /// <summary>Reads an RMP's screen (null when unread); tests replace it.</summary>
    internal Func<int, Task<IReadOnlyList<A350.Display.RmpLine>?>>? RmpScreenRead { get; set; }

    private async Task<IReadOnlyList<A350.Display.RmpLine>?> ReadRmpScreenAsync(int rmp)
    {
        if (RmpScreenRead != null)
            return await RmpScreenRead(rmp);
        return Displays != null && (await Displays.DrawAsync(A350Rmp.Gauge(rmp)))?.FirstOrDefault() is { Ok: true } capture
            ? A350.Display.A350RmpPage.Read(capture) : null;
    }

    /// <summary>The tune's own confirmation (a tuning panel's sentence, the RMP window's read-back of the line) says whether it took: the
    /// stock mirror following it is its echo, as a window's set is. VHF 3 has no mirror.</summary>
    internal void NoteOwnTune(int line = 1)
    {
        foreach (string key in A350RadioCallouts.KeysOf(line))
        {
            if (!WindowEchoActive(key))
                _radiosKept.Remove(key);   // of a tune long over
            ArmWindowEcho(key);
        }
    }

    /// <summary>VHF frequencies that changed while a window's tune was their echo, each as it was before: said after all when that window
    /// never read the line back (<see cref="NoteTuneReadBack"/>).</summary>
    private readonly Dictionary<string, double> _radiosKept = new(StringComparer.Ordinal);

    /// <summary>The RMP window's read-back of <paramref name="line"/> is over. Not <paramref name="said"/> (the window closed at once, its
    /// Side box moved, nothing drawn): what the call-outs kept back is said now, and what still comes as it arrives.</summary>
    internal void NoteTuneReadBack(int line, bool said, ScreenReaderAnnouncer announcer)
    {
        foreach (string key in A350RadioCallouts.KeysOf(line))
        {
            bool kept = _radiosKept.Remove(key, out double before);
            if (said)
                continue;
            _windowEcho.Remove(key);
            if (kept && _radios.TryGetValue(key, out double now) && Math.Abs(now - before) > 0.0004)
                SayRadio(key, now, announcer);
        }
    }

    /// <summary>A VHF frequency's or the squawk's call-out, by its Ctrl+M row.</summary>
    private void SayRadio(string key, double value, ScreenReaderAnnouncer announcer)
    {
        bool squawk = key == A350RadioCallouts.SquawkKey;
        if ((squawk || A350RadioCallouts.InVhfBand(value)) && !IsMuted(key) && !_disposed)
            announcer.Announce(squawk ? A350RadioCallouts.Squawk((int)Math.Round(value)) : A350RadioCallouts.Frequency(key, value));
    }

    /// <summary>From the last key to a read of the RMP's screen, and how many such reads.</summary>
    private const int RmpReadGapMs = 300, RmpReadAttempts = 4;

    /// <summary>What a tuning panel's tune or swap says while another of the panel's is still running: nothing is sent.</summary>
    public const string TuningInProgress = "Tuning in progress, press Enter again when it finishes";

    /// <summary>A tuning panel's tune or swap is running (<see cref="A350RmpTuning"/>): one at a time, as two runs of keys would mix.</summary>
    private bool _panelTuneBusy;

    /// <summary>A tuning panel's standby entry (<paramref name="frequencyHz"/>) or swap (null) on RMP <paramref name="rmp"/>'s VHF
    /// <paramref name="line"/>: refused while another runs, else its keys pressed and the RMP's screen read back, said once. On RMP 1 it is
    /// the latest tune, as the Surroundings window's are (<see cref="_tuneRun"/>), so the two never mix their keys there.</summary>
    private A350WriteOutcome StartPanelTune(A350PlacedRow row, int rmp, int line, int? frequencyHz, SimConnectManager sim,
        ScreenReaderAnnouncer announcer)
    {
        if (_panelTuneBusy || _surroundingsTuneRun != 0)
        {
            announcer.Announce(TuningInProgress);
            return A350WriteOutcome.Refused;
        }
        if (!CanLand(sim))
        {
            announcer.Announce($"{SaidName(row.Key, row.Name)} unavailable");
            return A350WriteOutcome.Unavailable;
        }
        _sim = sim;
        _panelTuneBusy = true;
        _ = PanelTuneAsync(rmp, line, frequencyHz, sim, announcer);
        return A350WriteOutcome.Sent;
    }

    private async Task PanelTuneAsync(int rmp, int line, int? frequencyHz, SimConnectManager sim, ScreenReaderAnnouncer announcer)
    {
        double? before = null, expected = frequencyHz;
        // What the tune says when it read nothing back: "sent", "could not be read" (deferred 12: a tune that threw said nothing).
        string Unread() => frequencyHz is int asked
            ? A350RmpTuning.ReadBack(line, false, asked, before, null)
            : A350RmpTuning.SwapReadBack(line, expected, before, null);
        try
        {
            int? run = rmp == 1 ? ++_tuneRun : null;
            bool Stopped() => _disposed || (run is int r && r != _tuneRun);
            bool swap = frequencyHz == null;
            // What the RMP held, from the stock mirrors (VHF 1 and 2 only): the standby a tune replaces, the standby a swap puts in.
            double? Mirror(string key) => line <= 2 && Cached(sim, key) is double mhz && A350RadioCallouts.InVhfBand(mhz) ? Math.Round(mhz * 1_000_000) : null;
            before = Mirror(swap ? A350RadioCallouts.ActiveKey(line) : A350RadioCallouts.StandbyKey(line));
            expected = swap ? Mirror(A350RadioCallouts.StandbyKey(line)) : frequencyHz;
            var keys = frequencyHz is int hz ? A350Rmp.ComTuningKeys(hz, false, line) : A350Rmp.SwapKeys(line);
            bool taken = true;
            string? shown = null;   // the active as the last read drew it: a swap into the datalink mode shows DATA, no frequency
            double? after = await PressRmpKeysAsync(sim, rmp, line, keys, swap,
                read => expected is double e ? Services.Com1Tuning.Holds(read, (int)e) : read != null, Stopped,
                lines => shown = A350.Display.A350RmpPage.VhfShown(lines, line, active: true), () => taken = false);
            if (Stopped())
                return;
            announcer.Announce(!taken ? A350RmpTuning.KeysNotTaken(line, frequencyHz) : frequencyHz is int asked
                ? A350RmpTuning.ReadBack(line, false, asked, before, after)
                : A350RmpTuning.SwapReadBack(line, expected, before, after, shown));
        }
        catch (Exception ex)
        {
            Log.Warn("A350", $"A tuning panel's tune of RMP {rmp} VHF {line} failed: {ex.Message}");
            if (!_disposed)
                announcer.Announce(Unread());
        }
        finally
        {
            _panelTuneBusy = false;
        }
    }

    /// <summary>The FCU's METRIC ALT pushbutton row (INI_FCU_METRIC_STATE: 0 only feet, 1 showing meters).</summary>
    public const string MetricAltitudeKey = "A350_FCU_METER";

    // METRIC ALT is the A350's metric altitude, as MTRS is the A380's (parity task 10): MainForm's A / Q read-outs and
    // altitude call-outs ask it here. Unread is feet, the switch's rest.
    public override bool? MetricAltitude =>
        _rows.ContainsKey(MetricAltitudeKey) ? _sim is { } sim && Cached(sim, MetricAltitudeKey) is double on && on >= 0.5 : null;

    // The turn-rollout lead, as the A330's: its yaw rate followed the tiller 0.5 to 1 s late at 13 to 16 kt (two scripted taxis, 2026-10-30, peak
    // 14 deg/s), on a wheelbase between the A330's and the A380's. Conservative; not yet flown with the tone: tune in-sim if rollouts run long or short.
    public override double TaxiTurnLeadSeconds => 1.7;

    // Visual landing guidance. The rate caps are the measured ones every airliner has (VisualGuidanceToneRateTests). The glidepath bias is
    // measured on three coupled ILS approaches, the datum over distance from the landing threshold x tan 3: OMDB 12L twice, 2026-10-30,
    // medians 52 and 53 ft; VCBI 04, 2026-11-03, median 54. The wheel offset (FlareAltitude) is read from version 2.0.0's flight_model.cfg
    // (2026-12-22): at 3 degrees of pitch the main wheels hang 18.0 ft below the datum on the A350-900 and the ULR, 17.8 ft on the
    // A350-1000. Not yet checked against a recorded landing. The flare at about 40 ft radio altitude is Airbus's figure for the
    // A330/A340/A350/A380 family (Safety First).
    public override VisualGuidanceProfile GetVisualGuidanceProfile() => new()
    {
        MaxPitchRateDegPerSec = 2.5,
        MaxBankRateDegPerSec = 3.0,
        GlideslopeAltitudeBiasFt = 53.0,
        FlareAltitudeBiasFt = 18.0,
        FlareTriggerWheelHeightFt = 40.0,
    };

    public override FCUControlType GetAltitudeControlType() => FCUControlType.SetValue;
    public override FCUControlType GetHeadingControlType() => FCUControlType.SetValue;
    public override FCUControlType GetSpeedControlType() => FCUControlType.SetValue;
    public override FCUControlType GetVerticalSpeedControlType() => FCUControlType.SetValue;

    public override Dictionary<string, string> GetButtonStateMapping() => new();

    public override Dictionary<string, List<string>> GetPanelStructure()
    {
        var structure = _sections.ToDictionary(s => s, s => new List<string>(_placement.Structure[s]));
        structure[DisplaysSection] = DisplayPanels.Select(d => d.Panel).ToList();
        return structure;
    }

    /// <summary>Every panel gets an entry, even an empty one: a panel with no controls entry is never built (HS-5).
    /// The Displays panels hold only their status display.</summary>
    protected override Dictionary<string, List<string>> BuildPanelControls()
    {
        var controls = _sections.SelectMany(s => _placement.Structure[s])
            .ToDictionary(p => p, p => _placement.RowsByPanel[p].Select(r => r.Key).ToList());
        foreach (var d in DisplayPanels)
            controls[d.Panel] = new List<string>();
        return controls;
    }

    /// <summary>Each panel's status display: its lights, built once ([SIM-16]).</summary>
    public override Dictionary<string, List<string>> GetPanelDisplayVariables() => _panelDisplays;

    /// <summary>A button row reads its state as the cockpit shows it: the state it switches where that says more than its
    /// lights or it has none (<see cref="A350ButtonStates"/>), else its lit legends. Nothing while an input is unread.</summary>
    public override bool TryDescribeControlState(string varKey, out string stateText)
    {
        if (_sim is { } sim && _rows.TryGetValue(varKey, out var row))
        {
            // A button the pilot presses and holds: the cockpit's own record of it held down, and its lights if it has
            // any. It streams, so the label repaints when the press lands, or a flight load lets go of it.
            if (_held.TryGetValue(varKey, out var heldVar))
            {
                bool lit = _buttonLamps.ContainsKey(varKey);
                string? lights = lit ? Legends(row, sim) : null;
                if (Cached(sim, KeyForInput(heldVar)) is double held && (!lit || lights != null))
                {
                    stateText = A350ButtonStates.HeldState(A350WritePlan.IsHeldDown(row.Control!, held), lights);
                    return true;
                }
            }
            else if (PowerKeyStateNow(varKey) is { } unitState)
            {
                // A display power key shows its unit's state (A350UnitStates); before the units were read, after a flight load and once
                // the readings have stopped it shows none and says "pressed".
                stateText = unitState;
                return true;
            }
            else if (_buttonStates.ContainsKey(varKey))
            {
                // A knob's push and pull show no mode: the mode call-out says it (A350ButtonStates.KnobRows).
                if (!A350ButtonStates.KnobRows.Contains(varKey) && ButtonState(varKey, sim) is { } shown)
                {
                    stateText = shown;
                    return true;
                }
            }
            else if (_buttonLamps.ContainsKey(varKey))
            {
                if (Legends(row, sim) is { } legends)
                {
                    stateText = legends;
                    return true;
                }
            }
        }
        return base.TryDescribeControlState(varKey, out stateText);
    }

    /// <summary>The mode an FCU knob's push or pull row changes, as the mode call-out says it ("Managed", "Selected"; V/S
    /// "Engaged"), or null while an input is unread or for any other row.</summary>
    internal string? KnobMode(string knobRow) =>
        A350ButtonStates.KnobRows.Contains(knobRow) && _sim is { } sim ? ButtonState(knobRow, sim) : null;

    /// <summary>A row's state from the variables it switches (<see cref="A350ButtonStates"/>), or null while one is unread.</summary>
    private string? ButtonState(string rowKey, SimConnectManager sim)
    {
        if (!_buttonStates.TryGetValue(rowKey, out var state))
            return null;
        var values = state.Vars.Select(v => Cached(sim, KeyForInput(v))).ToList();
        if (!values.All(v => v.HasValue))
            return null;
        var read = values.Select(v => v!.Value).ToList();
        if (state.Lamp is { } node)
        {
            // The button's light as every light reads: its rule AND its bus power, ANN LT TEST included; unread, nothing is said.
            if (!_lamps.TryGetValue("A350_LT_" + node, out var lamp) || lamp.IsLit(key => Cached(sim, key)) is not bool lit)
                return null;
            read.Add(lit ? 1 : 0);
        }
        return state.Words(read);
    }

    /// <summary>A button's lights as <see cref="A350ButtonStates.LegendState"/> reads them, or null while one is unread.</summary>
    private string? Legends(A350PlacedRow row, SimConnectManager sim)
    {
        var lit = _buttonLamps[row.Key].Select(l => (l.Name, Lit: l.IsLit(key => Cached(sim, key)))).ToList();
        return lit.All(l => l.Lit.HasValue)
            ? A350ButtonStates.LegendState(row.Name, lit.Select(l => (l.Name, l.Lit!.Value)).ToList())
            : null;
    }

    /// <summary>A light's status line as the cockpit shows it, its rule AND its bus's light power: "On" or "Off".
    /// While an input is unread it is not composed, as on the iniBuilds A300.</summary>
    public override bool TryGetDisplayOverride(string varKey, double value, out string displayText)
    {
        if (DisplayPanels.FirstOrDefault(d => d.Key == varKey) is { } display)
        {
            displayText = DisplayText(display);
            return true;
        }
        if (varKey == RefuelPreselectedKey)
        {
            displayText = PreselectedLine(value);
            return true;
        }
        if (_lamps.TryGetValue(varKey, out var lamp) && _sim is { } sim && lamp.IsLit(key => Cached(sim, key)) is bool lit)
        {
            displayText = lit ? "On" : "Off";
            return true;
        }
        if (_lightSummaries.TryGetValue(varKey, out var summary))
        {
            // Never the carrying variable's own value: the line is its lights, each read as its own line was.
            var summarySim = _sim;
            displayText = A350LightSummary.Compose(summary.Lights.Select(l =>
                (l.Word, summarySim is null ? (bool?)null : l.Lamp.IsLit(key => Cached(summarySim, key)))));
            return true;
        }
        if (_fcuWindows.TryGetValue(varKey, out var window) && _sim is { } fcuSim
            && window.Compose(input => Cached(fcuSim, WindowInputKey(window, input))) is string shown)
        {
            displayText = shown;
            return true;
        }
        if (varKey == SdPageKey)
        {
            // The status display's own symbol hold, never the SD window's (A350SymbolHold). The page is the engine and warning display's: while
            // it is starting or shown on no screen its reading's own words, as every other status display says them (review 2, Important 2),
            // never "no power"; with no draw at all, the reader's refusal while it refuses (final review I1).
            var capture = Ecam?.LatestCapture;
            string? instead = NoDisplayWords(Pfd?.Latest(A350.Display.A350Screen.EngineWarning))
                ?? (capture is null ? DisplaysRefused() : null);
            displayText = A350.Display.A350SdText.Build(capture, value, _statusDisplaySymbols, instead, PackColour, Streamed);
            return true;
        }
        if (_statusLines.TryGetValue(varKey, out var line))
        {
            // A line made of more than its own variable (a quantity and the aircraft's unit): "--" while one is unread, never a number alone.
            var more = line.With.Select(name => _sim is { } lineSim ? Cached(lineSim, KeyForInput(name)) : null).ToList();
            displayText = line.Compose is not { } compose ? line.Format(value)
                : more.All(v => v.HasValue) ? compose(value, more.Select(v => v!.Value).ToList()) : "--";
            return true;
        }
        if (_doors.TryGetValue(varKey, out var door))
        {
            displayText = A350Doors.State(door, A350Doors.IsOpen(value));
            return true;
        }
        if (_values.TryGetValue(varKey, out var readout))
        {
            displayText = A350Readouts.Format(readout.Control, value);
            return true;
        }
        // A VHF frequency on an RMP's tuning panel, in MHz as the RMP shows it ("121.900"); outside the band (an unpowered RMP's 0) it is
        // not available, as the displays' own lines say a value they cannot show ("Baro: not available").
        if (A350RadioCallouts.IsRadioKey(varKey) && varKey != A350RadioCallouts.SquawkKey)
        {
            displayText = A350RadioCallouts.InVhfBand(value)
                ? value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)
                : "not available";
            return true;
        }
        return base.TryGetDisplayOverride(varKey, value, out displayText);
    }

    /// <summary>Rows that share a variable with another row and leave it the batch: the All thrust levers row reads lever 1's
    /// angle and says nothing on its own delivery, while the two levers must arrive in one message, or a lone lever's
    /// sentence comes before "All thrust levers" (review 2026-10-29: lever 1 streamed on its own 1 Hz subscription).</summary>
    private static readonly HashSet<string> BatchYields = new(StringComparer.Ordinal) { A350.A350LeverSpeech.AllLevers };

    /// <summary>
    /// One variable per panel row. Switch positions ride the continuous batches (no individual definitions); knobs
    /// are read when their panel opens; buttons are write-only. A position variable two rows share rides the batch
    /// once ([VAR-7]) and the second row streams it on its own subscription; a row in <see cref="BatchYields"/> is
    /// always the second.
    /// </summary>
    protected override Dictionary<string, SimVarDefinition> BuildVariables()
    {
        var vars = GetBaseVariables();
        var batchNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var def in vars.Values)
            if (ContinuousBatchLayout.RidesBatch(def))
                batchNames.Add(ContinuousBatchLayout.FullName(def));

        var rowDefs = new List<(string Key, SimVarDefinition Def)>();
        foreach (var row in _rows.Values)
        {
            if (vars.ContainsKey(row.Key))
                continue;   // never shadow a base variable
            var def = BuildRowVariable(row);
            if (row.Key == A350RunwayCondition.Key)
                def.RunTimeComboItems = RunwayConditionCombo;   // its items are the knob's menu's, there only while it is open ([A350-41])
            if (_setTwins.ContainsKey(row.Key))
                def.ExcludeFromMonitorManager = true;   // its twin speaks for both: a Ctrl+M row here would mute nothing ([VAR-9])
            if (_buttonLamps.TryGetValue(row.Key, out var buttonLamps))
                def.StateVariables = buttonLamps.SelectMany(l => l.InputKeys).Distinct().ToList();   // the label repaints when a light changes
            rowDefs.Add((row.Key, def));
            vars[row.Key] = def;
            if (def.UpdateFrequency == UpdateFrequency.Continuous)
                _keyByName.TryAdd(def.Name, row.Key);
        }
        foreach (var (key, def) in rowDefs.OrderBy(r => BatchYields.Contains(r.Key) ? 1 : 0))
            if (ContinuousBatchLayout.RidesBatch(def) && !batchNames.Add(ContinuousBatchLayout.FullName(def)))
                def.ExcludeFromBatch = true;

        foreach (var lamp in _lamps.Values)
        {
            Register(lamp.Key, lamp.Rule.Inputs[0], SpokenName(lamp), lamp.InputKeys);
            // Spoken by the definition as the cockpit lights it, one Ctrl+M row each; an echo of another light or row is not.
            vars[lamp.Key].ExcludeFromMonitorManager = IsEcho(lamp);
        }
        foreach (var lamp in _lamps.Values)
            foreach (var input in lamp.Rule.Inputs.Skip(1))
                if (!vars.ContainsKey(lamp.KeyFor(input)))
                    Register(lamp.KeyFor(input), input, input, null);
        foreach (var option in A350Options.All)
        {
            Register(option.Key, option.Var, option.Name + " option", Array.Empty<string>());
            vars[option.Key].ValueDescriptions = new Dictionary<double, string> { [0] = "Not fitted", [1] = "Fitted" };
        }
        foreach (var window in _fcuWindows.Values)
        {
            var keys = new List<string> { window.Key };
            keys.AddRange(window.StreamedInputs.Skip(1).Select(A350PanelLamps.InputKey));
            Register(window.Key, window.Inputs[0], window.Name, keys);
            vars[window.Key].ValueDescriptions = new Dictionary<double, string>();
            // A window that speaks on its own (A350FcuCallouts) has its Ctrl+M row; the call-out checks it ([A320-37]).
            vars[window.Key].ExcludeFromMonitorManager = !A350FcuCallouts.Speaking.Contains(window.Name);
            foreach (var input in window.StreamedInputs.Skip(1))
                if (!vars.ContainsKey(A350PanelLamps.InputKey(input)))
                    Register(A350PanelLamps.InputKey(input), input, input, null);
        }
        foreach (var (key, value) in _values)
        {
            Register(key, Bare(value.Control.StateVar!), value.Name, Array.Empty<string>());
            vars[key].ValueDescriptions = new Dictionary<double, string>();
        }
        foreach (var line in _statusLines.Values)
        {
            Register(line.Key, line.Var, line.Name, Array.Empty<string>(), line.Unit);
            vars[line.Key].ValueDescriptions = new Dictionary<double, string>();
        }
        foreach (var name in _statusLines.Values.SelectMany(l => l.With).Distinct().Where(v => !_keyByName.ContainsKey(v)).ToList())
        {
            Register(A350PanelLamps.InputKey(name), name, name, null);
            _lampInputKeys.Add(A350PanelLamps.InputKey(name));   // consumed silently
        }
        // The lines that sum up a group of lights ([A350-48], [A350-49]): each carried by its first light's variable (any streamed
        // one would do) and composed from its lights (TryGetDisplayOverride), so it has no words of its own for a value.
        foreach (var (key, (line, lights)) in _lightSummaries)
        {
            Register(key, lights[0].Lamp.Rule.Inputs[0], line.Name, lights.SelectMany(l => l.Lamp.InputKeys).Distinct().ToList());
            vars[key].ValueDescriptions = new Dictionary<double, string>();
        }
        // The rudder trim's line speaks as it moves (A350RudderTrimCallout): its Ctrl+M row.
        if (vars.TryGetValue(A350RudderTrimCallout.Key, out var rudderTrim))
            rudderTrim.ExcludeFromMonitorManager = false;
        // The IRS alignment call-out's Ctrl+M row (A350IrsAlignment), on the A350's own overall flag, consumed silently.
        if (HasIrsPanel)
        {
            Register(IrsAlignmentKey, "INI_IRS_ALIGNED", "IRS alignment", null);
            vars[IrsAlignmentKey].ExcludeFromMonitorManager = false;
            _lampInputKeys.Add(IrsAlignmentKey);
        }
        // The OIS's cover banners (A350CoverAlerts): the engine covers on the call-out's Ctrl+M row, the pitot covers, both
        // consumed and judged at each batch end.
        Register(A350CoverAlerts.EnginesKey, "INI_COVERS_ENABLED", A350CoverAlerts.MuteLabel, null);
        vars[A350CoverAlerts.EnginesKey].ExcludeFromMonitorManager = false;
        _lampInputKeys.Add(A350CoverAlerts.EnginesKey);
        Register(A350CoverAlerts.PitotKey, "COVER ON:2", "Pitot covers", null, "bool");
        _lampInputKeys.Add(A350CoverAlerts.PitotKey);
        // The VHF 1 and 2 frequencies and the squawk (A350RadioCallouts), each on its own Ctrl+M row, consumed and said.
        foreach (var (key, name, label, units) in A350RadioCallouts.Rows)
        {
            Register(key, name, label, null, units);
            vars[key].ExcludeFromMonitorManager = false;
            vars[key].ValueDescriptions = new Dictionary<double, string>();
        }
        // The doors (A350Doors): each its interactive point, on its own Ctrl+M row, consumed and said as it moves.
        foreach (var door in _doors.Values)
        {
            Register(door.Key, door.Var, door.Name, null, "percent over 100");
            vars[door.Key].ExcludeFromMonitorManager = false;
            vars[door.Key].ValueDescriptions = new Dictionary<double, string>();
        }
        // The TCAS's advisories (A350TcasCallouts): each aural's flag and the vertical speed it commands, consumed and said at
        // a batch end, all on one Ctrl+M row.
        foreach (var advisory in A350TcasCallouts.Advisories)
            Register(advisory.Key, advisory.Var, "TCAS " + advisory.Said, null);
        Register(A350TcasCallouts.TargetKey, A350TcasCallouts.TargetVar, "TCAS target vertical speed", null);
        vars[A350TcasCallouts.TargetKey].ValueDescriptions = new Dictionary<double, string>();
        // The module watchdog (A350ModuleWatchdog): the heartbeat on the call-out's own Ctrl+M row and the sim's clock, both
        // consumed silently and judged at each batch end.
        Register(A350ModuleWatchdog.HeartbeatKey, A350ModuleWatchdog.HeartbeatVar, A350ModuleWatchdog.MuteLabel, null);
        vars[A350ModuleWatchdog.HeartbeatKey].ExcludeFromMonitorManager = false;
        vars[A350ModuleWatchdog.HeartbeatKey].ValueDescriptions = new Dictionary<double, string>();
        _lampInputKeys.Add(A350ModuleWatchdog.HeartbeatKey);
        Register(A350ModuleWatchdog.SimTimeKey, "SIMULATION TIME", "Sim time", null, "seconds");
        vars[A350ModuleWatchdog.SimTimeKey].ValueDescriptions = new Dictionary<double, string>();
        _lampInputKeys.Add(A350ModuleWatchdog.SimTimeKey);
        Register(A350PanelLamps.AcPowerKey, A350PanelLamps.AcPowerVar, "AC light power", null);
        Register(A350PanelLamps.DcPowerKey, A350PanelLamps.DcPowerVar, "DC light power", null);
        Register(A350PanelLamps.AnnLtKey, A350PanelLamps.AnnLtVar, "Annunciator light test", null);

        // What the displays show straight from the sim (engine N2, the baro settings): streamed, consumed
        // silently, and answered to the display component from the cache (A350AVarAnswers).
        foreach (var a in A350.Display.A350AVars.All)
        {
            Register(a.Key, a.Name, a.Name, null, a.Units);
            _lampInputKeys.Add(a.Key);
        }

        // The display lines: carried by the FD switch's variable (any streamed one would do); the text is the
        // display's latest read (DisplayText), refreshed by the status display's tick. Consumed silently.
        foreach (var d in DisplayPanels)
        {
            Register(d.Key, "INI_FD_ON", d.Panel, null);
            _lampInputKeys.Add(d.Key);
        }
        // No screen's power is streamed for its darkness: whether a display is dark comes from its draw (IsDark, plan v2-01).

        // What a typed value is planned from and read back in, where nothing above streams it yet.
        foreach (var field in _typed.Values)
            foreach (var input in A350TypedEntry.Inputs(field))
                if (!_keyByName.ContainsKey(input))
                {
                    Register(A350PanelLamps.InputKey(input), input, input, null);
                    _lampInputKeys.Add(A350PanelLamps.InputKey(input));   // consumed silently
                }

        // What the read-out hotkeys say where nothing above streams it (the characteristic speeds, A350Hotkeys).
        foreach (var name in A350Hotkeys.ReadoutVars.Where(v => !_keyByName.ContainsKey(v)))
        {
            Register(A350PanelLamps.InputKey(name), name, name, null);
            _lampInputKeys.Add(A350PanelLamps.InputKey(name));   // consumed silently
        }

        // What COND's packs are coloured by (A350CondPacks) and WHEEL's gears are told from (A350WheelGears), where nothing above streams
        // it, consumed silently.
        foreach (var name in A350.Display.A350CondPacks.Inputs.Concat(A350.Display.A350WheelGears.Inputs).Where(v => !_keyByName.ContainsKey(v)))
        {
            Register(A350PanelLamps.InputKey(name), name, name, null);
            _lampInputKeys.Add(A350PanelLamps.InputKey(name));
        }

        // The two standby units' light, which tells the unit MODE switched off and which minus and plus turn, consumed silently.
        foreach (var name in StandbyLights.Where(v => !_keyByName.ContainsKey(v)))
        {
            Register(A350PanelLamps.InputKey(name), name, name, null);
            _lampInputKeys.Add(A350PanelLamps.InputKey(name));
        }

        // What the First Officer reads where nothing above streams it (A350StateEvaluator), consumed silently.
        foreach (var (name, unit) in MSFSBlindAssist.FirstOfficer.A350.A350StateEvaluator.Inputs.Where(i => !_keyByName.ContainsKey(i.Name)))
        {
            Register(A350PanelLamps.InputKey(name), name, name, null, unit);
            _lampInputKeys.Add(A350PanelLamps.InputKey(name));
        }

        // The take-off roll call-outs (A350TakeoffCallouts), as the A380's: the indicated airspeed per sim frame on its own
        // subscription (the 1 Hz batch would call "Rotate" up to a second late), consumed. The FMS's V-speeds are no sim
        // variable: the display reader reads them (ObserveTakeoffSpeeds), INI_V1, INI_VR and INI_V2 being never written.
        vars[A350TakeoffCallouts.IasKey] = new SimVarDefinition
        {
            Name = "AIRSPEED INDICATED",
            DisplayName = "Take-off callout airspeed",
            Type = SimVarType.SimVar,
            Units = "knots",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ExcludeFromBatch = true,
            HighFrequency = true,
            ExcludeFromMonitorManager = true,
        };

        // What a pick of an ND knob reads before it steps: each side's EFIS availability and the FMS source selector (A350SteppedSelector).
        if (_rows.Keys.Any(k => A350SteppedSelector.ForRow(k) != null))
            foreach (var name in A350SteppedSelector.InputVars.Where(v => !_keyByName.ContainsKey(v)))
            {
                Register(A350PanelLamps.InputKey(name), name, name, null);
                _lampInputKeys.Add(A350PanelLamps.InputKey(name));   // consumed silently
            }

        // Where each side's OIS is shown, for its window's gate (EfbOisGate), where nothing above
        // streams it (the VIEW OFFSIDE and DISPLAY CYCLE lamps stream theirs), consumed silently.
        foreach (var name in AllOisPlaceVars().Where(v => !_keyByName.ContainsKey(v)))
        {
            Register(A350PanelLamps.InputKey(name), name, name, null);
            _lampInputKeys.Add(A350PanelLamps.InputKey(name));   // consumed silently
        }

        // What a button reads on its label from the state it switches (A350ButtonStates); the label repaints with it.
        foreach (var (rowKey, state) in _buttonStates)
        {
            foreach (var name in state.Vars.Where(v => !_keyByName.ContainsKey(v)))
            {
                Register(A350PanelLamps.InputKey(name), name, name, null);
                _lampInputKeys.Add(A350PanelLamps.InputKey(name));   // consumed silently
            }
            if (vars.TryGetValue(rowKey, out var rowDef) && !A350ButtonStates.KnobRows.Contains(rowKey))   // a knob's label shows no mode
                rowDef.StateVariables = state.Vars.Select(v => _keyByName[v])
                    .Concat(state.Lamp != null && _lamps.TryGetValue("A350_LT_" + state.Lamp, out var stateLamp) ? stateLamp.InputKeys : Array.Empty<string>())
                    .Distinct().ToArray();   // its light's inputs too: the label repaints when the FAULT light or its power moves
        }

        // Each RMP's STBY RAD NAV, for the state on the RMP window's button (A350Rmp.StbyRadNav), consumed silently.
        foreach (var name in new[] { 1, 2, 3 }.Select(A350Rmp.RadioModeVar).Where(v => !_keyByName.ContainsKey(v)))
        {
            Register(A350PanelLamps.InputKey(name), name, name, null);
            _lampInputKeys.Add(A350PanelLamps.InputKey(name));
        }

        // What a held button reads (the cockpit's record of it held down): its label repaints with it, and with its lights.
        foreach (var (rowKey, heldVar) in _held)
        {
            if (!_keyByName.ContainsKey(heldVar))
            {
                Register(A350PanelLamps.InputKey(heldVar), heldVar, heldVar, null);
                _lampInputKeys.Add(A350PanelLamps.InputKey(heldVar));   // consumed silently
            }
            if (vars.TryGetValue(rowKey, out var rowDef))
                rowDef.StateVariables = (rowDef.StateVariables ?? Array.Empty<string>()).Append(_keyByName[heldVar]).Distinct().ToList();
        }

        // A light streams its rule's first variable under its own key, which carries its status line; its rule's other
        // variables and the bus powers stream once each, consumed silently. A name already batched streams on its own
        // subscription ([VAR-7]).
        void Register(string key, string name, string displayName, IReadOnlyList<string>? stateVariables, string? stockUnit = null)
        {
            var def = new SimVarDefinition
            {
                Name = name,
                DisplayName = displayName,
                Type = SimVarType.LVar,
                UpdateFrequency = UpdateFrequency.Continuous,
                IsAnnounced = true,                     // consumed silently in ProcessSimVarUpdate
                ExcludeFromMonitorManager = true,       // a row only where something speaks: the lights, FCU windows and IRS rows set theirs ([VAR-9])
                ValueDescriptions = new Dictionary<double, string> { [0] = "Off", [1] = "On" },
                RenderAsReadOnlyStatus = stateVariables != null,
                StateVariables = stateVariables is { Count: > 0 } ? stateVariables : null,   // a power change repaints a light
            };
            if (stockUnit is { } units || A350FcuWindows.StockUnits.TryGetValue(name, out units))
            {
                def.Type = SimVarType.SimVar;   // a window input that is a sim variable (the baro setting), in its unit
                def.Units = units;
            }
            if (!batchNames.Add(ContinuousBatchLayout.FullName(def)))
                def.ExcludeFromBatch = true;
            vars[key] = def;
            _keyByName.TryAdd(name, key);
        }

        // Every A350 write is a calculator-path string, dropped without a word when MobiFlight's WASM module is
        // missing; registering this opts the A350 into MainForm's probe and its spoken warning.
        vars["MSFSBA_BRIDGE_PROBE"] = new SimVarDefinition
        {
            Name = "MSFSBA_BRIDGE_PROBE",
            DisplayName = "Bridge Probe",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
        };

        vars[KccuKeyVar] = new SimVarDefinition
        {
            Name = KccuKeyVar,
            DisplayName = "KCCU key state",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.OnRequest,
        };

        SetPanelLabels(vars);

        Log.Info("A350", $"Built {vars.Count} variables, {_rows.Count} panel rows.");
        return vars;
    }

    /// <summary>D5: every row, light and status line on a side's own panel is labelled there without the side the panel already names
    /// (<see cref="A350PanelLayout.PanelLabelFor"/>), by the panel that holds it; on a panel named for one unit, without that unit's
    /// word ("BLEED" for "ECAM BLEED" on "ECAM Control Panel", <see cref="A350PanelLayout.PanelWords"/>, [A350-47]). A key on more
    /// than one panel keeps its name unless its label is the same on each. A slider's label ends in its unit ("Dome light (percent)", <see cref="A350PanelLayout.SliderUnit"/>;
    /// the owner, 2026-12-21: a slider's bare number said no unit), as a typed row's name does ("Cabin altitude target (feet)").</summary>
    private void SetPanelLabels(Dictionary<string, SimVarDefinition> vars)
    {
        var held = _sections.SelectMany(s => _placement.Structure[s])
            .SelectMany(panel => _placement.RowsByPanel[panel].Select(r => (Panel: panel, Key: r.Key)))
            .Concat(_panelDisplays.SelectMany(p => p.Value.Select(key => (Panel: p.Key, Key: key))));
        var labels = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (panel, key) in held)
        {
            if (!vars.TryGetValue(key, out var def))
                continue;
            // A light that speaks under a name without its side (SpokenName: "Master caution") is labelled in its panel by its
            // own name: the panel lists each pilot's light, and "Master caution" beside "First officer master caution light"
            // would not say whose it is. A light both pilots' keys share has one line and no pilot: its spoken name ([A350-50]).
            string own = !_lamps.TryGetValue(key, out var lamp) ? def.DisplayName
                : _sharedLights.Contains(key) ? SpokenName(lamp)
                : lamp.Name;
            string? label = A350PanelLayout.PanelLabelFor(panel, own) ?? (own != def.DisplayName ? own : null);
            if (!labels.TryGetValue(key, out var earlier))
                labels[key] = label;
            else if (earlier != label)
                labels[key] = null;
        }
        foreach (var (key, label) in labels)
            vars[key].PanelLabel = vars[key].RenderAsSlider
                ? $"{label ?? vars[key].DisplayName} ({A350PanelLayout.SliderUnit})"
                : label;
    }

    /// <summary>A panel row's variable. An RMP tuning row has no map control (<see cref="A350RmpTuning"/>): its field is a typed row's,
    /// its swap a press row's, neither of which reads the control.</summary>
    private static SimVarDefinition BuildRowVariable(A350PlacedRow row)
    {
        var control = row.Control!;   // read only by the Set rows, which always have one
        switch (row.Action)
        {
            // A temperature selector (A350PanelLayout.TemperatureSelectors): a list of its bands' words, read as the slider it was
            // (when its panel opens, never announced); a knob left between two bands reads its band (TemperatureBand).
            case A350RowAction.Set when control.Kind == A350Kinds.Knob && row.Positions.Count > 0:
                return new SimVarDefinition
                {
                    Name = Bare(control.StateVar!),
                    DisplayName = row.Name,
                    Type = SimVarType.LVar,
                    UpdateFrequency = UpdateFrequency.OnRequest,
                    ValueDescriptions = new Dictionary<double, string>(row.Positions),
                    ValueToDescriptionKey = A350PanelLayout.TemperatureBand,
                    RefreshControlWhenDefHandled = _ => true,
                };

            case A350RowAction.Set when control.Kind == A350Kinds.Knob:
                return new SimVarDefinition
                {
                    Name = Bare(control.StateVar!),
                    DisplayName = row.Name,
                    Type = SimVarType.LVar,
                    UpdateFrequency = UpdateFrequency.OnRequest,   // read when its panel opens
                    RenderAsSlider = true,
                    SliderMin = 0,
                    SliderMax = 100 * (control.Scale ?? 1),
                    RefreshControlWhenDefHandled = _ => true,
                };

            case A350RowAction.Set:
            {
                bool stockVar = control.StateVar!.StartsWith("A:", StringComparison.Ordinal);
                var positions = row.Positions.Keys.ToArray();
                return new SimVarDefinition
                {
                    Name = Bare(control.StateVar),
                    DisplayName = row.Name,
                    Type = stockVar ? SimVarType.SimVar : SimVarType.LVar,
                    Units = stockVar ? control.StateUnit ?? "Bool" : "number",
                    UpdateFrequency = UpdateFrequency.Continuous,
                    // Spoken by MainForm's generic path when something other than the pilot's own pick moves it, one
                    // Ctrl+M row each (the A380's switch combos); the pick itself is the echo the screen reader said.
                    // A spring switch's return to rest follows the pilot's own press: consumed silently ([VAR-9]).
                    IsAnnounced = true,
                    ExcludeFromMonitorManager = control.Kind == A350Kinds.Spring,
                    ValueDescriptions = new Dictionary<double, string>(row.Positions),
                    SpokenOnlyDescriptions = A350Levers.SpokenOnlyWordsFor(control.Id),
                    // The combo follows a change made elsewhere (the write fires only on a user commit), and only to one of
                    // its positions: a lever sweeping between detents never moves it through values it does not hold
                    // ([VAR-6]; review 2026-10-29).
                    RefreshControlWhenDefHandled = v => positions.Any(p => Math.Abs(p - v) < A350WritePlan.SameValueTolerance),
                };
            }

            // The runway condition (A350RunwayCondition): a combo whose items BuildVariables gives at run time, from the knob's menu;
            // no variable gives it, so nothing is read through this one. Its descriptions are the codes a pick can carry.
            case A350RowAction.Custom:
                return new SimVarDefinition
                {
                    Name = "MSFSBA_" + row.Key,
                    DisplayName = row.Name,
                    Type = SimVarType.LVar,
                    UpdateFrequency = UpdateFrequency.Never,
                    ValueDescriptions = new Dictionary<double, string>(row.Positions),
                };

            case A350RowAction.Typed:   // a "_SET" key: MainForm renders a typed field, applied by Enter
                return new SimVarDefinition
                {
                    Name = "MSFSBA_" + row.Key,
                    DisplayName = row.Name,
                    Type = SimVarType.LVar,
                    UpdateFrequency = UpdateFrequency.Never,
                    UnparseableTextAsNaN = true,   // A350TypedEntry refuses NaN; a 0 would be north or level off
                };

            default:   // Press, Increase, Decrease: write-only buttons, never registered
                return new SimVarDefinition
                {
                    Name = "MSFSBA_" + row.Key.Replace('#', '_'),
                    DisplayName = row.Name,
                    Type = SimVarType.LVar,
                    UpdateFrequency = UpdateFrequency.Never,
                    RenderAsButton = true,
                };
        }
    }

    /// <summary>"L:NAME" → "NAME", "A:NAME:2" → "NAME:2" (SimVarDefinition names carry no prefix).</summary>
    private static string Bare(string stateVar) => stateVar.Length > 2 && stateVar[1] == ':' ? stateVar.Substring(2) : stateVar;

    /// <summary>A switch row's delivery tells <see cref="NotePickReached"/> the switch moved, then goes on to MainForm's
    /// generic announce, which speaks a change the pilot did not pick (its echo gate keeps the pick quiet); a spring
    /// switch's is consumed, its return to rest being the pilot's own press.</summary>
    public override bool ProcessSimVarUpdate(string varName, double value, ScreenReaderAnnouncer announcer)
    {
        _batchAnnouncer = announcer;   // MainForm's one announcer: what a batch end speaks with
        // A seed still pending counts this delivery as evidence for or against the cache having settled (all the A350's own).
        if (_seedGate.Armed && _seedKeys.Contains(varName))
            _seedGate.NoteValue(varName, value, ownedByAircraft: true);
        if (varName == SecondLightKey) NoteSecondLight(value);
        if (HandleTakeoffCallouts(varName, value, announcer))
            return true;
        if (HandleLeverDelivery(varName, value, announcer))
            return true;
        if (_rows.TryGetValue(varName, out var row))
        {
            NotePickReached(varName, value);
            // A stepped ND knob's delivery while a run (or its echo) goes is the pick's own way there: never spoken.
            return row.Control?.Kind == A350Kinds.Spring || _setTwins.ContainsKey(varName) || IsTwinPick(varName, value)
                || IsSteppedQuiet(varName) || IsUnitPickEcho(varName) || IsUnitSaidByItsAltimeter(varName)
                || varName == SdPageKey && A350Levers.SdPageWord(value) == null;   // no page yet: 0 while a flight is left or loaded
        }
        if (_lampBoard.Handles(varName))
            HandleLampDelivery(varName, value, announcer);
        if (_speakingByInputKey.TryGetValue(varName, out var windows))
            foreach (var window in windows)
                ObserveWindow(window, varName, value, announcer);
        // A VHF frequency or the squawk, as the A380's: said as it changes, never while the seed settles; the squawk the RMP
        // window just set (and said) once not.
        if (A350RadioCallouts.IsRadioKey(varName))
        {
            double? was = _radios.TryGetValue(varName, out var last) ? last : null;
            _radios[varName] = value;
            if (_seedGate.Armed || was is not double before)
                return true;
            bool squawk = varName == A350RadioCallouts.SquawkKey;
            if (squawk ? (int)Math.Round(value) == (int)Math.Round(before) : Math.Abs(value - before) <= 0.0004)
                return true;
            if (WindowEchoActive(varName))
            {
                _radiosKept.TryAdd(varName, before);
                return true;
            }
            if (squawk && (int)Math.Round(value) == _windowSquawk && Clock() <= _windowSquawkUntil)
            {
                _windowSquawk = -1;
                return true;
            }
            SayRadio(varName, value, announcer);
            return true;
        }
        // A door, as the A380's: said once per transition, never while the seed settles (the new flight's state).
        if (_doors.TryGetValue(varName, out var door))
        {
            bool open = A350Doors.IsOpen(value);
            bool? was = _doorOpen.TryGetValue(varName, out var before) ? before : null;
            _doorOpen[varName] = open;
            if (!_seedGate.Armed && was is bool closedOrOpen && closedOrOpen != open && !IsMuted(varName) && !_disposed)
                announcer.Announce(A350Doors.Said(door, open));
            return true;
        }
        if (A350TcasCallouts.IsAdvisory(varName))
        {
            _tcas.Deliver(varName, value, Clock());   // said at a batch end, with the vertical speed to fly
            return true;
        }
        if (varName == A350TcasCallouts.TargetKey)
            return true;
        // The rudder trim, said as it moves as the pitch trim is (Shift+T for both); while a load settles it only follows.
        if (varName == A350RudderTrimCallout.Key)
        {
            if (_rudderTrim.Observe(value) is { } trim && !_seedGate.Armed && _trimAnnouncementsEnabled && !IsMuted(varName) && !_disposed)
                announcer.Announce(trim);
            return true;
        }
        if (varName.StartsWith("A350_STAT_IR", StringComparison.Ordinal))
            _irsAnnouncer = announcer;   // the IRS call-out speaks at the batch end
        else if (varName is A350ModuleWatchdog.HeartbeatKey or A350ModuleWatchdog.SimTimeKey)
            _watchdogAnnouncer = announcer;   // so does the module watchdog
        if (_values.ContainsKey(varName))
            ObserveStepValue(varName, value);   // a stepped encoder's value arriving: its read-back may go
        // The FMS's flight phase, said as it changes as the FlyByWire aircraft say theirs: its first read is the baseline, and while
        // a load settles it only follows (the new flight's phase is no change of phase). The First Officer reads the same input.
        if (_keyByName.TryGetValue(A350FlightPhase.Var, out var phaseKey) && varName == phaseKey && A350FlightPhase.Name(value) is { } phase)
        {
            string? was = _fmsPhase;
            _fmsPhase = phase;
            if (was != null && was != phase && !_seedGate.Armed && !IsMuted(A350FlightPhase.MuteKey) && !_disposed)
                announcer.Announce(A350FlightPhase.Said(phase));
        }
        if (_lampInputKeys.Contains(varName) || _values.ContainsKey(varName) || A350Options.All.Any(o => o.Key == varName))
            return true;   // a light's input: the status display composes it on its next paint
        return base.ProcessSimVarUpdate(varName, value, announcer);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ReleaseOwedSteps();   // a held button or a spring switch is let go before the definition goes away
        _runwayKnob?.Dispose();   // the runway condition knob's clicks still to send are abandoned, never sent in a burst
        _seedGate.Disarm();   // nor may a pending seed run for it
        _sim = null;
        GC.SuppressFinalize(this);
    }
}
