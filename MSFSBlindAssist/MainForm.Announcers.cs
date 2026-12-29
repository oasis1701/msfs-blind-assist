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
using MSFSBlindAssist.Services.Geography;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.Patching;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist;

public partial class MainForm
{
    /// <summary>
    /// A continuous batch has finished dispatching. Every definition hears about every delivery
    /// (IAircraftDefinition.OnContinuousBatchDelivered — the MD-11 counts them as the evidence
    /// its context-reset seed pass waits for); then, if the current definition is holding an
    /// announcement that was waiting on a variable in THIS batch, that variable is now current
    /// for this sample, so let the definition speak it.
    ///
    /// This is what replaced a wall-clock timer on the FBW armed-ALT call-out: the qualifier
    /// that names it rides a different batch on the A380, delivered by a separate SimConnect
    /// request made ~330 ms after the one carrying the armed bitmask, so no fixed interval can
    /// be known to span the gap. Batch delivery is the event that actually answers the question.
    /// </summary>
    private void OnContinuousBatchDelivered(object? sender, int batchNum)
    {
        // Ordering IS the guarantee being sold here: the flush must see every SimVarUpdated this
        // batch carried. Dispatch is synchronous on the UI thread, so that holds on the normal
        // path. If we are ever off it, or the producer queue still has undrained updates, do
        // nothing rather than risk flushing against a half-applied sample — the hold stays
        // pending and the next delivery of the same batch flushes it one period later.
        if (InvokeRequired || Volatile.Read(ref queuedEventCount) > 0) return;

        var aircraft = currentAircraft;
        if (aircraft == null) return;

        try
        {
            aircraft.OnContinuousBatchDelivered(batchNum);      // every delivery; base no-op
        }
        catch (Exception ex)
        {
            // Its own catch, so a definition's counting can never cost the flush below its period.
            Log.Debug("Announcements", $"OnContinuousBatchDelivered threw for batch {batchNum}: {ex.Message}");
        }

        if (aircraft.DeferredFlushWatchVariable is not string watchVar) return;
        if (simConnectManager == null) return;

        if (simConnectManager.TryGetContinuousBatch(watchVar, out int watchBatch))
        {
            if (watchBatch != batchNum) return;
        }
        else
        {
            // The watched variable is not batch-covered — it was made ExcludeFromBatch, renamed,
            // or dropped. Its batch will therefore NEVER be delivered, so honouring the contract
            // literally would hold the call-out forever and lose it silently. Flush on the first
            // delivery instead: the qualifier may be one sample stale, which is exactly the
            // pre-hold behaviour, and a slightly mis-named call-out beats none at all.
            Log.Warn("Announcements",
                $"Deferred-flush watch variable '{watchVar}' is not batch-covered; flushing on "
                + $"batch {batchNum} instead. To release the hold on schedule the variable must "
                + "be Continuous + IsAnnounced and not ExcludeFromBatch.");
        }

        aircraft.OnDeferredFlushBatchDelivered(announcer);
    }

