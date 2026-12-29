using System.Collections.Concurrent;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Database.Models;
using MSFSBlindAssist.Forms;
using MSFSBlindAssist.Forms.FenixA320;
using MSFSBlindAssist.Forms.PMDG737;
using MSFSBlindAssist.Forms.PMDG777;
using MSFSBlindAssist.Forms.HS787;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.Patching;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist;

public partial class MainForm
{
    /// <summary>
    /// Re-arms the calc-path bridge probe: this timer's own attempt state AND the manager's latched
    /// verdict, which is per CONNECTION and therefore outlives an aircraft.
    ///
    /// ONE owner, called from both places a fresh verdict is owed — this timer (reconnect, first
    /// detection) and <see cref="SwitchAircraft"/> (a mid-session profile change from the Aircraft
    /// menu, which never disconnects). Split across the two, they drifted: only the timer path
    /// existed, so a session that began on a profile registering no probe target — the PMDG 737/777,
    /// HS787 or iFly — concluded UNVERIFIED and silently, and that verdict then stood for an
    /// MD-11 selected afterwards. Every MD-11 write was refused "unavailable" for the rest of the
    /// connection with a perfectly healthy calc path, and no warning was ever spoken because the
    /// conclusion had been reached on the previous profile. It also closes the older, quieter half
    /// of the same bug: a PMDG → FBW switch left a stale conclusion that dropped SetLVar to the
    /// unreliable data-def write and dotted events to the legacy transport, with nothing said.
    ///
    /// ⚠️ A verdict of VERIFIED is KEPT, and only a negative one is cleared. What the probe
    /// establishes is that the MobiFlight WASM executes an RPN write and it lands
    /// (<c>L:MSFSBA_BRIDGE_PROBE</c> through <c>MF.SimVars.Set</c>) — a property of the MODULE and
    /// the connection, which an aircraft switch does not touch; the aircraft supplies only the
    /// data-def registration the read-back uses, which matters for REACHING a verdict, not for
    /// whether writes land once one is reached. Clearing a positive verdict as well cost a
    /// guaranteed degraded window on every Aircraft-menu switch and bought nothing: for at least
    /// two probe ticks (the timer is 1500 ms and the read-back lags its write by one round)
    /// <c>CalcPathVerified</c> was false, so every FBW <c>SetLVar</c> fell back to the data-def
    /// write [A320-7] calls unreliable for FBW L:vars — overhead switches revert silently — and
    /// every dotted A32NX FCU event was queued instead of sent. With no WASM module installed the
    /// window is the probe's full 40 × 1500 ms ≈ 60 s, after which <c>FlushPendingCalcEvents</c>
    /// replays a minute of queued heading/altitude/speed sets at once and drops anything past the
    /// 64-entry cap. Nothing names a failure the positive clear prevents: a calc path that died
    /// mid-connection fails its writes whether or not the flag says so, and the probe does not
    /// re-run once it has concluded anyway.
    ///
    /// The reconnect caller is unaffected: <c>Disconnect()</c> already clears the verdict itself,
    /// so the guard below is a no-op there and a new connection is always judged afresh.
    /// </summary>
    private void ArmBridgeProbe()
    {
        // Already proven on this connection: leave it proven. Anything else — no verdict yet, or
        // concluded UNVERIFIED (which is what a profile registering no probe target reaches, and
        // silently) — is re-armed so the next aircraft is judged on its own evidence. The rule is
        // pure and pinned (CalcPathVerdict.ShouldRearmOnAircraftSwitch) so it can be reasoned about
        // without a manager.
        if (!CalcPathVerdict.ShouldRearmOnAircraftSwitch(simConnectManager?.CalcPathVerified == true)) return;

        _bridgeProbeAttempts = 0;
        _bridgeProbeAwaitingRead = false;
        _bridgeProbeRebound = false;
        simConnectManager?.ResetCalcPathProbe();
    }

    private void BridgeProbeTimer_Tick(object? sender, EventArgs e)
    {
        try
        {
            // Gate on FULL detection, not just the socket: a probe started while the
            // sim is still in the menu burns its attempts against an empty world
            // (calc writes no-op without an aircraft) and falsely logs "gave up" —
            // observed live 2026-06-12 (all 40 attempts spent before the A320 loaded).
            // Treating not-fully-connected like disconnected re-arms the probe on a reconnect and
            // on the first detection of a session. It does NOT cover a mid-session profile switch
            // from the Aircraft menu — IsFullyConnected only drops in Disconnect(), and a switch
            // never disconnects — so SwitchAircraft calls ArmBridgeProbe itself. It must: the
            // verdict is per CONNECTION, and a profile that does not register the probe concludes
            // UNVERIFIED (silently), which would otherwise stand for the aircraft switched to.
            if (simConnectManager == null || !simConnectManager.IsConnected || !simConnectManager.IsFullyConnected)
            {
                _bridgeProbeWasDisconnected = true;
                return;
            }
            if (_bridgeProbeWasDisconnected)
            {
                _bridgeProbeWasDisconnected = false;
                ArmBridgeProbe();   // fresh connection/aircraft (CalcPathVerified resets on teardown)
            }
            if (simConnectManager.CalcPathVerified || simConnectManager.CalcPathProbeConcluded) return;
            // Only an aircraft whose definition registers the probe target can ever verify —
            // the registration is the opt-in (the FBW defs, the Headwind A330 through the A320's
            // set, the TFDi MD-11, whose every control write is a calculator-path CEVENT, the
            // BlueBird 757, and the Fenix, whose knob steps are calculator writes).
            // Anything else concludes immediately and silently so dotted events route via the
            // legacy transport. GetVariables() is cached, so this is a dictionary lookup.
            if (currentAircraft?.GetVariables().ContainsKey("MSFSBA_BRIDGE_PROBE") != true)
            {
                simConnectManager.MarkCalcPathProbeConcluded();
                return;
            }

            if (_bridgeProbeAwaitingRead)
            {
                double cached = simConnectManager.GetCachedVariableValue("MSFSBA_BRIDGE_PROBE") ?? 0;
                // Accept the PREVIOUS nonce too — the read-back lags the write by one round, so
                // comparing against only the current one misses by exactly one every time and the
                // probe never converges. See SimConnect.BridgeProbe for the measurements.
                if (SimConnect.BridgeProbe.IsEcho(cached, _bridgeProbeNonce, _bridgeProbePrevNonce))
                {
                    simConnectManager.MarkCalcPathVerified(_bridgeProbeAttempts);
                    return;
                }
                // First mismatch: the probe L:var did not exist when the data
                // definitions were registered at connect, and a def bound to a
                // nonexistent L:var never delivers — re-bind it now that the
                // first write has created the var (live finding 2026-06-12:
                // writes held at the sim while our reads stayed empty).
                if (!_bridgeProbeRebound)
                {
                    _bridgeProbeRebound = true;
                    simConnectManager.RebindVariableDataDefinition("MSFSBA_BRIDGE_PROBE");
                }
                _bridgeProbePrevNonce = _bridgeProbeNonce;          // the lagging read may still echo this
                _bridgeProbeNonce = (_bridgeProbeNonce % 16384) + 1; // new nonce each retry
            }
            if (_bridgeProbeAttempts >= 40)
            {
                // All 40 writes have been issued and attempt 40's read-back (above) just
                // failed — give up: module absent or data-def read failing.
                simConnectManager.MarkCalcPathProbeConcluded(_bridgeProbeAttempts, aircraftNeedsCalcPath: true);
                return;
            }
            _bridgeProbeAttempts++;
            simConnectManager.ExecuteCalculatorCode($"{_bridgeProbeNonce} (>L:MSFSBA_BRIDGE_PROBE)");
            simConnectManager.RequestVariable("MSFSBA_BRIDGE_PROBE", forceUpdate: true);
            _bridgeProbeAwaitingRead = true;
        }
        catch { /* a probe fault must never disturb the app */ }
    }

    private IAircraftDefinition LoadAircraftFromCode(string aircraftCode)
    {
        return aircraftCode switch
        {
            "A320" => new FlyByWireA320Definition(),
            "FENIX_A320CEO" => new FenixA320Definition(),
            "PMDG_777" => new PMDG777Definition(),
            "FBW_A380" => new FlyByWireA380Definition(),
            "PMDG_737" => new PMDG737Definition(),
            "HS_787" => new HorizonSim787Definition(),
            "HW_A330" => new HeadwindA330Definition(),
            "IFLY_737MAX8" => new IFly737MAXDefinition(),
            "COWS_DA40NG" => new Aircraft.DA40.CowsDA40Definition(Aircraft.DA40.DA40Variant.NG),
            "COWS_DA40XLS" => new Aircraft.DA40.CowsDA40Definition(Aircraft.DA40.DA40Variant.XLS),
            "TFDI_MD11" => new TFDiMD11Definition(),
            IniBuildsA350Definition.Code => new IniBuildsA350Definition(),
            "BBS_757" => new BBS757Definition(),
            // Future aircraft will be added here
            _ => new FlyByWireA320Definition() // Default to A320
        };
    }

