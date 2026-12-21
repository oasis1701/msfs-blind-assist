using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The crew alerting system: a background monitor over the pilot PFD's CAS list (Ctrl+E toggles
/// its call-outs; four Ctrl+M rows mute a severity each), and the Alt+E window that lists the
/// messages above the MFD's engine strip. The MFD has ONE inspector socket, so the definition
/// owns the one MFD client every reader shares: the FMA monitor's continuous poll, the engine strip,
/// the synoptic panes and the destination readout.
/// </summary>
public partial class SkywardC680Definition
{
    private C680CasMonitor? _casMonitor;
    private C680FmaMonitor? _fmaMonitor;
    private CoherentDisplayClient? _mfdClient;

    /// <summary>The four Ctrl+M rows. Never fed by the sim (their Name is their own key); they exist to carry a mute each.</summary>
    private static Dictionary<string, SimVarDefinition> BuildCasVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        foreach (var (key, display) in new[] { ("C680_CAS_WARNING", "CAS Warnings"), ("C680_CAS_CAUTION", "CAS Cautions"), ("C680_CAS_ADVISORY", "CAS Advisories"), ("C680_CAS_STATUS", "CAS Status Messages") })
            v[key] = new SimVarDefinition
            {
                Name = key, DisplayName = display, Type = SimVarType.LVar, Units = "number",
                UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ExcludeFromBatch = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Quiet", [1] = "Posted" }
            };
        return v;
    }

    private static bool IsCasPseudoVariable(string key) => key.StartsWith("C680_CAS_", StringComparison.Ordinal);

    public bool IsCasClassMuted(string cls)
        => Settings.SettingsManager.Current.C680DisabledMonitorVariablesSet.Contains("C680_CAS_" + cls.ToUpperInvariant());

    /// <summary>
    /// MainForm starts the CAS monitor and the switch mirror when the Sovereign+ is selected; both
    /// run for as long as the aircraft is current.
    /// </summary>
    public void Start(ScreenReaderAnnouncer announcer, SimConnectManager simConnect)
    {
        _mirrorTarget = simConnect;
        _backgroundAnnouncer = announcer;
        AttachSimSource(simConnect);
        StartWaypointPassing(simConnect);
        StartMessageIndicator(simConnect);
        if (_casMonitor != null) return;
        // The avionics power row (cached, both sims) tells a CAS list emptied by the displays losing power from one cleared.
        _casMonitor = new C680CasMonitor(announcer, IsCasClassMuted,
            () => ReadNow(_mirrorTarget ?? simConnect, "C680_AVN_POWER") is { } p ? p >= 0.5 : null);
        _casMonitor.Start();
        _fmaMonitor = new C680FmaMonitor(announcer, MfdClient, () => IsFmaMuted);
        _fmaMonitor.ReadingChanged += OnFmaReadingChanged;   // the mode buttons' labels follow the FMA
    }

    private SimConnectManager? _mirrorTarget;

    /// <summary>
    /// Where the definition reads the connected simulator from, for its per-sim electrical rows
    /// ([C680-40]). SwitchAircraft attaches it as soon as the C680 is the current aircraft, before
    /// the re-registration's DoEvents pump: a SimVar event in that pump builds MainForm's display-list
    /// cache, keyed on the simulator already known, and rows built from no source then stayed 2024 on 2020.
    /// </summary>
    public void AttachSimSource(SimConnectManager simConnect) => AttachSimVersion(() => simConnect.DetectedSimulatorVersion);

    internal void AttachSimVersion(Func<string?> detectedSimulatorVersion) => _simVersion = detectedSimulatorVersion;

    // Kept after StopCasMonitor: read live, for the per-sim rows.
    private Func<string?>? _simVersion;

    /// <summary>The simulator connected now (Unknown reads as 2024): which electrical rows the panels show.</summary>
    private C680Sim Sim => C680ElectricalSources.SimFrom(_simVersion?.Invoke());

    /// <summary>
    /// Copies the B:-only switch positions into their L:vars once per batch cycle (<see cref="C680SwitchMirror"/>), and
    /// judges the yaw-damper ground line on every delivery ([C680-50]).
    /// </summary>
    public override void OnContinuousBatchDelivered(int batchNum)
    {
        base.OnContinuousBatchDelivered(batchNum);
        _rebaseline.OnBatchDelivered(batchNum);
        if (C680SwitchMirror.RunsOn(batchNum) && _mirrorTarget is { IsConnected: true } sc)
            foreach (string part in C680SwitchMirror.PartsFor(Sim))
                sc.ExecuteCalculatorCodeUnique(part);
        CheckYawDamperOnGround();
    }

    public void StopCasMonitor()
    {
        StopWaypointPassing();
        StopMessageIndicator();
        _mirrorTarget = null;
        _backgroundAnnouncer = null;
        _casMonitor?.Dispose(); _casMonitor = null;
        _fmaMonitor?.Dispose(); _fmaMonitor = null;
        _mfdClient?.Dispose(); _mfdClient = null;
        DisposePfdClients();
    }

    /// <summary>How often the MFD client polls the FMA, in milliseconds.</summary>
    internal const int MfdPollMs = 250;

    /// <summary>
    /// The one MFD reader ([C680-4]): created by <see cref="Start"/> beside the CAS monitor and ACTIVE for as
    /// long as the aircraft is current, so its loop polls the autopilot's FMA (the agent's scrape) about four
    /// times a second and reconnects by itself after a drop or a panel reload. The engine strip, the panes
    /// and the destination are read on demand over the same socket through <see cref="CoherentDisplayClient.InvokeAsync"/>.
    /// Created lazily too, for a reader called before Start; Start then hangs the FMA monitor on it.
    /// </summary>
    private CoherentDisplayClient MfdClient
    {
        get
        {
            if (_mfdClient == null)
            {
                _mfdClient = new CoherentDisplayClient("WTG3000_MFD", MfdPollMs, "coherent-c680-mfd-agent.js");
                _mfdClient.Start();
            }
            return _mfdClient;
        }
    }

    /// <summary>The Alt+E engine strip, read on demand (the client's own poll reads the FMA).</summary>
    public async Task<List<string>> ScrapeEngineStripAsync()
    {
        string raw = await MfdClient.InvokeAsync("__MSFSBA_C680_EIS && __MSFSBA_C680_EIS.eis ? __MSFSBA_C680_EIS.eis() : ''");
        if (raw.Length > 0)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(raw);
                if (doc.RootElement.TryGetProperty("ok", out var ok) && ok.ValueKind == System.Text.Json.JsonValueKind.True
                    && doc.RootElement.TryGetProperty("rows", out var rows) && rows.ValueKind == System.Text.Json.JsonValueKind.Array)
                    _engineStrip = WithTrimRow(rows.EnumerateArray().Select(r => r.GetString() ?? "").ToList(),
                        doc.RootElement.TryGetProperty("trim", out var trim) ? TrimValues(trim) : null, OnGround);
            }
            catch (System.Text.Json.JsonException) { }
        }
        return _engineStrip;   // the last good strip while the MFD is unreachable, as ScrapeNowAsync gave
    }

    private List<string> _engineStrip = new();

    /// <summary>The strip's trim values (stabilizer degrees, aileron and rudder percent), or null when it sent none.</summary>
    private static (double stab, double ail, double rud)? TrimValues(System.Text.Json.JsonElement trim)
    {
        if (trim.ValueKind != System.Text.Json.JsonValueKind.Object) return null;
        double? Num(string name) => trim.TryGetProperty(name, out var p) && p.ValueKind == System.Text.Json.JsonValueKind.Number ? p.GetDouble() : null;
        return Num("stab") is { } s && Num("ail") is { } a && Num("rud") is { } r ? (s, a, r) : null;
    }

    /// <summary>The strip with its TRIM row in the call-outs' words (<see cref="C680Trim.EisRow"/>, [C680-49]) where the
    /// strip sent the trim values; otherwise as the page wrote it. Pure.</summary>
    internal static List<string> WithTrimRow(List<string> rows, (double stab, double ail, double rud)? trim, bool onGround)
    {
        if (trim is not { } t) return rows;
        string row = C680Trim.EisRow(t.stab, t.ail, t.rud, onGround);
        int i = rows.FindIndex(r => r.StartsWith("TRIM:", StringComparison.Ordinal));
        var copy = new List<string>(rows);
        if (i >= 0) copy[i] = row; else copy.Add(row);
        return copy;
    }

    /// <summary>The glareshield acknowledge buttons the Alt+E window carries, caution first.</summary>
    internal static readonly IReadOnlyList<string> CasWindowButtonKeys = new[] { "C680_MASTER_CAUT_ACK", "C680_MASTER_WARN_ACK" };

    /// <summary>
    /// The Alt+E window's buttons: the glareshield's acknowledge buttons, so a "new" message is acknowledged without
    /// leaving the CAS (user 2026-12-11), each labelled with its control's own name ("MASTER &amp;CAUTION Acknowledge").
    /// Its access key is the first letter of the first word its name does not share with the others' (C and W); the
    /// window has no other access key.
    /// </summary>
    internal IReadOnlyList<(string label, string controlKey)> CasWindowButtons
    {
        get
        {
            var vars = GetVariables();
            var names = CasWindowButtonKeys.Select(k => vars[k].DisplayName).ToList();
            return CasWindowButtonKeys.Select((k, i) => (WithAccessKey(names[i], names.Where((_, j) => j != i)), k)).ToList();
        }
    }

    /// <summary>
    /// <paramref name="name"/> with "&amp;" before the first word none of <paramref name="others"/> has (the name unmarked
    /// when every word is shared). Pure.
    /// </summary>
    internal static string WithAccessKey(string name, IEnumerable<string> others)
    {
        var shared = others.Select(o => o.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase)).ToList();
        var words = name.Split(' ');
        int own = Array.FindIndex(words, w => w.Length > 0 && shared.All(s => !s.Contains(w)));
        if (own < 0) return name;
        words[own] = "&" + words[own];
        return string.Join(' ', words);
    }

    /// <summary>A window button's press: the panel's own press of that control (<see cref="HandleUIVariableSet"/>),
    /// the same write ([C680-1]) and the same feedback as the glareshield button.</summary>
    private void PressFromCasWindow(string controlKey)
    {
        if (_mirrorTarget is not { IsConnected: true } sc || _backgroundAnnouncer is not { } ann) return;
        if (!GetVariables().TryGetValue(controlKey, out var def)) return;
        HandleUIVariableSet(controlKey, 1, def, sc, ann);
    }

    private bool HandleCasHotkey(HotkeyAction action, ScreenReaderAnnouncer ann, HotkeyManager hk)
    {
        switch (action)
        {
            case HotkeyAction.ReadDisplayUpperECAM:   // Alt+E: the CAS and engine window
                hk.ExitOutputHotkeyMode();
                if (_casMonitor == null) { ann.AnnounceImmediate("CAS not available."); return true; }
                ShowWindow("cas", () => new Forms.Citation680.C680CasForm(_casMonitor, ScrapeEngineStripAsync, CasWindowButtons, PressFromCasWindow));
                return true;
            case HotkeyAction.ToggleECAMMonitoring:   // Ctrl+E: the call-outs
                hk.ExitOutputHotkeyMode();
                if (_casMonitor == null) { ann.AnnounceImmediate("CAS not available."); return true; }
                _casMonitor.Enabled = !_casMonitor.Enabled;
                ann.AnnounceImmediate(_casMonitor.Enabled ? "CAS call-outs on" : "CAS call-outs off");
                return true;
        }
        return false;
    }
}
