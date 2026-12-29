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
    private void OnHotkeyTriggered(object? sender, HotkeyEventArgs e)
    {
        // Actions that don't require SimConnect connection (can be used offline)
        var offlineActions = new HashSet<HotkeyAction>
        {
            // The First Officer window opens before the sim connects (as from the File menu) and
            // re-wires on connect (IFirstOfficerWindow.OnSimConnectChanged).
            HotkeyAction.ShowFirstOfficer,
            HotkeyAction.ShowMETARReport,
            HotkeyAction.ShowColdTempCorrection,
            HotkeyAction.SimBriefBriefing,
            HotkeyAction.ShowElectronicFlightBag,
            HotkeyAction.ShowFenixMCDU,
            HotkeyAction.ShowPMDGEFB,
            HotkeyAction.ShowPMDGEFBFirstOfficer,
            // The A350's OIS windows open before the sim connects, as its Shift+T does.
            HotkeyAction.ShowA350Ois,
            HotkeyAction.ShowA350OisFirstOfficer,
            HotkeyAction.TaxiStatus,
            // The two SayIntentions readouts only touch flight.json and the SAPI
            // endpoints. Building a taxi route is NOT offline — it needs a position.
            HotkeyAction.SayIntentionsLastTransmission,
            HotkeyAction.SayIntentionsAssignedStatus,
            // Muting VATSIM chatter has nothing to do with the simulator. Without this
            // the pilot gets "Not connected to simulator, please wait" while trying to
            // silence a busy frequency.
            HotkeyAction.ToggleVatsimAnnouncements,
            // The Volanta window reads Volanta's web map and opens from Extras whether or not the
            // sim is connected; its hotkey must too.
            HotkeyAction.ShowVolanta,
            // The aircraft's window list opens before the sim connects, like the MCDU and EFB windows.
            // An aircraft without one must still say so rather than "Not connected to simulator".
            HotkeyAction.ShowAircraftWindows
        };

        // Guard clause: Block SimConnect-dependent actions if not fully connected
        if (!offlineActions.Contains(e.Action) && !simConnectManager.IsFullyConnected)
        {
            announcer.Announce("Not connected to simulator, please wait");
            return;
        }

        // If the pilot fired a manual readout query while visual guidance is active, open a
        // short grace window so VG's bank callouts don't interrupt the
        // readout mid-sentence. See VisualGuidanceManager.NotifyManualQuery.
        if (visualGuidanceManager.IsActive && IsManualReadoutAction(e.Action))
        {
            visualGuidanceManager.NotifyManualQuery();
        }
        if (waypointFdManager.IsActive && IsManualReadoutAction(e.Action))
        {
            waypointFdManager.NotifyManualQuery();
        }

        // Try aircraft-specific handler first
        bool handledByAircraft = currentAircraft.HandleHotkeyAction(e.Action, simConnectManager, announcer, this, hotkeyManager);

        // If aircraft handled it and it's a button action, check for state announcement
        if (handledByAircraft)
        {
            // Get the variable mapping to see if this needs state announcement
            var buttonStateMap = currentAircraft.GetButtonStateMapping();
            var variableMap = (currentAircraft as Aircraft.BaseAircraftDefinition)?.GetType()
                .GetMethod("GetHotkeyVariableMap", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                ?.Invoke(currentAircraft, null) as Dictionary<HotkeyAction, string>;

            if (variableMap != null && variableMap.TryGetValue(e.Action, out string? eventName))
            {
                // Check if this button has a state announcement
                if (!string.IsNullOrEmpty(eventName))
                {
                    HandleButtonStateAnnouncement(eventName);
                }
            }
            return; // Action was handled by aircraft
        }

        // Fall through to universal actions (truly universal, not aircraft-specific)
        switch (e.Action)
        {
            case HotkeyAction.ReadAltitudeAGL:
                simConnectManager.RequestAltitudeAGL();
                break;
            case HotkeyAction.ReadAltitudeMSL:
                simConnectManager.RequestAltitudeMSL();
                break;
            case HotkeyAction.ReadAirspeedIndicated:
                simConnectManager.RequestAirspeedIndicated();
                break;
            case HotkeyAction.ReadAirspeedTrue:
                simConnectManager.RequestAirspeedTrue();
                break;
            case HotkeyAction.ReadGroundSpeed:
                simConnectManager.RequestGroundSpeed();
                break;
            case HotkeyAction.ReadMachSpeed:
                simConnectManager.RequestMachSpeed();
                break;
            case HotkeyAction.ReadLastLandingRate:
            {
                // Read straight from the persistent touchdown-velocity cache (ft/s × 60 = fpm).
                // The value is latched by the sim at touchdown and survives until the next landing.
                // Gated on a touchdown edge actually OBSERVED this session (HasLanding) — the
                // SimVar can hold a junk latched value at a runway spawn.
                double? td = simConnectManager.GetCachedVariableValue("PLANE_TOUCHDOWN_NORMAL_VELOCITY");
                if (landingRateAnnouncer.HasLanding && td.HasValue && System.Math.Abs(td.Value) > 0.01)
                {
                    int fpm = (int)System.Math.Round(System.Math.Abs(td.Value) * 60.0);
                    announcer.AnnounceImmediate($"Landing rate {fpm} feet per minute.");
                }
                else
                {
                    announcer.AnnounceImmediate("No landing recorded this session.");
                }
                break;
            }
            case HotkeyAction.ReadLastLandingPeakG:
            {
                double? g = landingRateAnnouncer.LastPeakG;
                if (g.HasValue)
                {
                    announcer.AnnounceImmediate(FormattableString.Invariant($"Landing g-force {g.Value:F2} g."));
                }
                else
                {
                    announcer.AnnounceImmediate("No landing recorded this session.");
                }
                break;
            }
            case HotkeyAction.ReadVerticalSpeed:
                simConnectManager.RequestVerticalSpeed();
                break;
            case HotkeyAction.ReadBankAngle:
                simConnectManager.RequestBankAngle();
                break;
            case HotkeyAction.ReadPitch:
                simConnectManager.RequestPitch();
                break;
            case HotkeyAction.ReadHeadingMagnetic:
                simConnectManager.RequestHeadingMagnetic();
                break;
            case HotkeyAction.ReadHeadingTrue:
                simConnectManager.RequestHeadingTrue();
                break;
            case HotkeyAction.RunwayTeleport:
                ShowRunwayTeleportDialog();
                break;
            case HotkeyAction.GateTeleport:
                ShowGateTeleportDialog();
                break;
            case HotkeyAction.LocationInfo:
                ShowLocationInfoDialog();
                break;
            case HotkeyAction.ReadNearestCity:
                AnnounceNearestCity(userInitiated: true);
                break;
            case HotkeyAction.SimBriefBriefing:
                OpenSimBriefBriefing();
                break;
            case HotkeyAction.ShowTcasWindow:
                OpenTcasWindow();
                break;
            case HotkeyAction.AnnounceTcasTraffic:
                AnnounceTrackedTcasTraffic();
                break;
            case HotkeyAction.ShowWeatherRadar:
                OpenWeatherRadarWindow();
                break;
            case HotkeyAction.ShowVolanta:
                OpenVolantaWindow();
                break;
            case HotkeyAction.ReadOutsideTemperature:
                simConnectManager.RequestOutsideTemperature();
                break;
            case HotkeyAction.ReadSquawkCode:
                simConnectManager.RequestSquawkCode();
                break;
            case HotkeyAction.SelectDestinationRunway:
                ShowDestinationRunwayDialog();
                break;
            case HotkeyAction.ReadDestinationRunwayDistance:
                RequestDestinationRunwayDistance();
                break;
            case HotkeyAction.ReadILSGuidance:
                RequestILSGuidance();
                break;
            case HotkeyAction.ReadWindInfo:
                RequestWindInfo();
                break;
            case HotkeyAction.ReadNavRadioInfo:
                RequestNavRadioInfo();
                break;
            case HotkeyAction.ShowMETARReport:
                ShowMETARReportDialog();
                break;
            case HotkeyAction.ShowColdTempCorrection:
                ShowColdTempCorrectionDialog();
                break;
            case HotkeyAction.ShowChecklistECL:
                ShowChecklistECLDialog();
                break;
            case HotkeyAction.ShowFirstOfficer:
                ShowFirstOfficerFromHotkey();
                break;
            case HotkeyAction.ShowElectronicFlightBag:
                ShowElectronicFlightBagDialog();
                break;
            case HotkeyAction.ShowFenixMCDU:
                // Single "show MCDU" hotkey routed by the currently-selected
                // aircraft. The action's enum name is historical (it was added
                // for Fenix first); FBW A380 reuses the same chord.
                if (currentAircraft is IPMDGAircraft && simConnectManager.PMDGDataManager != null)
                {
                    ShowPMDGCDUDialog();
                }
                else if (currentAircraft?.AircraftCode == "FBW_A380")
                {
                    ShowFBWA380MCDUDialog();
                }
                else if (currentAircraft?.AircraftCode == "HS_787")
                {
                    ShowHS787FMCDialog();
                }
                else if (currentAircraft?.AircraftCode == "IFLY_737MAX8")
                {
                    // iFly 737 MAX8 — CDU screen from the iFly SDK shared memory.
                    ShowIFlyCDUDialog();
                }
                else if (currentAircraft?.AircraftCode == "TFDI_MD11")
                {
                    // MD-11 — all three MCDUs as text from the MD11MCDU client data area.
                    ShowMd11McduDialog();
                }
                else if (currentAircraft?.AircraftCode == "BBS_757")
                {
                    // BlueBird 757 — both CDUs as text from the aircraft's Comm Bus, over Coherent.
                    ShowBBS757CduDialog();
                }
                else if (currentAircraft?.AircraftCode == "A320" || currentAircraft?.AircraftCode == "HW_A330")
                {
                    // The Headwind A330 MCDU is the same FBW instrument (the Coherent view
                    // "A339X_MCDU" — FlightInfoMcduView — and the same SimBridge relay), so
                    // the A320 MCDU service/form serve it with only the view name changed.
                    ShowFlyByWireMCDUDialog();
                }
                else
                {
                    ShowFenixMCDUDialog();
                }
                break;
            case HotkeyAction.ShowPMDGEFB:
                if (currentAircraft?.AircraftCode == "BBS_757")
                {
                    // BlueBird 757 — the tablet window while a simulator runs, BlueBird's settings window while none does.
                    // First, so no broader test (an interface check) can ever take the 757's Shift+T.
                    ShowBBS757EfbDialog();
                }
                else if (currentAircraft is IniBuildsA350Definition)
                {
                    // The A350's EFB tablet, the captain's (2.0.0; the OIS is on Alt+T).
                    ShowA350EfbDialog(firstOfficer: false);
                }
                else if (currentAircraft is IPMDGAircraft pmdgEFB && pmdgEFB.HasEFBSupport)
                {
                    // The PMDG tablet: one per crew side over the Coherent debugger.
                    ShowPmdgCoherentEfbDialog(firstOfficer: false);
                }
                else if (currentAircraft?.AircraftCode == "FBW_A380")
                {
                    ShowFbwEfbDialog();
                }
                else if (currentAircraft?.AircraftCode == "HS_787")
                {
                    announcer.AnnounceImmediate("787 E F B not available.");
                }
                else if (currentAircraft?.AircraftCode == "TFDI_MD11")
                {
                    // MD-11 EFB — a Coherent view from the separate tfdidesign-aircraft-efb
                    // package, read through the same debugger transport as the PMDG tablet.
                    ShowMd11EfbDialog();
                }
                else if (currentAircraft?.AircraftCode == "IFLY_737MAX8")
                {
                    // iFly SP1 EFB — served over HTTP by the iFly EFB process, hosted in WebView2.
                    ShowIFlyEfbDialog();
                }
                else if (currentAircraft?.AircraftCode == "A320" || currentAircraft?.AircraftCode == "HW_A330")
                {
                    // Unified flyPad: the A320 (and the Headwind A330 fork) use the SAME
                    // generic WebView2 form + CoherentEFBClient as the A380 (all drive the
                    // one shared coherent-flypad-agent.js over the "- EFB" Coherent view).
                    ShowFbwEfbDialog();
                }
                else if (currentAircraft?.AircraftCode == "FENIX_A320CEO")
                {
                    // The Fenix EFB web UI is not screen-reader accessible on its own, so we host
                    // the live site directly and inject an accessibility layer into it (no
                    // scraping/shim like the FBW flyPad).
                    ShowFenixEFBDialog();
                }
                break;
            case HotkeyAction.ShowPMDGEFBFirstOfficer:
                if (currentAircraft is IniBuildsA350Definition)
                    ShowA350EfbDialog(firstOfficer: true);   // the first officer's EFB tablet (the OIS is on Alt+Shift+T)
                else if (currentAircraft is IPMDGAircraft pmdgEfbFo && pmdgEfbFo.HasEFBSupport)
                    ShowPmdgCoherentEfbDialog(firstOfficer: true);
                break;
            case HotkeyAction.ShowA350Ois:
                // Alt+T (input mode). Reached on another aircraft only when the aircraft did not take it: today only the A350 has an OIS window.
                if (currentAircraft is IniBuildsA350Definition)
                    ShowA350OisDialog(firstOfficer: false);
                else
                    announcer.AnnounceImmediate("The OIS window is only on the A350.");
                break;
            case HotkeyAction.ShowA350OisFirstOfficer:
                // Alt+Shift+T (input mode).
                if (currentAircraft is IniBuildsA350Definition)
                    ShowA350OisDialog(firstOfficer: true);
                else
                    announcer.AnnounceImmediate("The OIS window is only on the A350.");
                break;
            case HotkeyAction.ShowRMP:
                if (currentAircraft is FlyByWireA380Definition)
                {
                    ShowFBWA380RmpDialog();
                }
                else
                {
                    announcer.AnnounceImmediate("The Radio Management Panel window is only available on the A380 and the A350.");
                }
                break;
            case HotkeyAction.ShowDCDU:
                if (currentAircraft?.AircraftCode == "A320" || currentAircraft?.AircraftCode == "HW_A330")
                {
                    // The Headwind A330 fork shares the whole A32NX DCDU surface: the
                    // CoherentEvalClient "DCDU" title needle substring-matches its
                    // A339X_DCDU view, the scrape targets the svg.dcdu markup (CSS
                    // class, not element name), and the soft keys fire the fork-shared
                    // H:A32NX_DCDU_* events.
                    ShowA32NXDcduDialog();
                }
                else
                {
                    announcer.AnnounceImmediate("The DCDU window is only available on the A32NX, the Headwind A330 and the Fenix; on the A350 this key opens its ATC mailbox.");
                }
                break;
            case HotkeyAction.ShowAircraftWindows:
                // Reached only when the aircraft did not handle the key (today the Fenix A320 and the A350
                // are the aircraft with a window list). Say so: a silent key reads as a broken one.
                announcer.AnnounceImmediate("This aircraft has no extra windows.");
                break;
            case HotkeyAction.ShowOANS:
                if (currentAircraft?.AircraftCode == "FBW_A380")
                {
                    ShowFBWA380OansDialog();
                }
                else
                {
                    // The A350 has its airport map in its ND window, on Alt+N with every ND function (plan 26).
                    announcer.AnnounceImmediate("The airport map is only available on the A380; on the A350 it is in the ND window, output Alt+N.");
                }
                break;
            case HotkeyAction.ShowStandbyNavDisplay:
                // Alt+Shift+N reaches here only when the aircraft did not take it: today only the A350 has a standby navigation display window.
                announcer.AnnounceImmediate("The standby navigation display window is only on the A350.");
                break;
            case HotkeyAction.ShowTrackFixWindow:
                ShowTrackFixDialog();
                break;
            case HotkeyAction.ToggleTakeoffAssist:
                ToggleTakeoffAssist();
                break;
            case HotkeyAction.ToggleHandFlyMode:
                ToggleHandFlyMode();
                break;
            case HotkeyAction.ToggleVisualGuidance:
                ToggleVisualGuidance();
                break;
            case HotkeyAction.ToggleWaypointFlightDirector:
                ToggleWaypointFlightDirector();
                break;
            case HotkeyAction.ToggleSlipCue:
                ToggleSlipCue();
                break;
            case HotkeyAction.ReadTargetFPM:
                if (visualGuidanceManager.IsActive)
                {
                    // The phase, the sideways position, then the vertical (VG-22), e.g.
                    // "On final, 6.2 miles. On the centreline. 40 feet high, target 750 down."
                    announcer.AnnounceImmediate(visualGuidanceManager.GetStatusReadout());
                }
                else
                {
                    announcer.AnnounceImmediate("Visual guidance not active");
                }
                break;
            case HotkeyAction.ReadTrackSlot1:
                ReadTrackedWaypoint(1);
                break;
            case HotkeyAction.ReadTrackSlot2:
                ReadTrackedWaypoint(2);
                break;
            case HotkeyAction.ReadTrackSlot3:
                ReadTrackedWaypoint(3);
                break;
            case HotkeyAction.ReadTrackSlot4:
                ReadTrackedWaypoint(4);
                break;
            case HotkeyAction.ReadTrackSlot5:
                ReadTrackedWaypoint(5);
                break;
            case HotkeyAction.DescribeScene:
                DescribeSceneAsync();
                break;
            case HotkeyAction.TaxiAssistForm:
                ShowTaxiAssistForm();
                break;
            case HotkeyAction.TaxiStatus:
                // Y — rolling current status from live position (current taxiway, next turn,
                // distance to destination). Recomputed on every press from the route + position.
                // While docking owns the final approach, report ITS distance to the precise
                // stop — not taxi's distance to the route-end node — so the status never
                // contradicts the live docking countdown ("25 m to gate" vs "20 m to stop").
                if (dockingGuidanceManager.IsActive)
                {
                    string dockStatus = dockingGuidanceManager.GetStatusAnnouncement();
                    announcer.AnnounceImmediate(string.IsNullOrEmpty(dockStatus)
                        ? taxiGuidanceManager.GetStatusAnnouncement()
                        : dockStatus);
                }
                else
                {
                    announcer.AnnounceImmediate(taxiGuidanceManager.GetStatusAnnouncement());
                }
                break;
            case HotkeyAction.TaxiRepeat:
                // Ctrl+Y — replays the most recent actionable instruction (turn callout,
                // hold-short, taxiway change, lineup, arrival, etc.) verbatim. Distinct from
                // TaxiStatus: that recomputes a snapshot; this gives back exactly what the
                // pilot just heard, useful when the announcement was clipped by another sound.
                announcer.AnnounceImmediate(taxiGuidanceManager.RepeatLastInstruction());
                break;
            case HotkeyAction.TaxiContinue:
                taxiGuidanceManager.ContinuePastHoldShort();
                break;
            case HotkeyAction.TaxiHoldShort:
                // Input Alt+Y — ATC took a crossing back: the stop at the next cleared runway is put back, or the manager
                // says the aircraft is past the line or names the next stop. Speaks for itself; never clears a runway.
                taxiGuidanceManager.HoldShortOfNextClearedRunway();
                break;
            case HotkeyAction.TaxiStop:
                taxiGuidanceManager.StopGuidance();
                dockingGuidanceManager?.SetDestinationGate(null);
                simConnectManager.StopTaxiGuidanceMonitoring();
                announcer.AnnounceImmediate("Taxi guidance stopped.");
                break;
            case HotkeyAction.TaxiWhereAmI:
                AnnounceWhereAmI();
                break;
            case HotkeyAction.LookAround:
                AnnounceLookAround();
                break;
            case HotkeyAction.ShowSurroundings:
                ShowSurroundingsWindow();
                break;
            case HotkeyAction.AnnounceGroundTraffic:
                groundTrafficMonitor.AnnounceNearestTrafficSummary();
                break;
            case HotkeyAction.LandingExitPlanner:
                ShowLandingExitForm();
                break;
            case HotkeyAction.ShowAccessGSX:
                ShowAccessGSXForm();
                break;
            case HotkeyAction.ReadGsxTooltip:
                ReadLatestGsxTooltip();
                break;
            // Fire-and-forget by design: each of these owns a top-level try/catch and
            // reports its own failure, so nothing escapes unobserved.
            case HotkeyAction.SayIntentionsLastTransmission:
                _ = AnnounceSayIntentionsLastTransmissionAsync();
                break;
            case HotkeyAction.SayIntentionsAssignedStatus:
                _ = AnnounceSayIntentionsAssignedStatusAsync();
                break;
            case HotkeyAction.SayIntentionsBuildTaxiRoute:
                _ = BuildTaxiRouteFromSayIntentionsAsync();
                break;
            case HotkeyAction.ToggleVatsimAnnouncements:
            {
                if (vatsimService == null || !vatsimService.IsEnabled)
                {
                    // Say why nothing happened rather than being a silent dead key.
                    announcer.AnnounceImmediate("VATSIM announcements are turned off in Settings");
                    break;
                }
                bool muted = vatsimService.ToggleMute();
                announcer.AnnounceImmediate(muted
                    ? "VATSIM announcements muted"
                    : "VATSIM announcements unmuted");
                break;
            }
            // Note: FCU push/pull, autopilot toggles, FCU set value dialogs, and A32NX-specific hotkeys
            // are now handled by the aircraft definition via HandleHotkeyAction()
        }
    }

    private void OnOutputHotkeyModeChanged(object? sender, HotkeyModeEventArgs e)
    {
        if (e.Status == HotkeyModeStatus.Activated)
            announcer.AnnounceImmediate("output");
        else if (e.Status == HotkeyModeStatus.Cancelled)
            announcer.AnnounceImmediate("cancelled");
    }

    private void OnInputHotkeyModeChanged(object? sender, HotkeyModeEventArgs e)
    {
        if (e.Status == HotkeyModeStatus.Activated)
            announcer.AnnounceImmediate("input");
        else if (e.Status == HotkeyModeStatus.Cancelled)
            announcer.AnnounceImmediate("cancelled");
    }

    private void ToggleTakeoffAssist()
    {
        if (!simConnectManager.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        // Request current position for takeoff assist toggle
        simConnectManager.RequestPositionForTakeoffAssist();
    }

    private void OnTakeoffAssistActiveChanged(object? sender, bool isActive)
    {
        if (isActive)
        {
            // If taxi guidance is still running (e.g. pilot stayed in LiningUp state after
            // reaching the runway), stop it now — otherwise both systems compete for the
            // steering tone channel during takeoff roll and the pilot hears two tones.
            if (taxiGuidanceManager.State != TaxiGuidanceState.Inactive)
            {
                taxiGuidanceManager.StopGuidance();
            }

            // The flight is departing — clear any docking destination from the previous
            // arrival. Without this the gate (and a latched Docking/Stopped state) survived
            // the whole flight: on landing, the rollout's position frames fed docking a stale
            // departure-airport gate and could keep the landing-exit steering tone muted.
            // (The Stopped state also self-heals on absolute distance now, but takeoff is the
            // unambiguous "previous arrival is over" boundary — clear it here.)
            dockingGuidanceManager?.SetDestinationGate(null);

            // Start monitoring position, pitch, and IAS for takeoff assist
            simConnectManager.StartTakeoffAssistMonitoring();
        }
        else
        {
            // Takeoff Assist off for ANY reason (manual toggle, settings-driven
            // recreation) voids a pending liftoff → Hand Fly handoff — the
            // handoff exists to hand over FROM an active Takeoff Assist. Without
            // this, a reject-and-retry inside the confirm window (deactivate,
            // re-arm for the second attempt) could see the zombie timer kill the
            // just-re-armed assist. The fire-time gates re-check anyway; this
            // stops the timer (and invalidates an in-flight confirm) at the
            // semantically-correct edge.
            _liftoffHandoffTimer?.Stop();
            _liftoffHandoffConfirmToken++;

            // Stop monitoring
            simConnectManager.StopTakeoffAssistMonitoring();
        }
    }

    private void OnTakeoffRunwayReferenceSet(object? sender, TakeoffRunwayReferenceEventArgs e)
    {
        // Set the runway reference in the takeoff assist manager when user teleports to a runway
        takeoffAssistManager.SetRunwayReference(e.ThresholdLat, e.ThresholdLon,
            e.RunwayHeadingTrue, e.RunwayHeadingMagnetic,
            e.RunwayID, e.AirportICAO);
    }

    /// <summary>
    /// Fires when TaxiGuidanceManager detects the aircraft has become lined up
    /// on its destination runway (one-shot per route). Auto-activates Takeoff
    /// Assist when the user setting permits, via the standard CTRL+T flow.
    /// </summary>
    private void OnTaxiGuidanceRequestTakeoffAssistAutoActivate(
        object? sender, TakeoffAssistAutoActivateEventArgs e)
    {
        // Marshal to the UI thread — the event is raised from a SimConnect-
        // thread UpdatePosition callback (inside _stateLock), but we touch
        // takeoffAssistManager / announcer / SettingsManager.Current here.
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() =>
                OnTaxiGuidanceRequestTakeoffAssistAutoActivate(sender, e)));
            return;
        }

        if (!SettingsManager.Current.TakeoffAssistAutoActivateOnLineup) return;
        if (takeoffAssistManager.IsActive) return;
        if (!_lastOnGround) return;

        // e.RunwayId / e.AirportIcao are informational only; the actual
        // reference seeding goes through TryGetRunwayLineupReference in the
        // POSITION_FOR_TAKEOFF_ASSIST reply handler.

        // Tell the pilot WHY takeoff assist is coming on — they didn't press
        // a key, and a sudden system-initiated activation needs a verbal
        // breadcrumb. The standard "Takeoff assist active, runway X at Y"
        // callout follows from Toggle() once the position request returns.
        announcer.AnnounceImmediate("Lined up. Activating takeoff assist.");

        // Re-uses the same path as CTRL+T: the POSITION_FOR_TAKEOFF_ASSIST
        // reply handler will see takeoffAssistManager.HasRunwayReference == false,
        // probe TryGetRunwayLineupReference (which succeeds because the event
        // fires AT the lineup-aligned moment), seed the reference, and call
        // Toggle. No special-case wiring needed.
        simConnectManager.RequestPositionForTakeoffAssist();
    }

    private void ToggleHandFlyMode()
    {
        if (!simConnectManager.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        handFlyManager.Toggle();
    }

    private void OnHandFlyModeActiveChanged(object? sender, bool isActive)
    {
        if (isActive)
        {
            // Start monitoring pitch, bank, and optionally heading/VS
            simConnectManager.StartHandFlyMonitoring(handFlyManager.MonitorHeading, handFlyManager.MonitorVerticalSpeed);

            // Register global H, V, Q hotkeys for quick access during hand fly mode
            bool hotkeysRegistered = hotkeyManager.RegisterHandFlyHotkeys();
            // Recorded for the liftoff auto-handoff: its breadcrumb's
            // AnnounceImmediate cancels pending speech, which would silently
            // swallow the standalone warning below — the handoff folds the
            // warning into the breadcrumb instead.
            _handFlyQuickKeysRegistered = hotkeysRegistered;
            if (!hotkeysRegistered)
            {
                // Registration failed - another application holds one of the quick-access keys,
                // or output mode was already active. The warning fragment is shared with the
                // liftoff handoff's cue, which folds it into its own utterance — one wording, so
                // the pilot cannot hear two different phrasings for one condition depending on
                // how hand fly was armed. It names neither the keys nor a remedy; which keys
                // hand fly captures is documentation, not something to recite on every failure.
                announcer.Announce($"Hand fly mode active, {LiftoffHandoffBreadcrumb.QuickKeysWarning}.");
            }
        }
        else
        {
            // Stop monitoring
            simConnectManager.StopHandFlyMonitoring();

            // Unregister global H, V, Q hotkeys
            hotkeyManager.UnregisterHandFlyHotkeys();

            // Visual guidance is now independent of HandFly mode — do NOT stop it just
            // because HandFly is being toggled off. VG runs its own attitude monitoring
            // (VISUAL_GUIDANCE_PITCH / VISUAL_GUIDANCE_BANK) and has nothing to lose from
            // HandFly going inactive. If anything, HandFly turning off makes VG audio
            // cleaner because there are now only two tones playing instead of three.
        }
    }

    private void ToggleVisualGuidance()
    {
        if (!simConnectManager.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator");
            return;
        }

        visualGuidanceManager.Toggle();
    }

    private void OnVisualGuidanceActiveChanged(object? sender, bool isActive)
    {
        if (isActive)
        {
            // Validation: visual guidance no longer requires HandFly mode — it monitors its
            // own pitch/bank/heading via VISUAL_GUIDANCE_DATA. Decoupled per pilot feedback that
            // HandFly's single tone interfered with VG's dual tones, making it hard to tell
            // which tone to follow. If HandFly happens to also be active, its tone is paused
            // for the duration of VG (see HandFlyManager.SuppressAudio).
            // Use Stop(announce: false) — Toggle has already flipped isActive=true but the user
            // never actually had a running guidance session, so the public "Visual guidance off"
            // callout would be misleading after a validation error.
            var runway = simConnectManager.GetDestinationRunway();
            var airport = simConnectManager.GetDestinationAirport();
            if (runway == null)
            {
                announcer.Announce("No destination runway selected");
                visualGuidanceManager.Stop(announce: false);
                return;
            }
            // Defensive: Initialize() dereferences the airport (MagVar / Altitude). Runway and
            // airport are set as a pair today, so this won't currently fire, but guarding here
            // mirrors the runway check and prevents an NPE if that invariant ever changes.
            if (airport == null)
            {
                announcer.Announce("No destination airport selected");
                visualGuidanceManager.Stop(announce: false);
                return;
            }

            // Mutual exclusion: Visual Guidance and the Waypoint Flight Director share the
            // dual-tone engine and the 505 stream; only one runs at a time. Stop the FD if active
            // (its Stop releases its stream claim + resumes HandFly; we re-suppress below).
            if (waypointFdManager.IsActive)
                waypointFdManager.Stop(announce: false);

            // Task 1 — Destination prefetch (silent, fire-and-forget; claimed only while online data is on)
            if (_augmentingProvider?.Enabled == true && _augmentPrefetched.Add(airport.ICAO))
                _ = _augmentingProvider?.PrefetchAsync(airport.ICAO, force: true);

            // Get user preferences from settings
            var settings = MSFSBlindAssist.Settings.SettingsManager.Current;
            var guidanceToneWaveform = settings.VisualGuidanceToneWaveform;
            var guidanceVolume = settings.VisualGuidanceToneVolume;

            // Initialize visual guidance with runway, audio preferences (desired + optional follower tone),
            // and aircraft-specific tunables from the current aircraft definition.
            visualGuidanceManager.Initialize(
                runway, airport,
                guidanceToneWaveform, guidanceVolume,
                settings.VisualGuidanceCurrentToneWaveform,
                settings.VisualGuidanceCurrentToneVolume,
                settings.VisualGuidanceHardPanTone,
                currentAircraft.GetVisualGuidanceProfile(),
                currentAircraft.AircraftName,
                simConnectManager.DetectedSimulatorVersion,
                settings.VisualGuidanceCenteredToneEnabled,
                settings.VisualGuidanceCenteredToneWaveform);
            // The air/ground state as of now, before the first update (the SIM_ON_GROUND handler
            // keeps it current): pressed on the ground, there is nothing to flare.
            visualGuidanceManager.UpdateOnGround(_lastOnGround);

            // Start monitoring position variables (ref-counted: shared with the Waypoint FD).
            simConnectManager!.AcquireVisualGuidanceMonitoring();
            _vgHoldsStream = true;

            // Silence HandFly's tone if it's also active — VG's two tones use the same
            // Hz/pan mapping as HandFly's single tone, and pilots reported the three tones
            // together were impossible to follow. Announcements (if HandFly's feedback mode
            // includes them) still fire. Idempotent — no-op if HandFly was already silent.
            handFlyManager.SuppressAudio();
            _vgSuppressedHandFly = true;

            // Register the quick-access hotkey set (H, V, Q, S, D, B, P, A, F). The set is
            // shared with HandFly — VG is a hand-flying scenario with extra audio guidance, so
            // the same per-key readouts apply. The shared registration is reference-counted
            // inside HotkeyManager, so activating both modes is conflict-free; whichever
            // deactivates last releases the keys. If a key fails to register (some other app
            // is holding it globally), the user is told to fall back to output mode.
            bool allQuickKeysRegistered = hotkeyManager.RegisterVisualGuidanceHotkeys();
            if (!allQuickKeysRegistered)
            {
                announcer.Announce("Visual guidance active. Some quick-access keys unavailable; use output mode.");
            }
        }
        else
        {
            // Stop monitoring (ref-counted) — only if VG actually acquired (not on a validation abort).
            if (_vgHoldsStream)
            {
                simConnectManager.ReleaseVisualGuidanceMonitoring();
                _vgHoldsStream = false;
            }

            // Release VG's claim on the quick-access hotkey set. If HandFly is still active,
            // its claim keeps the keys registered; if not, this drops the ref count to zero
            // and unregisters all 9 keys.
            hotkeyManager.UnregisterVisualGuidanceHotkeys();

            // Resume HandFly's tone if HandFly is still active and its feedback mode wants
            // tones — but only if VG actually suppressed it (not on a validation abort, and not
            // while the FD holds the suppression). Idempotent. Prevents un-muting HandFly under a
            // running FD when a VG activation aborts (no runway) after the FD was already active.
            // ...and NOT while the manual-landing flare assist is engaged (main): VG
            // auto-deactivates on the touchdown edge while the flare assist's rollout pan tone
            // is running, so unmuting HandFly here would stack a second tone on the rollout.
            // The flare assist's own EngagedChanged(false) resumes HandFly when it ends.
            // The ownership flag still clears either way — this feature is done with it.
            if (_vgSuppressedHandFly)
            {
                if (!flareAssistManager.IsEngaged) handFlyManager.ResumeAudio();
                _vgSuppressedHandFly = false;
            }
        }
    }

    private void ToggleWaypointFlightDirector()
    {
        if (!simConnectManager.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator");
            return;
        }

        waypointFdManager.Toggle();
    }

    private void ToggleSlipCue()
    {
        _slipCueOn = !_slipCueOn;
        if (_slipCueOn)
        {
            // TURN_COORDINATOR_BALL is a DeferredSubscription var — it does not stream at all until
            // this call, so the cue costs nothing (no SIM_FRAME traffic, no per-frame dispatch) for
            // the majority of users who never switch it on.
            simConnectManager.StartDeferredVariableMonitoring("TURN_COORDINATOR_BALL");
            slipCueGenerator.Start(MSFSBlindAssist.Settings.SettingsManager.Current.SlipCueVolume);
            announcer.AnnounceImmediate("Rudder coordination ticks on");
        }
        else
        {
            simConnectManager.StopDeferredVariableMonitoring("TURN_COORDINATOR_BALL");
            slipCueGenerator.Stop();
            announcer.AnnounceImmediate("Rudder coordination ticks off");
        }
    }

    private void OnWaypointFdActiveChanged(object? sender, bool isActive)
    {
        if (isActive)
        {
            // The FD walks the tracked Shift+F slots in order (starting at the first FILLED slot,
            // skipping gaps). If NO slot holds a waypoint there is nothing to track — don't activate a
            // dead tone. Stop(announce:false) because the public "Flight director off" callout would be
            // misleading after this guard (the pilot never had a running session).
            if (!waypointTracker.HasAnyWaypoint())
            {
                announcer.Announce("No waypoints to track");
                waypointFdManager.Stop(announce: false);
                return;
            }

            // Mutual exclusion: stop Visual Guidance if it's running (shared dual-tone + 505 stream).
            if (visualGuidanceManager.IsActive)
                visualGuidanceManager.Stop(announce: false);

            // Silence HandFly's single tone while the FD runs — the FD's two tones use the same
            // Hz/pan mapping; three tones together are impossible to follow. Idempotent.
            handFlyManager.SuppressAudio();
            _fdSuppressedHandFly = true;

            // Initialize with the aircraft's FD tuning profile + the user's tone preferences.
            var settings = MSFSBlindAssist.Settings.SettingsManager.Current;
            waypointFdManager.Initialize(
                waypointTracker,
                currentAircraft.GetWaypointFlightDirectorProfile(),
                settings.WaypointFdToneWaveform, settings.WaypointFdToneVolume,
                settings.WaypointFdCurrentToneWaveform, settings.WaypointFdCurrentToneVolume,
                settings.WaypointFdHardPanTone, settings.WaypointFdApAutoMute,
                settings.WaypointFdCenteredToneEnabled, settings.WaypointFdCenteredToneWaveform);

            // Acquire the shared VISUAL_GUIDANCE_DATA (req 505) stream (ref-counted).
            simConnectManager!.AcquireVisualGuidanceMonitoring();
            _fdHoldsStream = true;

            // Claim the shared quick-access hotkey set (H, V, Q, S, D, B, P, A, F), exactly as
            // Visual Guidance does above. Flying the FD IS hand-flying — the per-key readouts are
            // as useful here as in HandFly or VG, and the pilot should not have to switch HandFly
            // on first just to get them. The registration is reference-counted inside
            // HotkeyManager, so holding it alongside HandFly and/or VG is conflict-free and
            // whichever mode deactivates last releases the keys. (The method is named for VG for
            // historical reasons; the SET is shared, not VG-specific.)
            _fdHoldsQuickKeys = hotkeyManager.RegisterVisualGuidanceHotkeys();
            if (!_fdHoldsQuickKeys)
            {
                // Partial registration still holds whatever DID register, so the release below
                // must run either way — track the claim, not the success.
                _fdHoldsQuickKeys = true;
                announcer.Announce("Some quick-access keys unavailable; use output mode.");
            }
        }
        else
        {
            // Release only if the FD actually acquired (not on the empty-slot validation abort),
            // so we never stop the stream out from under an active Visual Guidance session.
            if (_fdHoldsStream)
            {
                simConnectManager.ReleaseVisualGuidanceMonitoring();
                _fdHoldsStream = false;
            }

            // Drop the FD's claim on the quick-access set. HandFly's or VG's claim keeps the keys
            // registered if either is still running; this only unregisters when the count hits zero.
            if (_fdHoldsQuickKeys)
            {
                hotkeyManager.UnregisterVisualGuidanceHotkeys();
                _fdHoldsQuickKeys = false;
            }

            // Resume HandFly's tone if HandFly is still active — but only if the FD actually
            // suppressed it (not on the empty-slot validation abort). Idempotent.
            // Same flare-assist carve-out as the VG path above: the hazard (stacking a tone on
            // the rollout) is identical whichever feature held the suppression, and the flare
            // assist resumes HandFly itself when it disengages.
            if (_fdSuppressedHandFly)
            {
                if (!flareAssistManager.IsEngaged) handFlyManager.ResumeAudio();
                _fdSuppressedHandFly = false;
            }
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // A held Enter presses a PressOncePerKey panel button once: its auto-repeats are swallowed
        // here, before the button takes them (the MD-11's trim buttons, one trim step per press).
        if (keyData == Keys.Enter
            && (msg.LParam.ToInt64() & 0x40000000) != 0   // WM_KEYDOWN bit 30: the key was already down
            && Control.FromHandle(msg.HWnd) is Button heldButton
            && currentAircraft != null
            && currentAircraft.GetVariables().TryGetValue(heldButton.Name, out var heldDef)
            && heldDef.PressOncePerKey)
        {
            return true;
        }

        // Handle local navigation hotkeys first (only work when app is in focus)
        if (keyData == (Keys.Control | Keys.D1))
        {
            sectionsListBox.Focus();
            return true;
        }
        else if (keyData == (Keys.Control | Keys.D2))
        {
            panelsListBox.Focus();
            return true;
        }
        // Ctrl+3 jumps straight to the current panel's Status Display field, mirroring
        // Ctrl+1 (sections list) / Ctrl+2 (panels list). Status displays are the primary
        // readout for the A320/A380, so a one-key jump to them is high-value.
        //
        // No conflict with the FCU "Pull Speed" global hotkey (also Ctrl+3): that hotkey
        // is only registered while INPUT mode is active, and a registered global hotkey
        // consumes the keystroke before ProcessCmdKey sees it — so this branch only fires
        // when input mode is OFF. This is the exact same coexistence the existing Ctrl+1/
        // Ctrl+2 panel-nav already relies on against FCU Pull-Heading/Pull-Altitude.
        else if (keyData == (Keys.Control | Keys.D3))
        {
            if (currentControls.TryGetValue("_DISPLAY_", out var dispCtrl) && dispCtrl is ListBox dispBox)
            {
                bool wasFocused = dispBox.Focused;
                dispBox.Focus();
                // If the list is empty (OnRequest display vars don't auto-update until a
                // refresh), pull live content so the user lands on real status rather than a
                // blank list. The refresh is silent; the screen reader reads the list itself.
                // If it already has content (continuously-monitored vars / a prior refresh),
                // leave it untouched so NVDA reads the current value immediately. Focus() just
                // rebuilt the SD-page snapshot through the list's GotFocus unless the list
                // already had focus, so the refresh does not rebuild it a second time.
                if (dispBox.Items.Count == 0)
                    RefreshDisplayNow(dispBox, "Ctrl+3", rebuildSnapshot: wasFocused);
            }
            else
            {
                announcer.AnnounceImmediate("No status display on this panel.");
            }
            return true;
        }
        // F5 refreshes the current panel's Status Display at once, from the list or from the
        // edit field/combo you're on, without moving focus. The list also updates itself live.
        // A held F5 refreshes once: its auto-repeats would re-read the whole panel about 30 times
        // a second. The refresh changes nothing the screen reader would say, so it is confirmed
        // once ([CORE-7]), as the E/WD window's F5 is.
        else if (keyData == Keys.F5 &&
                 currentControls.TryGetValue("_DISPLAY_", out var refreshCtrl) &&
                 refreshCtrl is ListBox refreshList)
        {
            bool isAutoRepeat = (msg.LParam.ToInt64() & 0x40000000) != 0;   // WM_KEYDOWN bit 30: the key was already down
            if (!isAutoRepeat && RefreshDisplayNow(refreshList, "F5"))
                announcer.Announce("Status display refreshed");
            return true;
        }

        // Let hotkey manager process other hotkeys
        if (hotkeyManager.ProcessKeyDown(keyData))
        {
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        // Process hotkey messages first
        if (hotkeyManager != null && hotkeyManager.ProcessWindowMessage(ref m))
        {
            return;
        }
        
        // Then process SimConnect messages
        if (simConnectManager != null)
        {
            simConnectManager.ProcessWindowMessage(ref m);
        }

        // GSX no longer has a SimConnect client to pump here: the Couatl Remote API
        // carries menu/tooltip/settings AND (Spec 2) gate selection/list, and the
        // retained SetGate_* confirmation client that used to need this WndProc route
        // (WM_USER 0x0403) was deleted along with the menu-walking GsxGateSelector that
        // was its only consumer — gate.select's own synchronous result payload replaced
        // the SetGate_* polling entirely.

        base.WndProc(ref m);
    }
}
