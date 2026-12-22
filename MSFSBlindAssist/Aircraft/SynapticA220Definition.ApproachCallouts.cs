using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.A220;

namespace MSFSBlindAssist.Aircraft;

/// <summary>
/// Final-approach PM callouts (plan W4, pilot-guide standards): localizer alive +
/// within-1-dot cue (the vectored-ILS APPR timing aid, A220-FOT-22-30-012 — its own
/// window, <see cref="A220LocalizerCue"/>, since intercepts are flown above 2500 ft RA),
/// Stabilized/Not-stabilized at the 1000 ft gate, Speed/Sink-rate exceedances on
/// final, and Bank/Pitch in the flare (the A220 tail-strike-protection calls).
///
/// Driven at the 1 Hz batch cadence off RADIO HEIGHT updates — a deliberate
/// stopgap resolution (the flare calls especially are coarse at 1 Hz); none of
/// these duplicate a native aural (verified against the AuralVars list: the
/// aircraft speaks only V1, radio heights, minimums and warnings).
/// Everything else is latched per approach and resets above 2500 ft RA or on ground.
/// </summary>
public partial class SynapticA220Definition
{
    private double _apprVsi, _apprPitch, _apprBank, _apprCdi, _apprIas;
    private bool _apprHasLoc;
    private double _apprPrevRa = double.NaN;
    private bool _stabGateCalled;
    private readonly A220LocalizerCue _locCue = new();
    private long _sinkCallTicks, _speedCallTicks, _flareCallTicks;

    private void ObserveApproachCallouts(string varName, double value, ScreenReaderAnnouncer announcer)
    {
        switch (varName)
        {
            case "A22X_VSI": _apprVsi = value; return;
            case "A22X_PITCH": _apprPitch = value; return;
            case "A22X_BANK": _apprBank = value; return;
            case "A22X_NAV1_CDI": _apprCdi = value; return;
            case "A22X_NAV1_HAS_LOC": _apprHasLoc = value > 0.5; return;
            case "A22X_IAS": _apprIas = value; return;
            case "SIM_ON_GROUND" when value > 0.5:
                ResetApproachLatches();
                _locCue.Reset();
                return;
            case "A22X_RA":
                break; // the 1 Hz evaluation tick
            default:
                return;
        }

        double ra = value;
        double prevRa = _apprPrevRa;
        _apprPrevRa = ra;
        try
        {
            // ---- Localizer alive / within one dot: its own window (A220LocalizerCue) ----
            bool onGround = _sim != null && Cached(_sim, "SIM_ON_GROUND") > 0.5;
            if (_locCue.Step(onGround, _apprHasLoc, _apprCdi, ra, _apprVsi) is { } locLine
                && !Muted(A220MonitorRows.ApproachKey))
                announcer.Announce(locLine);

            if (ra > 2500 || double.IsNaN(prevRa))
            {
                if (ra > 2500) ResetApproachLatches();
                return;
            }
            if (_sim != null && Cached(_sim, "SIM_ON_GROUND") > 0.5) return;

            // These run inside ProcessSimVarUpdate but on vars with no Ctrl+M row (A22X_RA and
            // friends are AddQuiet), so the mute wrap cannot reach them: they answer to their
            // own synthetic row. The latches still advance while muted, so un-muting mid-
            // approach never replays an old call.
            bool quiet = Muted(A220MonitorRows.ApproachKey);

            bool descending = _apprVsi < -200;

            // ---- Stabilized gate: first descent through 1000 ft RA ---------------
            if (!_stabGateCalled && descending && prevRa > 1000 && ra <= 1000)
            {
                _stabGateCalled = true;
                var problems = new List<string>();
                if (-_apprVsi > 1000) problems.Add("sink rate high");
                if (_sim != null && Cached(_sim, "A22X_GEAR_EXT") < 0.9) problems.Add("gear not down");
                if (_sim != null && Cached(_sim, "A22X_FLAP_LEVER") < 4) problems.Add("flaps not landing flap");
                if (TryGetApproachTargetSpeed(out int vtgt) && _apprIas > 0)
                {
                    double dev = _apprIas - vtgt;
                    if (dev > 20) problems.Add("speed high");
                    else if (dev < -5) problems.Add("speed low");
                }
                if (!quiet)
                    announcer.AnnounceImmediate(problems.Count == 0
                        ? "Stabilized"
                        : "Not stabilized: " + string.Join(", ", problems));
            }

            // ---- Continuous exceedances below 1000 ft (rate-limited) -------------
            long now = Environment.TickCount64;
            if (ra < 1000 && descending)
            {
                if (-_apprVsi > 1100 && now - _sinkCallTicks > 12000)
                {
                    _sinkCallTicks = now;
                    if (!quiet) announcer.Announce("Sink rate");
                }
                if (TryGetApproachTargetSpeed(out int tgt) && _apprIas > 0 && now - _speedCallTicks > 10000)
                {
                    double dev = _apprIas - tgt;
                    if (dev > 20 || dev < -5)
                    {
                        _speedCallTicks = now;
                        if (!quiet) announcer.Announce("Speed");
                    }
                }
            }

            // ---- Flare band: tail-strike-protection calls ------------------------
            // MSFS pitch is positive NOSE-DOWN — invert for the nose-up test.
            // Gated on RA not increasing: without it every TAKEOFF rotation (nose-up
            // 12°+ climbing through 65 ft) fired a spurious "Pitch" call. RA-based
            // (not VSI): late-flare VSI shallows past the -200 descending gate.
            if (ra < 65 && ra <= prevRa && now - _flareCallTicks > 5000)
            {
                double noseUp = -_apprPitch;
                if (Math.Abs(_apprBank) > 7) { _flareCallTicks = now; if (!quiet) announcer.Announce("Bank"); }
                else if (noseUp > 7.5 || noseUp < -1) { _flareCallTicks = now; if (!quiet) announcer.Announce("Pitch"); }
            }
        }
        catch { /* callouts must never take down the update path */ }
    }

    /// <summary>VREF from the PFD's own bugs (A22X.L PFD Data) first, then the scraped
    /// VAPP/VREF bug — never guessed. (The tape labels its bugs REF and VAC; VAC is the
    /// approach-climb speed, not an approach target, so it is never used here.)</summary>
    private bool TryGetApproachTargetSpeed(out int target)
    {
        if (LatestSystems?.lpfd?.vref is { } vref && vref > 0)
        {
            target = (int)Math.Round(vref);
            return true;
        }
        var v = _vSpeeds;
        if (v.TryGetValue("VAPP", out target)) return true;
        if (v.TryGetValue("VREF", out target)) return true;
        target = 0;
        return false;
    }

    private void ResetApproachLatches()
    {
        _stabGateCalled = false;
    }
}