    private void OnSimulatorVersionDetected(object? sender, string version)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnSimulatorVersionDetected(sender, version)));
            return;
        }

        // Announce the detected simulator version
        announcer.Announce(version);
    }

    /// <summary>When AircraftLoaded last fired (Environment.TickCount64), or null if it never has.</summary>
    private long? _lastAircraftLoadedTick;

    /// <summary>An Aircraft-menu switch within this long of AircraftLoaded is treated as made during the
    /// load: the new definition's FCU callouts settle until the aircraft publishes. A judgement value,
    /// not a measurement — there is no captured timing for how long a manual switch can trail a load.
    /// The cost of picking it too wide: a switch made AFTER the aircraft has already published, but
    /// still inside the window, gets a settle it does not need and absorbs the pilot's own knob turns
    /// until the settle's SettleMaxDeliveries ceiling releases it.</summary>
    private const long AircraftLoadSettleWindowMs = 60_000;

    /// <summary>
    /// A flight or aircraft was loaded on a live connection. The definition's baseline-first
    /// announcers re-seed from the new situation rather than narrate it — the second job the
    /// old Connected-branch wipe used to do (an app connected at the menu, then a flight load),
    /// now on the earliest signal there is. SimConnect dispatches on the UI thread; the marshal
    /// is belt-and-braces.
    /// </summary>
    private void OnAircraftLoaded(object? sender, string file)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnAircraftLoaded(sender, file)));
            return;
        }
        _lastAircraftLoadedTick = Environment.TickCount64;
        currentAircraft?.OnSimContextReset();
        SwapDA40ProfileToMatch(file);
        RestartPmdg737DisplaysIfSimulatorChanged();
        RestartBbs757DisplaysIfSimulatorChanged();
        // The First Officer window outlives a flight load (only an aircraft switch disposes it):
        // the last flight's SimBrief plan and phase latches are dropped here, and so are the
        // universal automation's legs (a flight loaded in the air is no takeoff it watched).
        if (firstOfficerForm is { IsDisposed: false } foForm)
            foForm.OnFlightLoaded();
        ResetUniversalAutomation();
        ScheduleCurrentAirportWarmUp();
    }

    /// <summary>
    /// A DA40 profile follows the DA40 airframe the sim has loaded — see
    /// <see cref="Aircraft.DA40.DA40Airframe"/>. Called with the AircraftLoaded file path on an
    /// in-session change, and with the connect's title on the first connect (the connect
    /// pipeline runs once per connection, so it never reports a later change).
    /// </summary>
    private void SwapDA40ProfileToMatch(string? titleOrFile)
    {
        if (currentAircraft == null) return;
        string? target = Aircraft.DA40.DA40Airframe.SwapTarget(currentAircraft.AircraftCode, titleOrFile);
        if (target == null) return;
        Log.Debug("MainForm", $"DA40 profile {currentAircraft.AircraftCode} does not match '{titleOrFile}' - switching to {target}");
        SwitchAircraft(LoadAircraftFromCode(target));
    }

    /// <summary>How long after AircraftLoaded the aircraft's position is read for the warm-up: the
    /// event fires as the aircraft file loads, before the flight's own position has settled.</summary>
    private const int WarmUpAfterLoadMs = 10_000;
    private System.Windows.Forms.Timer? _warmUpAfterLoadTimer;

    /// <summary>Warms the airport the aircraft is at once a flight or aircraft load has settled; a
    /// second load inside the wait restarts it.</summary>
    private void ScheduleCurrentAirportWarmUp()
    {
        _warmUpAfterLoadTimer?.Stop();
        _warmUpAfterLoadTimer?.Dispose();
        _warmUpAfterLoadTimer = new System.Windows.Forms.Timer { Interval = WarmUpAfterLoadMs };
        _warmUpAfterLoadTimer.Tick += (_, _) =>
        {
            _warmUpAfterLoadTimer?.Stop();
            WarmCurrentAirport();
        };
        _warmUpAfterLoadTimer.Start();
    }

    /// <summary>
    /// Asks the simulator where the aircraft is and, on the ground, readies that airport
    /// (<see cref="MSFSBlindAssist.Services.AirportWarmUp.AtCurrentAirport"/>) — so the taxiway
    /// names, OSM buildings and scenery are in hand before the taxi form, Where Am I or Look Around
    /// asks. The position callback lands on the UI thread.
    /// </summary>
    private void WarmCurrentAirport()
    {
        var provider = airportDataProvider;
        if (provider == null || _airportWarmUp == null || !simConnectManager.IsConnected) return;
        simConnectManager.RequestAircraftPositionAsync(p =>
        {
            try
            {
                bool onGround = p.SimOnGround >= 0.5;
                string? icao = onGround ? MSFSBlindAssist.Services.CurrentAirport.Resolve(provider, p.Latitude, p.Longitude) : null;
                _airportWarmUp?.AtCurrentAirport(icao, onGround);
            }
            catch (Exception ex) { Log.Warn("Surroundings", $"current-airport warm-up failed: {ex.Message}"); }
        });
    }

    /// <summary>
    /// The connection is going down — every drop, not only one after a completed detection (the
    /// Disconnected status below is gated on that). The definition's baseline-first announcers
    /// are wiped on the way down so the reconnect's re-fire re-seeds them silently.
    /// </summary>
    private void OnConnectionLost(object? sender, EventArgs e)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnConnectionLost(sender, e)));
            return;
        }
        currentAircraft?.OnSimContextReset();
        currentAircraft?.OnVariableCacheCleared();
    }

    private void OnConnectionStatusChanged(object? sender, string status)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnConnectionStatusChanged(sender, status)));
            return;
        }

        statusLabel.Text = status;

        if (status.StartsWith("Connected to"))
        {
            // Before anything announces the profile: a DA40 profile on the other DA40 airframe
            // swaps to the right one here, so the pilot hears the profile that is flying.
            SwapDA40ProfileToMatch(status.Substring("Connected to".Length));

            // Start event batching timer for high-volume variable updates
            eventBatchTimer?.Start();
            Log.Debug("MainForm", "Event batching timer started");

            announcer.Announce(status);
            announcer.Announce($"{currentAircraft.AircraftName} Profile and panels active");

            // Start the Access GSX service alongside the main SimConnect
            // client. Safe to call repeatedly — it no-ops if already open.
            try { _gsxService?.Start(); }
            catch (Exception ex)
            {
                Log.Debug("MainForm", $"GsxService.Start failed: {ex.Message}");
            }

            // GSX's handler dialogs are watched for as long as the GSX service runs. Start()
            // does nothing when the loop already runs.
            _gsxDialogWatcher?.Start();

            // After SimConnect connects, if current aircraft is a PMDG type, initialize data manager.
            // Use IPMDGAircraft (not == "PMDG_777") so the 737 NG3 is initialized too.
            if (currentAircraft is IPMDGAircraft)
            {
                simConnectManager.InitializePMDG(currentAircraft);
                if (simConnectManager.PMDGDataManager != null)
                {
                    simConnectManager.PMDGDataManager.VariableChanged += OnPMDGVariableChanged;
                }
                // Dispose any existing PROG monitor — it holds a reference
                // to the previous data-manager instance (which is now
                // disposed if this is a reconnect, or never existed if
                // this is the first connect). EnsurePMDGProgPageMonitor
                // will recreate against the fresh data manager.
                if (pmdgProgPageMonitor != null)
                {
                    pmdgProgPageMonitor.Dispose();
                    pmdgProgPageMonitor = null;
                }
                EnsurePMDGProgPageMonitor();
            }
            else if (currentAircraft?.AircraftCode == "TFDI_MD11")
            {
                // The MD-11 is NOT an IPMDGAircraft, but it still reads a SimConnect client data
                // area — its MCDU text export. InitializePMDG is the shared client-data hook (it
                // registers the MD11MCDU manager); without this call the manager is never created
                // and all three CDUs stay blank. No PMDGDataManager/PROG-monitor wiring here —
                // those are PMDG-only and InitializePMDG leaves PMDGDataManager null for the MD-11.
                simConnectManager.InitializePMDG(currentAircraft);
            }

            // Notify the First Officer window so it can re-wire its data manager references
            if (firstOfficerForm is { IsDisposed: false } foForm)
                foForm.OnSimConnectChanged();

            // Automatically switch database if simulator version doesn't match
            CheckAndSwitchDatabase();

            // Request all current values when connected
            RequestAllCurrentValues();

            // The airport the aircraft is at, readied now rather than when first asked about.
            WarmCurrentAirport();

            // Start a grace period before enabling continuous variable announcements
            // This prevents initial ECAM messages and other variables from being announced
            // when connecting to a cold and dark aircraft. Also mute the announcer's
            // automatic paths so aircraft-specific ProcessSimVarUpdate branches (which
            // announce directly, bypassing simVarMonitor) stay silent on first detect —
            // e.g. the A380 altimeter setting. User hotkeys (AnnounceImmediate) still talk.
            // GATED TO THE A380: this extra announcer-level mute was added for the A380's
            // direct-announce branches; other aircraft keep their prior behaviour (the
            // simVarMonitor + ECAM grace below already applies to every aircraft).
            if (announcer != null && currentAircraft?.AircraftCode == "FBW_A380") announcer.Suppressed = true;
            System.Windows.Forms.Timer announcementGracePeriodTimer = new System.Windows.Forms.Timer();
            announcementGracePeriodTimer.Interval = 5000; // 5 second grace period
            announcementGracePeriodTimer.Tick += (s, e) =>
            {
                announcementGracePeriodTimer.Stop();
                announcementGracePeriodTimer.Dispose();
                if (announcer != null) announcer.Suppressed = false;
                simVarMonitor.EnableAnnouncements();
                simConnectManager.EnableECAMAnnouncements();
            };
            announcementGracePeriodTimer.Start();

            // Start nearest city announcement timer if enabled in settings
            StartNearestCityAnnouncementTimer();

            // Start weather auto-announcement timer
            _prevPrecipState = -1;
            _prevPrecipRate = -1;
            _prevInCloud = -1;
            _prevVisibility = -1;
            _prevVisLow = false;
            _prevAsPrecip = null;
            _iceAccretionTracker.Reset();
            // Same rationale as the ice reset: flight 1 can end in moderate turbulence;
            // without a reconnect re-baseline, flight 2's first calm poll would announce
            // a phantom "Smooth air" transition.
            activeSkyWeatherMonitor?.ResetTurbulenceTracker();
            _announcedSigmetKeys.Clear();
            _announcedPirepKeys.Clear();
            _sigmetKeysClearedAt = DateTime.UtcNow;
            _routeAdvisoryProximity.Reset();
            _emptyRouteFeedTicks = 0;
            _turnaroundDetector.Reset();
            surroundingsMonitor?.Reset();
            // The aircraft definition's OWN baselines. MainForm's trackers above are reset for
            // exactly this reason; the definition object also survives a reconnect, so its
            // baseline-first announcers need the same treatment (A380 altitude mode, both
            // airframes' armed-mode bitmasks).
            currentAircraft?.ResetAnnouncementBaselines();
            weatherAnnouncementTimer?.Start();
        }
        else if (status.Contains("Disconnected"))
        {
            // A disconnect voids any held call-out for the same reason it voids the pending
            // timers below: the flush is fed by the continuous batch stream, which has just
            // stopped, so nothing would consume the hold until the sim came back — and a
            // "Altitude armed" arriving after "Disconnected" describes an aircraft that is gone.
            currentAircraft?.CancelDeferredFlush();

            // Baseline-first trackers were wiped on the way down by OnConnectionLost (raised on
            // every drop, where this status is gated on a completed detection) — never on the
            // Connected branch above, which runs after the reconnect's first batch has already
            // re-fired every variable into the definition (IAircraftDefinition.OnSimContextReset;
            // the AircraftLoaded system event is its other caller).

            // Stop event batching timer and clear queue
            eventBatchTimer?.Stop();

            // Stop nearest city announcement timer
            nearestCityAnnouncementTimer?.Stop();

            // Stop weather auto-announcement timer
            weatherAnnouncementTimer?.Stop();

            // A disconnect voids any pending liftoff → Hand Fly handoff. The
            // fire-time gates would abort anyway (IsConnected check), but don't
            // leave a dead timer pending across a reconnect — and bump the
            // confirm token: a fresh-position confirm whose response was lost
            // to this disconnect leaks its one-shot handler, which would
            // otherwise fire on the NEXT flight's first position response and
            // bypass the debounce.
            _liftoffHandoffTimer?.Stop();
            _liftoffHandoffConfirmToken++;
            // The same for a pending go-around check (LandingExitGoAround).
            _goAroundTimer?.Stop();
            _goAroundConfirmToken++;

            // The flare assist's SIM_FRAME request died with the connection: silence
            // any tone still sounding on its last frame, and clear the latched
            // monitoring flag so the first slow sample after reconnect re-issues it.
            flareAssistManager?.OnConnectionLost();

            // Clear event queue and reset counters
            while (eventQueue.TryDequeue(out _)) { }
            queuedEventCount = 0;
            droppedEventCount = 0;
            Log.Debug("MainForm", "Event batching timer stopped, queue cleared");

            announcer.Announce(status);
            // Reset window title when disconnected
            this.Text = "MSFS Blind Assist";
            // Disable announcements when disconnected
            simVarMonitor.Reset();
            // The iFly keeps feeding over shared memory through a SimConnect drop — re-arm
            // the announce grace so its combo announcements resume instead of going silent
            // while the def's self-announced lights keep speaking (PR #163 review).
            if (currentAircraft is IFly737MAXDefinition) StartIFlyAnnouncementGrace();
            // Reset ECAM suppression flag for next connection
            simConnectManager.SuppressECAMAnnouncements = true;

            // Stop the GSX SimConnect client so we don't leak it across
            // reconnects. Start() will be called again on the next connect.
            try { _gsxService?.Stop(); }
            catch (Exception ex)
            {
                Log.Debug("MainForm", $"GsxService.Stop failed: {ex.Message}");
            }

            // With the simulator gone there is no dialog to answer: stop asking and put the
            // answer window away.
            StopGsxDialogWatcher();
        }
    }

    /// <summary>
    /// Called when SimConnect resolves the loaded aircraft's ICAO type designator.
    /// Looks up the aircraft's gsx.cfg geometry and feeds the preferred-door SIDE to the
    /// docking guidance manager (the "jetway on your left/right" cue). The longitudinal
    /// door offset is deliberately NOT plumbed anywhere — the stop math aligns the aircraft
    /// DATUM to the stop position (see the comment block in DockingGuidanceManager); the
    /// offset's only former consumer was a telemetry column.
    /// </summary>
    private void OnAircraftIcaoTypeDetected(object? sender, string icaoType)
    {
        // Run on a background thread so neither the UI thread nor the SimConnect
        // thread is blocked by the GsxAirplaneProfile disk scan (~12 s on first call).
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var geom = _gsxAirplaneProfile.GetGeometry(icaoType);
                bool shouldRefresh;
                if (geom == null && GsxLikelyInstalled())
                {
                    // _refreshedIcaos is mutated from concurrently-running Task.Run handlers
                    // (the event fires on connect, on every AircraftLoaded, and again from the
                    // aircraft.cfg catalog fallback) — HashSet is not thread-safe, so lock it.
                    lock (_refreshedIcaos) { shouldRefresh = _refreshedIcaos.Add(icaoType ?? ""); }
                }
                else shouldRefresh = false;

                if (shouldRefresh)
                {
                    // First miss for this ICAO — rebuild the map in case a gsx.cfg was
                    // written after startup (e.g. user just installed a GSX profile via
                    // the GSX installer into %APPDATA%\Virtuali\Airplanes). Only useful
                    // when GSX is actually installed; skip the disk scan otherwise.
                    _gsxAirplaneProfile.Refresh();
                    geom = _gsxAirplaneProfile.GetGeometry(icaoType);
                }

                // Stale-task guard: the Refresh() scan can take seconds; if the user swapped
                // aircraft meanwhile, a late-finishing task for the OLD ICAO must not clobber
                // the NEW aircraft's door side (the spoken "jetway on your left/right" cue).
                // Mirrors the title-snapshot recheck in SimConnectManager's catalog fallback.
                if (!string.Equals(simConnectManager.CurrentAircraftIcaoType, icaoType, StringComparison.OrdinalIgnoreCase))
                    return;

                string side = geom?.Side switch
                {
                    MSFSBlindAssist.Services.Gsx.DoorSide.Left => "left",
                    MSFSBlindAssist.Services.Gsx.DoorSide.Right => "right",
                    _ => ""
                };
                dockingGuidanceManager.SetDoorSide(side);
                Log.Debug("MainForm", $"Door side for ICAO '{icaoType}': '{side}'");

                try { _dockingAircraftLog.Info($"ICAO=\"{icaoType}\"  doorSide={side}"); }
                catch { /* never propagate log failures */ }
            }
            catch { }
        });
    }

    /// <summary>
    /// Validates that the selected database matches the running simulator version
    /// </summary>
    /// <returns>True if validation passes or user chooses to continue anyway, false otherwise</returns>
    private bool ValidateDatabaseSimulatorMatch()
    {
        // If no database provider, skip validation
        if (airportDataProvider == null)
            return true;

        string simVersion = simConnectManager.DetectedSimulatorVersion;
        string dbType = airportDataProvider.DatabaseType;

        // Unknown simulator version - allow operation
        if (simVersion == "Unknown")
            return true;

        bool isFs2024Sim = simVersion.Contains("2024");
        bool isFs2024Db = dbType.Contains("FS2024");

        // Check for mismatch
        if (isFs2024Sim && !isFs2024Db)
        {
            // FS2024 sim with FS2020 database
            var result = DatabaseMismatchDialog.ShowMismatchWarning("FS2024", dbType);

            if (result == DialogResult.Yes)
            {
                // Open database settings
                DatabaseSettingsMenuItem_Click(null, EventArgs.Empty);
                return false; // Cancel teleport
            }
            else if (result == DialogResult.Cancel)
            {
                return false; // Cancel teleport
            }
            // If "No", continue anyway
        }
        else if (!isFs2024Sim && isFs2024Db)
        {
            // FS2020 sim with FS2024 database
            var result = DatabaseMismatchDialog.ShowMismatchWarning("FS2020", dbType);

            if (result == DialogResult.Yes)
            {
                DatabaseSettingsMenuItem_Click(null, EventArgs.Empty);
                return false;
            }
            else if (result == DialogResult.Cancel)
            {
                return false;
            }
        }

        return true; // Match is valid or user chose to continue
    }

    /// <summary>
    /// Public accessor for the PROG-page monitor. PMDG777Definition's distance
    /// handlers call its <see cref="PMDGProgPageMonitor.ReadProgPageAsync"/> when
    /// Enhanced distance mode is on. Returns null when the monitor isn't
    /// running (non-PMDG aircraft or Enhanced mode off).
    /// </summary>
    public MSFSBlindAssist.Services.PMDGProgPageMonitor? GetPMDGProgPageMonitor() => pmdgProgPageMonitor;

    /// <summary>
    /// Starts or stops the PROG-page monitor to match current state. Called
    /// at startup, on aircraft swap, and after the FMC Settings dialog
    /// closes with OK. The monitor only runs when both conditions hold:
    /// (a) a PMDG aircraft is loaded, (b) Enhanced distance mode is on.
    /// </summary>
    private void EnsurePMDGProgPageMonitor()
    {
        bool wantRunning = currentAircraft != null
            && currentAircraft.AircraftCode.StartsWith("PMDG_", StringComparison.Ordinal)
            && Settings.SettingsManager.Current.PMDGEnhancedDistanceMode;

        if (wantRunning)
        {
            // Lazy-create on first need. Recreated whenever the
            // PMDG data manager changes (e.g., after aircraft swap)
            // because the monitor holds a reference to a specific
            // data-manager instance.
            // The PROG-page monitor is currently 777-specific; cast
            // through the interface slot. Non-777 PMDG aircraft will
            // need their own monitor wiring (Phase D).
            var dm = simConnectManager?.PMDGDataManager as PMDG777DataManager;
            if (dm == null) return;
            if (pmdgProgPageMonitor == null)
            {
                pmdgProgPageMonitor = new MSFSBlindAssist.Services.PMDGProgPageMonitor(dm);
            }
            if (!pmdgProgPageMonitor.IsRunning)
            {
                pmdgProgPageMonitor.Start();
            }
        }
        else if (pmdgProgPageMonitor != null)
        {
            pmdgProgPageMonitor.Stop();
        }
    }

    // Start the background A380X E/WD failure monitor. The sensed abnormal/warning
    // PROCEDURES (failure titles + ECAM action items) have NO SimVar — the FwsCore
    // publishes them on an in-process EventBus and only the E/WD instrument renders
    // them — so they are scraped from the E/WD Coherent view and announced here.
    // Memos (PARK BRK, etc.) are NOT announced by this client; the SimVar EWD_LOWER
    // path already covers them.
    private void StartA380EWDMonitor()
    {
        if (coherentEWDClient != null) return;
        // Hand E/WD call-outs to the scrape: suppress the SimVar EWD_LOWER memo
        // auto-announce so failures AND memos come from the one DOM source.
        if (currentAircraft is FlyByWireA380Definition a380def) a380def.EwdScrapeHandlesAnnounce = true;
        coherentEWDClient = new CoherentEWDClient();
        // Let the SD "Upper E/WD" page read the live E/WD content through this one shared
        // socket (a second client on A380X_EWD is rejected — one inspector per page).
        if (currentAircraft is FlyByWireA380Definition a380ewd) a380ewd.EwdMonitor = coherentEWDClient;
        coherentEWDClient.LineAnnounced += line =>
        {
            // Honour the Ctrl+M / Ctrl+E ECAM-monitor mute (same sentinel the
            // SimVar EWD memo path consults), so the user can silence E/WD chatter.
            if (Settings.SettingsManager.Current.A380DisabledMonitorVariablesSet.Contains(
                    Forms.FBWA380.FBWA380MonitorManagerForm.EcamMemosKey))
                return;
            // Audio dedup: skip a memo the FwsFailureClient already calls out as an active
            // warning (e.g. XPDR STBY — amber in the FWS list AND green in the memos).
            if (currentAircraft is FlyByWireA380Definition a380dd && a380dd.IsTextAnActiveWarning(line))
                return;
            announcer.Announce(line);
        };
        coherentEWDClient.Start();

        // Authoritative failure announcer — reads the FwsCore (presentedFailures) directly,
        // so a master caution always names its cause even for WIP procedures the E/WD DOM
        // doesn't render (ENG 3/4 FAIL). It OWNS failure call-outs; the DOM scrape above
        // therefore stops announcing warning lines (no double-speak) but keeps memos/PFD/
        // status. The live list is pushed into the A380 def for the displays panel.
        coherentEWDClient.AnnounceWarnings = false;
        coherentFwsFailureClient = new CoherentFwsFailureClient();
        coherentFwsFailureClient.FailureAnnounced += line =>
        {
            if (Settings.SettingsManager.Current.A380DisabledMonitorVariablesSet.Contains(
                    Forms.FBWA380.FBWA380MonitorManagerForm.EcamMemosKey))
                return;
            announcer.Announce(line);
        };
        coherentFwsFailureClient.FailuresChanged += (ewd, status) =>
        {
            if (currentAircraft is FlyByWireA380Definition a380f) a380f.SetActiveFwsFailures(ewd, status);
        };
        coherentFwsFailureClient.Start();
    }

    /// <summary>
    /// The A350 display tick's E/WD hook (<c>A350PfdMonitor.EcamDrawn</c>, called on the tick's pool thread) with the runway
    /// condition knob behind it ([A350-41]): the tick's readings go to the E/WD monitor (<paramref name="observe"/>) as before,
    /// and then, whether or not that threw, the knob's follow is posted to the UI thread (<paramref name="post"/>: the knob may
    /// send what waited for the reading, [SIM-20]) and runs there only while the A350 is still the aircraft
    /// (<paramref name="isAircraft"/>). A static so a test can reach it (A350RunwayConditionRowsTests): no test can build MainForm.
    /// </summary>
    internal static Action<Aircraft.A350.Display.A350ScreenReading?, Aircraft.A350.Display.A350ScreenReading?> A350EcamDrawn(
        Action<Aircraft.A350.Display.A350ScreenReading?, Aircraft.A350.Display.A350ScreenReading?> observe,
        Action<Action> post, Func<bool> isAircraft, Action follow) =>
        (ewd, sd) =>
        {
            try
            {
                observe(ewd, sd);
            }
            finally
            {
                post(() =>
                {
                    if (isAircraft()) follow();
                });
            }
        };

    // The A350 display reader (idempotent): prepares in the background (longer the first time per A350
    // version, spoken "A350 displays getting ready" / "ready") and is handed to
    // the definition, which draws through it.
    private void StartA350DisplayService()
    {
        if (a350DisplayService != null) return;
        // Whether a Ctrl+M row is unticked, asked by its key: the reader's own (low memory), the E/WD monitor's, the display
        // monitor's and the definition's.
        Func<string, bool> muted = key => Settings.SettingsManager.Current.A350DisabledMonitorVariablesSet.Contains(key);
        a350DisplayService = new Aircraft.A350.Display.A350DisplayService();
        // Everything said while the A350's reader runs goes in a350_speech.log, what is unticked in Ctrl+M in the main log:
        // together they answer "it never told me" from a pilot's logs.
        announcer.Trace = Aircraft.A350.Display.A350SpeechLog.Said;
        Log.Info("A350", "Ctrl+M rows unticked: " + string.Join(", ", Settings.SettingsManager.Current.A350DisabledMonitorVariablesSet));
        a350DisplayService.Muted = muted;
        // The reader speaks from its worker thread and the monitors from pool threads: each line is posted to the UI thread,
        // the only one the announcer speaks from (off it a line is lost unheard, [A380C-22]).
        a350DisplayService.Spoken += line => SafeBeginInvoke(() => announcer.Announce(line));
        // Why nothing can be read is said only in an A350 flight (the menu or another aircraft finds no A350).
        a350DisplayService.A350Flight = () => simConnectManager is { IsConnected: true } sim && sim.FlightRunning
            && sim.CurrentAircraftTitle.Contains("A350", StringComparison.OrdinalIgnoreCase);
        // What the displays show straight from the sim (engine N2, baro settings): answered from the streamed cache.
        var avars = new Aircraft.A350.Display.A350AVarAnswers(key => simConnectManager?.GetCachedVariableValue(key),
            ask => Log.Info("A350Display", "the displays asked an A: var MSFSBA does not stream: " + ask));
        a350DisplayService.AVarAnswer = avars.Answer;
        // The idents it asks through calculator code (NAV 2, both ADFs): from the NAV radio read, every 2 s.
        var idents = new Aircraft.A350.Display.A350CalcStrings();
        a350DisplayService.CalcStringAnswer = idents.Answer;
        a350IdentTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        // One ask out at a time (A350IdentPoll): each leaves a handler waiting for its answer, and a sim that does not answer
        // would collect one every tick.
        var identPoll = new Aircraft.A350.Display.A350IdentPoll();
        a350IdentTimer.Tick += (_, _) =>
        {
            if (simConnectManager is not { IsConnected: true } sim || identPoll.Ask(DateTime.UtcNow) is not int ticket) return;
            sim.RequestNavRadioInfo(d =>
            {
                if (identPoll.Answered(ticket))
                    idents.Update(d.Nav1Ident ?? "", d.Nav2Ident ?? "", d.Adf1Ident ?? "", d.Adf2Ident ?? "");
            });
        };
        a350IdentTimer.Start();
        var service = a350DisplayService;
        // A red E/WD line or PFD flag interrupts (plan 28, D11): the monitors hand a read's first red line to speakNow, and one
        // gate for the service lets one interrupt through in four seconds; one it refuses is queued like any other line.
        var interruptGate = new Aircraft.A350.Display.A350InterruptGate();
        Action<string> speak = line => SafeBeginInvoke(() => announcer.Announce(line));
        Action<string> speakNow = line => SafeBeginInvoke(() =>
        {
            if (interruptGate.TryInterrupt(DateTime.UtcNow)) announcer.AnnounceImmediate(line);
            else announcer.Announce(line);
        });
        // What a tick's readers say is collected and spoken at the tick's end, the interrupting line first (plan 28, R6): an
        // interrupt cancels the screen reader's pending speech, so a line queued ahead of it in the tick would be lost.
        var tickSpeech = new Aircraft.A350.Display.A350TickSpeech(speak, speakNow);
        a350EcamMonitor = new Aircraft.A350.Display.A350EcamMonitor(
            muted,
            tickSpeech.Say,
            speakNow: tickSpeech.SayNow);
        // The displays, asked for by screen: the captain's side (the E/WD and SD for the E/WD call-outs, the PFD for the FMA
        // call-outs, one Ctrl+M row per column, the ND, the MFD for the FMS messages) each tick in one read, the first officer's
        // screens while someone reads them (A350PfdMonitor.QuietScreens); and, as gauges, RMP 1 and the SFD in turn and a
        // display only a status display or window reads while it is read (A350PfdMonitor.Quiet), all in one reading a tick
        // (A350DisplayService.ReadAsync(screens, gauges)). Each screen's latest reading
        // and each gauge's latest draw feeds its status display. The E/WD monitor is fed from the tick, never by a reading of its own.
        var ecam = a350EcamMonitor;
        a350PfdMonitor = new Aircraft.A350.Display.A350PfdMonitor(
            async (screens, gauges) => await service.ReadAsync(screens, gauges),
            muted,
            tickSpeech.Say,
            speakNow: tickSpeech.SayNow) { TickEnded = tickSpeech.Flush };
        // The engine and warning display and the system display of each tick go to the E/WD monitor as their own readings, paired
        // (A350Ewd.Pair: no 1.2.8 "CTR" gauge is composed, plan v2-05 Task 9); a tick that could not read either hands it nothing, as
        // a failed draw did. The FMA, the flags and the FMS messages are read by the monitor itself, from the PFD's and the MFD's own captures.
        a350PfdMonitor.EcamDrawn = (ewd, sd) =>
            ecam.Observe(Aircraft.A350.Display.A350Ewd.Pair(new[] { ewd, sd }));
        if (currentAircraft is IniBuildsA350Definition a350)
        {
            a350.Displays = a350DisplayService;
            a350.Ecam = a350EcamMonitor;
            a350.Pfd = a350PfdMonitor;
            // A TCAS resolution advisory notes its time on the same gate, so a red display line just after it is queued.
            a350.InterruptGate = interruptGate;
            // The runway condition knob's menu ([A350-41]) is followed from the E/WD reading each tick has just kept, with no read
            // of its own: after the E/WD monitor had its screens, on the UI thread (the knob may send what waited for the reading,
            // [SIM-20]) and only while it is the aircraft. What it says is queued. The open panel's "Runway condition" combo is
            // filled again whenever the knob says its items or its item changed (SimVarDefinition.RunTimeComboItems).
            a350.RunwayConditionComboChanged = () => RefreshRunTimeCombo(Aircraft.A350.A350RunwayCondition.Key);
            a350PfdMonitor.EcamDrawn = A350EcamDrawn(
                (ewd, sd) => ecam.Observe(Aircraft.A350.Display.A350Ewd.Pair(new[] { ewd, sd })),
                SafeBeginInvoke,
                () => ReferenceEquals(currentAircraft, a350),
                () => a350.FollowRunwayConditionMenu(announcer));
            // The FMS messages heard with the MFD window closed: quiet while it is open (it says them). A dark MFD's reading is never
            // handed to the message reader: the monitor judges it from the draw, so no MfdDark is set.
            a350PfdMonitor.MfdWindowOpen = () => a350.MfdWindowOpen;
            // The PFD and ND the call-outs follow each tick (the captain's while its PFD is shown, else the first officer's:
            // A350MonitorSource), for the ND's background reads (a350.ObserveCaptainNd, handed on from the monitor's pool
            // thread, so what the definition says goes into the tick's speech like the monitors' own, and only while it is the
            // aircraft): the ND's own capture and the PFD's beside it, which the radio altitude is read from (each the same reader on
            // either side, plan v2-04 Task 5). A tick whose ND or PFD could not be read hands nothing on.
            a350PfdMonitor.SourceDrawn = (pfd, nd, at, settling) =>
            {
                static bool Readable(Aircraft.A350.Display.A350ScreenReading r) =>
                    !r.Failed && (r.Dark || r.Shown is null || r.Shown.Capture.Ok);
                if (ReferenceEquals(currentAircraft, a350) && nd != null && Readable(pfd) && Readable(nd))
                    a350.ObserveCaptainNd(nd.Dark ? null : nd.Shown?.Capture, at, settling, muted, tickSpeech.Say, tickSpeech.SayNow, nd.Dark,
                        pfd.Dark ? null : pfd.Shown?.Capture);
            };
            // And, on each tick the E/WD monitor read, the ATC mailbox from the reading of the system display that draws it (plan
            // v2-03 Task 5; the same tick's, the monitor's latest): a new uplink read out, queued into the tick's speech (it never
            // interrupts), only while it is the aircraft. The mailbox window stays silent.
            ecam.UnitRead = (_, _, settling) =>
            {
                if (ReferenceEquals(currentAircraft, a350))
                    a350.ObserveMailbox(a350PfdMonitor.Latest(Aircraft.A350.Display.A350Screen.SystemDisplay), settling, muted, tickSpeech.Say);
            };
            // The FMS's take-off speeds in each reading: said as entered, and the roll call-outs' speeds.
            a350DisplayService.TakeoffSpeedsRead += speeds => SafeBeginInvoke(() =>
            {
                if (ReferenceEquals(currentAircraft, a350)) a350.ObserveTakeoffSpeeds(speeds, announcer);
            });
            // And its approach minimums, set, changed or cleared.
            a350DisplayService.MinimumsRead += minimums => SafeBeginInvoke(() =>
            {
                if (ReferenceEquals(currentAircraft, a350)) a350.ObserveMinimums(minimums, announcer);
            });
            // And BTV's rollout: the distance to the exit and the runway remaining.
            a350DisplayService.BtvRead += btv => SafeBeginInvoke(() =>
            {
                if (ReferenceEquals(currentAircraft, a350)) a350.ObserveBtv(btv, announcer);
            });
            // The six units' states, for the display power keys' labels: A350UnitStates is thread-safe and touches no control, so the
            // service's worker thread notes into it directly; removed when the aircraft is switched away (StopA350DisplayService).
            a350DisplayService.UnitsRead += a350.UnitStates.Note;
            a350UnitsNoted = a350.UnitStates;
            // A power key's label follows its unit within one reading, whoever changed it: the keys whose state changed (the first
            // reading names every key with a state) are relabeled on the UI thread; nothing is said here (the press read-back is
            // the definition's own, A350 ConfirmPowerKeyAsync).
            a350UnitsChanged = keys => SafeBeginInvoke(() =>
            {
                if (!ReferenceEquals(currentAircraft, a350)) return;
                foreach (var key in keys) RefreshDescribedState(key);
            });
            a350.UnitStates.Changed += a350UnitsChanged;
            // A display moved to another unit nobody pressed a key for, and a unit that failed or went off: said once, queued (never an
            // interrupt), from the same reading. The call-out's own clock work is on the service's thread; what it says is posted to the
            // UI thread, only while it is the aircraft. The Ctrl+M row mutes it; a display key pressed through MSFSBA is its own echo.
            var unitChange = new Aircraft.A350.Display.A350UnitChangeCallout(
                () => a350.DisplayKeyPress.Last,
                muted,
                line => SafeBeginInvoke(() =>
                {
                    if (ReferenceEquals(currentAircraft, a350)) announcer.Announce(line);
                }));
            a350.UnitChange = unitChange;
            a350UnitChangeFed = unitChange.Feed;
            a350DisplayService.UnitsRead += a350UnitChangeFed;
            // And the sim's pause: the aircraft's own, at the top of descent or an autopilot drop.
            a350DisplayService.PauseRead += pause => SafeBeginInvoke(() =>
            {
                if (ReferenceEquals(currentAircraft, a350)) a350.ObservePause(pause, announcer);
            });
            // The aircraft's own crash window ([A350-35]): asked every 3 s in the center upper unit's view, on its own loop, only in an
            // A350 flight; said once as it appears, queued (a background change), in the aircraft's words; while it shows it heads
            // every A350 display window, whose pictures are frozen.
            var crashView = new Aircraft.A350.Display.A350CrashView();
            a350CrashPoll = new Aircraft.A350.Display.A350CrashPoll(crashView.ReadAsync,
                line => SafeBeginInvoke(() =>
                {
                    if (ReferenceEquals(currentAircraft, a350)) announcer.Announce(line);
                }),
                a350DisplayService.A350Flight);
            a350.CrashPoll = a350CrashPoll;
        }
        a350DisplayService.Start();
        a350PfdMonitor.Start();
        a350CrashPoll?.Start();
    }

    private void StopA350DisplayService(IAircraftDefinition? owner = null)
    {
        announcer.Trace = null;
        if (a350UnitsNoted is { } noted && a350DisplayService is { } units)
            units.UnitsRead -= noted.Note;
        if (a350UnitsNoted is { } states && a350UnitsChanged is { } changed)
            states.Changed -= changed;
        if (a350UnitChangeFed is { } fed && a350DisplayService is { } feeder)
            feeder.UnitsRead -= fed;
        a350UnitsNoted = null;
        a350UnitsChanged = null;
        a350UnitChangeFed = null;
        if ((owner ?? currentAircraft) is IniBuildsA350Definition a350)
        {
            // Nothing reads the E/WD any more: the runway condition combo empties (while its panel is still this aircraft's).
            a350.ForgetRunwayConditionMenu();
            a350.RunwayConditionComboChanged = null;
            a350.UnitChange = null;
            a350.CrashPoll = null;
            a350.Displays = null;
            a350.Ecam = null;
            a350.Pfd = null;
        }
        a350IdentTimer?.Dispose();
        a350IdentTimer = null;
        a350CrashPoll?.Dispose();
        a350CrashPoll = null;
        a350EcamMonitor?.Dispose();
        a350EcamMonitor = null;
        a350PfdMonitor?.Dispose();
        a350PfdMonitor = null;
        a350DisplayService?.Dispose();
        a350DisplayService = null;
    }

    private void StopA380EWDMonitor(IAircraftDefinition? owner = null)
    {
        // `owner` lets the aircraft-swap cleanup clear the flag on the OUTGOING def —
        // by the time the cleanup runs, currentAircraft is already the NEW aircraft,
        // so the no-arg form would silently no-op when leaving the A380.
        if ((owner ?? currentAircraft) is FlyByWireA380Definition a380def) a380def.EwdScrapeHandlesAnnounce = false;
        coherentFwsFailureClient?.Dispose();
        coherentFwsFailureClient = null;
        if (coherentEWDClient == null) return;
        coherentEWDClient.Dispose();
        coherentEWDClient = null;
    }

    // Start the background monitors of an aircraft flown through the stock G1000 (the DA40 and the
    // Cessna 172); does nothing for any other. ⚠️ Called from MainForm_Load AND SwitchAircraft (DA40S-7).
    // The CAS/FMA watcher (G1000CasWatcher) runs whether or not the PFD window is open, because a
    // caution appearing is not something a pilot should have to be already watching for - and on these
    // aeroplanes the CAS window is the only place most failures are announced at all (the DA40 has
    // four annunciator lamps, the C172 none). The PFD window suspends it while open: one inspector
    // socket per view.
    private void StartG1000Monitors(IAircraftDefinition? aircraft)
    {
        if (aircraft is Aircraft.G1000.IG1000DisplayOwner g1000)
            g1000.StartCasMonitor(announcer);
        if (aircraft is Aircraft.DA40.CowsDA40Definition da40)
        {
            da40.AttachLampWatch(simConnectManager);
            da40.AttachWaypointSequencer(simConnectManager, announcer);
            da40.UiEchoMark = SuppressUiEcho;
            da40.RelabelControl = RefreshDescribedState;
        }
    }

    // Start the always-on HS787 Coherent monitors (idempotent): the IRS-alignment reader (writes
    // MSFSBA_IRS_ALIGN_STATE/_MINUTES from the PFD view) and the EICAS CAS alert monitor (announces
    // new cautions/warnings from the MFD_1 view).
    private void StartHS787IrsMonitor()
    {
        if (hs787IrsClient == null)
        {
            hs787IrsClient = new SimConnect.CoherentHS787IrsClient();
            hs787IrsClient.Start();
        }
        if (hs787CasClient == null)
        {
            hs787CasClient = new SimConnect.CoherentHS787CasClient();
            hs787CasClient.Start();
        }
    }

    // Open the EICAS alert window on demand (the HS787 Alt+E key). A navigable read-only window
    // (arrow keys to read every active warning/caution/advisory, Escape to close), refreshed live —
    // not a one-shot spoken read-back.
    public void AnnounceHs787CasAlerts()
    {
        hotkeyManager.ExitOutputHotkeyMode();
        // The EICAS window reads engine indications + the CAS monitor's alert list. If the monitor
        // isn't up yet (HS787 not fully initialised, or a startup failure left it null), speak a cue
        // rather than returning in total silence — a blind pilot can't otherwise tell whether there
        // are zero alerts or the feature is broken.
        if (hs787CasClient == null)
        {
            announcer.AnnounceImmediate("EICAS not available.");
            return;
        }
        if (hs787EicasForm == null || hs787EicasForm.IsDisposed)
            hs787EicasForm = new Forms.HS787.HS787EicasForm(BuildHs787EicasText);
        hs787EicasForm.ShowForm();
    }

    // Full EICAS read-out for the Alt+E window: the primary/secondary engine indications (per
    // engine N1 / EGT / N2 / oil), fuel + gross weight + TAT, then the live crew-alert list — i.e.
    // what the real 787 EICAS shows, not just the alert messages. Values come from the cached
    // HS787_Eicas* SimVars (see GetVariables); the alerts from the always-on CAS monitor.
    private string BuildHs787EicasText()
    {
        double GV(string k) => simConnectManager?.GetCachedVariableValue(k) ?? 0;
        int Pct(string k) => (int)Math.Round(GV(k) * 100);     // N1/N2 are 0..1 ratios
        int C(string k) => (int)Math.Round(GV(k));
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("EICAS");
        sb.AppendLine($"Engine 1 N1: {Pct("HS787_EicasN1_1")}%");
        sb.AppendLine($"Engine 1 EGT: {C("HS787_EicasEGT_1")} C");
        sb.AppendLine($"Engine 1 N2: {Pct("HS787_EicasN2_1")}%");
        sb.AppendLine($"Engine 1 Oil Pressure: {C("HS787_EicasOilP_1")} psi");
        sb.AppendLine($"Engine 1 Oil Temp: {C("HS787_EicasOilT_1")} C");
        sb.AppendLine($"Engine 2 N1: {Pct("HS787_EicasN1_2")}%");
        sb.AppendLine($"Engine 2 EGT: {C("HS787_EicasEGT_2")} C");
        sb.AppendLine($"Engine 2 N2: {Pct("HS787_EicasN2_2")}%");
        sb.AppendLine($"Engine 2 Oil Pressure: {C("HS787_EicasOilP_2")} psi");
        sb.AppendLine($"Engine 2 Oil Temp: {C("HS787_EicasOilT_2")} C");
        sb.AppendLine($"Total Fuel: {C("HS787_EicasFuelKg")} kg");
        sb.AppendLine(FormattableString.Invariant($"Gross Weight: {Math.Round(GV("HS787_EicasGwKg") / 1000.0, 1)} t"));
        sb.AppendLine($"TAT: {C("HS787_EicasTat")} C");
        sb.AppendLine();
        sb.Append(hs787CasClient?.GetAlertsText() ?? "");
        return sb.ToString();
    }

    // Dispose the HS787 CDU / EFB windows + the IRS monitor (e.g. on aircraft swap)
    // so their Coherent debugger connections close. There is no HTTP bridge to stop.
    private void DisposeHS787Forms()
    {
        if (hs787FMCForm != null && !hs787FMCForm.IsDisposed)
        {
            hs787FMCForm.Dispose();
            hs787FMCForm = null;
        }

        hs787IrsClient?.Dispose();
        hs787IrsClient = null;
        if (hs787EicasForm != null && !hs787EicasForm.IsDisposed) hs787EicasForm.Dispose();
        hs787EicasForm = null;
        hs787CasClient?.Dispose();
        hs787CasClient = null;
    }

    private void SwitchAircraft(IAircraftDefinition newAircraft)
    {
        // Capture the OUTGOING definition BEFORE reassignment — several cleanup steps
        // below must act on the old instance (its motion timers, its EWD-announce flag),
        // and `currentAircraft` already points at the new aircraft by the time the
        // cleanup block runs.
        var oldAircraft = currentAircraft;
        // The First Officer window FIRST, before anything below tears the old definition down: its
        // Dispose cancels a running flow and detaches the executor, so no flow step or queued write
        // runs into the switch. Disposed late, a flow could still write the old aircraft's event ids
        // into the new one, and say "flow complete" after the switch. Shift+C and the menu then
        // build the new aircraft's window. Dispose() is idempotent, and unconditional nulling
        // releases an already-disposed form a `!IsDisposed` guard would leave referenced.
        firstOfficerForm?.Dispose(); firstOfficerForm = null;
        // Halt the old A380 def's seat-motor / slider-ramp timers — they keep firing
        // calc-path L:var writes at the new aircraft otherwise (sim stays connected).
        // Both FBW defs' StopAllMotion also disposes that def's TCAS RA compose timer.
        (oldAircraft as FlyByWireA380Definition)?.StopAllMotion();
        (oldAircraft as FlyByWireA320Definition)?.StopAllMotion();
        // The HS787 def owns its synoptic-display window (a live MFD_2 Coherent socket) + the
        // autopilot window (a refresh timer) — dispose them so they don't outlive the def.
        (oldAircraft as HorizonSim787Definition)?.CloseAuxWindows();
        // Every def's tracked hotkey windows (FBW FCU/Baro/E/WD, PMDG Ctrl+P autopilot).
        // UNCONDITIONAL on purpose — a per-type line here is how the PMDG autopilot window
        // slipped through: it was the first ShowTrackedWindow user outside the FBW pair,
        // whose StopAllMotion happened to cover them. A surviving window keeps its 500 ms
        // refresh timer alive AND stays clickable against the OLD def's HandleUIVariableSet,
        // so e.g. a stale 777 window can fire 777 event IDs at a loaded 737 (the two
        // EventIds tables use different event_base + N numberings) and actuate an arbitrary
        // wrong control. Idempotent, so the FBW double-call above is a no-op.
        (oldAircraft as BaseAircraftDefinition)?.DisposeTrackedWindows();
        // Every def's own timers that could still SPEAK over the next aircraft (the PMDG
        // speed-brake settle announcer). Unconditional for the same reason as the line above —
        // never a per-type line — but never on the instance being switched TO.
        if (!ReferenceEquals(oldAircraft, newAircraft))
            (oldAircraft as BaseAircraftDefinition)?.OnSwitchedAway();

        // A manually-engaged 737 warning test (stick shaker / overspeed clacker) holds its
        // spring switch open-ended via a transmit press — release it on swap so it can't
        // keep sounding or bleed into the next aircraft (mirrors StopAllMotion above).
        (oldAircraft as PMDG737Definition)?.ReleaseEngagedWarningTests(simConnectManager);

        // The MD-11 def owns the CEVENT pump — a background task draining a queue of event ids
        // into L:CEVENT. Left running it would keep actuating controls on whatever aircraft is
        // loaded NEXT (the sim stays connected across a switch), which is the same failure the
        // A380 motion-timer teardown above exists to prevent — except CEVENT ids are meaningless
        // on another airframe, so the writes would be arbitrary. Dispose writes what is already
        // queued (bounded), releases any test button still held, cancels every walk in flight,
        // and only then stops the pump — so re-selecting the MD-11 mid-hold never leaves a button
        // held, and no walk speaks "did not move" against the aircraft that follows.
        if (oldAircraft is TFDiMD11Definition oldMd11 && !ReferenceEquals(oldAircraft, newAircraft))
            oldMd11.Dispose();

        // The A350's definition lets go of any button it is still holding (a hold button's press, a spring
        // switch's nudge) and stops writing before the next aircraft takes over.
        if (oldAircraft is IniBuildsA350Definition oldA350 && !ReferenceEquals(oldAircraft, newAircraft))
            oldA350.Dispose();

        // An armed liftoff → Hand Fly handoff must not survive the switch — its
        // confirm could otherwise fire against the new aircraft in the middle of
        // the re-registration churn below (same hygiene as the disconnect path
        // in OnConnectionStatusChanged). The token bump also invalidates an
        // already-in-flight confirm callback.
        _liftoffHandoffTimer?.Stop();
        _liftoffHandoffConfirmToken++;
        // The same for a pending go-around check (LandingExitGoAround).
        _goAroundTimer?.Stop();
        _goAroundConfirmToken++;

        // Update the aircraft instance
        currentAircraft = newAircraft;
        WatchPanelVariant();

        // A profile picked while a flight is still loading (AircraftLoaded fired, the new aircraft has not
        // published yet) would take the pre-publish values as its FCU callout baselines and then speak the
        // published ones as knob turns. Settle the new definition until the aircraft publishes.
        if (_lastAircraftLoadedTick is long loadedTick
            && Environment.TickCount64 - loadedTick < AircraftLoadSettleWindowMs)
            (newAircraft as BaseAircraftDefinition)?.BeginFcuValueSettle();

        // The MD-11's composed-state hook reads the SimConnect cache through the handle Attach
        // captures. Without this the first panel opens before any control has been pressed and
        // every button shows a bare label (Attach used to run only from a press or a hotkey).
        if (newAircraft is TFDiMD11Definition newMd11)
            newMd11.Attach(simConnectManager);
        if (newAircraft is IniBuildsA350Definition newA350)
            newA350.Attach(simConnectManager);
        // The 757 reads the loaded aircraft's title through it, for the engine type its section lists follow.
        if (newAircraft is BBS757Definition newBbs757)
            newBbs757.Attach(simConnectManager);

        taxiGuidanceManager.TurnLeadSeconds = newAircraft.TaxiTurnLeadSeconds;
        taxiGuidanceManager.SharpTurnLeadSeconds = newAircraft.TaxiSharpTurnLeadSeconds;
        taxiGuidanceManager.TurnLeadMaxDegrees = newAircraft.TaxiTurnLeadMaxDegrees;

        // Refresh aircraft-conditional menu items (FMC Settings is PMDG-only).
        UpdateAircraftSpecificMenuItems();

        // Dispose the old PROG-page monitor — it references the previous
        // aircraft's data manager. Recreation happens later, AFTER
        // InitializePMDG() has produced a fresh data manager for the new
        // aircraft (see EnsurePMDGProgPageMonitor call near the end of this
        // method). Calling EnsurePMDGProgPageMonitor here would no-op for a
        // PMDG-to-PMDG swap because the new data manager doesn't yet exist.
        if (pmdgProgPageMonitor != null)
        {
            pmdgProgPageMonitor.Dispose();
            pmdgProgPageMonitor = null;
        }

        // Invalidate PMDG field map so it rebuilds for the new aircraft
        _pmdgFieldToKeyMap = null;

        // Update SimConnectManager
        simConnectManager.CurrentAircraft = currentAircraft;

        // Re-arm the calc-path probe for the aircraft now loaded. The verdict is per CONNECTION and
        // a switch never disconnects, so without this the PREVIOUS profile's conclusion stands: a
        // session begun on any aircraft that registers no probe target (PMDG, HS787, iFly)
        // concludes unverified and silently, and an MD-11 picked afterwards then refused every
        // write as "unavailable" with the module installed and the path healthy. Placed with the
        // re-registration below, beside the CurrentAircraft assignment the probe's own
        // "does this aircraft register MSFSBA_BRIDGE_PROBE?" test reads — so the next tick judges
        // the NEW aircraft. Cheap and unconditional: an aircraft that cannot verify simply
        // concludes again on the next tick, exactly as it did on the first.
        ArmBridgeProbe();

        // Reset monitor to clear cache and disable announcements during transition
        // This prevents flooding TTS with hundreds of "initial" values when switching aircraft
        simVarMonitor.Reset();
        simConnectManager.SuppressECAMAnnouncements = true;

        ResetUniversalAutomation();
        // The NEW aircraft's floor, press spacing and wait flag now (currentAircraft is already the new
        // definition), not at the next 1 s tick: an Update in between would act on the previous aircraft's.
        PushUniversalAircraftLimits();

        // Hazard announcers re-baseline on switch — stale category/ice baselines
        // from the previous airframe must not announce as "changes".
        activeSkyWeatherMonitor?.ResetTurbulenceTracker();
        _iceAccretionTracker.Reset();
        _routeAdvisoryProximity.Reset();
        _emptyRouteFeedTicks = 0;
        _turnaroundDetector.Reset();
        surroundingsMonitor?.Reset();

        // Re-register variables and restart continuous monitoring for new aircraft
        if (simConnectManager.IsConnected)
        {
            simConnectManager.ReregisterAllVariables();
            simConnectManager.RestartContinuousMonitoring();
            // Re-read ATC MODEL / ICAO for the newly selected aircraft definition so
            // the door-offset map is refreshed for the new aircraft profile.
            simConnectManager.RequestAircraftInfo();

            // First-detect announcer grace for a mid-session switch TO the A380 — the
            // connect handler arms this on initial connection, but a swap reaches the
            // A380's direct-announce ProcessSimVarUpdate branches (E/WD memo codes,
            // flight phase) during batch re-registration without it. AnnounceImmediate
            // (user hotkeys) is unaffected.
            if (newAircraft is FlyByWireA380Definition) announcer.Suppressed = true;

            // Start grace period for new aircraft variables to populate
            // This prevents announcement flood when hundreds of continuous variables send initial values
            System.Windows.Forms.Timer gracePeriodTimer = new System.Windows.Forms.Timer();
            gracePeriodTimer.Interval = 5000; // 5 second grace period (same as initial connection)
            gracePeriodTimer.Tick += (s, e) =>
            {
                gracePeriodTimer.Stop();
                gracePeriodTimer.Dispose();
                simVarMonitor.EnableAnnouncements();
                simConnectManager.EnableECAMAnnouncements();
                // Unconditional: clearing an already-false flag is harmless, and NOT
                // clearing it would mute every queued announce forever.
                announcer.Suppressed = false;
                Log.Debug("MainForm", "Aircraft switch grace period ended - announcements enabled");
            };
            gracePeriodTimer.Start();
            Log.Debug("MainForm", "Aircraft switch grace period started (5 seconds)");
        }
        else if (newAircraft is IFly737MAXDefinition) { StartIFlyAnnouncementGrace(); }

        // Update window title
        this.Text = "MSFS Blind Assist";

        // Clear existing UI
        sectionsListBox.Items.Clear();
        panelsListBox.Items.Clear();
        controlsContainer.Controls.Clear();

        // Dispose A380 monitor manager when switching aircraft
        if (fbwA380MonitorManagerForm != null && !fbwA380MonitorManagerForm.IsDisposed)
        {
            fbwA380MonitorManagerForm.Dispose();
            fbwA380MonitorManagerForm = null;
        }
        // Dispose the DA40 monitor manager when switching aircraft — it snapshots the
        // variable dictionary at construction, so a stale one would list the old airframe.
        if (cowsDA40MonitorManagerForm != null && !cowsDA40MonitorManagerForm.IsDisposed)
        {
            cowsDA40MonitorManagerForm.Dispose();
            cowsDA40MonitorManagerForm = null;
        }

        // Dispose fenixMonitorManagerForm when switching aircraft
        if (fenixMonitorManagerForm != null && !fenixMonitorManagerForm.IsDisposed)
        {
            fenixMonitorManagerForm.Dispose();
            fenixMonitorManagerForm = null;
        }

        // Same for PMDGAnnouncementMonitorForm — its variable list is
        // snapshotted at construction time, so a stale instance would show
        // the previous aircraft's variables after a swap.
        if (pmdgAnnouncementMonitorForm != null && !pmdgAnnouncementMonitorForm.IsDisposed)
        {
            pmdgAnnouncementMonitorForm.Dispose();
            pmdgAnnouncementMonitorForm = null;
        }

        // Dispose Fenix MCDU form and service when switching aircraft
        if (fenixMCDUForm != null && !fenixMCDUForm.IsDisposed)
        {
            fenixMCDUForm.Dispose();
            fenixMCDUForm = null;
        }
        if (fenixEFBForm != null && !fenixEFBForm.IsDisposed)
        {
            fenixEFBForm.Dispose();
            fenixEFBForm = null;
        }
        if (fenixMCDUService != null)
        {
            fenixMCDUService.Dispose();
            fenixMCDUService = null;
        }

        // Dispose FlyByWire MCDU form and service when switching aircraft
        if (flyByWireMCDUForm != null && !flyByWireMCDUForm.IsDisposed)
        {
            flyByWireMCDUForm.Dispose();
            flyByWireMCDUForm = null;
        }
        if (flyByWireMCDUService != null)
        {
            flyByWireMCDUService.Dispose();
            flyByWireMCDUService = null;
        }

        // Dispose PMDG CDU form when switching aircraft
        if (pmdgCDUForm != null && !pmdgCDUForm.IsDisposed)
        {
            pmdgCDUForm.Dispose();
            pmdgCDUForm = null;
        }

        // Dispose the MD-11 MCDU form on swap. It holds a poll timer and the outgoing definition
        // (its key-press target), so leaving it alive would tick against a disposed aircraft.
        if (md11McduForm != null && !md11McduForm.IsDisposed)
        {
            md11McduForm.Dispose();
            md11McduForm = null;
        }

        // The MD-11 monitor manager (Ctrl+M), for the stale-snapshot reason its A380/Fenix/A32NX/
        // HS787/iFly siblings are disposed on swap: its rows are built from the definition's
        // variables when it is constructed, so a surviving instance — left open, or re-shown after
        // the MD-11 is loaded again — lists the OUTGOING definition. The next Ctrl+M rebuilds it
        // from the live one (ShowMd11MonitorManagerDialog's null/IsDisposed check).
        if (md11MonitorManagerForm != null && !md11MonitorManagerForm.IsDisposed)
        {
            md11MonitorManagerForm.Dispose();
            md11MonitorManagerForm = null;
        }

        // The A350's, for the same stale-snapshot reason.
        if (a350MonitorManagerForm != null && !a350MonitorManagerForm.IsDisposed)
        {
            a350MonitorManagerForm.Dispose();
            a350MonitorManagerForm = null;
        }

        // The MD-11 EFB client holds the ONE inspector socket Coherent allows for that view —
        // leaving it open would block the page for the rest of the process, so the next aircraft
        // (or a re-loaded MD-11) could never connect to its EFB again.
        if (md11EfbForm != null && !md11EfbForm.IsDisposed)
        {
            md11EfbForm.Dispose();
            md11EfbForm = null;
        }
        if (coherentMd11Efb != null)
        {
            coherentMd11Efb.Stop();
            coherentMd11Efb.Dispose();
            coherentMd11Efb = null;
        }

        // The in-sim tablet (Extras) is left open: its view is the sim's, not the aircraft's, the
        // window serves every aircraft, and its client reconnects by itself if the sim rebuilds the
        // view. It is closed only on exit (MainForm.cs).

        // Dispose FBW A380 MCDU + EFB forms on swap; disposing the forms clears
        // their state-update wiring so the next aircraft doesn't get cross-talk.
        if (fbwA380MCDUForm != null && !fbwA380MCDUForm.IsDisposed)
        {
            fbwA380MCDUForm.Dispose();
            fbwA380MCDUForm = null;
        }
        if (fbwEfbForm != null && !fbwEfbForm.IsDisposed)
        {
            fbwEfbForm.Dispose();
            fbwEfbForm = null;
        }
        // Tear down the Coherent debugger client on every swap; it is
        // recreated below only when the new aircraft is the A380X.
        if (coherentClient != null)
        {
            coherentClient.Dispose();
            coherentClient = null;
        }
        if (coherentEFBClient != null)
        {
            coherentEFBClient.Dispose();
            coherentEFBClient = null;
        }
        // Tear down the PMDG EFB Coherent clients + windows on swap.
        pmdgCoherentEfbCaptainForm?.Dispose(); pmdgCoherentEfbCaptainForm = null;
        pmdgCoherentEfbFirstOfficerForm?.Dispose(); pmdgCoherentEfbFirstOfficerForm = null;
        coherentPmdgEfbCaptain?.Dispose(); coherentPmdgEfbCaptain = null;
        coherentPmdgEfbFirstOfficer?.Dispose(); coherentPmdgEfbFirstOfficer = null;
        a350FapForm?.Dispose(); a350FapForm = null;
        coherentA350Fap?.Dispose(); coherentA350Fap = null;
        a350EfbCaptainForm?.Dispose(); a350EfbCaptainForm = null; coherentA350EfbCaptain?.Dispose(); coherentA350EfbCaptain = null;
        a350EfbFirstOfficerForm?.Dispose(); a350EfbFirstOfficerForm = null; coherentA350EfbFirstOfficer?.Dispose(); coherentA350EfbFirstOfficer = null;

        // The First Officer window was disposed at the top of this method.

        if (coherentNDClient != null)
        {
            coherentNDClient.Dispose();
            coherentNDClient = null;
        }
        // The OANS window holds the ND client by reference; dispose it too so a later
        // reopen rebuilds it against the freshly-created client (otherwise it would keep
        // the now-disposed client and never update).
        if (fbwA380OansForm != null && !fbwA380OansForm.IsDisposed)
        {
            fbwA380OansForm.Dispose();
            fbwA380OansForm = null;
        }
        // The RMP window owns its own CoherentDisplayClient + three timers and hides
        // (not closes) on user-close, so it survives a swap polling the old aircraft's
        // view — and on return it would be reused bound to the DISCARDED def instance.
        // Its Dispose(bool) override runs the full teardown.
        if (fbwA380RmpForm != null && !fbwA380RmpForm.IsDisposed)
        {
            fbwA380RmpForm.Dispose();
            fbwA380RmpForm = null;
        }
        // The DCDU window polls the A32NX DCDU view via one-shot evals on a timer —
        // dispose on swap so it can't keep evaluating against the wrong aircraft.
        if (fbwDcduForm != null && !fbwDcduForm.IsDisposed)
        {
            fbwDcduForm.Dispose();
            fbwDcduForm = null;
        }
        // The ECL checklist form is bound (readonly ctor field) to the CoherentEWDClient
        // that StopA380EWDMonitor disposes below; left alive it would be reused on the
        // next A380 load permanently blank against the dead client.
        if (fbwA380ChecklistForm != null && !fbwA380ChecklistForm.IsDisposed)
        {
            fbwA380ChecklistForm.Dispose();
            fbwA380ChecklistForm = null;
        }
        // A32NX monitor manager — same stale-snapshot reason as its A380/Fenix/PMDG
        // siblings, which are already disposed in this block.
        if (fbwA320MonitorManagerForm != null && !fbwA320MonitorManagerForm.IsDisposed)
        {
            fbwA320MonitorManagerForm.Dispose();
            fbwA320MonitorManagerForm = null;
        }
        if (hs787MonitorManagerForm != null && !hs787MonitorManagerForm.IsDisposed)
        {
            hs787MonitorManagerForm.Dispose();
            hs787MonitorManagerForm = null;
        }
        StopA380EWDMonitor(oldAircraft);
        StopA350DisplayService(oldAircraft);

        // Same trap the line above documents: by now currentAircraft is the NEW aircraft,
        // so the OUTGOING definition is the one that has to be told to let its Coherent
        // socket and its timers go.
        (oldAircraft as Aircraft.G1000.IG1000DisplayOwner)?.StopBackgroundWork();

        // Dispose HS 787 forms when switching aircraft
        if (hs787FMCForm != null && !hs787FMCForm.IsDisposed)
        {
            hs787FMCForm.Dispose();
            hs787FMCForm = null;
        }

        // PMDG data manager lifecycle
        // The MD-11 rides the same hook (InitializePMDG registers its MD11MCDU client-data
        // manager) even though it is not an IPMDGAircraft — otherwise a switch INTO the MD-11
        // lands in the else branch and disposes the manager, leaving all three CDUs blank.
        // Not `newAircraft?.` — every caller passes a freshly constructed definition and this method
        // dereferences the parameter unconditionally hundreds of lines earlier. The null-conditional
        // told the compiler otherwise, which is what put a CS8602 on the plain dereference below it.
        if ((newAircraft is IPMDGAircraft || newAircraft.AircraftCode == "TFDI_MD11")
            && simConnectManager.IsConnected)
        {
            simConnectManager.InitializePMDG(newAircraft);
            if (simConnectManager.PMDGDataManager != null)
            {
                simConnectManager.PMDGDataManager.VariableChanged += OnPMDGVariableChanged;
            }
        }
        else
        {
            // Unwire events before disposing
            if (simConnectManager.PMDGDataManager != null)
            {
                simConnectManager.PMDGDataManager.VariableChanged -= OnPMDGVariableChanged;
            }
            simConnectManager.DisposePMDG();
        }

        // Start the PROG-page monitor now that the new aircraft's data
        // manager exists (or stop it cleanly if we just left PMDG). This
        // must happen AFTER InitializePMDG so EnsurePMDGProgPageMonitor
        // can see the freshly-created data manager — calling it before the
        // init would silently no-op (see comment above the dispose block).
        EnsurePMDGProgPageMonitor();

        // EFB transport per aircraft. PMDG (Shift+T) and FBW A320/A380 flyPad all
        // read live through the Coherent GT debugger now — the PMDG/A320 clients are
        // created lazily when the user opens the EFB and are disposed by the swap
        // cleanup above. The A380 MCDU client is pre-started so it is connected by
        // the time the user opens the MCDU.
        if (newAircraft.AircraftCode == "FBW_A380")
        {
            coherentClient = new CoherentDebuggerClient();
            coherentClient.Start();
            coherentClient.SetActive(false);   // connect + install agent now; scrape only while the MCDU window is open
            StartA380EWDMonitor();
        }

        // Here AND in MainForm_Load (DA40S-7).
        StartG1000Monitors(newAircraft);

        // Every switch, not only onto the DA40: its single "Rotate" call must be taken back
        // when the next aircraft is loaded, or that aircraft has no 80 and 100 knot calls.
        Services.TakeoffRollCallouts.Apply(takeoffAssistManager, newAircraft);

        if (newAircraft.AircraftCode == IniBuildsA350Definition.Code)
            StartA350DisplayService();

        // The HS787 CDU + EFB open their own Coherent debugger connections on demand (from
        // their forms) — no HTTP bridge to start. The IRS-alignment monitor runs continuously
        // (so it catches the alignment countdown). When leaving the HS787, dispose its forms +
        // the IRS monitor so their Coherent connections close.
        if (newAircraft.AircraftCode == "HS_787")
            StartHS787IrsMonitor();
        else
            DisposeHS787Forms();

        // The iFly def owns the shared-memory SDK client — stop its poll and close the
        // mapping so it doesn't keep firing events at the new aircraft.
        if (oldAircraft is IFly737MAXDefinition oldIFly && oldAircraft != newAircraft)
        {
            oldIFly.Sdk.VariableChanged -= OnIFlyVariableChanged;
            oldIFly.Shutdown();
            DisposeIFlyForms();
        }

        // Starting the SDK bridge is a no-op unless the new aircraft is the iFly.
        StartIFlySdkBridge();

        // The 757's windows, on every switch: the monitor manager lists the definition it was
        // built for, so the next Ctrl+M rebuilds it from the live one. Before the readers start, as
        // StartBbs757Displays makes the hidden CDU window the closed-window message watch needs.
        DisposeBBS757Forms();

        // Likewise the PMDG 737 display readers unless it is the PMDG 737 (a reader already running restarts).
        StartPmdg737Displays();
        StartBbs757Displays();   // and the BlueBird 757's (with its CDU message watch) unless it is the 757

        // Rebuild sections from new aircraft structure
        foreach (var section in currentAircraft.GetPanelStructure().Keys)
        {
            sectionsListBox.Items.Add(section);
        }

        // Update all aircraft menu items' checked state
        UpdateAircraftMenuItems();

        // Announce the switch
        announcer.AnnounceImmediate($"Switched to {currentAircraft.AircraftName}");

        // Save preference
        var settings = MSFSBlindAssist.Settings.SettingsManager.Current;
        settings.LastAircraft = currentAircraft.AircraftCode;
        MSFSBlindAssist.Settings.SettingsManager.Save();

        // Update aircraft-specific menu items visibility
        UpdateAircraftSpecificMenuItems();

        // Not awaited: the switch is done, and the check reports through its own dialog.
        _ = OfferPmdgSdkSetupAsync(currentAircraft.AircraftCode);
    }

    // Bumped by every check, so only the latest pick's check may open the setup dialog.
    private int _pmdgSdkSetupSeq;

    /// <summary>
    /// The PMDG SDK setup check ([PSDK-2]): after an Aircraft-menu pick of the PMDG 737 or 777
    /// (SwitchAircraft's only callers for them), and at startup when the restored profile is one
    /// (MainForm_Shown awaits it between the startup data check and the update check, so the
    /// dialogs never stack). Reads every installed variant's options file off the UI thread and,
    /// while any lacks the [SDK] lines or none exists yet, shows how to add them; it never edits the
    /// file ([PSDK-1]). Runs connected or not, every time while something is missing: a dismissal is
    /// never remembered. Never at connect, where the dialog would open behind the simulator unheard.
    /// Completes when the dialog closes; never throws.
    /// </summary>
    private async Task OfferPmdgSdkSetupAsync(string aircraftCode)
    {
        int ticket = ++_pmdgSdkSetupSeq;
        var family = MSFSBlindAssist.Services.PMDG.PMDGSdkFamily.ForAircraftCode(aircraftCode);
        if (family == null) return;
        try
        {
            var result = await Task.Run(() => MSFSBlindAssist.Services.PMDG.PMDGSdkSetupCheck.Run(family));
            if (ticket != _pmdgSdkSetupSeq || IsDisposed || !result.NeedsAttention) return;

            using var dialog = new Forms.PMDG.PMDGSdkSetupDialog(result, announcer);
            dialog.ShowDialog(this);
        }
        catch (Exception ex)
        {
            Log.Warn("PMDG", $"SDK setup check failed for {aircraftCode}: {ex.Message}");
        }
    }

    /// <summary>
    /// Toggles visibility of menu items that are only meaningful for specific
    /// aircraft. Called whenever the loaded aircraft changes (and at initial
    /// MainForm_Load). Gates the FMC Settings item — it's hidden for any
    /// aircraft that doesn't have an MCDU/CDU the dialog applies to (PMDG
    /// or Fenix), so the screen reader doesn't surface a settings option
    /// the user can't act on.
    /// </summary>
    private void UpdateAircraftSpecificMenuItems()
    {
        bool isPmdg = currentAircraft != null &&
                      currentAircraft.AircraftCode.StartsWith("PMDG_", StringComparison.Ordinal);
        bool isFenix = currentAircraft != null &&
                       currentAircraft.AircraftCode.StartsWith("FENIX_", StringComparison.Ordinal);
        bool isHs787 = currentAircraft != null &&
                       currentAircraft.AircraftCode.StartsWith("HS_", StringComparison.Ordinal);
        fmcSettingsMenuItem.Visible = isPmdg || isFenix || isHs787;

        // The one First Officer item shows only for an aircraft that has one, read with that
        // aircraft's name ("Fenix A320 First Officer"). FirstOfficerWindows decides (FO-24).
        string? firstOfficerName = Forms.FirstOfficer.FirstOfficerWindows.NameFor(currentAircraft);
        firstOfficerMenuItem.Visible = firstOfficerName != null;
        if (firstOfficerName != null)
            firstOfficerMenuItem.AccessibleName = firstOfficerName;
        // First Officer automation settings now live in the unified Settings dialog
        // (Forms/Settings/FirstOfficerPanel.cs), always reachable regardless of aircraft.
    }

    /// <summary>
    /// Updates aircraft menu item check states to match the current aircraft.
    /// </summary>
    private void UpdateAircraftMenuItems()
    {
        // Clear all menu item checks first
        flyByWireA320MenuItem.Checked = false;
        fenixA320MenuItem.Checked = false;
        pmdg777MenuItem.Checked = false;
        flyByWireA380MenuItem.Checked = false;
        pmdg737MenuItem.Checked = false;
        horizonSim787MenuItem.Checked = false;
        headwindA330MenuItem.Checked = false;
        ifly737MaxMenuItem.Checked = false;
        tfdiMd11MenuItem.Checked = false;
        iniBuildsA350MenuItem.Checked = false;
        bbs757MenuItem.Checked = false;
        cowsDA40NGMenuItem.Checked = false;
        cowsDA40XLSMenuItem.Checked = false;

        // Set the check on the current aircraft's menu item.
        // NOTE: HeadwindA330Definition derives from FlyByWireA320Definition, so it MUST
        // be tested BEFORE the A320 (a derived instance also matches the base type).
        if (currentAircraft is TFDiMD11Definition)
        {
            tfdiMd11MenuItem.Checked = true;
        }
        else if (currentAircraft is IniBuildsA350Definition)
        {
            iniBuildsA350MenuItem.Checked = true;
        }
        else if (currentAircraft is HeadwindA330Definition)
        {
            headwindA330MenuItem.Checked = true;
        }
        else if (currentAircraft is FlyByWireA320Definition)
        {
            flyByWireA320MenuItem.Checked = true;
        }
        else if (currentAircraft is FenixA320Definition)
        {
            fenixA320MenuItem.Checked = true;
        }
        else if (currentAircraft is PMDG777Definition)
        {
            pmdg777MenuItem.Checked = true;
        }
        else if (currentAircraft is FlyByWireA380Definition)
        {
            flyByWireA380MenuItem.Checked = true;
        }
        else if (currentAircraft is PMDG737Definition)
        {
            pmdg737MenuItem.Checked = true;
        }
        else if (currentAircraft is HorizonSim787Definition)
        {
            horizonSim787MenuItem.Checked = true;
        }
        else if (currentAircraft is IFly737MAXDefinition)
        {
            ifly737MaxMenuItem.Checked = true;
        }
        else if (currentAircraft is BBS757Definition)
        {
            bbs757MenuItem.Checked = true;
        }
        else if (currentAircraft is Aircraft.DA40.CowsDA40Definition da40)
        {
            // One definition, two airframes: the item of the airframe it is (DA40-15 swaps it to the one loaded).
            (da40.Variant == Aircraft.DA40.DA40Variant.XLS ? cowsDA40XLSMenuItem : cowsDA40NGMenuItem).Checked = true;
        }
    }

    private void UpdateDatabaseStatusDisplay()
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => UpdateDatabaseStatusDisplay()));
            return;
        }

        try
        {
            if (airportDataProvider == null || !airportDataProvider.DatabaseExists)
            {
                // Database status will be shown in file menu or on-demand
                return;
            }

            // Database info is available but not shown in status bar by default
            // It can be queried when needed (e.g., in database settings dialog)
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Error updating database status: {ex.Message}");
        }
    }

    private void RefreshDatabaseProvider()
    {
        // Save current flight plan state before recreating managers
        var savedFlightPlan = flightPlanManager?.CurrentFlightPlan;

        // Reload database provider based on current settings (can be null if not built yet), wrapped
        // in the same taxi-data augmentation every reader expects — see WithTaxiAugmentation's doc
        // comment for the bug a raw, never-rewrapped assignment here used to cause.
        airportDataProvider = WithTaxiAugmentation(DatabaseSelector.SelectProvider());
        _loadedDatabaseStamp = DatabaseSelector.CurrentStamp();

        // Recreate flight plan manager with new navigation database path
        var settings = MSFSBlindAssist.Settings.SettingsManager.Current;
        string navigationDatabasePath = NavdataReaderBuilder.GetDefaultDatabasePath(settings.SimulatorVersion ?? "FS2020");
        flightPlanManager = new MSFSBlindAssist.Navigation.FlightPlanManager(navigationDatabasePath, airportDataProvider);

        // Restore flight plan state if one existed — every property, via FlightPlan.CopyFrom, not a
        // hand-kept field list: the old field-by-field copy dropped ExtractedFlightData and the
        // aircraft/airline fields, so the re-created EFB left Describe Route disabled until the
        // pilot reloaded SimBrief.
        if (savedFlightPlan != null && !savedFlightPlan.IsEmpty())
            flightPlanManager.CurrentFlightPlan.CopyFrom(savedFlightPlan);

        // Close EFB window if open - it will be recreated with the new manager when reopened
        if (electronicFlightBagForm != null && !electronicFlightBagForm.IsDisposed)
        {
            electronicFlightBagForm.Close();
            electronicFlightBagForm = null;
        }
        // A route description still being prepared was computed against the old database and the old flight plan
        // manager: discard it when it finishes (the kept description itself stays).
        if (routeDescriptionSession.IsGenerating) routeDescriptionSession.Abandon();

        // Same for the TCAS window, and for the same reason: its GateResolver is built ONCE in
        // OpenTcasWindow from DatabaseSelector.SelectProvider() and captures that provider in a
        // readonly field, plus a GateDataSource built over it and a per-ICAO cache of that
        // database's parking spots. Nothing else invalidates any of it — GateResolver.ClearCache
        // has no production caller, and could not help here anyway since it does not (and cannot)
        // replace the readonly provider. The gate-list staleness token does not move on a
        // database switch either, so without this the traffic list kept naming stands from the
        // PREVIOUS simulator's scenery for the rest of the session. Rebuilding the window is the
        // only correct invalidation; OpenTcasWindow already recreates it when tcasForm is null.
        if (tcasForm != null && !tcasForm.IsDisposed)
        {
            tcasForm.Close();
            tcasForm = null;
        }

        // And the Taxi Assist window, for the same reason as the two above: it captures
        // IAirportDataProvider in a readonly field at construction (MainForm.Dialogs.cs), so
        // a rebuilt or switched database never reaches an already-open window — it keeps
        // naming stands from the previous database for the rest of the session.
        //
        // Dispose() rather than Close(): TaxiAssistForm cancels its own FormClosing and
        // hides instead, so Close() would leave the stale instance alive and merely
        // invisible. GetOrCreateTaxiAssistForm already rebuilds it when the field is null
        // or disposed.
        if (taxiAssistForm != null && !taxiAssistForm.IsDisposed)
        {
            taxiAssistForm.Dispose();
            taxiAssistForm = null;
        }

        // Every cached AirportFeatureCatalog was built from the OLD provider's navdata/GSX
        // reads; a database switch changes what those reads return but moves neither the
        // gate-list token nor anything else SurroundingsCatalogCache's staleness check
        // watches, so without this an Alt+L after a switch kept describing the previous
        // database's stands and buildings for the rest of the session.
        surroundingsCache.Clear();

        // And the passing-callout monitor, which holds the airport it resolved and what it has
        // already announced there — both read off the provider this switch replaced.
        surroundingsMonitor?.Reset();

        // And the stored OSM buildings with it: a radius-sourced result is kept only inside the
        // navdata airport box, which this switch has just changed.
        onlineFeatures?.Clear();

        // And the ad-hoc Where-Am-I graph, with the runway-shape memo beside it. Both were built
        // from the provider this switch replaced, and the same airport can carry different runway
        // geometry and different stand names in the two databases. The memo answers the
        // passing-callout monitor's "am I on a runway?" and is deliberately built to OUTLIVE the
        // taxiway-name fetch that drops the graph, so a database switch is the one thing left that
        // has to say so. Active guidance's own graph is a different field and keeps flying its
        // route — but this also moves the manager's database generation, and that graph records the
        // one it was installed under, so the runway probe stops answering from it.
        taxiGuidanceManager?.ClearWhereAmICache();

        // And anything holding runway GEOMETRY from the old database. Both of these captured a
        // whole runway list when the pilot set them up, and both now use it at touchdown to decide
        // which runway the aircraft is on — the landing-exit plan to choose the rollout's
        // measurement frame, the manual landing assist to aim its tones. The two databases really
        // do differ: the same airport can carry different runway names (a renumbering for magnetic
        // drift) and different geometry. Left standing, the check either fails to recognise the
        // landing at all, or names a runway this database no longer has.
        //
        // Both tell the pilot, because both are things they deliberately set up and would
        // otherwise expect to still be armed on the approach. The assist says which it switched off
        // (LandingFlareAssistManager.DisarmAnnouncement): "Manual landing assist off" for the checkbox
        // arming, "Rollout centerline tone off" for the rollout-only cue, so that cue's silence at the
        // next touchdown is never mistaken for an on-track tone.
        //
        // Order matters: the destination's arming record is forgotten and the assist disarmed BEFORE
        // the plan is cleared, because clearing raises PlanChanged, whose re-arm would otherwise find
        // the old database's destination runway for an instant (RefreshRolloutCueArming).
        _rolloutCueDestination = null;
        _rolloutCueApplied = null;
        flareAssistManager?.Disarm(announce: true);
        landingExitPlanner?.Clear();

        // The ground-traffic runway watch caches an airport's runways too (the line-up wait needs them
        // after taxi guidance has stopped). Silent: the next route or takeoff-assist runway reloads them.
        groundTrafficMonitor?.ClearRunwayCache();

        UpdateDatabaseStatusDisplay();
    }

    /// <summary>
    /// Closes all database connections to allow file operations (like rebuilding databases).
    /// Saves the current flight plan state to restore after reconnection.
    /// </summary>
    public void CloseDatabaseConnections()
    {
        try
        {
            Log.Debug("MainForm", "Closing database connections...");

            // Close EFB window if open - it holds database connections
            if (electronicFlightBagForm != null && !electronicFlightBagForm.IsDisposed)
            {
                electronicFlightBagForm.Close();
                electronicFlightBagForm = null;
            }
            // Same for a route description still being prepared: it reads the database being released.
            if (routeDescriptionSession.IsGenerating) routeDescriptionSession.Abandon();

            // Set providers to null to release connections — through WithTaxiAugmentation, so the augmenting decorator
            // (_augmentingProvider, which holds the navdata provider) is released with it.
            airportDataProvider = WithTaxiAugmentation(null);
            flightPlanManager = null!;

            // Force garbage collection to ensure connections are fully released
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Log.Debug("MainForm", "Database connections closed");
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Error closing database connections: {ex.Message}");
        }
    }

    /// <summary>
    /// Reopens database connections after file operations complete.
    /// Uses RefreshDatabaseProvider() to restore connections and flight plan state.
    /// </summary>
    public void ReopenDatabaseConnections()
    {
        try
        {
            Log.Debug("MainForm", "Reopening database connections...");
            RefreshDatabaseProvider();
            Log.Debug("MainForm", "Database connections reopened");
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Error reopening database connections: {ex.Message}");
        }
    }

    /// <summary>
    /// Automatically switches database setting if detected simulator version doesn't match
    /// </summary>
    private void CheckAndSwitchDatabase()
    {
        try
        {
            string detectedSim = simConnectManager.DetectedSimulatorVersion;

            // Unknown simulator - no action needed
            if (detectedSim == "Unknown")
            {
                Log.Debug("MainForm", "Simulator version unknown, keeping current database setting");
                return;
            }

            var settings = MSFSBlindAssist.Settings.SettingsManager.Current;
            string currentDbSetting = settings.SimulatorVersion ?? "FS2020";

            // Check if database setting matches detected simulator
            bool needsSwitch = false;
            string? targetVersion = null;

            if (detectedSim == "FS2024" && currentDbSetting != "FS2024")
            {
                needsSwitch = true;
                targetVersion = "FS2024";
            }
            else if (detectedSim == "FS2020" && currentDbSetting != "FS2020")
            {
                needsSwitch = true;
                targetVersion = "FS2020";
            }

            if (needsSwitch && targetVersion != null)
            {
                Log.Debug("MainForm", $"Auto-switching database from {currentDbSetting} to {targetVersion}");

                // Update settings
                settings.SimulatorVersion = targetVersion;
                MSFSBlindAssist.Settings.SettingsManager.Save(settings);

                // Reload database provider
                RefreshDatabaseProvider();

                // Announce the change to the user
                string announcement = $"Database automatically switched to {targetVersion}";
                Log.Debug("MainForm", $"{announcement}");
                announcer.Announce(announcement);
            }
            else
            {
                Log.Debug("MainForm", $"Database setting ({currentDbSetting}) already matches detected simulator ({detectedSim})");
            }
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Error in CheckAndSwitchDatabase: {ex.Message}");
        }
    }
}
