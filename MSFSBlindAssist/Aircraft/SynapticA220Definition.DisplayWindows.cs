using System.Text.Json;
using MSFSBlindAssist.Aircraft.A220;
using MSFSBlindAssist.Forms.BBS757;
using MSFSBlindAssist.Hotkeys;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// The A220's display windows: Alt+P (PFD, the FMA first), Alt+N (navigation), Alt+E
/// (engine and alerts) and Alt+S (systems). Each is the shared live list window the 757
/// uses: nothing is spoken on open, the screen reader reads the list, and a row is
/// rewritten only when it changes.
///
/// The rows come from the aircraft's own data stores (A220DisplayRows), fetched whole
/// from the display agent while a window is showing: once a second, over the one
/// DisplayUnits socket the display pump already owns. The list shows the newest copy
/// fetched, and each refresh asks for the next.
/// </summary>
public partial class SynapticA220Definition
{
    private BBS757DisplayForm? _pfdWindow, _navWindow, _engineWindow, _systemsWindow;
    private volatile JsonDocument? _stores;          // newest stores() answer; never disposed while readable
    private long _storesTicks;                       // when it arrived
    private int _storesFetchBusy;
    private volatile List<string> _casLines = new(); // newest CAS column, "Severity: text"

    /// <summary>The Alt+E window's alerts: the CAS store's messages, warnings first, whenever the
    /// store has been seen ([A220-36], the same list the CAS call-outs diff); the EICAS scrape's
    /// column while it is missing.</summary>
    private IReadOnlyList<string> CasAlertLines()
    {
        if (_casMonitor.HasData && LatestSystems?.cas != null)
        {
            var current = _casMonitor.Current;
            return current.Count == 0 ? new List<string>() : A220Systems.FormatCasWindow(current).Split('\n').ToList();
        }
        return _casLines;
    }

    /// <summary>Handles the four display keys. True when the key was one of them.</summary>
    private bool HandleDisplayWindowHotkey(HotkeyAction action, HotkeyManager hotkeyManager)
    {
        switch (action)
        {
            case HotkeyAction.ReadDisplayPFD:
                ShowDisplayWindow(ref _pfdWindow, "A220 PFD", "PFD", s => A220DisplayRows.Pfd(s), hotkeyManager);
                return true;
            case HotkeyAction.ReadDisplayND:
                ShowDisplayWindow(ref _navWindow, "A220 Navigation", "Navigation", s => A220DisplayRows.Navigation(s), hotkeyManager);
                return true;
            case HotkeyAction.ReadDisplayUpperECAM:
                ShowDisplayWindow(ref _engineWindow, "A220 Engine and Alerts", "Engine and alerts",
                    s => A220DisplayRows.Engine(s, CasAlertLines()), hotkeyManager);
                return true;
            case HotkeyAction.ReadDisplayLowerECAM:
                ShowDisplayWindow(ref _systemsWindow, "A220 Systems", "Systems", s => A220DisplayRows.Systems(s), hotkeyManager);
                return true;
            default:
                return false;
        }
    }

    private void ShowDisplayWindow(ref BBS757DisplayForm? window, string title, string listName,
        Func<JsonElement, List<string>> build, HotkeyManager hotkeyManager)
    {
        hotkeyManager.ExitOutputHotkeyMode();   // the window takes the keyboard
        EnsureDisplayPump();
        if (window is not { IsDisposed: false })
            window = new BBS757DisplayForm(title, listName, () => DisplayWindowRows(build));
        RequestStores();
        window.ShowForm();
    }

