using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Navigation;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Forms;

/// <summary>
/// Landing Exit Planner form. Lets the pilot pick a runway exit taxiway before
/// touchdown; the LandingExitPlanner then auto-activates taxi guidance on touchdown.
///
/// The form pre-fills the airport and runway from the existing ILS destination selection
/// (from SimConnectManager) when one is set, otherwise from the loaded flight plan's arrival
/// (LandingExitPlannerPreset) — no duplicate UI for picking the destination airport/runway.
/// With neither, the pilot types an ICAO and picks a runway here.
///
/// Screen reader optimized: tab order follows ATC-like flow (airport → runway → exit).
/// </summary>
public class LandingExitForm : Form
{
    private readonly IAirportDataProvider _dataProvider;
    private readonly ScreenReaderAnnouncer _announcer;
    private readonly LandingExitPlanner _planner;
    private readonly SimConnectManager? _simConnectManager;

    /// <summary>
    /// The authoritative gate list, only ever used to NAME the parking nodes of the graph this
    /// form builds (see <see cref="Services.ParkingSpotSource"/>). This form itself never speaks
    /// a stand name — but the graph it builds does reach the pilot: it is handed to
    /// <see cref="LandingExitPlanner.SetExit"/>, which passes it to <c>LoadRoute</c> as
    /// <c>prebuiltGraph</c>, making it <c>TaxiGuidanceManager._graph</c> — and
    /// <c>DescribeCurrentLocation</c> PREFERS that graph over its own cache whenever the ICAO
    /// matches. So this build supplies the Where-Am-I stand names for the whole rollout and
    /// taxi-in, which is exactly when a blind pilot asks where they are.
    /// </summary>
    private readonly Services.GateDataSource? _gateSource;

    private readonly string? _presetIcao;
    // A runway DESIGNATOR, not a Runway row: a flight plan names its arrival runway as text, and
    // PresetRunwayIndex matches it against the loaded rows by normalised designator.
    private readonly string? _presetRunwayId;

    /// <summary>
    /// Wraps a Runway so each combo item's ToString returns just the runway
    /// ID for the screen reader to read on focus. Avoids configuring
    /// DisplayMember on the combo (which only supports a single static
    /// property name and conflicts with custom item types).
    /// </summary>
    private sealed class RunwayChoice
    {
        public Runway Runway { get; }
        public RunwayChoice(Runway r) { Runway = r; }
        public override string ToString() => Runway.RunwayID;
    }

    private Label lblAirport = null!;
    private TextBox txtAirport = null!;
    private Label lblRunway = null!;
    private ComboBox cmbRunway = null!;
    private Label lblExit = null!;
    private ComboBox cmbExit = null!;
    private CheckBox chkLahso = null!;
    // The landing runway the LAHSO list was last built for: a pick survives a rebuild only for it.
    private string? _lahsoListRunwayId;
    private ComboBox cmbLahsoRunway = null!;

    /// <summary>Combo wrapper: a computed LAHSO hold with a speakable label.</summary>
    private sealed class LahsoChoice
    {
        public Navigation.LahsoHold Hold { get; }
        public LahsoChoice(Navigation.LahsoHold h) { Hold = h; }
        public override string ToString() =>
            $"Runway {Hold.CrossingRunwayId} — hold point {Services.DistanceFormatter.FromFeet(Hold.StopFromThresholdFeet, round: false)} from threshold (estimated)";
    }
    private Button btnPlan = null!;
    private Button btnClear = null!;
    private Label lblStatus = null!;

    private string _currentIcao = "";
    private TaxiGraph? _graph;
    private List<Runway> _runways = new();
    // Every runway end at the loaded airport, closed ones included — the list the graph was built
    // from. Handed to the planner so touchdown can tell which runway it landed on without a
    // database query.
    private List<Runway> _allRunways = new();
    private List<LandingExit> _exits = new();
    // What the pilot reads and picks from: _exits with same-turnoff duplicates collapsed
    // (LandingExitDisplayList). _exits stays the full list — every resolution below reads
    // the siblings, exactly as the rollout does.
    private List<LandingExit> _shownExits = new();

