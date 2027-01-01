using System.Text.Json;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// What the touchscreen windows' Display and Top strip stops read: an MFD half (the map and its Flight Plan
/// Text inset, a synoptic, the checklist, Traffic, Weather) and the MFD's navigation data bar over the
/// definition's one MFD client, and a PFD's screen over that PFD's socket (the CAS monitor's for the pilot PFD,
/// one of the definition's own for the copilot PFD; [C680-4]). Alt+S opens the Crew Seat's MFD touchscreen
/// window on its Display stop.
/// </summary>
public partial class SkywardC680Definition
{
    private static readonly JsonSerializerOptions PaneJson = new() { PropertyNameCaseInsensitive = true };
    private sealed class PaneResult
    {
        public bool ok { get; set; }
        public string? error { get; set; }
        public List<string>? rows { get; set; }
        /// <summary>Set when the pane is the navigation map: its Flight Plan Text inset.</summary>
        public C680FlightPlanText.Inset? fpl { get; set; }
        /// <summary>The inset a touchscreen page can scroll ("FlightPlanTextInset"), "" with none.</summary>
        public string? scroll { get; set; }
        /// <summary>Set when the pane is the Traffic Map: the intruders it draws.</summary>
        public C680TrafficText.Traffic? traffic { get; set; }
        /// <summary>The pane's range row ("Range rings: 6 NM, 12 NM", "Range: 5 NM"), "" or null with none shown.</summary>
        public string? range { get; set; }
    }

    /// <summary>
    /// One MFD half ("left" or "right"): "Pane: Navigation Map" then the pane's lines; empty when the MFD does not
    /// answer. On the navigation map the lines end with its Flight Plan Text inset (<see cref="C680FlightPlanText"/>),
    /// which is the part a touchscreen page scrolls. On the Traffic Map they end with the intruders it draws
    /// (<see cref="C680TrafficText"/>).
    /// </summary>
    internal async Task<C680DisplayText.Read> ReadMfdPaneAsync(string side)
    {
        string raw = await MfdClient.InvokeAsync($"__MSFSBA_C680_EIS ? __MSFSBA_C680_EIS.pane('{(side == "right" ? "right" : "left")}') : ''");
        if (string.IsNullOrEmpty(raw)) return C680DisplayText.Read.Empty;
        try
        {
            var r = JsonSerializer.Deserialize<PaneResult>(raw, PaneJson);
            if (r?.ok != true) return C680DisplayText.Read.Empty;
            var rows = (r.rows ?? new List<string>()).Select(C680DisplayText.Clean).Where(s => s.Length > 0).ToList();
            rows.AddRange(C680TrafficText.Compose(r.traffic));
            var scrollRows = new List<string>();
            var expandable = new List<string>();
            if (r.fpl != null)
            {
                var fpl = C680FlightPlanText.Compose(r.fpl);
                rows.AddRange(fpl);
                scrollRows = fpl.Skip(1).ToList();
                expandable = C680FlightPlanText.ExpandableLines(r.fpl);
            }
            return new C680DisplayText.Read(rows, r.fpl is { inset: true } ? r.scroll ?? "" : "", scrollRows, expandable)
                { Range = C680DisplayText.Clean(r.range ?? "") };
        }
        catch (JsonException) { return C680DisplayText.Read.Empty; }
    }

    /// <summary>The MFD's top strip, the navigation data bar: "GS: 0 KT", "DTK: none". Empty when the MFD does not answer.</summary>
    internal async Task<List<string>> ReadMfdTopStripAsync()
        => C680DisplayText.TopStrip(await MfdClient.InvokeAsync("__MSFSBA_C680_EIS && __MSFSBA_C680_EIS.navBar ? __MSFSBA_C680_EIS.navBar() : ''"));

    // ---- The PFDs -------------------------------------------------------------------------------------------
    private const string PfdAgentFile = "coherent-c680-pfd-agent.js";
    private CoherentDisplayClient? _pfd2Client;
    private string? _pfdAgentJs;
    private bool _pfd1AgentInstalled;

    /// <summary>
    /// One expression on PFD <paramref name="pfd"/> (1 the pilot's, 2 the copilot's). The pilot PFD's only socket
    /// is the CAS monitor's, where the PFD agent is added beside the CAS agent; the copilot PFD has a client of
    /// the definition's own, on demand only, released with the CAS monitor.
    /// </summary>
    private async Task<string> InvokePfdAsync(int pfd, string expression)
    {
        if (pfd != 1)
        {
            if (_pfd2Client == null)
            {
                _pfd2Client = new CoherentDisplayClient("WTG3000_PFD_2", 5000, PfdAgentFile);
                _pfd2Client.SetActive(false);   // on demand: its poll has nothing to read
                _pfd2Client.Start();
            }
            return await _pfd2Client.InvokeAsync(expression);
        }
        if (_casMonitor == null) return "";
        // Installed once per BA session (a page keeps an earlier session's agent, which may be older code), and again
        // whenever the page lost it (a panel reload).
        if (!_pfd1AgentInstalled || await _casMonitor.InvokeAsync("window.__MSFSBA_C680_PFD ? 'y' : 'n'") == "n")
        {
            _pfd1AgentInstalled = true;
            try { _pfdAgentJs ??= File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", PfdAgentFile)); }
            catch (Exception ex) { Log.Warn("C680", $"PFD agent: {ex.Message}"); return ""; }
            await _casMonitor.InvokeAsync(_pfdAgentJs);
        }
        return await _casMonitor.InvokeAsync(expression);
    }

    /// <summary>
    /// A seat's PFD Display stop: the PFD readout's rows (<see cref="PfdReadoutRowsAsync"/>), then what that PFD
    /// screen shows beyond them (the active leg, the HSI's source and boxes, bearing pointers, wind, TAS and GS,
    /// radios, timers, annunciations). Nothing on a PFD scrolls (no touchscreen page drives part of it, measured
    /// 2026-12-11), so the read names no scroll part.
    /// </summary>
    internal async Task<C680DisplayText.Read> ReadPfdDisplayAsync(SimConnectManager sc, C680Seat.Side seat)
    {
        var rows = C680DisplayText.PfdDisplay(await PfdReadoutRowsAsync(sc, seat), await InvokePfdAsync(C680Seat.PfdIndex(seat),
            "window.__MSFSBA_C680_PFD ? __MSFSBA_C680_PFD.extras() : ''"));
        return new C680DisplayText.Read(rows, "", new List<string>(), new List<string>());
    }

    private void DisposePfdClients()
    {
        try { _pfd2Client?.Dispose(); } catch { }
        _pfd2Client = null;
        _pfd1AgentInstalled = false;
    }

    private bool HandleSynopticHotkey(HotkeyAction action, SimConnectManager sc, ScreenReaderAnnouncer ann, HotkeyManager hk)
    {
        if (action != HotkeyAction.ReadDisplayLowerECAM) return false;   // Alt+S
        hk.ExitOutputHotkeyMode();
        ShowGtc(isMfd: true, CurrentSeat, sc, ann, focusDisplay: true);
        return true;
    }
}
