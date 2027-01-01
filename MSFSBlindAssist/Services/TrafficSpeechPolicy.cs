namespace MSFSBlindAssist.Services;

/// <summary>What a ground-traffic callout is, for deciding how it may be spoken.</summary>
public enum TrafficCalloutKind
{
    Warning,        // "Stop, … very close"                       — interrupts
    RunwayCritical, // new runway occupant / short final / landing while ON the runway — interrupts
    Caution,        // "Slow down, …"                              — interrupts
    Watched,        // the aircraft the pilot asked about: "Watching …", "… has stopped", "Clear of …: …, moving away."
    Converging,     // "… converging from the left, about 20 seconds."
    OnRoute,        // "… on your route, taxiway B, 800 feet ahead, …"
    Awareness,      // "Delta A320, ahead and to the left, 500 feet, stopped."
    Clear,          // "Clear of Delta A320."  the aircraft "Stop" was said for is out of the way
    QueueMoving,    // "Delta A320 ahead is moving."
    MoveUp,         // "Move up. …"
    RunwayInfo,     // runway status / changes at a hold
    QueuePosition,  // "Number 3 in the departure queue."
}

/// <summary>A candidate line; <see cref="OnEmitted"/> commits its one-shot state and runs ONLY if it is spoken.
/// <paramref name="Answers"/>: the pilot's own request is being answered, which a pause does not hold back.</summary>
public sealed record TrafficCallout(TrafficCalloutKind Kind, double DistFt, string Message, Action OnEmitted, bool Answers = false);

/// <summary>What one evaluation speaks: at most one interrupt, at most one alert line, and every informational line.</summary>
public sealed record SpeechPlan(TrafficCallout? Interrupt, TrafficCallout? Alert, IReadOnlyList<TrafficCallout> Info)
{
    public static readonly SpeechPlan Empty = new(null, null, Array.Empty<TrafficCallout>());
}

/// <summary>
/// Who may interrupt, and how much goes out per evaluation (PR #247 review R7/L4/L11; owner decision
/// 2026-09-23: only safety callouts interrupt).
///
/// <para>An interrupt (<c>AnnounceImmediate</c>) cancels whatever is being spoken AND everything
/// queued behind it, and evaluations run about once a second, so "one interrupt per evaluation" still
/// let the next second's ping cut a "Stop" off and wipe one-shot lines queued before it. Here only
/// <see cref="TrafficCalloutKind.Warning"/>, <see cref="TrafficCalloutKind.RunwayCritical"/> and
/// <see cref="TrafficCalloutKind.Caution"/> interrupt; everything else is queued (<c>Announce</c>).
/// Alert lines are rate-limited to one per <see cref="AlertLineSpacingMs"/> (a rate limit, not an
/// estimate of how long speech takes); informational lines always go out. While the announcer is
/// suppressed (aircraft-switch grace) nothing but the interrupt is planned, so nothing queued is lost
/// behind a latch (L4). Planning never marks anything spoken — the caller runs
/// <see cref="TrafficCallout.OnEmitted"/> for what it actually speaks.</para>
/// </summary>
public static class TrafficSpeechPolicy
{
    public const int AlertLineSpacingMs = 3000;

    /// <summary>
    /// For this long after an interrupt, the next one is withheld unless it is STRICTLY MORE urgent — so a
    /// "Slow down", or a second "Stop" for another aircraft, cannot cut off the "Stop" spoken a second
    /// earlier (PR #247 integration follow-up R3 — with the faster polling this task's own timing brought, a
    /// same-kind "Stop" routinely followed within a second, so equal urgency joined lesser urgency here). A
    /// withheld interrupt is left out of the plan, so the caller neither speaks nor latches it: it is
    /// re-evaluated at the caller's next evaluation and, still due, interrupts at the first evaluation after
    /// this window at which nothing more urgent, and nothing as urgent but nearer, is due.
    /// It is never moved to the queued alert slot instead — there it was latched with no protect window of
    /// its own, and the next interrupt, even a less urgent one, cancelled it before it was heard (PR #247
    /// focused re-review I1).
    /// </summary>
    public const int InterruptProtectMs = 3000;