    // The augmentation decorator, when the app wired one up (null when the feature is
    // off or the provider isn't decorated — tests pass a bare provider). Held typed so
    // the load path can AWAIT its fetch and so a late fetch can refresh the exit list.
    private readonly Services.TaxiAugment.AugmentingAirportDataProvider? _augProvider;
    private Action<string>? _augUpdatedHandler;
    // Re-entrancy latch for the late-augmentation refresh: the fetch can raise
    // AirportDataUpdated more than once (one per source) and each refresh awaits a
    // graph build, so two pushes could otherwise interleave two builds onto _graph.
    private bool _refreshingAfterAugment;
    // An update that came while a graph was being built from the data before it: built again right after. The
    // scenery's taxiways can land seconds after the names, and nothing else would ask for them again.
    private bool _refreshAgain;

    // The airport load in flight and the ICAO it is loading (see LoadAirportAsync).
    private System.Threading.Tasks.Task? _loadTask;
    private string _loadTaskIcao = "";

    public LandingExitForm(
        IAirportDataProvider dataProvider,
        ScreenReaderAnnouncer announcer,
        LandingExitPlanner planner,
        string? presetIcao,
        string? presetRunwayId,
        SimConnectManager? simConnectManager = null,
        Services.GateDataSource? gateSource = null)
    {
        _dataProvider = dataProvider;
        _announcer = announcer;
        _planner = planner;
        _simConnectManager = simConnectManager;
        _gateSource = gateSource;
        _presetIcao = presetIcao;
        _presetRunwayId = presetRunwayId;
        _augProvider = dataProvider as Services.TaxiAugment.AugmentingAirportDataProvider;
        InitializeFormControls();

        // A fetch slower than the bounded wait in LoadAirportAsync still lands eventually.
        // Without this the exit list would stay on the navdata-only reading for the whole
        // life of the form (LoadAirportAsync early-returns on the same ICAO once _graph is
        // built), which at an airport whose navdata names nothing — LSZH names 0 of 1407
        // taxi segments — is the difference between 0-2 exits per runway and 3-9.
        if (_augProvider != null)
        {
            _augUpdatedHandler = OnAirportDataUpdated;
            _augProvider.AirportDataUpdated += _augUpdatedHandler;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && _augProvider != null && _augUpdatedHandler != null)
        {
            _augProvider.AirportDataUpdated -= _augUpdatedHandler;
            _augUpdatedHandler = null;
        }
        base.Dispose(disposing);
    }

