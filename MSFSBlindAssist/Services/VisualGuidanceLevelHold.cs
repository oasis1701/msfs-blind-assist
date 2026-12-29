namespace MSFSBlindAssist.Services;

/// <summary>
/// When a joining aircraft counts as level (visual guidance redesign, piece 4, "Waiting"). While
/// joining, the altitude is ATC's or the pilot's: while the aircraft climbs or descends the cue sits
/// on its own pitch. Once it has been under <see cref="VisualGuidanceVerticalTuning.LevelVsFpm"/> for
/// <see cref="VisualGuidanceVerticalTuning.LevelHoldS"/>, this holds the altitude of that update: above it
/// the cue asks the pilot gently back down, below it for level flight, never a climb (VG-26).
///
/// Two things end the hold, so a descent ATC clears is never fought:
/// <list type="bullet">
/// <item>A pitch more than <see cref="VisualGuidanceVerticalTuning.HoldBreakPitchDeg"/> away from both the
/// cue the hold asks for (plan decision 9) and the learned level attitude, at once.</item>
/// <item>Leaving the altitude at <see cref="VisualGuidanceVerticalTuning.LevelVsFpm"/> or more for
/// <see cref="VisualGuidanceVerticalTuning.LevelHoldS"/>, with the pitch more than
/// <see cref="VisualGuidanceVerticalTuning.HoldFollowingDeg"/> off the cue on that side. A gentle descent
/// is only about 1° of pitch, so the first never saw it: a PMDG 777 whose descent paused for 5 s at
/// 3,328 ft (CYUL 24R, 2026-12-22) was held there for the next minute of it.</item>
/// </list>
/// Following the cue never ends it, even sinking in a turn: that pilot is doing what is asked. A later
/// level-off is held the same way.
/// </summary>
internal sealed class VisualGuidanceLevelHold
{
    private readonly VisualGuidanceVerticalTuning _tuning;
    private DateTime? _levelSince, _leavingSince;

    public VisualGuidanceLevelHold(VisualGuidanceVerticalTuning tuning) { _tuning = tuning; }

    /// <summary>The altitude held (MSL, ft), or null while not holding.</summary>
    public double? HeldAltitudeFt { get; private set; }

    /// <summary>
    /// One update. <paramref name="desiredPitchDeg"/> is the cue the pilot heard: the previous
    /// update's desired pitch; <paramref name="levelAttitudeDeg"/> the learned level attitude (the trim).
    /// </summary>
    public void Update(DateTime now, double altMslFt, double vsFpm, double pitchDeg, double desiredPitchDeg, double levelAttitudeDeg)
    {
        if (HeldAltitudeFt is double heldFt)
        {
            double offCueDeg = pitchDeg - desiredPitchDeg;
            // Away from the held altitude only: coming back to it is what the cue asks from above.
            bool leaving = altMslFt < heldFt
                ? vsFpm <= -_tuning.LevelVsFpm && offCueDeg < -_tuning.HoldFollowingDeg
                : vsFpm >= _tuning.LevelVsFpm && offCueDeg > _tuning.HoldFollowingDeg;
            if (leaving) _leavingSince ??= now;
            else _leavingSince = null;

            bool pitchedAway = Math.Abs(offCueDeg) > _tuning.HoldBreakPitchDeg
                && Math.Abs(pitchDeg - levelAttitudeDeg) > _tuning.HoldBreakPitchDeg;
            if (pitchedAway || HeldFor(_leavingSince, now)) Reset();
            return;
        }
        if (Math.Abs(vsFpm) < _tuning.LevelVsFpm && double.IsFinite(altMslFt))
        {
            _levelSince ??= now;
            if (HeldFor(_levelSince, now)) HeldAltitudeFt = altMslFt;
        }
        else _levelSince = null;
    }

    private bool HeldFor(DateTime? since, DateTime now)
        => since is DateTime from && (now - from).TotalSeconds >= _tuning.LevelHoldS - 1e-9;

    /// <summary>Forgets the hold and both timers (a new decision, or the pilot leaving the altitude).</summary>
    public void Reset()
    {
        HeldAltitudeFt = null;
        _levelSince = null;
        _leavingSince = null;
    }
}