    public static bool Interrupts(TrafficCalloutKind kind)
        => kind is TrafficCalloutKind.Warning or TrafficCalloutKind.RunwayCritical or TrafficCalloutKind.Caution;

    public static bool IsInfo(TrafficCalloutKind kind)
        => kind is TrafficCalloutKind.RunwayInfo or TrafficCalloutKind.QueuePosition;

    /// <summary>
    /// What may still be spoken on the landing exit above taxi speed
    /// (<see cref="GroundTrafficSuppression.LandingExitWarningsOnly"/>): "Stop", a runway event while on a
    /// runway, and the runway watch's status (queued). Never "Slow down", awareness or queue lines.
    /// </summary>
    public static bool SpeaksOnFastLandingExit(TrafficCalloutKind kind)
        => kind is TrafficCalloutKind.Warning or TrafficCalloutKind.RunwayCritical or TrafficCalloutKind.RunwayInfo;

    /// <summary>
    /// What may be spoken while taxi guidance is not engaged and the monitor runs only for a pushback or
    /// for an aircraft the pilot asked to be told about (<c>GroundTrafficMonitor.IdleCheck</c>): the safety callouts,
    /// their answer, converging traffic and the lines about that aircraft. Never an awareness ping, a
    /// route line or the queue: with no route there is none, and a pilot parked on a stand does not want
    /// every neighbour read out.
    /// </summary>
    public static bool SpeaksWhileIdle(TrafficCalloutKind kind)
        => kind is TrafficCalloutKind.Warning or TrafficCalloutKind.Caution or TrafficCalloutKind.Clear
            or TrafficCalloutKind.Converging or TrafficCalloutKind.Watched
            or TrafficCalloutKind.RunwayCritical or TrafficCalloutKind.RunwayInfo;

    public static SpeechPlan Plan(IReadOnlyList<TrafficCallout> candidates, DateTime nowUtc,
        DateTime lastAlertLineUtc, bool announcerSuppressed,
        TrafficCalloutKind? lastInterruptKind = null, DateTime lastInterruptUtc = default)
    {
        if (candidates.Count == 0) return SpeechPlan.Empty;

        var interrupt = candidates.Where(c => Interrupts(c.Kind))
            .OrderByDescending(c => Rank(c.Kind)).ThenBy(c => c.DistFt).FirstOrDefault();
        // Equal or lesser urgency within the protect window does not interrupt (R3: was "lesser" only). The
        // withheld line is left out of the plan — not spoken, not latched, re-evaluated next time — and never
        // joins the alert slot below (PR #247 focused re-review I1).
        bool interruptWithheld = interrupt != null && lastInterruptKind is { } last
            && (nowUtc - lastInterruptUtc).TotalMilliseconds < InterruptProtectMs
            && Rank(interrupt.Kind) <= Rank(last);
        if (interruptWithheld) interrupt = null;
        if (announcerSuppressed)
            return new SpeechPlan(interrupt, null, Array.Empty<TrafficCallout>());

        TrafficCallout? alert = null;
        if ((nowUtc - lastAlertLineUtc).TotalMilliseconds >= AlertLineSpacingMs)
            alert = candidates.Where(c => !Interrupts(c.Kind) && !IsInfo(c.Kind))
                .OrderByDescending(c => Rank(c.Kind)).ThenBy(c => c.DistFt).FirstOrDefault();

        var info = candidates.Where(c => IsInfo(c.Kind)).ToList();
        return new SpeechPlan(interrupt, alert, info);
    }

    private static int Rank(TrafficCalloutKind kind) => kind switch
    {
        TrafficCalloutKind.Warning => 100,
        TrafficCalloutKind.RunwayCritical => 90,
        TrafficCalloutKind.Caution => 80,
        TrafficCalloutKind.Watched => 50,
        TrafficCalloutKind.Converging => 40,
        TrafficCalloutKind.OnRoute => 30,
        TrafficCalloutKind.Awareness => 20,
        TrafficCalloutKind.Clear => 15,
        TrafficCalloutKind.QueueMoving => 10,
        TrafficCalloutKind.MoveUp => 5,
        _ => 0,
    };
}