    private void InitializeFormControls()
    {
        this.Text = "Landing Exit Planner";
        this.Size = new System.Drawing.Size(460, 410);
        this.StartPosition = FormStartPosition.CenterParent;
        this.FormBorderStyle = FormBorderStyle.FixedDialog;
        this.MaximizeBox = false;
        this.MinimizeBox = false;
        this.KeyPreview = true;
        this.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) this.Close(); };

        int y = 15, labelX = 15, controlX = 15, controlWidth = 410;

        lblAirport = new Label
        {
            Text = "&Airport ICAO:",
            Location = new System.Drawing.Point(labelX, y),
            AutoSize = true,
            AccessibleName = "Airport ICAO Label"
        };
        y += 20;
        txtAirport = new TextBox
        {
            Location = new System.Drawing.Point(controlX, y),
            Width = controlWidth,
            CharacterCasing = CharacterCasing.Upper,
            AccessibleName = "Airport ICAO",
            AccessibleDescription = "ICAO of the destination airport. Pre-filled from your ILS destination or flight plan if set."
        };
        txtAirport.Leave += (s, e) => LoadAirport(txtAirport.Text.Trim());
        y += 30;

        lblRunway = new Label
        {
            Text = "&Runway:",
            Location = new System.Drawing.Point(labelX, y),
            AutoSize = true,
            AccessibleName = "Runway Label"
        };
        y += 20;
        cmbRunway = new ComboBox
        {
            Location = new System.Drawing.Point(controlX, y),
            Width = controlWidth,
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Runway",
            AccessibleDescription = "Landing runway. Pre-filled from your ILS destination or flight plan if set."
        };
        cmbRunway.SelectedIndexChanged += (s, e) => RepopulateExits();
        y += 30;

        lblExit = new Label
        {
            Text = "&Exit taxiway:",
            Location = new System.Drawing.Point(labelX, y),
            AutoSize = true,
            AccessibleName = "Exit taxiway Label"
        };
        y += 20;
        cmbExit = new ComboBox
        {
            Location = new System.Drawing.Point(controlX, y),
            Width = controlWidth,
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Exit taxiway",
            AccessibleDescription = "Exit taxiway from the runway, sorted by distance from landing threshold. High-speed exits are marked."
        };
        y += 35;

        // LAHSO — land and hold short of a crossing runway (YMML's signature
        // procedure; VATSIM gap analysis 2026-08-31, P5). Opt-in per plan: when
        // checked, rollout guidance adds hold-point countdown callouts, and exits
        // beyond the hold point are refused at Plan time.
        chkLahso = new CheckBox
        {
            Text = "Land and hold short (LA&HSO) of:",
            Location = new System.Drawing.Point(labelX, y),
            AutoSize = true,
            AccessibleName = "Land and hold short, LAHSO",
            AccessibleDescription = "When checked, plan a land-and-hold-short operation: rollout guidance counts down to an estimated hold point short of the crossing runway selected below, and the exit must be before that point."
        };
        chkLahso.CheckedChanged += (s, e) => cmbLahsoRunway.Enabled = chkLahso.Checked;
        y += 25;
        cmbLahsoRunway = new ComboBox
        {
            Location = new System.Drawing.Point(controlX, y),
            Width = controlWidth,
            DropDownStyle = ComboBoxStyle.DropDownList,
            Enabled = false,
            AccessibleName = "LAHSO crossing runway",
            AccessibleDescription = "The crossing runway to hold short of, with the estimated hold point distance from the landing threshold. Only runways that actually cross the selected landing runway are listed."
        };
        y += 35;

        btnPlan = new Button
        {
            Text = "&Plan Exit",
            Location = new System.Drawing.Point(controlX, y),
            Width = 180,
            Height = 30,
            AccessibleName = "Plan Exit",
            AccessibleDescription = "Save the selected exit. Guidance will auto-activate on touchdown."
        };
        btnPlan.Click += OnPlanClicked;

        btnClear = new Button
        {
            Text = "&Clear Plan",
            Location = new System.Drawing.Point(controlX + 190, y),
            Width = 180,
            Height = 30,
            AccessibleName = "Clear Plan",
            AccessibleDescription = "Clear any active landing exit plan."
        };
        btnClear.Click += (s, e) => { _planner.Clear(); lblStatus.Text = "Plan cleared."; };
        y += 40;

        lblStatus = new Label
        {
            Text = "",
            Location = new System.Drawing.Point(labelX, y),
            Width = controlWidth,
            Height = 60,
            AccessibleName = "Status"
        };

        this.Controls.Add(lblAirport);
        this.Controls.Add(txtAirport);
        this.Controls.Add(lblRunway);
        this.Controls.Add(cmbRunway);
        this.Controls.Add(lblExit);
        this.Controls.Add(cmbExit);
        this.Controls.Add(chkLahso);
        this.Controls.Add(cmbLahsoRunway);
        this.Controls.Add(btnPlan);
        this.Controls.Add(btnClear);
        this.Controls.Add(lblStatus);

        int t = 0;
        txtAirport.TabIndex = t++;
        cmbRunway.TabIndex = t++;
        cmbExit.TabIndex = t++;
        chkLahso.TabIndex = t++;
        cmbLahsoRunway.TabIndex = t++;
        btnPlan.TabIndex = t++;
        btnClear.TabIndex = t++;

        this.Load += async (s, e) =>
        {
            // async void event handler: wrap body in try/catch so no exception
            // escapes to the UI message pump. If the preset load fails, show the
            // reason in the status label and leave the form usable (user can type
            // another ICAO).
            try
            {
                this.BringToFront();
                this.Activate();

                if (!string.IsNullOrEmpty(_presetIcao))
                {
                    txtAirport.Text = _presetIcao.ToUpperInvariant();
                    // The load selects the preset runway itself (PresetRunwayIndex), so a second
                    // load of this airport can never put row 0 back over it.
                    await LoadAirportAsync(_presetIcao);
                }
                if (!IsDisposed && !Disposing)
                    txtAirport.Focus();
            }
            catch (Exception ex)
            {
                if (!IsDisposed && !Disposing)
                {
                    lblStatus.Text = $"Error: {ex.Message}";
                    btnPlan.Enabled = true;
                }
            }
        };
    }

    // async void event-handler entry points: must not let exceptions escape to the
    // UI message pump (would crash the app). Every async-void path goes through
    // this wrapper so a bad DB query or a cancelled await can't kill the process.
    private async void LoadAirport(string icao)
    {
        try
        {
            await LoadAirportAsync(icao);
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing)
            {
                lblStatus.Text = $"Error loading {icao}: {ex.Message}";
                btnPlan.Enabled = true;
            }
        }
    }

    /// <summary>
    /// Loads <paramref name="icao"/>, or joins the load of that same airport already in flight. Two
    /// loads of one airport both pass LoadAirportCoreAsync's still-current checks — the preset load
    /// from Load and a txtAirport.Leave during its awaits of up to 8 s — so both appended their
    /// runways to the combo and the later one's row-0 selection could land over the preset
    /// (PR #236 review). A different airport still supersedes the load in flight.
    /// </summary>
    private System.Threading.Tasks.Task LoadAirportAsync(string icao)
    {
        string key = icao.Trim();
        if (_loadTask is { IsCompleted: false }
            && key.Equals(_loadTaskIcao, StringComparison.OrdinalIgnoreCase))
            return _loadTask;

        var task = LoadAirportCoreAsync(icao);
        _loadTask = task;
        _loadTaskIcao = key;
        return task;
    }

    private async System.Threading.Tasks.Task LoadAirportCoreAsync(string icao)
    {
        if (string.IsNullOrWhiteSpace(icao)) return;
        if (IsDisposed || Disposing) return;
        if (icao.Equals(_currentIcao, StringComparison.OrdinalIgnoreCase) && _graph != null) return;

        _currentIcao = icao.ToUpperInvariant();
        // Drop the old graph up front: every exit below (airport absent, no taxi data,
        // a superseded load) must leave NO graph standing rather than the previous
        // airport's under the new ICAO.
        _graph = null;
        _allRunways = new();
        cmbRunway.Items.Clear();
        cmbExit.Items.Clear();
        _exits.Clear();
        _shownExits.Clear();

        if (!_dataProvider.AirportExists(icao))
        {
            lblStatus.Text = $"Airport {icao} not found in database.";
            return;
        }

        // Fetch online taxiway-name augmentation BEFORE building the graph, exactly as
        // TaxiAssistForm does. GetLandingExits only ever returns a node whose edges carry a
        // taxiway NAME, so an airport whose navdata names nothing yields almost no exits until
        // the merge has landed (LSZH: 0 of 1407 segments named → 0-2 exits per runway raw,
        // 3-9 once merged). MainForm's prefetch is fire-and-forget and only runs for an ILS
        // destination that hasn't been prefetched this session, so a typed ICAO reached here
        // with nothing fetched at all — and the graph never rebuilds for the same airport
        // (early return above), so the pilot saw the navdata-only list for the whole session
        // of the form.
        if (_augProvider != null && _augProvider.Enabled)
        {
            lblStatus.Text = $"{icao}: fetching taxiway names…";
            // BOUND the wait, same reasoning as TaxiAssistForm: a cache hit returns instantly,
            // and a slow Overpass mirror must never hold the planner shut. If the fetch hasn't
            // landed we build from navdata now; the shared in-flight task keeps running and
            // OnAirportDataUpdated refreshes the list when it does.
            const int prefetchWaitMs = 8000;
            try
            {
                var prefetch = _augProvider.PrefetchAsync(icao);
                await System.Threading.Tasks.Task.WhenAny(
                    prefetch, System.Threading.Tasks.Task.Delay(prefetchWaitMs));
            }
            catch { /* offline / fetch failed — fall back to navdata names */ }

            if (IsDisposed || Disposing) return;
            // The pilot can retype during a wait this long (a cache hit for the second
            // airport finishes first), so anything below would populate THIS airport's
            // data under the newer ICAO — same re-check RefreshAfterAugmentation makes.
            if (!icao.Equals(_currentIcao, StringComparison.OrdinalIgnoreCase)) return;
        }

        lblStatus.Text = $"{icao}: building taxi graph…";
        btnPlan.Enabled = false;
        Navigation.TaxiGraph? builtGraph = null;
        List<Runway> allRunways = new();
        bool noTaxiData = false;
        try
        {
            // EVERYTHING the build needs is gathered on the background thread, not just the build
            // (PR #238 deferred finding §8a). GetNamedSpots alone is a directory listing, a JSON
            // read, a navdata query, the stand-name overlay and a re-augment; GetRunways is a
            // 30-column SELECT with three JOINs and two correlated ILS subqueries plus a lazy
            // orphan-ILS lookup. All of it used to run INLINE ON THE UI THREAD, with only
            // TaxiGraph.Build off-thread, while a screen-reader user was arrowing the exit combo.
            // Safe to move because GateDataSource's per-ICAO caches are now concurrent — that was
            // the prerequisite this finding named, and the reason the work sat here.
            _refreshAgain = false;                       // everything told so far is read below
            var built = await System.Threading.Tasks.Task.Run(() =>
            {
                var paths = _dataProvider.GetTaxiPaths(icao);
                if (paths.Count == 0) return (Graph: (Navigation.TaxiGraph?)null, Runways: new List<Runway>());
                var parking = Services.ParkingSpotSource.GetNamedSpots(_dataProvider, _gateSource, icao);
                var starts = _dataProvider.GetRunwayStarts(icao);
                // Runways passed so Build can repair laterally-bogus start rows
                // (SnapStartToRunwayCenterline) — the exit planner's runway geometry must
                // agree with every other graph in the app.
                var runways = _dataProvider.GetRunways(icao);
                return (Graph: (Navigation.TaxiGraph?)TaxiGraph.Build(paths, parking, starts, runways),
                        Runways: runways);
            });
            builtGraph = built.Graph;
            allRunways = built.Runways;
            noTaxiData = built.Graph == null;
        }
        finally
        {
            // Do NOT touch UI controls if the form was closed during the await —
            // BuildAsync can take 200–500 ms at large airports and the user may
            // have hit Escape / X in the meantime. Accessing disposed controls
            // throws ObjectDisposedException on the UI thread.
            if (!IsDisposed && !Disposing)
                btnPlan.Enabled = true;
        }

        // Re-check disposed state after the await before touching any controls, and that
        // this load is still the current one — a superseded load must not append its
        // runways to the newer airport's combo or hand it a mismatched graph.
        if (IsDisposed || Disposing) return;
        if (!icao.Equals(_currentIcao, StringComparison.OrdinalIgnoreCase)) return;

        if (noTaxiData || builtGraph == null)
        {
            lblStatus.Text = $"No taxi data for {icao}.";
            return;
        }

        _graph = builtGraph;
        _allRunways = allRunways;

        // Only exclude closed runways. IsLanding=false just means no published
        // instrument approach in the navdata — ATC can still assign the runway
        // for landing (as at EIDW 10R), so let the pilot pick any open direction.
        _runways = allRunways
            .Where(r => !r.IsClosed)
            .ToList();

        // Wrap each Runway so the combo's ToString returns just the runway ID.
        foreach (var rwy in _runways)
            cmbRunway.Items.Add(new RunwayChoice(rwy));

        lblStatus.Text = $"{icao}: {_runways.Count} runway directions loaded.";

        SelectPresetRunway(icao);
        if (_refreshAgain) RefreshAfterAugmentation(icao);
    }

    /// <summary>
    /// Selects the runway row a load opens on: the preset runway when <paramref name="icao"/> is the
    /// preset airport and a row matches it, otherwise the first row as before. Here rather than in
    /// the Load handler so it also applies when the pilot retypes the preset airport.
    ///
    /// <para>When the preset runway is NOT in the list, the pilot is told. Falling back to the first
    /// runway silently is the very default issue #234 grew from, and the runway box now advertises
    /// itself as pre-filled — so a pilot who plans an exit against what they see has every reason to
    /// think it came from their flight plan.</para>
    /// </summary>
    private void SelectPresetRunway(string icao)
    {
        bool presetAirport = !string.IsNullOrEmpty(_presetRunwayId)
            && string.Equals(icao.Trim(), _presetIcao, StringComparison.OrdinalIgnoreCase);

        var ids = _runways.Select(r => r.RunwayID).ToList();
        var selection = LandingExitPlannerPreset.SelectRunway(
            ids, presetAirport ? _presetRunwayId : null);

        if (selection.Index >= 0 && selection.Index < cmbRunway.Items.Count)
            cmbRunway.SelectedIndex = selection.Index;

        if (selection.Notice != null)
        {
            lblStatus.Text = selection.Notice;
            _announcer.Announce(selection.Notice);
        }
    }

    /// <param name="announce">
    /// False when the caller composes its own announcement (the late-augmentation refresh
    /// says WHY the list changed; a bare "9 exit options" arriving unprompted would not).
    /// </param>
    private void RepopulateExits(bool announce = true)
    {
        cmbExit.Items.Clear();
        _exits.Clear();
        _shownExits.Clear();

        if (_graph == null) return;
        if (cmbRunway.SelectedItem is not RunwayChoice choice) return;
        Runway rwy = choice.Runway;

        _exits = _graph.GetLandingExits(rwy);

        if (_exits.Count == 0)
        {
            // Blind users cannot see lblStatus — announce aloud so they know
            // the empty exit list is a data reality (runway lacks hold-short /
            // ILS hold-short nodes in the user's DB) and NOT a UI bug. Common
            // at newer / renumbered runways when the user's navdatareader DB
            // is older than the sim's scenery.
            string msg = $"No usable exits found on runway {rwy.RunwayID} in the database. Try another runway or update your navdata.";
            lblStatus.Text = msg;
            if (announce) _announcer.Announce(msg);
            return;
        }

        // Flag exits the rollout handoff would not be able to get clear of the runway.
        // Same resolution the handoff runs (LandingExitDestination), so the pre-flight
        // warning and the in-flight behaviour cannot disagree. At a few airports the
        // navdata maps no taxiway past the junction at all — better to learn that while
        // choosing than at 60 knots on the rollout.
        // Through the one owner (LandingExitVacateScreen) so this and the touchdown re-plan, which
        // now applies the same preference, cannot drift apart on what "gets clear" means. It also
        // marks the "(sharp turn back)" exits.
        Navigation.LandingExitVacateScreen.Mark(_graph, _exits, rwy);
        // A turn pad at the runway end reads "(backtrack required)", not as a data fault —
        // the same rule the rollout uses to guide that backtrack (LandingExitBacktrack).
        Navigation.LandingExitBacktrack.Mark(_graph, rwy, _exits);
        // One row per turnoff for DISPLAY only (LandingExitDisplayList) — the rollout still
        // reads every sibling in _exits.
        _shownExits = Navigation.LandingExitDisplayList.Collapse(_exits);
        int unusable = _shownExits.Count(e => !e.VacatesRunway && !e.NeedsBacktrack);

        foreach (var exit in _shownExits)
            cmbExit.Items.Add(exit);

        // Never a turnaround (Navigation.LandingExitDefault), then the old "gets clear" preference.
        cmbExit.SelectedIndex = Math.Max(0, Navigation.LandingExitDefault.Index(_shownExits));

        // LAHSO candidates: every runway direction whose centerline actually
        // crosses this landing runway's pavement. Both directions of a crossing
        // strip are listed (ATC names either designator). No crossings → the
        // whole LAHSO block is disabled for this runway.
        //
        // The pilot's crossing-runway pick survives a rebuild that still lists it (the online name
        // refresh, same runway). When it is gone (a different landing runway), LAHSO is UNTICKED rather
        // than left ticked on item 0, a runway the pilot never chose and never heard selected; Plan would
        // otherwise arm it or refuse the exit against it (PR #324 review).
        // Same LANDING runway too: the reciprocal or a parallel can cross the same runway at a different
        // hold point, which the pilot never heard (PR #324 re-review).
        string? pickedLahso = string.Equals(_lahsoListRunwayId, rwy.RunwayID, StringComparison.OrdinalIgnoreCase)
            ? (cmbLahsoRunway.SelectedItem as LahsoChoice)?.Hold.CrossingRunwayId
            : null;
        _lahsoListRunwayId = rwy.RunwayID;
        cmbLahsoRunway.Items.Clear();
        foreach (var other in _runways)
        {
            var hold = Navigation.LahsoHold.Compute(rwy, other);
            if (hold != null)
                cmbLahsoRunway.Items.Add(new LahsoChoice(hold));
        }
        if (cmbLahsoRunway.Items.Count > 0)
        {
            int keep = pickedLahso == null ? -1 : cmbLahsoRunway.Items.Cast<LahsoChoice>().ToList()
                .FindIndex(c => string.Equals(c.Hold.CrossingRunwayId, pickedLahso, StringComparison.OrdinalIgnoreCase));
            if (keep < 0) chkLahso.Checked = false;
            cmbLahsoRunway.SelectedIndex = Math.Max(0, keep);
            chkLahso.Enabled = true;
        }
        else
        {
            chkLahso.Checked = false;
            chkLahso.Enabled = false;
        }

        string warnSuffix = unusable > 0
            ? $" {unusable} of them ha{(unusable == 1 ? "s" : "ve")} no taxiway mapped clear of the runway."
            : "";
        lblStatus.Text = $"{_shownExits.Count} exit(s) on runway {rwy.RunwayID}.{warnSuffix}";

        if (announce)
            _announcer.Announce(
                $"{_shownExits.Count} exit option{(_shownExits.Count == 1 ? "" : "s")} for runway {rwy.RunwayID}.{warnSuffix}");
    }

    /// <summary>
    /// Raised by the augmentation decorator on a background thread when an online fetch for
    /// an airport completes. Marshals to the UI thread; ignores every airport but the one on
    /// screen.
    /// </summary>
    private void OnAirportDataUpdated(string icao)
    {
        if (string.IsNullOrEmpty(icao)) return;
        if (!icao.Equals(_currentIcao, StringComparison.OrdinalIgnoreCase)) return;
        SafeBeginInvoke(() => RefreshAfterAugmentation(icao));
    }

    // ObjectDisposedException derives from InvalidOperationException, so one catch covers both.
    // The bare IsHandleCreated check alone races a concurrent handle-destroy (the pilot closing
    // the planner while the fetch lands); without the guard the throw would be unobserved on the
    // marshalling thread.
    private void SafeBeginInvoke(Action action)
    {
        try { if (IsHandleCreated) BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    /// <summary>
    /// Rebuilds the graph and the exit list after a late augmentation fetch. Keeps the pilot's
    /// current exit selection by NAME when that taxiway survives, and speaks only when the
    /// option count actually changed — a silent list that grew is the failure this fixes, but
    /// an unprompted recital of an unchanged list is noise.
    /// </summary>
    private async void RefreshAfterAugmentation(string icao)
    {
        try
        {
            if (IsDisposed || Disposing) return;
            if (!icao.Equals(_currentIcao, StringComparison.OrdinalIgnoreCase)) return;
            if (_graph == null || _refreshingAfterAugment)
            {
                _refreshAgain = true;                 // the load, or the refresh under way, comes back to it
                return;
            }
            _refreshAgain = false;
            _refreshingAfterAugment = true;
            try
            {
                // Same inputs as the first load: the app-wide stand names through the one naming
                // seam (this graph becomes taxi guidance's when a plan activates, and a stand has ONE
                // name) and the runway table, so start rows are repaired and runway shapes carry the
                // real pavement. _allRunways is set and cleared with _graph, so it is live here.
                //
                // All of it on the background thread, not just the build — see the load path, and
                // PR #238 deferred finding §8a. This refresh fires from an online fetch completing,
                // i.e. while the pilot is already in the dialog arrowing the exit combo, which is
                // the worst moment to block the message pump.
                var runwaysSnapshot = _allRunways;
                var rebuilt = await System.Threading.Tasks.Task.Run(() =>
                {
                    var paths = _dataProvider.GetTaxiPaths(icao);
                    if (paths.Count == 0) return null;
                    var parking = Services.ParkingSpotSource.GetNamedSpots(_dataProvider, _gateSource, icao);
                    var starts = _dataProvider.GetRunwayStarts(icao);
                    return TaxiGraph.Build(paths, parking, starts, runwaysSnapshot);
                });
                if (rebuilt == null) return;

                // The form can be closed, or the pilot can have typed another ICAO, during the
                // build — re-check both before touching _graph or any control.
                if (IsDisposed || Disposing) return;
                if (!icao.Equals(_currentIcao, StringComparison.OrdinalIgnoreCase)) return;

                _graph = rebuilt;

                int before = _shownExits.Count;
                var selected = cmbExit.SelectedItem as LandingExit;

                RepopulateExits(announce: false);

                // Restore the pilot's pick when it is still offered - by identity, not index, because the
                // merge can insert exits ahead of it (Navigation.LandingExitDefault.RestoreIndex). When it is
                // not, the planner stands on another exit, and says so.
                int idx = Navigation.LandingExitDefault.RestoreIndex(_shownExits, selected);
                if (idx >= 0) cmbExit.SelectedIndex = idx;
                string moved = Navigation.LandingExitDefault.DescribeMovedPick(selected, cmbExit.SelectedItem as LandingExit);

                string updated = _shownExits.Count != before && cmbRunway.SelectedItem is RunwayChoice choice
                    ? $"Taxiway names updated for {icao}. Now {_shownExits.Count} exit" +
                      $"{(_shownExits.Count == 1 ? "" : "s")} for runway {choice.Runway.RunwayID}."
                    : "";
                if (updated.Length + moved.Length > 0) _announcer.Announce($"{updated} {moved}".Trim());
            }
            finally
            {
                _refreshingAfterAugment = false;
                // The airport shown NOW: the pilot may have typed another one, and its load comes back to it itself
                // as long as its graph is not there.
                if (_refreshAgain && _graph != null && !IsDisposed && !Disposing) RefreshAfterAugmentation(_currentIcao);
            }
        }
        catch (Exception ex)
        {
            // async void: nothing may escape to the UI message pump.
            if (!IsDisposed && !Disposing)
                lblStatus.Text = $"Could not refresh exits for {icao}: {ex.Message}";
        }
    }

    private void OnPlanClicked(object? sender, EventArgs e)
    {
        if (_graph == null)
        {
            _announcer.Announce("No airport loaded. Enter an ICAO first.");
            return;
        }
        if (cmbRunway.SelectedItem is not RunwayChoice choice)
        {
            _announcer.Announce("Select a runway.");
            return;
        }
        Runway rwy = choice.Runway;
        if (cmbExit.SelectedItem is not LandingExit exit)
        {
            _announcer.Announce("Select an exit.");
            return;
        }

        // Pass the actual current air/ground state. _simConnectManager may be
        // null in tests; default to airborne in that case (matches the typical
        // flow — pilot plans an exit during descent). LastKnownOnGround stays
        // null until the first SIM_ON_GROUND sample arrives, in which case
        // also default to airborne (better to arm and let the GS≥40 kt floor
        // reject false touchdowns than to fail to arm at all).
        bool currentlyAirborne = _simConnectManager?.LastKnownOnGround != true;

        // LAHSO: the exit must sit clearly BEFORE the hold point, or following
        // the exit guidance would roll the pilot toward the protected crossing
        // runway. Refuse out loud rather than plan a contradiction.
        Navigation.LahsoHold? lahso = null;
        if (chkLahso.Checked)
        {
            if (cmbLahsoRunway.SelectedItem is not LahsoChoice lc)
            {
                _announcer.Announce("Select the LAHSO crossing runway, or uncheck land and hold short.");
                return;
            }
            lahso = lc.Hold;
            const double LAHSO_EXIT_MARGIN_FT = 100.0;
            if (exit.DistanceFromThresholdFeet > lahso.StopFromThresholdFeet - LAHSO_EXIT_MARGIN_FT)
            {
                _announcer.Announce(
                    $"Exit {exit.TaxiwayName} is at {Services.DistanceFormatter.FromFeet(exit.DistanceFromThresholdFeet)}, " +
                    $"beyond the LAHSO hold point at {Services.DistanceFormatter.FromFeet(lahso.StopFromThresholdFeet)}. " +
                    "Pick an earlier exit or uncheck land and hold short.");
                return;
            }
        }

        _planner.SetExit(_dataProvider, _currentIcao, rwy, exit, _graph, _allRunways, currentlyAirborne, lahso);
        lblStatus.Text = $"Plan set: {exit}" + (lahso != null ? $" — LAHSO short of runway {lahso.CrossingRunwayId}" : "");
        this.Close();
    }
}