    /// <summary>The rows from the newest stores copy, and a request for the next one. A copy
    /// older than five seconds is not shown as current: the list says the link is down.</summary>
    private IReadOnlyList<string> DisplayWindowRows(Func<JsonElement, List<string>> build)
    {
        RequestStores();
        var doc = _stores;
        if (doc == null)
            return new[] { "Reading the aircraft displays…" };
        if (Environment.TickCount64 - Interlocked.Read(ref _storesTicks) > 5000)
            return new[] { "The display link is not answering — " + A220Afdx.DescribeTap(_afdxDiag) + "." };
        try
        {
            var root = doc.RootElement;
            if (!root.TryGetProperty("s", out var s)) return new[] { A220DisplayRows.NoData };
            return build(s);
        }
        catch (Exception) { return new[] { A220DisplayRows.NoData }; }
    }

    private void RequestStores()
    {
        if (Interlocked.Exchange(ref _storesFetchBusy, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var client = _displaysClient;
                if (client == null) return;
                string? raw = await client.CallAgentAsync("stores()");
                if (string.IsNullOrEmpty(raw)) return;
                var doc = JsonDocument.Parse(raw);
                if (!doc.RootElement.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True) return;
                _stores = doc;   // the old document is left to the collector: a reader may still hold it
                Interlocked.Exchange(ref _storesTicks, Environment.TickCount64);
            }
            catch { /* next refresh retries */ }
            finally { Interlocked.Exchange(ref _storesFetchBusy, 0); }
        });
    }

    // ---- Whole-route window (from the FMS window) ------------------------------

    private BBS757DisplayForm? _routeWindow;
    private volatile A220FlightPlan.Snapshot? _plan;
    private int _planFetchBusy;

    /// <summary>The FMS's own flight plan, read once from the aircraft's flight plan store.
    /// Null when the display link is down; check <c>Usable</c> before trusting it.</summary>
    internal async Task<A220FlightPlan.Snapshot?> ReadFlightPlanAsync()
    {
        var snap = A220FlightPlan.Parse(await DisplaysAgentCallAsync("plan()"));
        if (snap != null) _plan = snap;
        return snap;
    }

    /// <summary>Open the whole-route list: every leg of the plan the FMS is showing, in one
    /// list, refreshed while it is open. Nothing is spoken; the screen reader reads it.</summary>
    internal void ShowRouteWindow()
    {
        EnsureDisplayPump();
        if (_routeWindow is not { IsDisposed: false })
            _routeWindow = new BBS757DisplayForm("A220 Whole Route", "Route", RouteWindowRows);
        RequestPlan();
        _routeWindow.ShowForm();
    }

    private IReadOnlyList<string> RouteWindowRows()
    {
        RequestPlan();
        var snap = _plan;
        if (snap == null) return new[] { "Reading the flight plan…" };
        if (!snap.Usable) return new[] { "The flight plan is not available from the aircraft right now." };
        var (plan, name) = A220FlightPlan.Shown(snap);
        var rows = A220FlightPlan.RouteRows(plan, name);
        if (A220FlightPlan.ModificationSummary(snap.active, snap.modified) is { } mod) rows.Insert(1, mod + ".");
        return rows;
    }

    private void RequestPlan()
    {
        if (Interlocked.Exchange(ref _planFetchBusy, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var client = _displaysClient;
                if (client == null) return;
                // A failed read must not leave an old route on show as current.
                _plan = A220FlightPlan.Parse(await client.CallAgentAsync("plan()")) ?? new A220FlightPlan.Snapshot();
            }
            catch { _plan = new A220FlightPlan.Snapshot(); }
            finally { Interlocked.Exchange(ref _planFetchBusy, 0); }
        });
    }

    /// <summary>Aircraft-swap teardown (called from StopAllMotion): the windows hide on a
    /// user close, so they are ended here.</summary>
    private void DisposeDisplayWindows()
    {
        foreach (var w in new[] { _pfdWindow, _navWindow, _engineWindow, _systemsWindow, _routeWindow })
            try { w?.CloseForGood(); } catch { }
        _pfdWindow = _navWindow = _engineWindow = _systemsWindow = null;
        _routeWindow = null; _plan = null;
        _stores = null;
    }
}