    /// <summary>A queued FCU event has actually been sent; let the definition restart its echo window.</summary>
    private void OnQueuedEventDispatched(object? sender, string eventName)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => OnQueuedEventDispatched(sender, eventName)));
            return;
        }
        currentAircraft?.OnQueuedEventDispatched(eventName);
    }

    /// <summary>
    /// The sim paused or unpaused, or active pause or slew turned on or off (SimStateTracker).
    /// Interrupting, like a step read-back: the pilot pressed a key the sim says nothing about, and a
    /// quick on-off should end on the state it left.
    /// </summary>
    private void OnSimStateChanged(object? sender, SimStateChange change)
    {
        string? text = SimStateTracker.Describe(change);
        if (text != null) announcer.AnnounceImmediate(text);
    }

    /// <summary>The sim rate changed. Interrupting for the same reason: stepping through rates should
    /// end on the rate reached.</summary>
    private void OnSimRateChanged(object? sender, double rate)
        => announcer.AnnounceImmediate(SimStateTracker.DescribeSimRate(rate));

    /// <summary>
    /// Pause the take-off callouts' per-frame airspeed feed while the aircraft does not need it
    /// (airborne, no roll armed) and resume it when it does (touchdown) — judged after each delivery of
    /// the feed and of SIM_ON_GROUND, the only two things that change the answer. The manager ignores a
    /// call that changes nothing, so this costs a dictionary lookup per frame while the feed runs.
    /// </summary>
    private void UpdateTakeoffCalloutFeed(string varName)
    {
        string? feed = currentAircraft?.TakeoffCalloutFeedKey;
        if (feed == null || (varName != feed && varName != "SIM_ON_GROUND")) return;
        simConnectManager?.SetSimFrameSubscriptionActive(feed, currentAircraft!.TakeoffCalloutFeedNeeded);
    }

    private void OnSimVarUpdated(object? sender, SimVarUpdateEventArgs e)
    {
        if (InvokeRequired)
        {
            // PRODUCER: Enqueue event for batch processing instead of immediate BeginInvoke
            // This reduces UI thread marshaling overhead by ~95% for high-volume updates (400+ vars/sec)
            if (Interlocked.Increment(ref queuedEventCount) <= MAX_QUEUE_SIZE)
            {
                eventQueue.Enqueue(e);
            }
            else
            {
                // Queue full - drop event and track for diagnostics
                Interlocked.Decrement(ref queuedEventCount);
                Interlocked.Increment(ref droppedEventCount);

                // Log overflow warning (throttled to prevent log spam)
                if (droppedEventCount % 100 == 1)
                {
                    Log.Debug("MainForm", $"WARNING: Event queue overflow! Dropped {droppedEventCount} events. Consider increasing MAX_QUEUE_SIZE or reducing variable count.");
                }
            }
            return;
        }

        // CONSUMER: Process event on UI thread (called from ProcessEventBatch)
        // Step 1: ALWAYS store the value first (needed by all consumers)
        currentSimVarValues[e.VarName] = e.Value;

        if (e.VarName == "FO_ALTITUDE_AGL") _universalLatestAgl = e.Value;
        else if (e.VarName == "FO_GEAR_HANDLE") _universalLatestGearHandle = e.Value;
        else if (e.VarName == "FO_AIRSPEED_IAS") _universalLatestIas = e.Value;

        // Composed-state controls (MD-11): relabel every dependent of this key, on EVERY path
        // below — initial snapshot, def-handled (ProcessSimVarUpdate returns true and exits
        // early) and generic. The SimConnect cache already holds the new value here, which is
        // what the definition's hook reads.
        RelabelStateDependents(e.VarName);

        // Initial-snapshot fast path: populate caches and refresh UI controls
        // but skip all announcement paths. These events represent "what the
        // cockpit looked like when the app started", not user-triggered
        // transitions, so announcing them would spam the user on every launch.
        if (e.IsInitialSnapshot)
        {
            UpdateControlFromSimVar(e.VarName, e.Value);
            // Also mirror to displayValues so panel display textboxes have
            // the right initial content when first rendered.
            if (currentAircraft.GetVariables().ContainsKey(e.VarName) &&
                GetDisplayVarNamesCached().Contains(e.VarName))
            {
                displayValues[e.VarName] = e.Value;
            }
            return;
        }

        // FBW A380 engine-mode-selector watchdog: the cockpit ENG START knob only fans
        // ignition to engines 1+2 on builds whose template defaults ENGINE_COUNT=2 (the
        // A320 inheritance), so engines 3+4 motor but never light. The knob updates
        // XMLVAR_ENG_MODE_SEL (monitored as ENGINE_MODE_SELECTOR); mirror its position onto
        // engines 3+4 via TURBINE_IGNITION_SWITCH_SET3/4 (live-verified to address + light
        // the outboard engines). Keys on the selector var only → no feedback loop; harmless
        // when MSFSBA's own Engine Mode Selector combo is used (it already fires SET1-4).
        if (currentAircraft?.AircraftCode == "FBW_A380" && e.VarName == "ENGINE_MODE_SELECTOR")
        {
            int igPos = (int)Math.Round(e.Value);
            if (igPos >= 0 && igPos <= 2)
            {
                simConnectManager?.ExecuteCalculatorCode($"{igPos} (>K:TURBINE_IGNITION_SWITCH_SET3)");
                simConnectManager?.ExecuteCalculatorCode($"{igPos} (>K:TURBINE_IGNITION_SWITCH_SET4)");
            }
            // Fall through so ENGINE_MODE_SELECTOR still auto-announces its position.
        }

        // (The FBW A380 STD-flag watchdog that lived here is GONE. It back-filled the stock
        //  KOHLSMAN SETTING STD flag because the FCU only wrote it on TRANSITIONS, so a
        //  session starting in STD read a stale 0. FBW #10855 deleted that writer entirely
        //  and the A380 STD flag is now the FCU's own per-frame L:var, which is never stale.
        //  Do NOT reinstate it: nothing reads the stock flag any more, so the back-fill
        //  write converges on nothing and a genuine QNH of 1013 would retry it every 2 s.)

        // Step 2: Handle special one-off announcements (terminal cases only)
        if (HandleSpecialAnnouncements(e))
        {
            return; // These are terminal - no further processing needed
        }

        // Step 2.5: Allow aircraft-specific variable processing (e.g., FCU display combining)
        // This lets each aircraft handle complex variables before generic processing.
        //
        // A definition that announces from INSIDE ProcessSimVarUpdate returns true and exits this
        // method BEFORE the generic disabled-monitor gate and the generic _uiSetEcho gate further
        // down, so two suppressions that work for every generic announcement silently never fire
        // for it: (1) the Ctrl+M mute, (2) the UI-set echo. Both are applied here the same way —
        // suppress the announcer for this var's processing: the per-branch state updates still run,
        // only the queued speech is dropped (AnnounceImmediate, kept for hotkey readouts, is not
        // affected). Which Ctrl+M list applies to which airframe — the HS787, the A32NX family, the
        // iFly, the PMDGs, the MD-11 and the FBW A380, all of this self-announcing shape — is
        // DefAnnounceMuteSets' (the A380 was the one left out until 2026-09-25, so its baro call-outs
        // ignored their rows). A variable whose branch also speaks ANOTHER row's call-out is left
        // unwrapped (IAircraftDefinition.IsMuteWrapExempt), or its mute would silence that row too.
        bool defMuted = Services.DefAnnounceMuteSets.ShouldWrap(currentAircraft!, e.VarName,
            Settings.SettingsManager.Current);
        // UI-set echo suppression — applies to EVERY aircraft, not just the HS787 (was the bug).
        // A def that auto-announces from INSIDE ProcessSimVarUpdate (the PMDG APU selector + the
        // Boris Audio Works soundpack switches, the HS787, the A380, ...) returns true and exits
        // this method BEFORE the generic _uiSetEcho gate further down ever runs, so without
        // suppressing right here the value the user JUST set via a combo is spoken TWICE: once by
        // the screen reader (the combo selection) and again by the def. Match on the time window
        // ONLY (not the value): a combo set can write a different encoding than the SDK reads back
        // (event position vs struct field, 0/1 vs 0/100), so a value compare silently misses and
        // the double-announce survives. The user just touched THIS control, so any change to it
        // inside the short echo window IS the echo. The generic value-matched gate below still
        // guards the non-def-handled announce path and its own baseline accuracy.
        bool uiEcho = _uiSetEcho.TryGetValue(e.VarName, out var ue)
            && Environment.TickCount64 - ue.tick < UiSetEchoSuppressMs;
        bool suppressDefAnnounce = defMuted || uiEcho;
        bool prevSuppressed = announcer.Suppressed;
        if (suppressDefAnnounce) announcer.Suppressed = true;
        bool wasProcessedByAircraft;
        try
        {
            wasProcessedByAircraft = currentAircraft.ProcessSimVarUpdate(e.VarName, e.Value, announcer);
        }
        finally
        {
            if (suppressDefAnnounce) announcer.Suppressed = prevSuppressed;
        }
        UpdateTakeoffCalloutFeed(e.VarName);

        if (wasProcessedByAircraft)
        {
            // The def announced (suppressed) and updated its own baseline — consume the echo so a
            // later change from any source still announces. (If the def did NOT handle it, the echo
            // is left intact for the generic _uiSetEcho gate further down.)
            if (uiEcho) _uiSetEcho.Remove(e.VarName);
            // Update window title if flight phase changed (for aircraft that track flight phases)
            if (!string.IsNullOrEmpty(currentAircraft.CurrentFlightPhase))
            {
                this.Text = $"MSFS Blind Assist - {currentAircraft.CurrentFlightPhase} phase active";
            }
            // Check StateVariable reverse lookup only (don't call full UpdateControlFromSimVar
            // which can interfere with aircraft-specific processing — we tried it and combo
            // programmatic updates appear to trigger the user-action SIC handler despite the
            // updatingFromSim flag for HS787 vars whose write handler toggles state).
            //
            // iFly self-announced BUTTON vars (the 14 MCP mode lights): their
            // ProcessSimVarUpdate returns true, which skips Step 4's control refresh, so
            // an open panel's button labels froze on background state changes. The Button
            // branch of UpdateControlFromSimVar is a pure label update — no user-action
            // handler can fire (the combo caveat in the comment above is combo-specific),
            // so refreshing it here is safe. A control whose RefreshControlWhenDefHandled
            // accepts the value joins them on any aircraft (first user: the iFly speed-brake
            // lever COMBO, which self-announces on a settle timer, and accepts only its resting
            // positions): without this refresh an open combo kept the position it was built
            // with — "Armed" while the auto speed brake had the lever up, or "Down" while it was
            // deployed, where picking Down commits nothing because the item is already selected.
            // It is only set where the write fires on a user commit alone, so a refresh sends
            // nothing. Everything else keeps the StateVariable-only path.
            if (currentAircraft.GetVariables().TryGetValue(e.VarName, out var iflyBtnDef) &&
                ((currentAircraft is IFly737MAXDefinition && iflyBtnDef.RenderAsButton)
                 || iflyBtnDef.RefreshesControlWhenDefHandled(e.Value)))
            {
                UpdateControlFromSimVar(e.VarName, e.Value);
            }
            else
            {
                UpdateButtonStateFromStateVariable(e.VarName, e.Value);
            }
            return; // Aircraft handled it completely, no further generic processing needed
        }

        // Step 3: Update display values (if this variable is used in any panel display)
        // This happens silently without announcements - users read the display manually
        // (cached name set — this gate runs PER EVENT; see GetDisplayVarNamesCached)
        if (currentAircraft.GetVariables().ContainsKey(e.VarName) &&
            GetDisplayVarNamesCached().Contains(e.VarName))
        {
            displayValues[e.VarName] = e.Value;

            // Repaint the display list if visible — COALESCED. During the auto-refresh tick the
            // whole panel is force-read at once, so N responses land in quick succession; without
            // debouncing, each would rebuild + reconcile the entire list (O(N) × N). Schedule one
            // repaint instead.
            if (currentControls.ContainsKey("_DISPLAY_") && currentControls["_DISPLAY_"] is ListBox)
            {
                ScheduleDisplayRepaint();
            }
            // DON'T return - continue processing for announcements if needed
        }

        // Step 4: Update UI controls (if this variable has a control in current panel)
        UpdateControlFromSimVar(e.VarName, e.Value);

        // Step 5: Handle pending state announcements (button press feedback)
        if (pendingStateAnnouncements.TryRemove(e.VarName, out _))
        {
            AnnounceVariableState(e.VarName, e.Value);
            // DON'T return - might also need continuous monitoring
        }

        // Step 6: Process continuous monitoring for auto-announcements
        // Only announce variables marked with IsAnnounced = true and UpdateFrequency = Continuous
        if (currentAircraft.GetVariables().ContainsKey(e.VarName))
        {
            var varDef = currentAircraft.GetVariables()[e.VarName];
            if (varDef.IsAnnounced && varDef.UpdateFrequency == UpdateFrequency.Continuous)
            {
                // INDICATED_ALTITUDE is continuously monitored only to feed the 1,000-ft
                // crossing announcer (HandleSpecialAnnouncements); never speak it as a raw
                // "Altitude: 5234" through the generic gate. Display/feed already ran above.
                if (e.VarName == "INDICATED_ALTITUDE") return;

                // Check if disabled in Fenix Monitor Manager
                if (currentAircraft.AircraftCode == "FENIX_A320CEO" &&
                    Settings.SettingsManager.Current.FenixDisabledMonitorVariablesSet.Contains(e.VarName))
                {
                    return; // Skip announcement for disabled variable
                }

                // Check if disabled in PMDG Announcement Monitor. AircraftCode
                // for PMDG aircraft starts with "PMDG_" (e.g. "PMDG_777") so
                // a single prefix check covers any future PMDG additions
                // sharing the same disabled-variables list.
                if (currentAircraft.AircraftCode.StartsWith("PMDG_", StringComparison.Ordinal) &&
                    Settings.SettingsManager.Current.PMDGDisabledMonitorVariablesSet.Contains(e.VarName))
                {
                    return; // Skip announcement for disabled variable
                }

                // Check if disabled in the MD-11 Monitor Manager. Carries the most weight of any
                // of these: the MD-11 announces 532 annunciator lamps, because with no readable
                // displays those lamps ARE its instrument panel.
                if (currentAircraft.AircraftCode == "TFDI_MD11" &&
                    Settings.SettingsManager.Current.Md11DisabledMonitorVariablesSet.Contains(e.VarName))
                {
                    return; // Skip announcement for disabled variable
                }

                // Check if disabled in the iniBuilds A350 Monitor Manager (its switch combos speak here).
                if (currentAircraft.AircraftCode == IniBuildsA350Definition.Code &&
                    Settings.SettingsManager.Current.A350DisabledMonitorVariablesSet.Contains(e.VarName))
                {
                    return; // Skip announcement for disabled variable
                }

                // Check if disabled in the A380 Monitor Manager.
                if (currentAircraft.AircraftCode == "FBW_A380" &&
                    Settings.SettingsManager.Current.A380DisabledMonitorVariablesSet.Contains(e.VarName))
                {
                    return; // Skip announcement for disabled variable
                }

                // Check if disabled in the A32NX Monitor Manager. The Headwind A330
                // is an A32NX fork that reuses the same monitor-manager form and the
                // same A32NXDisabledMonitorVariables setting.
                if ((currentAircraft.AircraftCode == "A320" || currentAircraft.AircraftCode == "HW_A330") &&
                    Settings.SettingsManager.Current.A32NXDisabledMonitorVariablesSet.Contains(e.VarName))
                {
                    return; // Skip announcement for disabled variable
                }

                // Check if disabled in the HS787 Monitor Manager.
                if (currentAircraft.AircraftCode == "HS_787" &&
                    Settings.SettingsManager.Current.HS787DisabledMonitorVariablesSet.Contains(e.VarName))
                {
                    return; // Skip announcement for disabled variable
                }

                // Check if disabled in the iFly 737 Monitor Manager. Self-announced iFly
                // vars (lights, MCP windows, altimeter) are muted by the Step-2.5
                // DefAnnounceMuteSets wrap above; the deferred off-sweep in the def checks the list
                // itself. This gate covers the plain switch/selector combos that announce
                // on the generic path.
                if (currentAircraft.AircraftCode == "IFLY_737MAX8" &&
                    Settings.SettingsManager.Current.IFlyDisabledMonitorVariablesSet.Contains(e.VarName))
                {
                    return; // Skip announcement for disabled variable
                }

                // Check if disabled in the BlueBird 757 Monitor Manager (its status rows speak here;
                // the base call-outs it speaks from ProcessSimVarUpdate take the Step-2.5 wrap).
                if (currentAircraft.AircraftCode == "BBS_757" &&
                    Settings.SettingsManager.Current.BBS757DisabledMonitorVariablesSet.Contains(e.VarName))
                {
                    return; // Skip announcement for disabled variable
                }

                // Suppress the generic announce for a var the iFly autopilot window
                // JUST wrote: the focused button's label rename is the screen-reader
                // feedback (NVDA reads the name change), so the Step-6 announce would
                // speak the same state twice. Time-window echo, same philosophy as
                // _uiSetEcho; Steps 3-4 already ran, so the panel combo stays fresh.
                if (currentAircraft is IFly737MAXDefinition iflyEchoDef &&
                    iflyEchoDef.WindowEchoActive(e.VarName))
                {
                    // Update the baseline silently, same as the _uiSetEcho gate below —
                    // otherwise a later genuine change BACK to the pre-click value is
                    // swallowed because the monitor still holds the stale pre-echo baseline.
                    simVarMonitor.SetBaseline(e.VarName, e.Value);
                    return;
                }

                // The same for a row the A350's ND window just set from its own mode or range box.
                if (currentAircraft is IniBuildsA350Definition a350EchoDef && a350EchoDef.WindowEchoActive(e.VarName))
                {
                    simVarMonitor.SetBaseline(e.VarName, e.Value);
                    return;
                }

                // A held master LIGHTS TEST shifts the composite switch+light combo values
                // (start levers, EEC, fire switches, cargo arm/discharge, high-altitude
                // landing) with no real switch movement — this generic path would speak every
                // row on the press AND the release. Swallow WITHOUT SetBaseline (unlike the
                // echo gates above): the release edge reverts each value to the held baseline
                // and stays silent, while a REAL switch change during the test still
                // announces once the test releases.
                if (currentAircraft is IFly737MAXDefinition iflyLtDef &&
                    iflyLtDef.SuppressGenericAnnounceDuringLightsTest(e.VarName))
                {
                    return;
                }

                // For PMDG variables, build the description from ValueDescriptions
                // since PMDG events don't carry description strings like SimConnect does
                string description = e.Description;
                if (string.IsNullOrEmpty(description) && varDef.ValueDescriptions.Count > 0)
                {
                    if (varDef.ValueDescriptions.TryGetValue(e.Value, out string? desc))
                        description = $"{varDef.DisplayName}: {desc}";
                    else if (!varDef.OnlyAnnounceValueDescriptionMatches)
                        description = FormattableString.Invariant($"{varDef.DisplayName}: {e.Value}");
                }
                else if (string.IsNullOrEmpty(description))
                {
                    description = FormattableString.Invariant($"{varDef.DisplayName}: {e.Value}");
                }

                // Generic ARINC429 auto-decode for the announce path (only reached for vars
                // the aircraft's ProcessSimVarUpdate did NOT handle, so existing ad-hoc ARINC
                // announce branches are untouched — no double-decode). Renders the spoken value
                // decoded instead of a raw word.
                if (currentAircraft is BaseAircraftDefinition arincAnnDef &&
                    arincAnnDef.TryDecodeArinc429(e.VarName, e.Value, out string arincSpoken))
                {
                    description = $"{varDef.DisplayName}: {arincSpoken}";
                }

                // Suppress the duplicate echo of a value the user JUST set via the UI (the
                // screen reader already spoke the combo). Update the baseline silently so a
                // later change to this var from any OTHER source still announces. Consumed
                // once; only a value matching what the user set within the window is dropped —
                // UNLESS the def opts into UiEchoMatchesAnyValue (composite switch+light combos
                // whose readback legitimately lands on a sibling encoding of the picked value,
                // e.g. a guard bit or arm light folded into the same field), in which case the
                // time window alone is enough (PR #163, minor 15).
                if (_uiSetEcho.TryGetValue(e.VarName, out var echo)
                    && (Math.Abs(echo.value - e.Value) < 0.001 || varDef.UiEchoMatchesAnyValue)
                    && Environment.TickCount64 - echo.tick < UiSetEchoSuppressMs)
                {
                    _uiSetEcho.Remove(e.VarName);
                    simVarMonitor.SetBaseline(e.VarName, e.Value);
                    return;
                }

                simVarMonitor.ProcessUpdate(e.VarName, e.Value, description);
            }
        }
    }

    /// <summary>
    /// CONSUMER: Process batched events from the queue on UI thread.
    /// Called by eventBatchTimer every EVENT_BATCH_INTERVAL_MS (~33ms).
    /// Drains the queue in controlled batches to prevent UI thread freezing.
    /// </summary>
    private void ProcessEventBatch(object? sender, EventArgs e)
    {
        int processedCount = 0;
        int batchStartQueueSize = queuedEventCount;

        // Drain queue in batches (up to MAX_BATCH_SIZE events per timer tick)
        // This prevents UI freezing if queue contains thousands of events
        while (processedCount < MAX_BATCH_SIZE && eventQueue.TryDequeue(out SimVarUpdateEventArgs? eventArgs))
        {
            Interlocked.Decrement(ref queuedEventCount);

            // Call OnSimVarUpdated directly on UI thread (InvokeRequired will be false)
            // This executes the exact same logic as before, just batched instead of individual
            OnSimVarUpdated(this, eventArgs);

            processedCount++;
        }
    }

    /// <summary>
    /// Handles special announcements that should terminate processing.
    /// Returns true if the event was handled and no further processing is needed.
    /// </summary>
    private bool HandleSpecialAnnouncements(SimVarUpdateEventArgs e)
    {
        // NOTE: Aircraft-specific ProcessSimVarUpdate() is now called in the main flow (line 206)
        // to avoid duplicate calls. Flight phase window title updates happen there.

        // Feed g-force to the landing-rate tracker so it can capture the peak touchdown g
        // inside the post-touchdown window (the ReadLastLandingPeakG hotkey). Not announced.
        // HOISTED to the top of this ladder: G_FORCE is registered HighFrequency=true
        // (BaseAircraftDefinition), i.e. it fires on every SIM_FRAME — every branch below
        // this one otherwise re-tests its own (much lower frequency) VarName first on every
        // single frame for no reason. Pure reorder; none of the string-equality checks below
        // can also match "G_FORCE", so moving this first changes no other branch's behavior.
        if (e.VarName == "G_FORCE")
        {
            landingRateAnnouncer.ProcessG(e.Value);
            return true;
        }

        // Inclinometer ball → the "step on the ball" rudder-coordination slip cue (Ctrl+K).
        // Sits beside G_FORCE at the top of the ladder for the SAME reason: TURN_COORDINATOR_BALL
        // is registered HighFrequency=true, so it fires every SIM_FRAME and would otherwise make
        // every branch below re-test its own VarName on every frame. Never a generic call-out.
        // The var is only SUBSCRIBED while the cue is on (StartSlipCueMonitoring), so in the normal
        // default-off case this branch is not reached at all — the _slipCueOn re-check below just
        // covers the frames already in flight when the pilot toggles it off.
        // Scaling/sign live in the SlipCueBallFullScale / SlipCueBallSign consts (MainForm.cs);
        // the sign is UNVERIFIED in-sim — see the comment there before trusting the cue's side.
        if (e.VarName == "TURN_COORDINATOR_BALL")
        {
            if (_slipCueOn)
            {
                double ball = e.Value / SlipCueBallFullScale * SlipCueBallSign;
                slipCueGenerator.Update(ball, deadband: 0.08, fullScale: 0.5, active: true);
            }
            return true;
        }

        // 1,000-foot crossing callouts. INDICATED_ALTITUDE is also a panel-display var, so
        // this is a NON-terminal feed (no early return) — processing continues so the
        // display box still updates. The var is registered IsAnnounced=true (that flag is what
        // puts it on the continuous batch - see BaseAircraftDefinition); the Step 6 generic gate
        // below returns for INDICATED_ALTITUDE before speaking, so only these callouts speak.
        if (e.VarName == "INDICATED_ALTITUDE")
        {
            // Metres under the aircraft's metric altitude (the A380's FCU MTRS, the A350's METRIC ALT), as the A / Q
            // read-outs below.
            altitudeCalloutAnnouncer.ProcessAltitude(e.Value, _lastOnGround, metric: currentAircraft?.MetricAltitude == true);
            // 1 Hz gate for the manual-landing flare assist: starts/stops its dedicated
            // SIM_FRAME feed when armed + within the approach altitude window. No-op
            // (single flag compare) when the assist isn't armed.
            flareAssistManager.ProcessSlowSample(e.Value, _lastOnGround);
        }

        // Handle FCU hotkey value announcements
        if (e.VarName == "FCU_HEADING" || e.VarName == "FCU_SPEED" || e.VarName == "FCU_ALTITUDE" ||
            e.VarName == "FCU_HEADING_WITH_STATUS" || e.VarName == "FCU_SPEED_WITH_STATUS" ||
            e.VarName == "FCU_ALTITUDE_WITH_STATUS" || e.VarName == "FCU_VSFPA_VALUE")
        {
            announcer.AnnounceImmediate(e.Description);
            return true;
        }

        // Ground-speed announcer. GROUND_VELOCITY is a continuous base variable (always
        // monitored while connected). Route it to the dedicated announcer's bucket/hysteresis
        // logic and return true so the generic "value changed" announcement is suppressed.
        // The announcer self-gates on the interval setting AND on the on-ground state
        // (_lastOnGround, cached from SIM_ON_GROUND) — GS callouts are on-ground only.
        if (e.VarName == "GROUND_VELOCITY")
        {
            groundSpeedAnnouncer.ProcessGroundSpeed(e.Value, _lastOnGround, takeoffAssistManager.IsActive);
            // Taxiway-name augmentation is fetched ONLY for the active flight's departure and
            // destination (the airports you actually taxi at, both force-fresh) plus on demand when
            // you type an ICAO into the gate-teleport dialog. The old 50 NM geofence scan was removed
            // — it added background fetching for airports you never taxi at, with no benefit.
            return true;
        }

        // Touchdown vertical speed is monitored only so the ReadLastLandingRate hotkey can
        // read it from the cache (it's latched by the sim at touchdown). It must never be
        // spoken as a generic "value changed" call-out — swallow it here.
        if (e.VarName == "PLANE_TOUCHDOWN_NORMAL_VELOCITY")
        {
            return true;
        }

        // Handle takeoff assist toggle activation (receives position from RequestPositionForTakeoffAssist)
        if (e.VarName == "POSITION_FOR_TAKEOFF_ASSIST")
        {
            if (e.PositionData.HasValue)
            {
                var pos = e.PositionData.Value;

                // If takeoff assist isn't already active AND doesn't already have a
                // reference, try to seed one. Probe order:
                //   (1) taxi-guidance lineup reference (the common case — pilot taxied
                //       to the runway via taxi guidance)
                //   (2) under-aircraft runway detection (pilot taxied manually; the
                //       runway centerline geometry is available from the airport's
                //       taxi graph, so we can identify the runway from position +
                //       heading alone — same geometry Where-Am-I uses)
                //   (3) (no fallback here — TakeoffAssistManager.Toggle's no-reference
                //       branch will create a synthetic centerline from current
                //       position and heading)
                if (!takeoffAssistManager.IsActive && !takeoffAssistManager.HasRunwayReference)
                {
                    // (1) Taxi-guidance lineup
                    bool seeded = false;
                    if (taxiGuidanceManager.TryGetRunwayLineupReference(
                        out double rwyLat, out double rwyLon,
                        out double rwyHdgTrue, out double rwyHdgMag,
                        out string rwyId, out string rwyIcao))
                    {
                        if (!string.IsNullOrEmpty(rwyId))
                        {
                            takeoffAssistManager.SetRunwayReference(
                                rwyLat, rwyLon, rwyHdgTrue, rwyHdgMag, rwyId, rwyIcao);
                            seeded = true;
                        }
                    }

                    // (2) Under-aircraft detection — only when on the ground, at the airport
                    //     CurrentAirport.Resolve names (the nearest reference point put KSNA's
                    //     runway 02L at heliport 10CL, which has no runways to find).
                    if (!seeded && _lastOnGround && airportDataProvider != null)
                    {
                        string? airportIcao = MSFSBlindAssist.Services.CurrentAirport.Resolve(
                            airportDataProvider, pos.Latitude, pos.Longitude);
                        if (airportIcao != null &&
                            taxiGuidanceManager.TryDetectRunwayUnderAircraft(
                                airportDataProvider, airportIcao,
                                pos.Latitude, pos.Longitude,
                                pos.HeadingMagnetic, pos.MagneticVariation,
                                out double detLat, out double detLon,
                                out double detHdgTrue, out double detHdgMag,
                                out string detRwyId, out string detIcao))
                        {
                            takeoffAssistManager.SetRunwayReference(
                                detLat, detLon, detHdgTrue, detHdgMag, detRwyId, detIcao);
                        }
                    }
                }

                takeoffAssistManager.Toggle(pos.Latitude, pos.Longitude, pos.HeadingMagnetic, pos.MagneticVariation);
            }
            return true;
        }

        // Handle takeoff assist position updates (for centerline tracking)
        if (e.VarName == "TAKEOFF_ASSIST_POSITION" && takeoffAssistManager.IsActive)
        {
            if (e.PositionData.HasValue)
            {
                var pos = e.PositionData.Value;
                takeoffAssistManager.ProcessPositionUpdate(pos.Latitude, pos.Longitude, pos.HeadingMagnetic);
            }
        }

        // Handle takeoff assist pitch updates
        if (e.VarName == "TAKEOFF_ASSIST_PITCH" && takeoffAssistManager.IsActive)
        {
            takeoffAssistManager.ProcessPitchUpdate(e.Value);
        }

        // Handle takeoff assist IAS updates (for speed callouts). An aircraft that plays its own
        // speed callouts (the BlueBird 757) hears takeoff assist's "100 knots" but not its "80 knots";
        // read per sample, so it follows the aircraft loaded now.
        if (e.VarName == "TAKEOFF_ASSIST_IAS" && takeoffAssistManager.IsActive)
        {
            takeoffAssistManager.ProcessSpeedUpdate(e.Value,
                aircraftCallsOwnSpeeds: currentAircraft.PlaysOwnTakeoffSpeedCallouts);
        }

        // Handle taxi guidance position updates (active during Taxiing, LiningUp,
        // LandingRollout AND both backtrack phases). LandingRollout is critical:
        // BeginLandingRollout sets state=LandingRollout and UpdateLandingRollout's
        // per-frame logic (auto-transition to Taxiing on slowdown, distance-based
        // callouts) only runs if UpdatePosition is fed every frame. Without
        // LandingRollout in this gate, the touchdown announcement fires once and then
        // the state-machine is silent until StopGuidance.
        //
        // EVERY state whose Update* runs per frame must be listed here — this is the
        // ONLY caller of UpdatePosition. BacktrackingOnRunway (landing-side backtaxi)
        // and BacktrackDeparture (full-length backtrack departure) each own a per-frame
        // steering tone, their approach callouts and their handoff out of the state, so
        // omitting them leaves the pilot on an active runway with no tone, no callouts
        // and no way out of the state — the frame starvation LogBacktrackFrame exists
        // to diagnose. A new taxi-guidance state with per-frame logic must be added here
        // at the same time as its Update* method.
        if (e.VarName == "TAXI_GUIDANCE_POSITION" &&
            (taxiGuidanceManager.State == TaxiGuidanceState.Taxiing ||
             taxiGuidanceManager.State == TaxiGuidanceState.LiningUp ||
             taxiGuidanceManager.State == TaxiGuidanceState.LandingRollout ||
             taxiGuidanceManager.State == TaxiGuidanceState.BacktrackingOnRunway ||
             taxiGuidanceManager.State == TaxiGuidanceState.BacktrackDeparture))
        {
            if (e.PositionData.HasValue)
            {
                var pos = e.PositionData.Value;
                // DIAGNOSTIC: log the first TAXI_GUIDANCE_POSITION event we
                // dispatch while in LandingRollout, so we can tell whether the
                // per-frame data is actually flowing during the rollout phase.
                if (taxiGuidanceManager.State == TaxiGuidanceState.LandingRollout &&
                    !_diagLoggedFirstRolloutPos)
                {
                    _diagLoggedFirstRolloutPos = true;
                    try
                    {
                        _landingExitLog.Info(
                            $"[MF] First TAXI_GUIDANCE_POSITION in LandingRollout: " +
                            $"lat={pos.Latitude:F6} lon={pos.Longitude:F6} hdgMag={pos.HeadingMagnetic:F1} " +
                            $"magVar={pos.MagneticVariation:F2} gs={pos.GroundSpeedKnots:F1}");
                    }
                    catch { }
                }
                taxiGuidanceManager.UpdatePosition(
                    pos.Latitude, pos.Longitude,
                    pos.HeadingMagnetic, pos.MagneticVariation,
                    pos.GroundSpeedKnots);
            }
        }

        // Docking guidance runs on every TAXI_GUIDANCE_POSITION frame regardless of
        // taxi-guidance state — it has its own guard (_gate == null / disabled / not Idle
        // → reset), so calling it every frame is safe and cheap. NOTE the feed itself is
        // taxi-scoped: OnTaxiGuidanceStateChanged stops position monitoring when taxi
        // reaches Arrived/Inactive, so docking gets NO frames after that point. That is
        // fine by design — arrival ownership is engage-latched (docking has either already
        // finished, or never engaged and taxi announced the arrival), and stale docking
        // state is cleared at the next flight boundary (takeoff-assist / LandingRollout)
        // or healed by the absolute-distance disengage on the next route's frames.
        // CRITICAL for anything scheduled inside DockingGuidanceManager: completing a dock
        // raises DockingCompleted → StopGuidance() → Inactive → StopTaxiGuidanceMonitoring()
        // below, so the completing frame is normally the LAST frame docking ever sees. Its
        // concluded-park hold tone therefore fades on a one-shot Timer, NOT a per-frame
        // countdown (that first attempt left the tone sounding forever). Any future
        // "N seconds after the park" behaviour must be timer-based for the same reason.
        if (e.VarName == "TAXI_GUIDANCE_POSITION" && e.PositionData.HasValue)
        {
            var pos = e.PositionData.Value;
            dockingGuidanceManager.UpdatePosition(
                pos.Latitude, pos.Longitude,
                pos.HeadingMagnetic, pos.MagneticVariation,
                pos.GroundSpeedKnots);

            // Exactly one panning tone at a time, and ENGAGE-LATCHED arrival ownership.
            // Docking owns the PRECISE final lineup: once it is engaged (within ~50 m of the
            // stop, roughly aligned, slow) it pans an intercept-angle cue to the gate centerline,
            // so mute the taxi steering tone AND taxi's terminal arrival callouts while docking
            // is active (Docking or Stopped). Before engagement taxi speaks and steers normally —
            // critical for navdata gates where docking may NEVER engage (approach outside the 70°
            // cone, stop beyond engage range, approximate navdata heading): the pilot still gets
            // taxi's full arrival sequence instead of total verbal silence. The brief overlap case
            // (taxi says "Stop. Hold position." at its route-end node and docking engages a moment
            // later with "Docking guidance… X to stop") is sequential and self-correcting — far
            // better than the silent-arrival failure mode of suppressing for the whole approach.
            // IsActive / IsArmedAwaitingEngage are lock-free volatile snapshots — no lock cost.
            bool dockingActive = dockingGuidanceManager.IsActive;
            taxiGuidanceManager.SetSteeringToneSuppressed(dockingActive);
            taxiGuidanceManager.SetDockingActive(dockingActive);
            // Pre-engage window: docking armed with the GSX stop still ahead — taxi's
            // arrival wording redirects forward instead of saying "parking brake" at
            // the navdata point (KATL F3 2026-06-11: 26 s parked short, docking Armed).
            taxiGuidanceManager.SetDockingPending(dockingGuidanceManager.IsArmedAwaitingEngage);

            // Exactly one panning tone, landing edition: when taxi guidance has just taken over from a
            // landing rollout, the manual landing assist hands its rollout tone over SILENTLY on this
            // frame — after UpdatePosition spoke taxi guidance's own sentence, and before its tone's first
            // audible frame (LandingFlareAssistManager.StepTaxiHandover).
            flareAssistManager.YieldIfTaxiGuidanceTookOver();
        }

        // Cache SIM_ON_GROUND on every update, regardless of which features are
        // currently active. AnnounceWhereAmI uses this to silence itself in
        // flight (it's a ground-only feature — there's a separate location/city
        // hotkey for airborne queries). The landing-exit planner forwarding is
        // gated separately on HasPendingExit, but the cache must always run.
        if (e.VarName == "SIM_ON_GROUND")
        {
            bool onGround = e.Value >= 0.5;
            bool justTouchedDown = onGround && !_lastOnGround;
            bool justLiftedOff = !onGround && _lastOnGround;
            _lastOnGround = onGround;
            // Mirror to SimConnectManager so other components (LandingExitForm,
            // etc.) that have a SimConnectManager reference can read the latest
            // air/ground state without a separate MainForm dependency.
            simConnectManager.LastKnownOnGround = onGround;
            // Visual guidance takes "on the ground" from this flag alone, never from a height.
            // Passed on here, whether or not it is active, so it never disagrees with the
            // touchdown edge that switches it off below (VG-11).
            visualGuidanceManager.UpdateOnGround(onGround);

            // Turnaround re-baseline for the route-advisory proximity announcements:
            // a liftoff after landing + ≥5 min on the ground is a NEW flight — reset so
            // flight 2 gets its full cycle (approach/enter/leave) even for an advisory
            // key that survived the turnaround in the AS feed. Touch-and-goes and
            // bounce flickers never fire (dwell gate inside the detector).
            if (_turnaroundDetector.ObserveEdge(justTouchedDown, justLiftedOff, DateTime.UtcNow))
            {
                _routeAdvisoryProximity.Reset();
                _emptyRouteFeedTicks = 0;
                surroundingsMonitor?.Reset();
                Log.Debug("MainForm", "route-advisory proximity reset (turnaround liftoff)");
            }

            // Auto-deactivate visual guidance on touchdown: from this moment on,
            // the landing-exit planner / taxi guidance take over the rollout and
            // taxi guidance respectively, so the dual-tone guidance no longer
            // has a useful job. Keeping it running would compete with the taxi
            // steering tone audibly. Only fires on the airborne→on-ground edge,
            // so a user who manually engages visual guidance on the ramp for any
            // reason (preflight test, etc.) is not surprised by auto-deactivation.
            if (justTouchedDown && visualGuidanceManager.IsActive)
            {
                visualGuidanceManager.Toggle();
            }
            // Same rationale for the Waypoint Flight Director: at touchdown the rollout/taxi tones
            // take over, so the en-route FD has no useful job and would compete audibly.
            if (justTouchedDown && waypointFdManager.IsActive)
            {
                waypointFdManager.Toggle();
            }

            // Open the peak-g capture window at the touchdown edge, seeded with the g at contact,
            // so the ReadLastLandingPeakG hotkey reports the impact spike. The landing RATE itself
            // is read live from the persistent PLANE_TOUCHDOWN_NORMAL_VELOCITY cache by its hotkey.
            if (justTouchedDown)
            {
                landingRateAnnouncer.OnTouchdown(
                    simConnectManager.GetCachedVariableValue("G_FORCE") ?? 1.0);
            }

            // A touchdown edge cancels any pending liftoff handoff — this is the
            // flicker-settled case (the aircraft came back to ground inside the
            // confirm window), so the roll-bump never hands off. The token bump
            // also invalidates an already-requested fresh-position confirm.
            if (justTouchedDown)
            {
                _liftoffHandoffTimer?.Stop();
                _liftoffHandoffConfirmToken++;
                // Back on the ground inside the go-around window: that liftoff was a bounce.
                _goAroundTimer?.Stop();
                _goAroundConfirmToken++;
            }

            // Auto hand-off at rotation: when the pilot lifts off WHILE Takeoff
            // Assist is running, hand control to Hand Fly mode (deactivate TA,
            // activate HandFly) so guidance continues seamlessly from centerline-
            // tracking to attitude hand-flying. We do NOT act on the raw edge — a
            // spurious airborne sample would otherwise drop centerline guidance
            // during the roll. Gate on the setting + TA active + a minimum ground
            // speed (rejects low-speed false-airborne; GROUND_VELOCITY is a cached
            // continuous base var, read like G_FORCE above — fail OPEN if it's
            // null, the debounce backstops it), then ARM the debounce timer.
            // PerformLiftoffHandoffIfValid runs ~1.5 s later and re-checks every
            // gate against a FRESH one-shot position read — the 1 Hz cache can
            // miss a settle-back in the last second before the tick.
            // HandFly-already-active is deliberately NOT a gate: a pilot who
            // pre-armed Hand Fly during the roll still needs Takeoff Assist (and
            // its centerline tone) shut off at liftoff — the handoff then only
            // skips the redundant HandFly activation.
            // Naturally one-shot: the handoff turns TA off, so it can't re-fire until
            // TA is re-armed on the ground.
            if (justLiftedOff
                && SettingsManager.Current.HandFlyAutoActivateOnTakeoff
                && takeoffAssistManager.IsActive
                && (simConnectManager.GetCachedVariableValue("GROUND_VELOCITY") ?? double.MaxValue) >= LIFTOFF_HANDOFF_MIN_GS_KTS)
            {
                _liftoffHandoffTimer?.Stop();   // reset the debounce interval
                _liftoffHandoffTimer?.Start();
            }

            // A liftoff during landing-exit guidance: a touch-and-go, a go-around - or a bounce. ARM the check; it
            // decides when LandingExitGoAround.ConfirmMs is up, against a fresh sample
            // (EndLandingExitGuidanceIfGoAround). Until then the rollout carries on, as it always did.
            if (justLiftedOff && taxiGuidanceManager.IsLandingExitGuidance)
            {
                _goAroundTimer?.Stop();         // reset the window
                _goAroundTimer?.Start();
            }

            // Feed SIM_ON_GROUND transitions to the landing-exit planner so it
            // can detect touchdown and auto-activate taxi guidance to the
            // pre-selected exit. ALWAYS request a fresh aircraft position at
            // this moment — do NOT trust SimConnectManager.LastKnownPosition.
            //
            // Why: lastKnownPosition is only updated by VISUAL_GUIDANCE,
            // TAXI_GUIDANCE, and TAKEOFF_ASSIST data paths. None of those
            // fire during a hand-flown approach without visual guidance
            // enabled. In that case the cached position is whatever the
            // last active path left there — typically the departure-airport
            // taxi-out at GS ~10 kts. Feeding that to ProcessGroundState
            // fails the planner's GS≥40 kt "real landing" gate and the
            // activation is silently skipped at touchdown. Always going
            // through RequestAircraftPositionAsync costs one SimConnect
            // roundtrip (~33 ms at 30 Hz) — negligible inside the rollout
            // window — and guarantees fresh GS / lat / lon at the moment
            // the planner needs them.
            //
            // _activatedThisLanding inside ActivateGuidance + a
            // HasPendingExit recheck inside the callback together prevent
            // double-fire if SIM_ON_GROUND bounces (oleo flicker on hard
            // landings).
            if (landingExitPlanner.HasPendingExit)
            {
                bool capturedOnGround = onGround;
                simConnectManager.RequestAircraftPositionAsync(p =>
                {
                    if (!landingExitPlanner.HasPendingExit) return;
                    double hdgTrue = p.HeadingMagnetic + p.MagneticVariation;
                    landingExitPlanner.ProcessGroundState(
                        capturedOnGround, p.GroundSpeedKnots, p.Latitude, p.Longitude, hdgTrue);
                });
            }
        }

        // Keep the open Taxi Assist form's cached position fresh so that
        // when the user presses Calculate (especially during a mid-taxi
        // route amendment), the route starts from the CURRENT position.
        if (e.VarName == "TAXI_GUIDANCE_POSITION" &&
            taxiAssistForm != null && !taxiAssistForm.IsDisposed && taxiAssistForm.Visible &&
            e.PositionData.HasValue)
        {
            var pos = e.PositionData.Value;
            taxiAssistForm.UpdateAircraftPosition(pos.Latitude, pos.Longitude, pos.HeadingMagnetic);
        }

        // Handle hand fly mode pitch updates
        if (e.VarName == "PLANE_PITCH_DEGREES" && handFlyManager.IsActive)
        {
            // Convert radians to degrees and negate (SimConnect uses body axis: negative = nose up)
            double pitchDegrees = -(e.Value * (180.0 / Math.PI));
            handFlyManager.ProcessPitchUpdate(pitchDegrees);
            // Don't return - allow data to flow to visual guidance too
        }

        // Handle hand fly mode bank updates
        if (e.VarName == "PLANE_BANK_DEGREES" && handFlyManager.IsActive)
        {
            // Convert radians to degrees (positive = right bank, negative = left bank)
            double bankDegrees = e.Value * (180.0 / Math.PI);
            handFlyManager.ProcessBankUpdate(bankDegrees);
            // Don't return - allow data to flow to visual guidance too
        }

        // Handle hand fly mode heading updates
        if (e.VarName == "PLANE_HEADING_DEGREES_MAGNETIC" && handFlyManager.IsActive)
        {
            // Convert radians to degrees
            double headingDegrees = e.Value * (180.0 / Math.PI);
            handFlyManager.ProcessHeadingUpdate(headingDegrees);
            // Don't return - allow data to flow to visual guidance too
        }

        // Handle hand fly mode vertical speed updates
        if (e.VarName == "HAND_FLY_VERTICAL_SPEED" && handFlyManager.IsActive)
        {
            // Already in feet per minute
            handFlyManager.ProcessVerticalSpeedUpdate(e.Value);
            return true;
        }

        // Handle visual guidance position updates
        // Handle visual guidance position updates (AIRCRAFT_POSITION struct)
        if (e.VarName == "VISUAL_GUIDANCE_POSITION" && visualGuidanceManager.IsActive && e.PositionData != null)
        {
            var pos = e.PositionData.Value;

            // Update position data from AIRCRAFT_POSITION struct
            visualGuidanceManager.UpdateLatitude(pos.Latitude);
            visualGuidanceManager.UpdateLongitude(pos.Longitude);
            visualGuidanceManager.UpdateAltitudeMSL(pos.Altitude);
            visualGuidanceManager.UpdateHeading(pos.HeadingMagnetic);
            visualGuidanceManager.UpdateGroundSpeed(pos.GroundSpeedKnots);
            visualGuidanceManager.UpdateVerticalSpeed(pos.VerticalSpeedFPM);

            // Note: AGL is updated separately via VISUAL_GUIDANCE_AGL handler
            // ProcessUpdate() is called when AGL arrives to ensure all data is complete

            return true;
        }

        // Handle visual guidance AGL updates (requested separately)
        if (e.VarName == "VISUAL_GUIDANCE_AGL" && visualGuidanceManager.IsActive)
        {
            visualGuidanceManager.UpdateAGL(e.Value);

            // Process the update now that all position data should be available
            visualGuidanceManager.ProcessUpdate();
            return true;
        }

        // Handle visual guidance ground track updates (for PID drift detection)
        if (e.VarName == "VISUAL_GUIDANCE_GROUND_TRACK" && visualGuidanceManager.IsActive)
        {
            visualGuidanceManager.UpdateGroundTrack(e.Value);
            return true;
        }

        // Visual guidance attitude (pitch / bank) now comes from VG's own SimConnect
        // monitoring batch — no longer dependent on HandFly being active. Heading is
        // already populated by the VG position update above.
        if (e.VarName == "VISUAL_GUIDANCE_PITCH" && visualGuidanceManager.IsActive)
        {
            // SimConnect pitch is positive=nose down (Euler convention); negate to
            // standard right-handed convention (positive=nose up).
            double pitchDegrees = VisualGuidanceManager.PitchDegreesFromSimConnect(e.Value);
            visualGuidanceManager.UpdatePitch(pitchDegrees);
            return true;
        }
        if (e.VarName == "VISUAL_GUIDANCE_BANK" && visualGuidanceManager.IsActive)
        {
            // SimConnect bank is left-positive; VisualGuidanceManager.StandardBank() applies
            // the sign conversion at the consumer side, so we pass the raw SimConnect value
            // (just converted from radians to degrees).
            double bankDegrees = VisualGuidanceManager.BankDegreesFromSimConnect(e.Value);
            visualGuidanceManager.UpdateBank(bankDegrees);
            return true;
        }
        // The sim's own glideslope needle, one NAV radio at a time, for visual guidance's flight
        // recording only. Consumed here whether or not guidance is active: it is never a variable
        // to announce.
        if (e.VarName == "VISUAL_GUIDANCE_GLIDESLOPE")
        {
            if (visualGuidanceManager.IsActive && e.GlideslopeNeedle is { } needle)
                visualGuidanceManager.UpdateGlideslopeNeedle(needle.Nav, needle.HasGlideslope, needle.ErrorDeg, needle.AngleDeg);
            return true;
        }
        // Airspeed, flaps, gear and wind, for the same recording and consumed for the same reason.
        if (e.VarName == "VISUAL_GUIDANCE_STATE")
        {
            if (visualGuidanceManager.IsActive && e.VisualGuidanceState is { } state)
                visualGuidanceManager.RecordAircraftState(state.AirspeedKnots, state.FlapsHandleIndex, state.FlapsAngleDegrees,
                    state.GearPercent, state.WindKnots, state.WindFromTrueDegrees);
            return true;
        }
        if (e.VarName == "VISUAL_GUIDANCE_AOA" && visualGuidanceManager.IsActive)
        {
            // INCIDENCE ALPHA from SimConnect arrives in radians. VG smooths and sanity-gates
            // it consumer-side; we just convert and forward.
            double aoaDegrees = VisualGuidanceManager.AoaDegreesFromSimConnect(e.Value);
            visualGuidanceManager.UpdateAoA(aoaDegrees);
            return true;
        }

        // AUTOPILOT MASTER, the airspeed and the true vertical velocity ride the 505 stream too, but
        // ONLY the FD consumes them. With VG active and the FD off they matched nothing below, so a
        // SIM_FRAME var walked the entire announcement ladder — plus ProcessSimVarUpdate and steps
        // 3-6 — on every frame of an approach, the app's hottest path. Consume them here when the FD
        // is not running; the FD's own switch handles them when it is. (VG's pitch/bank/AoA blocks
        // above already return for the same reason.)
        if ((e.VarName == "VISUAL_GUIDANCE_AP_MASTER" || e.VarName == "VISUAL_GUIDANCE_IAS"
             || e.VarName == "VISUAL_GUIDANCE_VERTICAL_VELOCITY")
            && !waypointFdManager.IsActive)
            return true;

        // Waypoint Flight Director — rides the SAME VISUAL_GUIDANCE_DATA (req 505) stream as VG.
        // FD and VG are mutually exclusive, so this only runs when VG is inactive (the VG blocks above
        // already returned true when VG owns the stream). One guarded dispatch fans the stream fields
        // out to the FD; pitch/bank/AoA use the identical radian→degree + sign conventions as VG above.
        if (waypointFdManager.IsActive)
        {
            switch (e.VarName)
            {
                case "VISUAL_GUIDANCE_POSITION":
                    if (e.PositionData != null)
                    {
                        var pos = e.PositionData.Value;
                        waypointFdManager.UpdateLatitude(pos.Latitude);
                        waypointFdManager.UpdateLongitude(pos.Longitude);
                        waypointFdManager.UpdateAltitudeMSL(pos.Altitude);
                        waypointFdManager.UpdateHeading(pos.HeadingMagnetic);
                        waypointFdManager.UpdateGroundSpeed(pos.GroundSpeedKnots);
                        waypointFdManager.UpdateMagVar(pos.MagneticVariation);
                        return true;
                    }
                    break;

                case "VISUAL_GUIDANCE_VERTICAL_VELOCITY":
                    // The TRUE vertical velocity, never the position's indicated figure (WFD-16).
                    waypointFdManager.UpdateVerticalSpeed(e.Value);
                    return true;

                case "VISUAL_GUIDANCE_AGL":
                    // AGL arrives last → all caches fresh → drive the FD for this frame.
                    waypointFdManager.ProcessUpdate();
                    return true;

                case "VISUAL_GUIDANCE_GROUND_TRACK":
                    waypointFdManager.UpdateGroundTrack(e.Value);
                    return true;

                case "VISUAL_GUIDANCE_PITCH":
                    waypointFdManager.UpdatePitch(-(e.Value * (180.0 / Math.PI))); // standard: + = nose up
                    return true;

                case "VISUAL_GUIDANCE_BANK":
                    waypointFdManager.UpdateBank(e.Value * (180.0 / Math.PI)); // raw SimConnect (left-positive); manager negates
                    return true;

                case "VISUAL_GUIDANCE_AOA":
                    waypointFdManager.UpdateAoA(e.Value * (180.0 / Math.PI));
                    return true;

                case "VISUAL_GUIDANCE_IAS":
                    waypointFdManager.UpdateIas(e.Value);
                    return true;

                case "VISUAL_GUIDANCE_AP_MASTER":
                    // e.Value is the stock AUTOPILOT MASTER simvar, which several addons DO NOT DRIVE —
                    // so it reads 0 with the autopilot flying and the FD's auto-mute never fires.
                    //   - FlyByWire A320/A380/A330 fork: use A32NX_AUTOPILOT_1/2_ACTIVE.
                    //   - PMDG: use their own annunciators. ⚠️ This comment previously asserted "PMDG /
                    //     Fenix / HS787 set the stock var" — MEASURED FALSE on the PMDG 777 (2026-09):
                    //     with the AP engaged and flying a HDG SEL turn, AUTOPILOT MASTER read 0 while
                    //     MCP_annunAP_left read true and AUTOPILOT HEADING LOCK DIR sat at a stale 314
                    //     against an MCP heading of 290. The stock heading/AP simvars are simply not
                    //     wired on that airframe. Do not trust them for any PMDG state.
                    // Keys below are the DEFINITION keys (GetCachedVariableValue keys by var key, not by
                    // the underlying Name): the 777 registers MCP_AP_L/MCP_AP_R over MCP_annunAP_0/_1, the
                    // 737 registers MCP_annunCMD_A/_B. A key the loaded aircraft does not define simply
                    // returns null and ORs in as false.
                    bool apEngaged = e.Value > 0.5
                        || (simConnectManager.GetCachedVariableValue("A32NX_AUTOPILOT_1_ACTIVE") ?? 0.0) > 0.5
                        || (simConnectManager.GetCachedVariableValue("A32NX_AUTOPILOT_2_ACTIVE") ?? 0.0) > 0.5
                        || (simConnectManager.GetCachedVariableValue("MCP_AP_L") ?? 0.0) > 0.5
                        || (simConnectManager.GetCachedVariableValue("MCP_AP_R") ?? 0.0) > 0.5
                        || (simConnectManager.GetCachedVariableValue("MCP_annunCMD_A") ?? 0.0) > 0.5
                        || (simConnectManager.GetCachedVariableValue("MCP_annunCMD_B") ?? 0.0) > 0.5;
                    waypointFdManager.UpdateApMaster(apEngaged ? 1.0 : 0.0);
                    return true;
            }
        }

        // Handle aircraft variable hotkey announcements
        // Metric altitude (IAircraftDefinition.MetricAltitude: the A380's FCU MTRS, PRIM FG word 5 bit 14,
        // A380MetricAltitude; the A350's METRIC ALT): an aircraft with the mode names the unit of the
        // current-altitude read-outs (A = MSL, Q = AGL), metres while it is on, feet otherwise. An aircraft
        // without it (null) falls through to the bare number below, unchanged.
        if ((e.VarName == "ALTITUDE_MSL" || e.VarName == "ALTITUDE_AGL")
            && currentAircraft?.MetricAltitude is bool metricAltitude)
        {
            announcer.AnnounceImmediate(AltitudeReadout.Text(e.Value, metricAltitude));
            return true;
        }

        if (e.VarName == "ALTITUDE_AGL" || e.VarName == "ALTITUDE_MSL" || e.VarName == "AIRSPEED_INDICATED" ||
            e.VarName == "AIRSPEED_TRUE" || e.VarName == "GROUND_SPEED" || e.VarName == "MACH_SPEED" ||
            e.VarName == "VERTICAL_SPEED" || e.VarName == "HEADING_MAGNETIC" || e.VarName == "HEADING_TRUE" ||
            e.VarName == "BANK_ANGLE" || e.VarName == "PITCH_ANGLE" ||
            e.VarName == "SPEED_GD" || e.VarName == "SPEED_S" || e.VarName == "SPEED_F" ||
            e.VarName == "SPEED_VFE" || e.VarName == "SPEED_VLS" || e.VarName == "SPEED_VS" ||
            e.VarName == "FUEL_QUANTITY" || e.VarName == "FUEL_QUANTITY_KG" || e.VarName == "GROSS_WEIGHT" || e.VarName == "GROSS_WEIGHT_KG" || e.VarName == "FLAP_POSITION" || e.VarName == "GEAR_POSITION" || e.VarName == "WAYPOINT_INFO" ||
            e.VarName == "OUTSIDE_TEMP" || e.VarName == "SQUAWK_CODE" ||
            e.VarName == "LOCAL_TIME_SECONDS" || e.VarName == "ZULU_TIME_SECONDS")
        {
            announcer.AnnounceImmediate(e.Description);
            return true;
        }

        // Handle destination runway distance announcements
        if (e.VarName == "DISTANCE_TO_RUNWAY")
        {
            announcer.AnnounceImmediate(e.Description);
            return true;
        }

        // Handle ILS guidance announcements
        if (e.VarName == "ILS_GUIDANCE")
        {
            announcer.AnnounceImmediate(e.Description);
            return true;
        }

        // ECAM LED announcements are now handled by aircraft-specific ProcessSimVarUpdate()

        // Handle special display updates
        if (e.VarName == "DISPLAY_UPDATE")
        {
            return true;
        }

        // Handle FCU_VALUES special case
        if (e.VarName == "FCU_VALUES")
        {
            announcer.Announce(e.Description);
            return true;
        }

        // Handle ECAM message announcements (using queue for sequential delivery)
        if (e.VarName == "ECAM_MESSAGE")
        {
            announcer.AnnounceWithQueue(e.Description);
            return true;
        }

        return false; // Not a special case, continue normal processing
    }

    /// <summary>
    /// Fired by <c>_goAroundTimer</c> once the aircraft has been airborne for
    /// <see cref="LandingExitGoAround.ConfirmMs"/> after lifting off during landing-exit guidance. Confirms
    /// against a FRESH position read - a settle-back in the last second is invisible to the 1 Hz cache - then
    /// ends that guidance silently, arms the pilot's plan for the next touchdown, and says one short sentence.
    /// A response that never arrives ends nothing: the rollout guidance carries on, as it always did.
    /// </summary>
    private void EndLandingExitGuidanceIfGoAround()
    {
        _goAroundTimer?.Stop(); // one-shot

        // Cheap pre-gates on cached state - each can only abort. _lastOnGround true means a touchdown already
        // arrived; the timer's own stop covers that, and this covers the tick racing it.
        if (_lastOnGround || !simConnectManager.IsConnected || !taxiGuidanceManager.IsLandingExitGuidance)
            return;

        int confirmToken = ++_goAroundConfirmToken;
        simConnectManager.RequestAircraftPositionAsync(p =>
        {
            if (confirmToken != _goAroundConfirmToken) return;
            if (!taxiGuidanceManager.EndLandingExitGuidanceIfGoAround(p.SimOnGround >= 0.5)) return;
            bool planKept = landingExitPlanner.RearmAfterGoAround();
            announcer.AnnounceImmediate(LandingExitGoAround.Message(planKept));
            try
            {
                _landingExitLog.Info(FormattableString.Invariant(
                    $"GO-AROUND: landing-exit guidance ended, plan {(planKept ? "armed again" : "none")} (gs={p.GroundSpeedKnots:F0} vs={p.VerticalSpeedFPM:F0})"));
            }
            catch { }
        });
    }

    /// <summary>
    /// Fired by <c>_liftoffHandoffTimer</c> after the liftoff edge has been
    /// sustained for <c>LIFTOFF_HANDOFF_CONFIRM_MS</c>. Runs on the UI thread
    /// (WinForms Timer tick), as does the confirm callback (SimConnect WndProc)
    /// — the same context the SIM_ON_GROUND handler and the Toggle calls rely
    /// on. Pre-checks the cheap gates on cached state, then re-checks EVERY
    /// gate against a fresh one-shot position read before performing the
    /// Takeoff Assist → Hand Fly handoff.
    /// </summary>
    private void PerformLiftoffHandoffIfValid()
    {
        _liftoffHandoffTimer?.Stop(); // one-shot

        // Cheap pre-gates on cached state — each can only ABORT (fail closed).
        // _lastOnGround true means a canceling ground sample already arrived.
        // IsConnected matches the manual ToggleHandFlyMode gate — a disconnect
        // inside the confirm window must not activate Hand Fly against a dead
        // sim (its monitoring would silently never register).
        if (_lastOnGround
            || !simConnectManager.IsConnected
            || !SettingsManager.Current.HandFlyAutoActivateOnTakeoff
            || !takeoffAssistManager.IsActive)
        {
            return;
        }

        // Authoritative confirm via a FRESH one-shot position read (~33 ms
        // roundtrip). Do NOT trust the cached _lastOnGround for the final
        // decision: SIM_ON_GROUND arrives on the 1 Hz continuous batch, so a
        // bounce that settled back onto the runway in the last second before
        // the tick is invisible to the cache — trusting it would kill
        // centerline guidance mid-rollout (and speak a false "Airborne")
        // during a rejected takeoff. Same fresh-read-at-the-decision-point
        // pattern as the landing-exit planner's SIM_ON_GROUND handler above.
        // If the response never arrives (disconnect in flight), the handoff
        // simply never happens — the safe direction.
        int confirmToken = ++_liftoffHandoffConfirmToken;
        simConnectManager.RequestAircraftPositionAsync(p =>
        {
            // Stale-callback guard: the one-shot AircraftPositionReceived
            // handler leaks if this request's response never arrives, and a
            // leaked handler fires on the next position response from ANY
            // requester — see the token field's comment. Every voiding event
            // (touchdown, disconnect, aircraft switch, TA off) bumps the token.
            if (confirmToken != _liftoffHandoffConfirmToken) return;

            // Re-check every gate against fresh state — the sim (and the
            // pilot) can change between tick and response. Fresh SimOnGround
            // closes the settle-back blind gap; the fresh GS floor re-rejects
            // slew/replay artifacts at fire time. HandFly being active does
            // NOT abort — TA must still be shut off; see the arm-site comment.
            if (p.SimOnGround >= 0.5
                || p.GroundSpeedKnots < LIFTOFF_HANDOFF_MIN_GS_KTS
                || !simConnectManager.IsConnected
                || !SettingsManager.Current.HandFlyAutoActivateOnTakeoff
                || !takeoffAssistManager.IsActive)
            {
                return;
            }

            // Toggle()'s deactivation branch ignores its position args (the !isActive
            // path of TakeoffAssistManager.Toggle reads none of lat/lon/heading/magVar),
            // so 0s are correct here.
            takeoffAssistManager.Toggle(0, 0, 0, 0);   // "Takeoff assist off" (clipped below)

            // Activate HandFly only if the pilot didn't already pre-arm it on the
            // ground — Toggle() here would otherwise turn it OFF.
            bool activatedHandFly = !handFlyManager.IsActive;
            if (activatedHandFly)
            {
                // Leave output hotkey mode FIRST, or the quick-access keys never come up.
                // RegisterHandFlyHotkeys early-returns false while outputHotkeyModeActive is
                // set, skipping registration wholesale — and nothing re-acquires the keys when
                // output mode later exits, so they stay dead for the rest of the session while
                // the pilot has been told only "quick keys failed". Output mode has no
                // auto-timeout (it "stays active until used or escape pressed"), so a pilot who
                // armed it and was then distracted really can still be in it at rotation.
                // HotkeyManager's own two entry points (HOTKEY_HAND_FLY_MODE and
                // HOTKEY_VISUAL_GUIDANCE) already guard exactly this by deactivating before they
                // toggle; this path calls Toggle() directly and so has to do it itself.
                // Silent by construction: OnOutputHotkeyModeChanged speaks only for Activated
                // and Cancelled, and this raises Deactivated. Idempotent when not in the mode.
                hotkeyManager.ExitOutputHotkeyMode();

                handFlyManager.Toggle();                // "Hand fly mode active" (clipped below)
            }

            // Waypoint Flight Director on the same handoff, when the pilot asked for it AND there
            // is something to track. The HasAnyWaypoint gate is what keeps this quiet: without it
            // the FD would activate, find no fixes, speak "No waypoints to track" and stop again —
            // on every takeoff. Its own "Flight director active" AnnounceImmediate is superseded by
            // the breadcrumb below, which is why the breadcrumb names it.
            bool activatedFlightDirector = false;
            if (SettingsManager.Current.WaypointFdAutoActivateOnTakeoff
                && !waypointFdManager.IsActive
                && waypointTracker.HasAnyWaypoint())
            {
                waypointFdManager.Toggle();
                activatedFlightDirector = waypointFdManager.IsActive;
            }

            // The Toggles AnnounceImmediate, and AnnounceImmediate interrupts — so speak
            // ONE clean breadcrumb LAST to supersede them. The pilot pressed no key, so
            // this single cue is the spoken source of truth for the handoff. The Toggles'
            // non-speech side effects (tone stop/start, monitoring start/stop, hotkey
            // registration, ActiveChanged events) all still run.
            //
            // The grace call is what makes the breadcrumb audible at all: HandFly's
            // first post-activation pitch/bank/heading callouts pass their announce
            // gates within one sim frame (thresholds reset / first-sample-always-
            // announce) and would interrupt the breadcrumb after a syllable. Mute
            // the callout stream (never the tone) until the breadcrumb has finished;
            // this covers the pre-armed case too, where the stream is already running.
            // The wording and its matching mute are ONE decision in LiftoffHandoffBreadcrumb —
            // including why the phrase is a single sentence (SAPI's inter-sentence pause is
            // longer than the mute can afford) and why the quick-access-keys warning has to
            // ride INSIDE this one utterance rather than be spoken separately.
            //
            // Ordering: the grace MUST be set AFTER handFlyManager.Toggle() — the
            // activation branch clears any stale grace window. _handFlyQuickKeysRegistered
            // is written by OnHandFlyModeActiveChanged, which that same Toggle() raised, so
            // it is already current here.
            var cue = LiftoffHandoffBreadcrumb.For(activatedHandFly, _handFlyQuickKeysRegistered,
                                                   activatedFlightDirector);
            handFlyManager.SuppressAnnouncementsFor(cue.GraceMs);
            announcer.AnnounceImmediate(cue.Text);
        });
    }

    /// <summary>
    /// Announces the state of a variable based on its value descriptions.
    /// </summary>
    private void AnnounceVariableState(string varName, double value)
    {
        if (currentAircraft.GetVariables().ContainsKey(varName))
        {
            var varDef = currentAircraft.GetVariables()[varName];
            if (varDef.ValueDescriptions != null && varDef.ValueDescriptions.ContainsKey(value))
            {
                string stateDescription = varDef.ValueDescriptions[value];
                announcer.AnnounceImmediate(stateDescription);
            }
            else
            {
                // Fallback to display name + value if no descriptions
                announcer.AnnounceImmediate(FormattableString.Invariant($"{varDef.DisplayName}: {value}"));
            }
        }
    }

    private void UpdateControlFromSimVar(string varName, double value)
    {
        bool controlFound = currentControls.ContainsKey(varName);

        if (controlFound)
        {
            updatingFromSim = true;

            Control control = currentControls[varName];
            if (control is TrackBar slider)
            {
                // Reflect a sim-side axis change back into the slider (updatingFromSim is set,
                // so the slider's ValueChanged handler won't write it back — no feedback loop).
                if (currentAircraft.GetVariables().TryGetValue(varName, out var sVarDef) && sVarDef.RenderAsSlider)
                {
                    double sspan = (sVarDef.SliderMax - sVarDef.SliderMin) == 0 ? 1 : (sVarDef.SliderMax - sVarDef.SliderMin);
                    int pct = (int)Math.Round((value - sVarDef.SliderMin) / sspan * 100.0);
                    pct = Math.Max(0, Math.Min(100, pct));
                    if (slider.Value != pct) slider.Value = pct;
                }
            }
            else if (control is ComboBox combo)
            {
                // Synthetic, MSFSBA-internal selector combos (the A32NX System Display page
                // picker A32NX_MSFSBA_SD_PAGE, the synthetic speed-brake combo, and the
                // thrust-lever _DETENT combos) are the SOLE source of truth for their own value:
                // the combo's SelectedIndex IS the state. They have no real, continuously
                // broadcast sim var to defer to — the backing L:var is written ONLY by the
                // user's own selection and is re-requested purely to repaint the status box.
                // Re-setting SelectedIndex from those (stale / async) round-trip reads yanks the
                // selection backward while the user is arrowing (the "wonky" A320 SD combo). Skip
                // the snap-back for them; the same update still flows on to repaint the box.
                // (The A380 SD combo is a REAL Continuous sim var whose broadcast always agrees
                // with the user's selection, so it is unaffected. Mirrors the synthetic-combo
                // exclusion list in FlyByWireA320Definition.cs.)
                bool isSyntheticSelector =
                    varName == "A32NX_MSFSBA_SD_PAGE" ||
                    varName == "A32NX_MSFSBA_SPEEDBRAKE" ||
                    // A380 ND option filter: an action combo whose own key has no backing L:var,
                    // so any value that ever arrives for it is a 0 from an unwritten var — which
                    // would snap the selection back to "Off" behind the pilot. The live filter is
                    // read from the WPT light's display row instead.
                    varName.StartsWith("ND_FILTER_", StringComparison.Ordinal) ||
                    varName.EndsWith("_DETENT", StringComparison.Ordinal);

                // Find the matching value in the combo box — through the definition's value→key
                // classifier (identity unless set), so a travel-valued var keyed on positions
                // (the MD-11 gear lever) re-syncs like any other combo.
                if (!isSyntheticSelector && currentAircraft.GetVariables().ContainsKey(varName))
                {
                    var varDef = currentAircraft.GetVariables()[varName];
                    double key = varDef.DescriptionKeyFor(value);
                    // A run-time combo (SimVarDefinition.RunTimeComboItems) holds what its aircraft gave it: no delivered
                    // value moves it, only RefreshRunTimeCombo.
                    if (varDef.RunTimeComboItems == null && varDef.ValueDescriptions.ContainsKey(key))
                    {
                        string description = varDef.ValueDescriptions[key];
                        int index = combo.Items.IndexOf(description);
                        if (index >= 0 && combo.SelectedIndex != index)
                        {
                            combo.SelectedIndex = index;
                        }
                    }
                }
            }
            else if (control is TextBox textBox && textBox.ReadOnly)
            {
                // Read-only status TextBox. Two flavors:
                //  (a) Continuous-numeric readout (RenderAsReadOnlyStatus + Units +
                //      no ValueDescriptions) — format as "<value:Format> <Units>".
                //  (b) Enum-style status field (door state, annunciator, etc.) —
                //      mirror the value through ValueDescriptions; fall back to
                //      raw numeric if the cached value isn't in the map.
                if (currentAircraft.TryDescribeControlState(varName, out string describedStatus))
                {
                    if (textBox.Text != describedStatus) textBox.Text = describedStatus;
                }
                else if (currentAircraft.GetVariables().ContainsKey(varName))
                {
                    var varDef = currentAircraft.GetVariables()[varName];
                    string newText;
                    bool isContinuousReadout =
                        varDef.RenderAsReadOnlyStatus &&
                        (varDef.ValueDescriptions == null || varDef.ValueDescriptions.Count == 0) &&
                        !string.IsNullOrEmpty(varDef.Units);
                    if (isContinuousReadout)
                    {
                        double displayValue = value * varDef.Scale + varDef.Offset;
                        newText = Utils.ReadoutFormat.WithUnit(
                            displayValue.ToString(varDef.Format, System.Globalization.CultureInfo.InvariantCulture), varDef.Units);
                    }
                    // Through the definition's value→key classifier, exactly as the combo branch
                    // above does. Identity unless the definition sets one, so nothing else moves —
                    // but a var whose delivered value is not itself a key (a travel-valued control
                    // keyed on positions, the MD-11 gear lever's 0-25) would otherwise render as
                    // the raw number here and keep rendering it, because this lookup never asked.
                    else if (varDef.ValueDescriptions != null
                             && varDef.ValueDescriptions.TryGetValue(varDef.DescriptionKeyFor(value), out string? desc))
                    {
                        newText = desc;
                    }
                    else
                    {
                        newText = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                    if (textBox.Text != newText)
                        textBox.Text = newText;
                }
            }
            else if (control is Button btn)
            {
                // Update stateful button label from StateVariable or ValueDescriptions
                if (currentAircraft.TryDescribeControlState(varName, out string describedState) &&
                    currentAircraft.GetVariables().TryGetValue(varName, out var describedDef))
                {
                    string newLabel = $"{describedDef.LabelInPanel}: {describedState}";
                    if (btn.Text != newLabel) { btn.Text = newLabel; btn.AccessibleName = newLabel; }
                }
                else if (currentAircraft.GetVariables().ContainsKey(varName))
                {
                    var varDef = currentAircraft.GetVariables()[varName];
                    if (!string.IsNullOrEmpty(varDef.StateVariable))
                    {
                        // This button uses a StateVariable — but this update is for the button's own variable,
                        // not the state variable. Skip — the state variable update will handle the label.
                    }
                    else if (varDef.ValueDescriptions != null && varDef.ValueDescriptions.Count > 0)
                    {
                        // Mirror the build-time button-label logic (the RenderAsButton branch):
                        // resting-state (value 0) suppression is OPT-IN via
                        // SuppressRestingButtonState, set by the momentary-button defs of the
                        // FBW A320/A380 (ECAM-CP keys, calls, acks, tests), the iFly 737 (Btn,
                        // McpModeStyleWarning) and the MD-11 (BuildControlVariable) — a
                        // momentary push-button has no meaningful RESTING state, so
                        // relabelling e.g. "ECAM All" to
                        // "ECAM All: Released" reads as noise. By DEFAULT the value-0 label
                        // shows: on PMDG ("LNAV: Off") and HS787 ("Baro STD: QNH") it IS
                        // meaningful state and must not be silenced. The functional dispatch
                        // keys on the var name/events, never the label, so this is cosmetic.
                        string newLabel = ((value != 0 || !varDef.SuppressRestingButtonState)
                                           && varDef.ValueDescriptions.TryGetValue(value, out string? stateText))
                            ? $"{varDef.LabelInPanel}: {stateText}"
                            : varDef.LabelInPanel;
                        if (btn.Text != newLabel)
                        {
                            btn.Text = newLabel;
                            btn.AccessibleName = newLabel;
                        }
                    }
                }
            }

            updatingFromSim = false;
        }

        // Also update any button labels whose StateVariable matches this variable
        UpdateButtonStateFromStateVariable(varName, value);
    }

    /// <summary>
    /// Updates button labels for any buttons whose StateVariable matches the given variable name.
    /// Separated from UpdateControlFromSimVar so it can be called independently without
    /// triggering control updates that could interfere with aircraft-specific processing.
    /// </summary>
    private void UpdateButtonStateFromStateVariable(string varName, double value)
    {
        foreach (var kvp in currentControls)
        {
            if (kvp.Value is Button stateBtn && currentAircraft.GetVariables().ContainsKey(kvp.Key))
            {
                var btnVarDef = currentAircraft.GetVariables()[kvp.Key];
                if (btnVarDef.StateVariable == varName)
                {
                    string stateLabel = $"{btnVarDef.LabelInPanel}: {btnVarDef.DescribeStateLight(value)}";
                    stateBtn.Text = stateLabel;
                    stateBtn.AccessibleName = stateLabel;
                }
            }
        }
    }

    private void RequestAllCurrentValues()
    {
        // The new continuous monitoring system automatically handles critical variables,
        // so we don't need to request ALL variables on connection anymore.
        // This dramatically improves connection performance.
        if (simConnectManager != null && simConnectManager.IsConnected)
        {
            Log.Debug("MainForm", "Connection established - continuous monitoring active for critical variables");
            // Continuous variables (IsAnnounced = true) are automatically requested every second
            // Panel variables are requested when panels are opened
            // Individual variables are requested on hotkey presses
        }
    }

    private void HandleButtonStateAnnouncement(string eventName)
    {
        // Check if this button has a corresponding state variable to announce
        if (currentAircraft.GetButtonStateMapping().ContainsKey(eventName))
        {
            string stateVarKey = currentAircraft.GetButtonStateMapping()[eventName];

            // Request the state after a short delay to allow the sim to update
            System.Windows.Forms.Timer stateTimer = new System.Windows.Forms.Timer();
            stateTimer.Interval = 300; // 300ms delay
            stateTimer.Tick += (s, e) =>
            {
                stateTimer.Stop();
                stateTimer.Dispose();

                // Request the current state and announce it
                if (currentAircraft.GetVariables().ContainsKey(stateVarKey))
                {
                    // Track this state announcement request
                    pendingStateAnnouncements.TryAdd(stateVarKey, true);

                    // Request with forceUpdate=true to ensure we get the update even if value hasn't changed
                    simConnectManager.RequestVariable(stateVarKey, forceUpdate: true);
                }
            };
            stateTimer.Start();
        }
    }

    private void UpdateDisplayText(ListBox displayBox)
    {
        if (GetPanelDisplayVarsCached().TryGetValue(currentPanel, out var displayVars))
        {
            var allVars = currentAircraft.GetVariables();
            List<string> values = new List<string>();

            foreach (var varKey in displayVars)
            {
                if (allVars.TryGetValue(varKey, out var varDef))
                {
                    // ALWAYS prefer SimConnectManager's lastVariableValues cache over the
                    // displayValues entry. The cache is written unconditionally, BEFORE any
                    // suppression, on every individual response AND every continuous-batch
                    // delivery — so it is at least as fresh as displayValues for every
                    // deliverable var. displayValues alone goes STALE for def-handled vars:
                    // when ProcessSimVarUpdate returns true, OnSimVarUpdated exits before the
                    // Step-3 displayValues write, so those rows (A32NX COM frequencies, A380
                    // EFIS baro, HS787 flight data) would freeze at their first-painted value
                    // forever — the old 3 s tick masked this by clearing displayValues every
                    // cycle via the Refresh button, which the live 1 s tick no longer does.
                    // displayValues remains the fallback for values delivered through paths
                    // that don't populate the cache, and covers stable continuous announced
                    // vars whose SimVarUpdated was suppressed (e.g. IRS POS_SET held at 1).
                    double? cached = simConnectManager?.GetCachedVariableValue(varKey);
                    if (cached.HasValue)
                    {
                        displayValues[varKey] = cached.Value;
                    }

                    if (displayValues.ContainsKey(varKey))
                    {
                        double value = displayValues[varKey];
                        string displayValue;

                        // Aircraft-specific decode for non-presentable raw values
                        // (e.g. ARINC429 baro/minimums words on the A380, which would
                        // otherwise render as a ~14-billion raw double).
                        if (currentAircraft.TryGetDisplayOverride(varKey, value, out string overrideText))
                        {
                            displayValue = overrideText;
                        }
                        // Generic ARINC429 auto-decode (after the ad-hoc override so baro/minimums/
                        // rudder etc. keep their custom logic; covers any IsArinc429 var with just
                        // value+unit, so a raw ~14-billion word never reaches a panel field).
                        else if (currentAircraft is BaseAircraftDefinition arincDef &&
                                 arincDef.TryDecodeArinc429(varKey, value, out string arincText))
                        {
                            displayValue = arincText;
                        }
                        // ARINC429 ENUM decode (mirrors the FBW ProcessSimVarUpdate announce
                        // guard): some announced FBW discretes (e.g. APU low fuel pressure)
                        // arrive as a huge SSM-encoded word (12884901888 = 0x3_00000000) that
                        // matches no 0/1 ValueDescription, so they'd render as a raw ~13-billion
                        // number. Decode to the 0/1 payload and map via ValueDescriptions.
                        else if (varDef.ValueDescriptions is { Count: > 0 } && value >= 4294967296.0
                                 && varDef.ValueDescriptions.TryGetValue(
                                        System.Math.Round(new SimConnect.Arinc429Word(value).ValueOr(0f)), out string? arincEnumDesc))
                        {
                            displayValue = arincEnumDesc;
                        }
                        // Check if we have value descriptions (like Off/Aligning/Aligned)
                        else if (varDef.ValueDescriptions != null && varDef.ValueDescriptions.ContainsKey(value))
                        {
                            displayValue = varDef.ValueDescriptions[value];
                        }
                        // A cleared sentinel (SimVarDefinition.NotSetBelow — the FBW V-speeds' -1/0)
                        // reads "not set" here as it is spoken; the numeric branch showed "V1: -1".
                        else if (varDef.IsNotSet(value))
                        {
                            displayValue = "not set";
                        }
                        else
                        {
                            // Use numeric formatting for values without descriptions
                            string unit = "";
                            string formattedValue = "";

                            switch (varDef.Units)
                            {
                                case "volts":
                                    formattedValue = FormattableString.Invariant($"{value:F1}");
                                    unit = "V";
                                    break;
                                case "millibars":
                                    formattedValue = FormattableString.Invariant($"{value:F2}");
                                    unit = " hPa";
                                    break;
                                case "inHg":
                                    formattedValue = FormattableString.Invariant($"{value:F2}");
                                    unit = " inHg";
                                    break;
                                case "kHz":
                                    // Convert kHz to MHz for display (better precision)
                                    double freqMHz = value / 1000.0;
                                    formattedValue = FormattableString.Invariant($"{freqMHz:F3}");
                                    unit = " MHz";
                                    break;
                                default:
                                    formattedValue = $"{value:F0}";
                                    break;
                            }

                            displayValue = $"{formattedValue}{unit}";
                        }

                        values.Add($"{varDef.LabelInPanel}: {displayValue}");
                    }
                    else
                    {
                        values.Add($"{varDef.LabelInPanel}: --");
                    }
                }
            }

            // Split any multi-line entries (the SD-page override block is one display var
            // whose value is a multi-row block) into one list item per row, then update only
            // the items whose text changed — preserving the selected ROW (by content) so the
            // reader stays put. A per-item list update never moves a caret, so NVDA's cursor
            // never jumps. The reconcile lives in Forms.DisplayList.UpdateInPlace.
            var lines = new List<string>();
            foreach (var v in values)
                lines.AddRange((v ?? "").Split(new[] { "\r\n", "\n" }, StringSplitOptions.None));
            Forms.DisplayList.UpdateInPlace(displayBox, lines);
        }
    }

    /// <summary>
    /// Request a status-list repaint, COALESCED via a short one-shot debounce: the FIRST push arms
    /// the 120 ms timer and later pushes leave it running, so a force-read burst (the auto-refresh
    /// tick reads the whole panel at once) collapses into a single
    /// <see cref="UpdateDisplayText(ListBox)"/> pass a bounded 120 ms after the burst began. The
    /// repaint reads the current cache, so the single pass shows the freshest data; a straggler
    /// landing after the tick simply arms the next window. Do NOT switch this to a
    /// restart-per-push trailing debounce — sustained sub-120 ms pushes (hand-fly's per-SIM_FRAME
    /// PLANE_PITCH/BANK/HEADING, which are PFD/ISIS display vars) starve a trailing debounce and
    /// freeze the "live" list exactly while values change fastest.
    /// </summary>
    private void ScheduleDisplayRepaint()
    {
        if (_displayRepaintDebounce == null)
        {
            _displayRepaintDebounce = new System.Windows.Forms.Timer { Interval = 120 };
            _displayRepaintDebounce.Tick += (s, e) =>
            {
                _displayRepaintDebounce!.Stop();
                if (currentControls != null &&
                    currentControls.TryGetValue("_DISPLAY_", out var dc) && dc is ListBox lb)
                    UpdateDisplayText(lb);
            };
        }
        if (!_displayRepaintDebounce.Enabled)
            _displayRepaintDebounce.Start();
    }

    private void OnSimVarValueChanged(object? sender, SimVarChangeEventArgs e)
    {
        // For PMDG aircraft, IsInitialValue is always true on first change because the
        // simVarMonitor has never seen the variable before. But PMDG data manager already
        // suppresses the initial snapshot, so any change that reaches here IS a real change.
        // The FBW A380 has the SAME behaviour: its L:vars are monitored changed-only, so a
        // var's first sample only arrives WHEN it first changes (no startup baseline) — which
        // made the first switch/flap movement after load silent (only the 2nd worked). The
        // 5-second announcement grace period (EnableAnnouncements) already suppresses the
        // cold-and-dark startup snapshot, so treating the A380 like PMDG here is safe.
        // The iFly 737 MAX is a third case with the same shape: IFlySdkClient fires its
        // startup sweep as IsInitialSnapshot, which OnSimVarUpdated returns on BEFORE
        // reaching simVarMonitor — so no baseline is ever seeded and every switch's first
        // movement of the session was silent (the whole cold-and-dark flow: fuel pumps,
        // generators, hydraulics). Its lights announce from ProcessSimVarUpdate and were
        // never affected, which is why only the combo-backed switches went quiet.
        bool isPMDG = currentAircraft is IPMDGAircraft;
        bool announceInitialChange = isPMDG
            || currentAircraft?.AircraftCode == "FBW_A380"
            || currentAircraft?.AircraftCode == "IFLY_737MAX8";
        bool shouldAnnounce = announceInitialChange ? !updatingFromSim : (!e.IsInitialValue && !updatingFromSim);

        if (shouldAnnounce && !string.IsNullOrEmpty(e.Description))
        {
            announcer.Announce(e.Description);
        }
    }

    private void BuildPMDGFieldMap()
    {
        _pmdgFieldToKeyMap = new Dictionary<string, string>();
        if (currentAircraft == null) return;
        foreach (var kvp in currentAircraft.GetVariables())
        {
            // Map Name (struct field name) → Key (variable key)
            if (!_pmdgFieldToKeyMap.ContainsKey(kvp.Value.Name))
                _pmdgFieldToKeyMap[kvp.Value.Name] = kvp.Key;
        }
    }

    private void OnPMDGVariableChanged(object? sender, PMDGVarUpdateEventArgs e)
    {
        if (_pmdgFieldToKeyMap == null) BuildPMDGFieldMap();

        // Translate struct field name to variable key
        if (!_pmdgFieldToKeyMap!.TryGetValue(e.FieldName, out string? varKey))
        {
            if (e.FieldName is "ELEC_GrdPwrSw" or "ELEC_GenSw_0" or "ELEC_GenSw_1" or "ELEC_APUGenSw_0" or "ELEC_APUGenSw_1")
                Log.Debug("MainForm", $"PMDG event {e.FieldName} DROPPED (varKey not found in map)");
            return;
        }

        if (e.FieldName is "ELEC_GrdPwrSw" or "ELEC_GenSw_0" or "ELEC_GenSw_1" or "ELEC_APUGenSw_0" or "ELEC_APUGenSw_1")
            Log.Debug("MainForm", $"PMDG event {e.FieldName} -> varKey={varKey} value={e.Value} initial={e.IsInitialSnapshot}");

        // Route PMDG variable changes through the same pipeline as SimVar updates
        var simVarEvent = new SimVarUpdateEventArgs
        {
            VarName = varKey,
            Value   = e.Value,
            Description = string.Empty,
            IsInitialSnapshot = e.IsInitialSnapshot,
        };
        OnSimVarUpdated(this, simVarEvent);
    }

    /// <summary>
    /// Output Ctrl+G: speak the most recent GSX tooltip without opening the
    /// AccessGSX window. The GsxService keeps the last tooltip cached for the
    /// duration of the SimConnect connection, so this works whether or not the
    /// AccessGSX form has been opened this session.
    /// </summary>
    private void ReadLatestGsxTooltip()
    {
        if (_gsxService == null)
        {
            announcer.AnnounceImmediate("Access GSX: service not initialized.");
            return;
        }
        if (!_gsxService.IsConnected)
        {
            // UnavailableReason names the ACTUAL cause — an older GSX with no
            // Remote API, a dropped Couatl, or no simulator connection. The old
            // wording blamed the simulator in all three cases, which sent a
            // pilot on a recent-enough-GSX hunt in the wrong place entirely.
            announcer.AnnounceImmediate(_gsxService.UnavailableReason);
            return;
        }
        _gsxService.RefreshTooltip();
        string tooltip = _gsxService.LastTooltip;
        if (string.IsNullOrWhiteSpace(tooltip))
        {
            announcer.AnnounceImmediate("No GSX tooltip yet.");
            return;
        }
        announcer.AnnounceImmediate(tooltip);
    }

    // Non-handler async void (called from the hotkey dispatcher, not subscribed to an
    // event) — wrapped so a fault in the poll/announce path can't escape as an
    // unobserved async-void exception.
    private async void AnnounceTrackedTcasTraffic()
    {
        try
        {
            if (tcasService == null || !tcasService.HasTracked)
            {
                announcer.AnnounceImmediate("No tracked aircraft. Add aircraft to track list from the TCAS window.");
                return;
            }

            // Kick off a fresh poll so SimConnect returns the latest positions.
            // Wait ~600 ms for responses to arrive before reading announcements.
            tcasService.PollNow();
            await Task.Delay(600);

            var items = tcasService.GetTrackedAnnouncements();
            announcer.AnnounceImmediate(string.Join(". ", items));
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Error in AnnounceTrackedTcasTraffic: {ex.Message}");
            announcer.AnnounceImmediate("Error reading traffic.");
        }
    }

    /// <summary>
    /// Speaks FMS flight progress for the A380 D / Shift+D hotkeys. The numbers come
    /// from the FMS guidance controller in the MFD page (no stock SimVar exposes
    /// them), read via the Coherent debugger. <paramref name="tod"/> selects Top of
    /// Descent (Shift+D) vs distance to destination (D). Async fire-and-forget; the
    /// announcement lands when the eval returns.
    /// </summary>
    public async void AnnounceA380FlightInfo(bool tod)
    {
        if (coherentClient == null) { announcer.AnnounceImmediate("Flight info unavailable."); return; }
        string raw = "";
        try { raw = await coherentClient.EvalForResultAsync("window.__MSFSBA_A380 ? __MSFSBA_A380.flightInfo() : ''"); }
        catch (Exception ex) { Log.Debug("MainForm", $"{ex.Message}"); }
        AnnounceFlightInfoJson(raw, tod);
    }

    /// <summary>
    /// A32NX equivalent. We read the FMS guidanceController directly with the self-contained
    /// coherent-a32nx-flightinfo.js evaluated on the MCDU's Coherent view, then announce
    /// identically to the A380 (PMDG-format TOD). Coherent GT allows ONE inspector socket per
    /// view: once the MCDU window has been opened, FlyByWireMCDUService owns that view for the
    /// rest of the aircraft session (reconnect gaps included — CoherentViewOwnership), so the
    /// script always rides ITS socket and says "not ready" while that socket is reconnecting;
    /// only before the MCDU window has ever been opened (or when its Coherent client could not
    /// load its agent, and so owns nothing) is a one-shot eval used.
    /// </summary>
    public async void AnnounceA32NXFlightInfo(bool tod)
    {
        string js = LoadA32NXFlightInfoJs();
        if (string.IsNullOrEmpty(js)) { announcer.AnnounceImmediate("Flight info unavailable."); return; }
        // The Headwind A330 hosts the MCDU in the "A339X_MCDU" Coherent view; the A32NX
        // uses "A32NX_MCDU". The flight-info JS queries both <a32nx-mcdu>/<a339x-mcdu>
        // elements, so only the view needle changes per airframe.
        string mcduView = (currentAircraft as Aircraft.FlyByWireA320Definition)?.FlightInfoMcduView
            ?? "A32NX_MCDU";
        string raw = "";
        try
        {
            var mcduService = flyByWireMCDUService;
            raw = mcduService != null
                ? await mcduService.EvalOnMcduViewAsync(js)
                : await SimConnect.CoherentEvalClient.EvalAsync(mcduView, js);
        }
        catch (Exception ex) { Log.Debug("MainForm", $"{ex.Message}"); }
        AnnounceFlightInfoJson(raw, tod);
    }

    private string LoadA32NXFlightInfoJs()
    {
        if (_a32nxFlightInfoJs == null)
        {
            try { _a32nxFlightInfoJs = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Resources", "coherent-a32nx-flightinfo.js")); }
            catch { _a32nxFlightInfoJs = ""; }
        }
        return _a32nxFlightInfoJs;
    }

    // Parse the flightInfo JSON (same shape for the A380 + A32NX) and speak the D/Shift+D
    // readout. Shared so both FBW jets announce identically (PMDG-format TOD).
    private void AnnounceFlightInfoJson(string raw, bool tod)
    {
        try
        {
            if (string.IsNullOrEmpty(raw)) { announcer.AnnounceImmediate("Flight management not ready."); return; }

            using var doc = System.Text.Json.JsonDocument.Parse(raw);
            var r = doc.RootElement;
            if (!r.TryGetProperty("ok", out var okEl) || okEl.ValueKind != System.Text.Json.JsonValueKind.True)
            {
                announcer.AnnounceImmediate("Flight management not ready.");
                return;
            }

            double? Num(string key) =>
                r.TryGetProperty(key, out var e) && e.ValueKind == System.Text.Json.JsonValueKind.Number
                    ? e.GetDouble() : (double?)null;

            if (tod)
            {
                double? td = Num("distToTD");
                double? tc = Num("distToTC");
                double? tdSecs = Num("timeToTD");   // FMS time-to-go (seconds), null until computed
                double? phase = Num("flightPhase");  // FMGC phase: >=4 = descent/approach/… = past TOD
                // Past TOD once descending — the robust PMDG-parity signal (PMDG keys off
                // FMC_DistanceToTOD going negative; the A380's (T/D) pseudo-waypoint just
                // disappears, so its distance/time can read stale — phase is authoritative).
                bool pastTod = phase.HasValue && phase.Value >= 4 && phase.Value <= 7;
                if (pastTod || (td.HasValue && td.Value <= 0.5))
                    announcer.AnnounceImmediate("Past top of descent");
                else if (td.HasValue)
                {
                    // Match the PMDG TOD readout format exactly:
                    // "145 miles to top of descent: 00:16:58" (time from the FMS).
                    string eta = tdSecs.HasValue ? FormatEtaSeconds(tdSecs.Value) : "";
                    announcer.AnnounceImmediate($"{Math.Round(td.Value)} miles to top of descent{eta}");
                }
                else if (tc.HasValue && tc.Value > 0.5)
                    announcer.AnnounceImmediate($"{Math.Round(tc.Value)} miles to top of climb");
                else
                    announcer.AnnounceImmediate("Top of descent not yet computed");
            }
            else
            {
                double? dd = Num("distToDest");
                double? ddSecs = Num("timeToDest");   // FMS time-to-go (seconds), null if the profile hasn't computed it
                if (dd.HasValue && dd.Value >= 0)
                {
                    // Match the TOD readout format: "1355 miles to destination: 02:54:33"
                    // (the ": HH:MM:SS" suffix is omitted when the FMS supplies no time).
                    string eta = ddSecs.HasValue ? FormatEtaSeconds(ddSecs.Value) : "";
                    announcer.AnnounceImmediate($"{Math.Round(dd.Value)} miles to destination{eta}");
                }
                else
                    announcer.AnnounceImmediate("Destination distance not available");
            }
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"{ex.Message}");
            announcer.AnnounceImmediate("Flight info error.");
        }
    }

    // ": HH:MM:SS" suffix for the A380 TOD readout — identical to the PMDG TOD
    // format (PMDG737Definition.FormatEtaFromDistance). Empty when there's no time.
    private static string FormatEtaSeconds(double seconds)
    {
        if (seconds <= 0) return "";
        int totalSeconds = (int)Math.Round(seconds);
        int hh = totalSeconds / 3600;
        int mm = (totalSeconds % 3600) / 60;
        int ss = totalSeconds % 60;
        return $": {hh:D2}:{mm:D2}:{ss:D2}";
    }

    /// <summary>
    /// "Where Am I" — tells the pilot which taxiway/runway/gate they're currently on at
    /// the airport they are AT (CurrentAirport.Resolve). Works whether or not taxi guidance is active. Format:
    /// "Taxiway Bravo at KJFK." / "Gate A25 at KJFK." / "Runway 22L at KJFK."
    /// </summary>
    private void AnnounceWhereAmI()
    {
        if (airportDataProvider == null)
        {
            announcer.AnnounceImmediate("Airport database not available.");
            return;
        }

        // Where Am I is GROUND-ONLY by design: it tells the pilot which gate /
        // taxiway / runway they're sitting on. In flight there's a separate
        // location/city hotkey for that — Where Am I would otherwise just pick
        // the nearest taxiway 4000 ft below, which is misleading. Silence it
        // when airborne. Default _lastOnGround = true means a startup-time
        // query before any SIM_ON_GROUND sample still works on the ramp.
        if (!_lastOnGround)
        {
            announcer.AnnounceImmediate("In flight.");
            return;
        }

        simConnectManager.RequestAircraftPositionAsync(position =>
        {
            string announcement;
            try
            {
                // Which airport the aircraft is AT — the resolver Alt+L uses, since it speaks this
                // same line. Short idents are fine: every provider lookup matches icao OR ident.
                string? icao = MSFSBlindAssist.Services.CurrentAirport.Resolve(
                    airportDataProvider, position.Latitude, position.Longitude);
                if (icao == null)
                {
                    announcement = "No airport nearby.";
                }
                else
                {
                    // The generation read WITH the provider, in this same UI-thread turn.
                    announcement = taxiGuidanceManager.DescribeCurrentLocation(
                        airportDataProvider,
                        icao,
                        position.Latitude,
                        position.Longitude,
                        taxiGuidanceManager.DatabaseGeneration);
                }
            }
            catch (Exception ex)
            {
                announcement = $"Location lookup failed. {ex.Message}";
            }

            if (this.InvokeRequired)
                this.Invoke(() => announcer.AnnounceImmediate(announcement));
            else
                announcer.AnnounceImmediate(announcement);
        });
    }


    /// <summary>The foreground window at the press, which Escape hands back to.</summary>
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    /// <summary>Newest request wins: a slow first lookup must not speak (or open a window) after
    /// the pilot has already pressed again.</summary>
    private sealed class LatestRequest
    {
        private int _seq;
        public int Next() => Interlocked.Increment(ref _seq);
        public bool IsLatest(int ticket) => Volatile.Read(ref _seq) == ticket;
    }
    private readonly LatestRequest _lookAroundRequests = new(), _surroundingsWindowRequests = new();

    private sealed record SurroundingsLookup(string Icao, MSFSBlindAssist.Navigation.Surroundings.AirportFeatureCatalog? Catalog,
        SimConnectManager.AircraftPosition Position, double HeadingTrue, string WhereAmI, long PressedAt);

    /// <summary>
    /// The one path both surroundings hotkeys take: guards, the press's timestamp, position, then on a
    /// pool thread the airport, the catalog and the Where-Am-I line side by side, then the UI action
    /// <paramref name="compose"/> returns. Every spoken line is timed from the press
    /// (<see cref="SpeakLookupLine"/>). The provider and its DatabaseGeneration are captured on the UI
    /// thread, so a database switch mid-lookup neither swaps the provider nor lets a stale Where-Am-I
    /// graph be cached; the catalog cache discards a build that straddled a switch on its own.
    /// </summary>
    private void RunSurroundingsLookup(LatestRequest requests, bool needWhereAmI, Func<SurroundingsLookup, Action> compose)
    {
        var provider = airportDataProvider;
        if (provider == null) { announcer.AnnounceImmediate("Airport database not available."); return; }
        // Read with the provider, in this same turn.
        long databaseGeneration = taxiGuidanceManager.DatabaseGeneration;
        if (!_lastOnGround) { announcer.AnnounceImmediate("In flight."); return; }

        // The press, before anything is asked of the simulator; every line is timed from here.
        long pressedAt = System.Diagnostics.Stopwatch.GetTimestamp();

        simConnectManager.RequestAircraftPositionAsync(position =>
        {
            // The ticket is taken here, not at the press: a press whose position never arrives must
            // not suppress the previous press's answer (two presses once gave total silence).
            int ticket = requests.Next();

            // Everything below runs on a pool thread, or a first scenery scan would stall the UI thread.
            Task.Run(async () =>
            {
                Action ui;
                try
                {
                    string? icao = MSFSBlindAssist.Services.CurrentAirport.Resolve(provider, position.Latitude, position.Longitude);
                    if (icao == null) ui = () => SpeakLookupLine(pressedAt, "No airport nearby.");
                    else
                    {
                        // Both start now, side by side, so a cold taxi graph and a cold catalog overlap.
                        var catalogTask = surroundingsCache.GetAsync(icao);
                        var whereTask = needWhereAmI
                            ? Task.Run(() => taxiGuidanceManager.DescribeCurrentLocation(provider, icao, position.Latitude, position.Longitude, databaseGeneration))
                            : Task.FromResult("");
                        var answer = Task.WhenAll(catalogTask, whereTask);
                        // "Looking around." once, queued, only when the whole answer is slow counted
                        // from the press, and only for the newest press.
                        if (await MSFSBlindAssist.Services.SurroundingsLookupNotice.IsSlowAsync(answer,
                                MSFSBlindAssist.Services.SurroundingsLookupNotice.NoticeWait(
                                    System.Diagnostics.Stopwatch.GetElapsedTime(pressedAt))).ConfigureAwait(false))
                            SafeBeginInvoke(() => { if (requests.IsLatest(ticket)) announcer.Announce("Looking around."); });
                        // Awaited as one task first, so a failure of either is observed and caught below.
                        await answer.ConfigureAwait(false);
                        var catalog = await catalogTask.ConfigureAwait(false);
                        string where = await whereTask.ConfigureAwait(false);
                        // AircraftPosition carries degrees (GroundTrafficMonitor adds these two the same way).
                        double hdgTrue = MSFSBlindAssist.Services.RelativeDirection.Normalize360(position.HeadingMagnetic + position.MagneticVariation);
                        ui = compose(new SurroundingsLookup(icao, catalog, position, hdgTrue, where, pressedAt));
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn("Surroundings", $"lookup failed: {ex.Message}");
                    ui = () => SpeakLookupLine(pressedAt, "Surroundings lookup failed.");
                }
                SafeBeginInvoke(() => { if (requests.IsLatest(ticket)) ui(); });
            });
        });
    }

    /// <summary>
    /// Alt+L (output mode): "Look around." One utterance — the Where-Am-I line, the zone, the
    /// nearest features with direction and distance. Ground-only like Where Am I.
    /// </summary>
    private void AnnounceLookAround() => RunSurroundingsLookup(_lookAroundRequests, needWhereAmI: true, l =>
    {
        string text = MSFSBlindAssist.Navigation.Surroundings.SurroundingsReport.Compose(
            l.WhereAmI, l.Icao, l.Catalog, l.Position.Latitude, l.Position.Longitude, l.HeadingTrue,
            m => MSFSBlindAssist.Services.DistanceFormatter.FromMetres(m));
        return () => SpeakLookupLine(l.PressedAt, text);
    });

    /// <summary>
    /// Ctrl+Shift+L (output mode): everything within 1 km as a browsable list, in the SayIntentions
    /// sectioned window. No spoken summary on open; a fresh press replaces the previous window.
    /// </summary>
    private void ShowSurroundingsWindow()
    {
        // Where Escape hands the foreground back to, captured at the press: this window opens
        // seconds later, when the foreground may be something else. Re-checked for life on open.
        IntPtr atPress = GetForegroundWindow();
        RunSurroundingsLookup(_surroundingsWindowRequests, needWhereAmI: false, l =>
        {
            string Fmt(double m) => MSFSBlindAssist.Services.DistanceFormatter.FromMetres(m);
            if (l.Catalog == null || (l.Catalog.Features.Count == 0 && l.Catalog.Facts.IsEmpty))
                return () => SpeakLookupLine(l.PressedAt, $"No surroundings data for {l.Icao}.");
            // Enter / Shift+Enter on a frequency tunes COM 1; the window calls this on the UI thread.
            var sections = MSFSBlindAssist.Navigation.Surroundings.SurroundingsReport.BuildSections(
                l.Catalog, l.Catalog.Facts, l.Position.Latitude, l.Position.Longitude, l.HeadingTrue, Fmt,
                tuneCom1: TuneCom1FromSurroundings);
            // Nothing to list: speak it rather than open an empty window.
            if (sections.Count == 0)
                return () => SpeakLookupLine(l.PressedAt, $"Nothing within {Fmt(MSFSBlindAssist.Navigation.Surroundings.SurroundingsReport.WindowRadiusMetres)}.");
            return () =>
            {
                // One window at a time; the replacement inherits the old window's return handle (the
                // old window may itself hold the foreground), and a candidate closed meanwhile gives
                // way to the foreground now — never the window being replaced.
                var old = surroundingsForm is { IsDisposed: false } open ? open : null;
                IntPtr focusReturn = MSFSBlindAssist.Forms.SayIntentionsInfoForm.ChooseFocusReturn(
                    preferred: old?.PreviousWindow ?? atPress,
                    foregroundNow: GetForegroundWindow(),
                    replacing: old is { IsHandleCreated: true } ? old.Handle : IntPtr.Zero,
                    isLive: MSFSBlindAssist.Forms.SayIntentionsInfoForm.IsLiveWindow);
                if (old != null) { try { old.Close(); } catch { } }
                surroundingsForm = new MSFSBlindAssist.Forms.SayIntentionsInfoForm(
                    sections, focusReturn, $"Surroundings at {l.Icao}", "Close the surroundings window");
                surroundingsForm.FormClosed += (_, _) => surroundingsForm = null;
                surroundingsForm.Show();
            };
        });
    }

    /// <summary>The newest COM 1 tune from the surroundings window; only it speaks its read-back.</summary>
    private int _com1TuneSeq;

    /// <summary>
    /// Enter (standby) or Shift+Enter (active) on a row of the surroundings window's Frequencies list:
    /// tunes COM 1 with the stock events (<see cref="MSFSBlindAssist.Services.Com1Tuning"/>), then
    /// reads COM 1 back and speaks what it holds — the pilot's only confirmation. An aircraft that
    /// tunes its own way does (IAircraftDefinition.TuneCom1Own), or says why it cannot just now
    /// (IAircraftDefinition.OwnComTuningRefusal); one that only ignores the stock events
    /// says so instead (IAircraftDefinition.StockComTuningRefusal). On the UI
    /// thread throughout, waits included: SendEvent's event map is not thread-safe.
    /// </summary>
    private async void TuneCom1FromSurroundings(int frequencyHz, bool active)
    {
        try
        {
            var sim = simConnectManager;
            if (sim == null || !sim.IsConnected) { announcer.AnnounceImmediate("Not connected to the simulator."); return; }
            // Refused before it takes a ticket: a refused press sends nothing, so a tune still running keeps its read-back.
            if (currentAircraft?.OwnComTuningRefusal(sim) is { } ownRefusal) { announcer.AnnounceImmediate(ownRefusal); return; }
            int ticket = ++_com1TuneSeq;
            double? read = null;
            if (currentAircraft?.TuneCom1Own(sim, frequencyHz, active) is { } own)
                read = await own;
            else
            {
                if (currentAircraft?.StockComTuningRefusal is { } refusal) { announcer.AnnounceImmediate(refusal); return; }

                sim.SendEvent(MSFSBlindAssist.Services.Com1Tuning.StandbySetEvent, (uint)frequencyHz);
                if (active)
                {
                    await Task.Delay(MSFSBlindAssist.Services.Com1Tuning.SwapGapMs);
                    sim.SendEvent(MSFSBlindAssist.Services.Com1Tuning.SwapEvent);
                }

                for (int attempt = 0; attempt < MSFSBlindAssist.Services.Com1Tuning.ReadAttempts
                                      && !MSFSBlindAssist.Services.Com1Tuning.Holds(read, frequencyHz); attempt++)
                {
                    await Task.Delay(MSFSBlindAssist.Services.Com1Tuning.SettleMs);
                    if (await sim.ReadCom1RadioAsync(MSFSBlindAssist.Services.Com1Tuning.ReadTimeout) is { } radio)
                        read = active ? radio.ActiveHz : radio.StandbyHz;
                }
            }

            // A newer press speaks for itself.
            if (ticket != _com1TuneSeq || IsDisposed) return;
            string line = MSFSBlindAssist.Services.Com1Tuning.Describe(active, frequencyHz, read);
            Log.Info("Surroundings", $"COM 1 {(active ? "active" : "standby")} tune {frequencyHz} Hz, read {read?.ToString("F0") ?? "none"}: {line}");
            announcer.AnnounceImmediate(line);
        }
        catch (Exception ex)
        {
            Log.Warn("Surroundings", $"COM 1 tune failed: {ex.Message}");
        }
    }

    /// <summary>Speaks one lookup line as SurroundingsLookupNotice.Delivery decides from the time since
    /// the press: interrupting while it is still the press's moment, queued after. UI thread only.</summary>
    private void SpeakLookupLine(long pressedAt, string text)
    {
        var delivery = MSFSBlindAssist.Services.SurroundingsLookupNotice.Delivery(
            System.Diagnostics.Stopwatch.GetElapsedTime(pressedAt), announcer.Suppressed);
        if (delivery == MSFSBlindAssist.Services.SurroundingsLookupDelivery.Immediate) announcer.AnnounceImmediate(text);
        else announcer.Announce(text);
    }

    /// <summary>Marshals to the UI thread, tolerating the form being torn down meanwhile (shutdown or
    /// aircraft swap mid-lookup). Same pattern as FBWA380MCDUForm.SafeBeginInvoke.</summary>
    private void SafeBeginInvoke(Action action)
    {
        // ObjectDisposedException derives from InvalidOperationException, so one catch covers both.
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    private void OnTaxiGuidanceStateChanged(object? sender, TaxiGuidanceState newState)
    {
        // DIAGNOSTIC: log state transitions to landing_exit.log so we can correlate
        // them with the rollout-phase per-frame log entries.
        try { _landingExitLog.Info($"OnTaxiGuidanceStateChanged newState={newState}"); }
        catch { }

        // DIAGNOSTIC: reset the first-rollout-pos one-shot whenever we ENTER
        // LandingRollout so each rollout gets its own fresh log entry.
        if (newState == TaxiGuidanceState.LandingRollout)
            _diagLoggedFirstRolloutPos = false;

        // Record only: this runs inside TaxiGuidanceManager.SetState. The manual landing assist hands
        // over on the TAXI_GUIDANCE_POSITION frame (YieldIfTaxiGuidanceTookOver) or on its own frame.
        flareAssistManager?.ObserveTaxiGuidanceState(newState);

        switch (newState)
        {
            case TaxiGuidanceState.Taxiing:
                simConnectManager.StartTaxiGuidanceMonitoring();
                break;
            case TaxiGuidanceState.LandingRollout:
                // A landing just started (Landing Exit Planner auto-activation). Any docking
                // destination still set belongs to the PREVIOUS flight's arrival — clear it so
                // the stale gate can't keep IsActive latched and mute the rollout steering tone.
                // Covers hand-flown departures where the takeoff-assist clear never ran.
                dockingGuidanceManager?.SetDestinationGate(null);
                // No stream start here. BeginLandingRollout arrives through StartGuidance's Taxiing
                // transition, which started the stream, and every mid-rollout return to LandingRollout
                // happens inside a position frame. The two entries that can arrive with no stream
                // raise TaxiGuidanceManager.PositionStreamRequired instead.
                break;
            case TaxiGuidanceState.Arrived:
            case TaxiGuidanceState.Inactive:
            case TaxiGuidanceState.ProgressiveHold:
                simConnectManager.StopTaxiGuidanceMonitoring();
                break;
        }
    }

    private void ReadTrackedWaypoint(int slotNumber)
    {
        if (!simConnectManager.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator");
            return;
        }

        // Check if slot is empty
        if (waypointTracker.IsSlotEmpty(slotNumber))
        {
            announcer.AnnounceImmediate($"Track slot {slotNumber} empty");
            return;
        }

        // Get current aircraft position
        simConnectManager.RequestAircraftPositionAsync(position =>
        {
            try
            {
                // Get tracked waypoint info with current distance and bearing
                string? waypointInfo = waypointTracker.GetTrackedWaypointInfo(
                    slotNumber,
                    position.Latitude,
                    position.Longitude,
                    position.MagneticVariation);

                if (waypointInfo != null)
                {
                    announcer.AnnounceImmediate(waypointInfo);
                }
                else
                {
                    announcer.AnnounceImmediate($"Track slot {slotNumber} waypoint not found");
                }
            }
            catch (Exception ex)
            {
                Log.Debug("MainForm", $"Error reading tracked waypoint: {ex.Message}");
                announcer.AnnounceImmediate($"Error reading track slot {slotNumber}");
            }
        });
    }

    // (Old PFD / ND / ECAM / Status display-window launchers removed — the FBW
    // aircraft read these through the accessible status-box panels now.)

    private void RequestDestinationRunwayDistance()
    {
        if (!simConnectManager.HasDestinationRunway())
        {
            announcer.AnnounceImmediate("No destination runway selected. Press left bracket then shift+d to select a destination runway first.");
            return;
        }

        if (!simConnectManager.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        // Request current aircraft position to calculate distance and bearing to destination runway
        // This will be handled asynchronously through the SimConnect event system
        simConnectManager.RequestDestinationRunwayDistance();
    }

    private void RequestILSGuidance()
    {
        // Check if destination runway is selected
        if (!simConnectManager.HasDestinationRunway())
        {
            announcer.AnnounceImmediate("No destination runway selected. Press left bracket then shift+d to select a destination runway first.");
            return;
        }

        // Check if connected to simulator
        if (!simConnectManager.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        // Check if airport database is available
        if (airportDataProvider == null || !airportDataProvider.DatabaseExists)
        {
            announcer.AnnounceImmediate("Airport database not found. ILS guidance requires database.");
            return;
        }

        // Get destination runway and airport
        var runway = simConnectManager.GetDestinationRunway();
        var airport = simConnectManager.GetDestinationAirport();

        if (runway == null || airport == null)
        {
            announcer.AnnounceImmediate("No destination runway selected.");
            return;
        }

        // Task 1 — Destination prefetch (silent, fire-and-forget; claimed only while online data is on)
        if (_augmentingProvider?.Enabled == true && _augmentPrefetched.Add(airport.ICAO))
            _ = _augmentingProvider?.PrefetchAsync(airport.ICAO, force: true);

        // Query ILS data from database
        var ilsData = airportDataProvider.GetILSForRunway(airport.ICAO, runway.RunwayID);

        if (ilsData == null)
        {
            announcer.AnnounceImmediate($"No ILS available for runway {runway.RunwayID} at {airport.ICAO}.");
            return;
        }

        // Request ILS guidance calculation
        // This will be handled asynchronously through the SimConnect event system
        simConnectManager.RequestILSGuidance(ilsData, runway, airport);
    }

    // Non-handler async void (called from the hotkey dispatcher, not subscribed to an
    // event) — wrapped so a fault in the callback/format path can't escape as an
    // unobserved async-void exception (mirrors the guard already on RequestWindInfo).
    private async void RequestNavRadioInfo()
    {
        try
        {
            if (simConnectManager == null || !simConnectManager.IsConnected)
            {
                announcer.AnnounceImmediate("Not connected to simulator.");
                return;
            }

            bool received = false;
            string announcement = "";

            simConnectManager.RequestNavRadioInfo(navData =>
            {
                announcement = FormatNavRadioData(navData);
                received = true;
            });

            var timeout = DateTime.Now.AddSeconds(2);
            while (!received && DateTime.Now < timeout)
            {
                await Task.Delay(50);
                Application.DoEvents();
            }

            if (received)
                announcer.AnnounceImmediate(announcement);
            else
                announcer.AnnounceImmediate("NAV radio data unavailable.");
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Error in RequestNavRadioInfo: {ex.Message}");
            announcer.AnnounceImmediate("Error getting NAV radio information");
        }
    }

    private string FormatNavRadioData(SimConnect.SimConnectManager.NavRadioData data)
    {
        var parts = new List<string>();

        parts.Add(MSFSBlindAssist.Services.NavRadioFormat.Single("Nav 1", data.Nav1Freq, data.Nav1HasNav, data.Nav1HasLocalizer,
            data.Nav1HasGlideSlope, data.Nav1HasDME, data.Nav1DME, data.Nav1Localizer,
            data.Nav1GlideSlope, data.Nav1Ident, data.Nav1Name));

        parts.Add(MSFSBlindAssist.Services.NavRadioFormat.Single("Nav 2", data.Nav2Freq, data.Nav2HasNav, data.Nav2HasLocalizer,
            data.Nav2HasGlideSlope, data.Nav2HasDME, data.Nav2DME, data.Nav2Localizer,
            data.Nav2GlideSlope, data.Nav2Ident, data.Nav2Name));

        return string.Join(". ", parts);
    }

    private async void RequestWindInfo()
    {
        if (!simConnectManager.IsConnected)
        {
            announcer.AnnounceImmediate("Not connected to simulator.");
            return;
        }

        try
        {
            // Current wind. #129: when the user has OPTED INTO ActiveSky (Weather
            // settings tab) read the AS ambient wind + gust — under AS the SimConnect
            // ambient wind can diverge (AS wind smoothing), and the radar's "wind at
            // altitude" reads AS, so the two must match. When the switch is off,
            // TryGetActiveSkyConditionsAsync returns null INSTANTLY (the central gate
            // in ActiveSkyClient.IsRunningAsync — no probe, no ~1.2 s floor) and the
            // SimConnect path below is authoritative.
            string currentWind = "unavailable";
            var asConditions = await TryGetActiveSkyConditionsAsync();
            // AS opted-in but unreachable (not running / fetch failed): say so BEFORE the
            // SimConnect wind, so a user whose ActiveSky quietly isn't running learns it
            // here instead of trusting a silently-degraded readout. Prefixed into the ONE
            // utterance below — a second AnnounceImmediate would cut the first one off.
            string sourceNotice = "";
            if (asConditions == null && MSFSBlindAssist.Settings.SettingsManager.Current.ActiveSkyEnabled)
                sourceNotice = "ActiveSky not responding, using simulator wind. ";
            if (asConditions != null)
            {
                currentWind = FormatActiveSkyWind(asConditions, _lastOnGround);
            }
            else
            {
                bool currentWindReceived = false;
                simConnectManager.RequestWindInfo(currentWindData =>
                {
                    currentWind = FormatWindData(currentWindData);
                    currentWindReceived = true;
                });

                // Wait briefly for current wind data
                var timeout = DateTime.Now.AddSeconds(2);
                while (!currentWindReceived && DateTime.Now < timeout)
                {
                    await Task.Delay(50);
                    Application.DoEvents();
                }
            }

            // Check if destination airport is set
            if (simConnectManager.HasDestinationRunway())
            {
                var destinationAirport = simConnectManager.GetDestinationAirport();

                // Task 1 — Destination prefetch (silent, fire-and-forget; claimed only while online data is on)
                if (destinationAirport != null && _augmentingProvider?.Enabled == true
                    && _augmentPrefetched.Add(destinationAirport.ICAO))
                    _ = _augmentingProvider?.PrefetchAsync(destinationAirport.ICAO, force: true);

                // Get destination wind from VATSIM API
                var destinationWindData = await VATSIMService.GetAirportWindAsync(destinationAirport?.ICAO ?? "");
                string destinationWind = VATSIMService.FormatWind(destinationWindData);

                announcer.AnnounceImmediate($"{sourceNotice}{currentWind}, {destinationWind}");
            }
            else
            {
                announcer.AnnounceImmediate($"{sourceNotice}{currentWind}, no destination");
            }
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Error in RequestWindInfo: {ex.Message}");
            announcer.AnnounceImmediate("Error getting wind information");
        }
    }

    private string FormatWindData(MSFSBlindAssist.SimConnect.SimConnectManager.WindData windData)
    {
        // Convert direction to integer and round speed to nearest knot
        int direction = (int)Math.Round(windData.Direction);
        int speed = (int)Math.Round(windData.Speed);

        if (speed == 0)
            return "calm";

        // Format as "direction at speed"
        return $"{direction:000} at {speed}";
    }

    /// <summary>Best-effort ActiveSky conditions for the wind readout; null if AS is off
    /// or the fetch fails (caller falls back to SimConnect). Cheap on repeat (cached port).</summary>
    private async Task<MSFSBlindAssist.Services.ActiveSkyClient.Conditions?> TryGetActiveSkyConditionsAsync()
    {
        try
        {
            if (!await weatherActiveSky.IsRunningAsync()) return null;
            return await weatherActiveSky.GetCurrentConditionsAsync();
        }
        catch { return null; }
    }

    /// <summary>ActiveSky wind for output+I — matches the Weather Radar's
    /// "Wind (at altitude)" line. The surface gust (#129) is appended only when the
    /// aircraft is ON the ground: AS's Ambient* and Surface* field groups are
    /// independent quantities (at-altitude vs ground level below the aircraft), so
    /// airborne the surface gust doesn't belong to the wind being read out — at
    /// FL360 it produced "061 at 11 gusting 21" mixing cruise wind with the ground
    /// gust six miles below. Internal for tests (WindReadoutGustTests).</summary>
    internal static string FormatActiveSkyWind(MSFSBlindAssist.Services.ActiveSkyClient.Conditions c, bool onGround)
    {
        int direction = (int)Math.Round(c.AmbientWindDirection);
        int speed = (int)Math.Round(c.AmbientWindSpeed);
        if (speed == 0) return "calm";
        string text = $"{direction:000} at {speed}";
        if (onGround && c.SurfaceGustSpeed > 0)
            text += $", gusting {(int)Math.Round(c.SurfaceGustSpeed)}";
        return text;
    }

    private async void DescribeSceneAsync()
    {
        // The same gate every display read takes. This path captures the simulator too, so run
        // beside a display read it captured that read's INSTRUMENT VIEW — or a frame taken
        // mid-switch — and described it as "the scene"; the two also announced over each other.
        if (!DisplayReadGate.Shared.TryEnter())
        {
            announcer.AnnounceImmediate(DisplayReadGate.BusyMessage);
            return;
        }

        try
        {
            announcer.AnnounceImmediate("Capturing scene...");

            // Resolve the AI provider fresh per call (same as ReadDisplay and the EFB route
            // briefing) so a provider switch in Settings applies to the very next scene read.
            var screenshotService = new ScreenshotService();
            var aiProvider = AiProviderFactory.Create();

            // Check if MSFS window is available
            if (!screenshotService.IsMsfsWindowAvailable())
            {
                announcer.AnnounceImmediate("Microsoft Flight Simulator window not found.");
                return;
            }

            // Capture screenshot
            byte[]? screenshot = await screenshotService.CaptureAsync();
            if (screenshot == null || screenshot.Length == 0)
            {
                announcer.AnnounceImmediate("Failed to capture scene screenshot.");
                return;
            }

            // Analyze scene with the selected AI provider
            string analysis = await aiProvider.AnalyzeSceneAsync(screenshot);

            // Show result in form (independent window with synchronous focus)
            var resultForm = new DisplayReadingResultForm("Scene", analysis, "Description");
            resultForm.ShowForm();

            announcer.AnnounceImmediate("Scene description ready");
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("API key"))
        {
            announcer.AnnounceImmediate("AI provider API key not configured. Please configure it in File menu, Settings, AI tab.");
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Error in DescribeSceneAsync: {ex.Message}");
            announcer.AnnounceImmediate($"Error describing scene: {ex.Message}");
        }
        finally
        {
            DisplayReadGate.Shared.Exit();
        }
    }

    /// <summary>
    /// Starts the nearest city announcement timer if enabled in settings.
    /// Checks the current setting value and configures the timer accordingly.
    /// Called when SimConnect initially connects.
    /// </summary>
    private void StartNearestCityAnnouncementTimer()
    {
        // Delegate to restart method for consistent behavior
        RestartNearestCityAnnouncementTimer();
    }

    /// <summary>
    /// Restarts the nearest city announcement timer with current settings.
    /// Stops timer if disabled (interval = 0), or updates interval and restarts if enabled.
    /// Should be called whenever the announcement settings are saved.
    /// </summary>
    private void RestartNearestCityAnnouncementTimer()
    {
        if (nearestCityAnnouncementTimer == null)
            return;

        // Always stop first to ensure clean state
        nearestCityAnnouncementTimer.Stop();

        // Read current setting
        var settings = MSFSBlindAssist.Settings.SettingsManager.Current;
        int intervalSeconds = settings.NearestCityAnnouncementInterval;

        // Start with new interval if enabled
        if (intervalSeconds > 0)
        {
            nearestCityAnnouncementTimer.Interval = intervalSeconds * 1000; // Convert to milliseconds
            nearestCityAnnouncementTimer.Start();
            Log.Debug("MainForm", $"Nearest city announcement timer restarted: {intervalSeconds} seconds interval");
        }
        else
        {
            Log.Debug("MainForm", "Nearest city announcement timer stopped (disabled in settings)");
        }
    }

    /// <summary>
    /// Timer tick handler for nearest city announcements.
    /// Requests current aircraft position and announces the nearest city.
    /// </summary>
    private void NearestCityAnnouncementTimer_Tick(object? sender, EventArgs e)
    {
        AnnounceNearestCity(userInitiated: false);
    }

    private void WeatherAnnouncementTimer_Tick(object? sender, EventArgs e)
    {
        var settings = MSFSBlindAssist.Settings.SettingsManager.Current;
        if (!simConnectManager.IsConnected) return;

        if (settings.WeatherAutoAnnounceEnabled)
            CheckAmbientWeatherChanges();

        if ((settings.SigmetProximityAlertsEnabled || settings.PirepProximityAlertsEnabled) && !_proximityCheckRunning)
            _ = CheckWeatherProximityAsync(settings.SigmetProximityRangeNm,
                    settings.SigmetProximityAlertsEnabled, settings.PirepProximityAlertsEnabled);

        if (settings.AnnounceRouteAdvisoriesEnabled && !_routeAdvisoryCheckRunning)
            _ = CheckRouteAdvisoriesAsync();
    }

    private async void CheckAmbientWeatherChanges()
    {
        // SimConnect ambient (cloud in/out, visibility, and the precip fallback when AS is off).
        // The timeout resolves to NULL, never default(AmbientWeatherData): an all-zeros struct
        // reads as "left cloud, visibility 0 m, precip stopped" and would false-announce all
        // three AND corrupt the change baselines whenever the sim stalls past 3 s (loading
        // screen, menu pause). No data = skip this pass entirely; the next tick retries.
        var tcs = new TaskCompletionSource<MSFSBlindAssist.SimConnect.SimConnectManager.AmbientWeatherData?>();
        simConnectManager.RequestWeatherInfo(d => tcs.TrySetResult(d));
        _ = Task.Delay(3000).ContinueWith(_ => tcs.TrySetResult(null));
        var maybeData = await tcs.Task;
        if (maybeData is not { } data) return;

        // #129: under ActiveSky the SimConnect AMBIENT PRECIP STATE bitmask sticks, so
        // when AS is running source precip from the METAR. Use the SAME precedence as the
        // AS decoded-weather monitor AND the Weather Radar — closest-station METAR first,
        // position METAR fallback — so all three features agree. null = AS not active
        // (fall back to SimConnect); "" = AS says no precip.
        string? asPrecip = null;
        try
        {
            if (await weatherActiveSky.IsRunningAsync())
            {
                string? metar = await weatherActiveSky.GetClosestStationMetarAsync();
                if (string.IsNullOrWhiteSpace(metar))
                    metar = await weatherActiveSky.GetPositionMetarAsync();
                if (!string.IsNullOrWhiteSpace(metar))
                    asPrecip = MSFSBlindAssist.Services.WeatherRadarFormPrecipShim.ParsePrecipFromMetar(metar);
            }
        }
        catch { asPrecip = null; }

        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(() => AnnounceAmbientChanges(data, asPrecip)); return; }
        AnnounceAmbientChanges(data, asPrecip);
    }

    private void AnnounceAmbientChanges(MSFSBlindAssist.SimConnect.SimConnectManager.AmbientWeatherData data,
        string? asPrecip = null)
    {
        // Cloud entry/exit — always from SimConnect (AS doesn't expose in-cloud).
        double inCloud = data.InCloud;
        if (_prevInCloud >= 0 && Math.Abs(inCloud - _prevInCloud) > 0.5)
            announcer.Announce(inCloud >= 0.5 ? "Entering cloud" : "Leaving cloud");
        _prevInCloud = inCloud;

        // Ice accretion (generic, sim-truth). Aircraft with their own tuned icing
        // announcer (HasOwnIcingAnnouncer, e.g. the FBW A380's ice stick) are skipped
        // entirely so one icing episode never speaks twice. A NaN/negative sample is
        // SKIPPED, not clamped — clamping to 0 mid-episode would speak a phantom
        // "Icing conditions cleared" and re-announce on the next good sample.
        if (MSFSBlindAssist.Settings.SettingsManager.Current.AnnounceIcingEnabled
            && currentAircraft?.HasOwnIcingAnnouncer != true
            && !double.IsNaN(data.StructuralIcePct) && data.StructuralIcePct >= 0)
        {
            string? icing = _iceAccretionTracker.Observe(data.StructuralIcePct);
            if (icing != null)
                announcer.Announce(icing);
        }

        if (asPrecip != null)
        {
            // ActiveSky path — announce on start / stop / phrase change. Trim + case-
            // insensitive compare so an unchanged phrase NEVER repeats ("light rain" ->
            // "light rain" stays silent; only a different phrase re-announces).
            string cur = asPrecip.Trim();
            if (_prevAsPrecip != null && !string.Equals(cur, _prevAsPrecip, StringComparison.OrdinalIgnoreCase))
            {
                bool wasNone = _prevAsPrecip.Length == 0;
                bool isNone = cur.Length == 0;
                if (wasNone && !isNone)
                    announcer.Announce($"Precipitation started: {cur}");
                else if (!wasNone && isNone)
                    announcer.Announce("Precipitation stopped");
                else
                    announcer.Announce($"Precipitation now {cur}");
            }
            _prevAsPrecip = cur;
            // Keep the SimConnect precip baseline in step so switching back (AS closed
            // mid-flight) doesn't fire a spurious change.
            _prevPrecipState = data.PrecipState;
            _prevPrecipRate = data.PrecipRate;
        }
        else
        {
            // SimConnect path (AS not running). Reset the AS baseline so AS re-baselines
            // silently if it comes back.
            _prevAsPrecip = null;

            double precipState = data.PrecipState;
            double precipRate = data.PrecipRate;
            bool wasRaining = _prevPrecipState > 0.5;
            bool isRaining = precipState > 0.5;

            if (_prevPrecipState >= 0)
            {
                if (!wasRaining && isRaining)
                    announcer.Announce($"Precipitation started: {DescribePrecipIntensity(precipRate)}");
                else if (wasRaining && !isRaining)
                    announcer.Announce("Precipitation stopped");
                else if (isRaining && _prevPrecipRate >= 0 && IntensityTier(precipRate) != IntensityTier(_prevPrecipRate))
                    announcer.Announce($"Precipitation now {DescribePrecipIntensity(precipRate)}");
            }
            _prevPrecipState = precipState;
            _prevPrecipRate = precipRate;
        }

        // Visibility — announce crossing the 1500 m threshold in either direction
        double vis = data.Visibility;
        if (_prevVisibility >= 0)
        {
            bool isLow = vis < 1500;
            if (isLow && !_prevVisLow)
                announcer.Announce(FormattableString.Invariant($"Visibility low: {vis / 1000.0:F1} km"));
            else if (!isLow && _prevVisLow)
                announcer.Announce(FormattableString.Invariant($"Visibility improving: {vis / 1000.0:F1} km"));
        }
        _prevVisibility = vis;
        _prevVisLow = vis < 1500;
    }

    private static int IntensityTier(double rate) => rate switch
    {
        < 20 => 0,   // light
        < 50 => 1,   // moderate
        < 80 => 2,   // heavy
        _    => 3    // extreme
    };

    private static string DescribePrecipIntensity(double rate) => rate switch
    {
        < 20 => "light",
        < 50 => "moderate",
        < 80 => "heavy",
        _    => "extreme"
    };

    private async Task CheckWeatherProximityAsync(int rangeNm, bool checkSigmets, bool checkPireps)
    {
        _proximityCheckRunning = true;
        try
        {
            var lastPos = simConnectManager.LastKnownPosition;
            if (lastPos == null) return;
            var pos = lastPos.Value;
            if (pos.Latitude == 0 && pos.Longitude == 0) return;

            // Clear stale announced keys every 15 minutes
            if ((DateTime.UtcNow - _sigmetKeysClearedAt).TotalMinutes > 15)
            {
                _announcedSigmetKeys.Clear();
                _announcedPirepKeys.Clear();
                _sigmetKeysClearedAt = DateTime.UtcNow;
            }

            if (!IsHandleCreated || IsDisposed) return;

            if (checkSigmets)
            {
                var advisories = await MSFSBlindAssist.Services.WeatherService.GetNearbyAdvisoriesAsync(
                    pos.Latitude, pos.Longitude, rangeNm);

                if (!IsHandleCreated || IsDisposed) return;

                foreach (var adv in advisories)
                {
                    string key = $"{adv.AdvisoryType}_{adv.Hazard}_{adv.ValidFrom}_{adv.ValidTo}";
                    if (_announcedSigmetKeys.Contains(key)) continue;
                    _announcedSigmetKeys.Add(key);

                    string msg = $"{adv.AdvisoryType}: {adv.HazardLabel}";
                    if (!string.IsNullOrEmpty(adv.AltitudeRange)) msg += $", {adv.AltitudeRange}";
                    msg += $", bearing {adv.BearingDeg:F0} degrees, {adv.DistanceNm:F0} nautical miles";
                    // No marshal needed: WeatherAnnouncementTimer_Tick fires on the UI thread and
                    // WeatherService has no ConfigureAwait(false), so the await above resumes here.
                    announcer.Announce(msg);
                }
            }

            if (checkPireps)
            {
                var pireps = await MSFSBlindAssist.Services.WeatherService.GetNearbyPirepsAsync(
                    pos.Latitude, pos.Longitude, rangeNm);

                if (!IsHandleCreated || IsDisposed) return;

                foreach (var p in pireps)
                {
                    if (!p.IsSignificantHazard) continue;  // skip light reports

                    string key = $"PIREP_{p.ObsTime}_{p.AltitudeFt}_{p.TurbulenceIntensity}_{p.IcingIntensity}";
                    if (_announcedPirepKeys.Contains(key)) continue;
                    _announcedPirepKeys.Add(key);

                    int fl = p.AltitudeFt / 100;
                    string msg = $"Pilot report: {p.HazardSummary} at FL{fl:D3}";
                    msg += $", bearing {p.BearingDeg:F0} degrees, {p.DistanceNm:F0} nautical miles";
                    // No marshal needed: see comment above (advisories loop).
                    announcer.Announce(msg);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Weather proximity check error: {ex.Message}");
        }
        finally
        {
            _proximityCheckRunning = false;
        }
    }

    /// <summary>
    /// Proximity-event route advisories (design 2026-07-14, distance made a setting
    /// 2026-07-14 same-day revision): every 30 s tick, fetch + parse the on-route advisories,
    /// compute a location fact per advisory, and let the proximity zone tracker decide what to
    /// say. An advisory announces when the aircraft first comes within the configured approach
    /// ring (<see cref="MSFSBlindAssist.Settings.UserSettings.RouteAdvisoryProximityNm"/>,
    /// default 100 nm, clamped 10-500) of its area (ahead), when it Enters, and when it
    /// Leaves — nothing else repeats (no more 15-minute reminder, no re-announce of areas
    /// behind or of hourly SIGMET re-issues beyond the ring). Independent of
    /// <see cref="MSFSBlindAssist.Settings.UserSettings.SigmetProximityRangeNm"/> — the two
    /// settings must never be folded together. Gates unchanged: AnnounceRouteAdvisories
    /// setting (caller) + the central ActiveSky gate below.
    /// </summary>
    private async Task CheckRouteAdvisoriesAsync()
    {
        _routeAdvisoryCheckRunning = true;
        try
        {
            // Central AS gate: instant false when the switch is off — this check
            // costs nothing for non-AS users despite riding every 30 s tick.
            if (!await weatherActiveSky.IsRunningAsync()) return;

            // Fire-and-forget position refresh (same pattern as GroundTrafficMonitor.OnTick):
            // nothing else refreshes LastKnownPosition during quiet cruise, so without this it
            // goes stale and silently breaks the 100 nm proximity triggers below — a null cache
            // freezes every tick, even AnnounceOnce. Never awaited: keeps the cache at most one
            // 30 s tick stale (same lesson as the Landing Exit Planner invariant — LastKnownPosition
            // can be stale from a prior mode) without delaying this tick's own read.
            if (simConnectManager.IsConnected) simConnectManager.RequestAircraftPosition();

            string? raw = await weatherActiveSky.GetRouteAdvisoriesTextAsync();
            if (raw == null) return;                              // failed fetch: tracker untouched (frozen tick)

            var advisories = MSFSBlindAssist.Services.ActiveSkyFormatting.ParseRouteAdvisories(raw);

            if (!IsHandleCreated || IsDisposed) return;

            // M3 (final review): a single successfully-fetched empty feed ("No airmet/sigmet…")
            // must not prune every tracked zone in one tick — symmetric with LeaveConfirmTicks, a
            // 1-tick feed flap (e.g. ActiveSky reloading its flight plan) can't wipe zone state
            // and re-announce everything nearby as first-sight; two consecutive empty ticks
            // confirm a genuine plan change. The frozen branch returns before Observe is ever
            // called, so the tracker's live state is untouched (same "freeze the tick" contract
            // as the other guards above/below).
            if (advisories.Count == 0)
            {
                if (++_emptyRouteFeedTicks < 2) return;   // one flap: frozen tick, wait for confirmation
                // else: fall through — confirmed empty; Observe(empty facts) below prunes for real.
            }
            else
            {
                _emptyRouteFeedTicks = 0;
            }

            // Proximity facts for EVERY advisory (spec 2026-07-14 §4-5). Anything short of a
            // COMPLETE fact set (unusable position, or a partial dict from a mid-loop failure)
            // freezes the tick — Observe would PRUNE any key missing from the dict, losing its
            // zone state and re-announcing it as first-sight next tick. Only an exact-match
            // fact set may advance the tracker; a CONFIRMED empty feed (0 == 0, past the
            // _emptyRouteFeedTicks guard above) still prunes.
            Dictionary<string, MSFSBlindAssist.Services.LocationFact> facts = new();
            if (simConnectManager.LastKnownPosition is { } locPos)
                facts = await MSFSBlindAssist.Services.RouteAdvisoryLocator.ComputeFactsAsync(
                    weatherActiveSky, advisories, locPos, _routeAdvisoryProximity.IsInside);
            if (facts.Count != advisories.Count) return;

            if (!IsHandleCreated || IsDisposed) return;

            // Clamp defensively: the NumericUpDown enforces 10-500 in the settings UI, but a
            // hand-edited settings JSON must not hand the tracker a 0/negative or absurd ring.
            double approachNm = Math.Clamp(MSFSBlindAssist.Settings.SettingsManager.Current.RouteAdvisoryProximityNm, 10, 500);

            var byKey = advisories.ToDictionary(a => a.Key, a => a, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, evt, dist) in _routeAdvisoryProximity.Observe(facts, approachNm))
            {
                if (!byKey.TryGetValue(key, out var adv)) continue;   // defensive; facts derive from advisories
                string phrase = MSFSBlindAssist.Services.ActiveSkyFormatting.BuildProximityAnnouncement(evt, adv, dist);
                Log.Debug("MainForm", $"route advisory {evt}: \"{key}\" -> \"{phrase}\"");
                announcer.Announce(phrase);
            }
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Route advisory check error: {ex.Message}");
        }
        finally
        {
            _routeAdvisoryCheckRunning = false;
        }
    }

    /// <summary>
    /// Output > C and the periodic nearest-place timer, answered from the offline location data
    /// (Settings → GeoNames) in milliseconds: "Over Chesapeake Bay, nearest land 5.2 miles west.
    /// Near Dares Beach, …" over water, the familiar "Near …" sentence over land (with the named
    /// coast within the Coast Range). The wording is <c>LocationPhrases.NearestCitySentence</c>'s alone.
    /// A press without the data says so; the timer stays silent rather than nag every interval.
    /// </summary>
    private void AnnounceNearestCity(bool userInitiated)
    {
        try
        {
            if (!simConnectManager.IsConnected)
            {
                Log.Debug("MainForm", "Nearest city announcement skipped: Not connected to simulator");
                return;
            }

            if (!offlineLocationService.IsAvailable)
            {
                if (userInitiated) announcer.Announce(LocationDataUnavailableText());
                return;
            }

            var query = LocationQuerySettings.From(MSFSBlindAssist.Settings.SettingsManager.Current);
            // The callback runs on the UI thread (SimConnect's message pump), so the await below
            // resumes there and the announcer is safe to call.
            simConnectManager.RequestAircraftPositionAsync(async position =>
            {
                try
                {
                    var report = await Task.Run(() => offlineLocationService.GetNearest(position.Latitude, position.Longitude, query));
                    if (report is null)
                    {
                        if (userInitiated) announcer.Announce(LocationDataUnavailableText());
                        return;
                    }
                    string sentence = LocationPhrases.NearestCitySentence(report.Where, report.Nearest, query.Kilometres, query.NearbyRange);
                    announcer.Announce(sentence);
                    Log.Debug("MainForm", $"Nearest city announced: {sentence}");
                }
                catch (Exception ex)
                {
                    Log.Warn("LocationData", $"Nearest place lookup failed: {ex.Message}");
                    if (userInitiated) announcer.Announce("Could not read the location data: " + ex.Message);
                }
            });
        }
        catch (Exception ex)
        {
            Log.Debug("MainForm", $"Error during nearest city announcement: {ex.Message}");
        }
    }

    /// <summary>What C and Shift+L say without usable location data: a download or build in
    /// progress, a build waiting for the next start, an old database, or none.</summary>
    private string LocationDataUnavailableText() => LocationPhrases.Unavailable(
        offlineLocationService.NeedsUpdate, locationDataDownloader.Status.Phase, offlineLocationService.ReadyAtNextStart);
}
