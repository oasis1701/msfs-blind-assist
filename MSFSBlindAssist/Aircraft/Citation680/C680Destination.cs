using System.Globalization;
using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Output D's sentence from the MFD agent's dest() reply (the avionics' own distance to the destination,
/// L:WT_LNavData_Destination_Distance, the missed approach left out) and the
/// SimConnect ETE, and Ctrl+W's leg name from the same reply. Pure, so it is testable without the aircraft.
/// </summary>
public static class C680Destination
{
    private sealed class Reply
    {
        public bool ok { get; set; }
        public bool plan { get; set; }
        public string? dest { get; set; }
        public double? remainingNm { get; set; }
        public string? next { get; set; }
        public string? prev { get; set; }
        public double? legNm { get; set; }
        public double? legBearing { get; set; }
    }

    /// <summary>
    /// Ctrl+W's reading with what the FMS itself says: a plan when the FMS has one (the stock flag read 0 with a
    /// plan loaded over ACARS), and the active leg's distance and magnetic bearing from the avionics when the stock
    /// GPS frame has none (parked with the plan loaded it read 0, and Ctrl+W said "distance not computed" while the
    /// Flight Plan Text showed the leg's distance, 2026-12-14 and 2026-12-17). A stock frame that has its numbers
    /// keeps them, with its time. Nothing is invented: no figure from the avionics, no change. Pure.
    /// </summary>
    public static Services.GpsWaypointSequencer.Reading WithFms(Services.GpsWaypointSequencer.Reading stock, string? agentJson)
    {
        if (Parse(agentJson) is not { ok: true, plan: true } r) return stock;
        var reading = stock with { HasPlan = true };
        return !stock.HasGeometry && r.legNm is > 0 && r.legBearing is { } bearing && double.IsFinite(bearing)
            ? reading with { DistanceNm = r.legNm.Value, BearingDeg = ((bearing % 360) + 360) % 360, HasGeometry = true }
            : reading;
    }

    /// <summary>
    /// The waypoint passing call's reading: the leg's distance from the SAME reply that named it, where it has one.
    /// The stock GPS frame is one frame behind the plan at a leg change, so its distance is still the one left to
    /// the waypoint just passed ("Passing C O Y. Next M O D U X, 0.8 miles." with MODUX 105 miles away, 2026-12-17;
    /// measured at ILURI: the reply read RIDIN 39.61 while the stock frame still read 23.65). A reply with no leg
    /// distance falls back to <see cref="WithFms"/>. Pure.
    /// </summary>
    public static Services.GpsWaypointSequencer.Reading WithFmsLeg(Services.GpsWaypointSequencer.Reading stock, string? agentJson)
    {
        if (Parse(agentJson) is { ok: true, plan: true, legNm: > 0 } r)
            return stock with { HasPlan = true, DistanceNm = r.legNm!.Value, HasGeometry = true };
        return WithFms(stock, agentJson);
    }

    /// <summary>
    /// "Destination EBBR, 540 miles, 1 hour 14 minutes". An empty or failed reply says the
    /// destination could not be read rather than inventing a number. The next waypoint is not
    /// part of D: it is Ctrl+W's, as on every other aircraft (user, 2026-12-03).
    /// </summary>
    public static string Compose(string? agentJson, double? destEteSec)
    {
        Reply? r = Parse(agentJson);
        if (r is { ok: true, plan: false }) return "No active flight plan";
        return r is { ok: true, remainingNm: not null }
            ? $"Destination {(string.IsNullOrEmpty(r.dest) ? "" : r.dest + ", ")}{Miles(r.remainingNm.Value)}, {Hm(destEteSec)}"
            : "Destination distance not available from the MFD";
    }

    /// <summary>
    /// The active leg's name from the same dest() reply, for Ctrl+W; empty when the reply failed
    /// or the leg has no fix. The stock GPS idents are the fallback (GpsWaypointSequencer.Read).
    /// </summary>
    public static string ActiveLegName(string? agentJson)
    {
        Reply? r = Parse(agentJson);
        return r is { ok: true, plan: true } && !string.IsNullOrWhiteSpace(r.next) ? r.next!.Trim() : "";
    }

    /// <summary>
    /// The name of the leg before the active one, from the same dest() reply, for the waypoint passing call
    /// (<see cref="C680WaypointPassing"/>); empty when the reply failed, the active leg is the first, or that leg has no fix.
    /// </summary>
    public static string PreviousLegName(string? agentJson)
    {
        Reply? r = Parse(agentJson);
        return r is { ok: true, plan: true } && !string.IsNullOrWhiteSpace(r.prev) ? r.prev!.Trim() : "";
    }

    /// <summary>
    /// Whether the FMS has a flight plan, from the same dest() reply (the FMS's own hasPrimaryFlightPlan); null when the
    /// reply failed. The stock GPS IS ACTIVE FLIGHT PLAN is never the answer: it read 0 with a plan loaded over ACARS
    /// and flown on LNAV (live 2026-12-10).
    /// </summary>
    public static bool? HasPlan(string? agentJson) => Parse(agentJson) is { ok: true } r ? r.plan : null;

    private static Reply? Parse(string? agentJson)
    {
        if (string.IsNullOrWhiteSpace(agentJson)) return null;
        try { return JsonSerializer.Deserialize<Reply>(agentJson); } catch (JsonException) { return null; }
    }

    private static string Miles(double nm) => nm.ToString("0", CultureInfo.InvariantCulture) + " miles";

    /// <summary>
    /// "1 hour 14 minutes", "55 minutes", or "time not available" for no time, none left, or one no time span holds
    /// (infinite, or past <see cref="TimeSpan.MaxValue"/>: a ground speed of 0 gives the ETE no bound).
    /// </summary>
    public static string Hm(double? seconds)
    {
        if (seconds is not { } s || !double.IsFinite(s) || s <= 0 || s >= TimeSpan.MaxValue.TotalSeconds) return "time not available";
        var t = TimeSpan.FromSeconds(seconds.Value);
        int h = (int)t.TotalHours;
        string m = t.Minutes == 1 ? "1 minute" : $"{t.Minutes} minutes";
        return h >= 1 ? $"{h} {(h == 1 ? "hour" : "hours")} {m}" : m;
    }
}
