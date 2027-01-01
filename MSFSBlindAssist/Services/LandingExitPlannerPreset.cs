using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Services;

/// <summary>The airport and runway the Landing Exit Planner opens with. Both null: it opens empty.</summary>
public readonly record struct LandingExitPlannerPresetResult(string? Icao, string? RunwayId);

/// <summary>What the aircraft's own flight plan says of the landing, and in one sentence for the pilot why the runway is not in it
/// (<paramref name="Missing"/>, null when it is).</summary>
public readonly record struct AircraftLanding(string? Airport, string? Runway, string? Missing);

/// <summary>
/// Which runway row the planner selects, and what to tell the pilot about it.
/// <paramref name="Index"/> is -1 when there are no runways to select from.
/// </summary>
public readonly record struct PresetRunwaySelection(int Index, bool PresetApplied, string? Notice);

/// <summary>
/// What the Landing Exit Planner pre-fills (PR #236 review, finding F11). The ILS destination wins
/// when one is set, then the aircraft's own flight plan where it can be read (the A350), its airport alone while it has no runway;
/// otherwise the loaded flight plan's arrival airport and runway, when it names both. With neither, the runway box
/// used to fall back to the airport's first runway, and a plan made against that default is how issue #234 began (OMDB: planned on 12L,
/// landed on 30L).
///
/// <para>Pure — <c>LandingExitPlannerPresetTests</c>.</para>
/// </summary>
public static class LandingExitPlannerPreset
{
    public static LandingExitPlannerPresetResult Resolve(
        string? ilsIcao, string? ilsRunwayId,
        string? flightPlanArrivalIcao, string? flightPlanArrivalRunway,
        string? aircraftIcao = null, string? aircraftRunway = null)
    {
        if (!string.IsNullOrWhiteSpace(ilsIcao))
            return new LandingExitPlannerPresetResult(
                ilsIcao.Trim().ToUpperInvariant(),
                string.IsNullOrWhiteSpace(ilsRunwayId) ? null : ilsRunwayId.Trim());

        // The aircraft's own flight plan (the A350's FMS): what will be flown. While it has no runway its airport still counts, with the
        // loaded plan's runway only where that plan goes to the same airport.
        if (!string.IsNullOrWhiteSpace(aircraftIcao))
        {
            string airport = aircraftIcao.Trim().ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(aircraftRunway))
                return new LandingExitPlannerPresetResult(airport, aircraftRunway.Trim());
            bool samePlan = string.Equals(flightPlanArrivalIcao?.Trim(), airport, StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(flightPlanArrivalRunway);
            return new LandingExitPlannerPresetResult(airport, samePlan ? flightPlanArrivalRunway!.Trim() : null);
        }

        if (!string.IsNullOrWhiteSpace(flightPlanArrivalIcao) && !string.IsNullOrWhiteSpace(flightPlanArrivalRunway))
            return new LandingExitPlannerPresetResult(
                flightPlanArrivalIcao.Trim().ToUpperInvariant(), flightPlanArrivalRunway.Trim());

        return new LandingExitPlannerPresetResult(null, null);
    }

    /// <summary>
    /// The runway row a load selects, and whether the pilot needs telling about it.
    ///
    /// <para>Pre-filling the runway exists BECAUSE issue #234 began with the box quietly defaulting
    /// to the airport's first runway. It still did exactly that whenever the pre-filled runway was
    /// not in the list — and the box now tells the pilot it is "pre-filled from your ILS
    /// destination or flight plan", so they have more reason to trust what they see. Two database
    /// shapes cause it: the list leaves out runways the database marks closed, and a runway renamed
    /// for magnetic drift is spelled one way in the flight plan and another in the database.</para>
    /// </summary>
    public static PresetRunwaySelection SelectRunway(
        IReadOnlyList<string> runwayIds, string? presetRunwayId)
    {
        if (runwayIds == null || runwayIds.Count == 0)
            return new PresetRunwaySelection(-1, false, null);

        if (string.IsNullOrWhiteSpace(presetRunwayId))
            return new PresetRunwaySelection(0, false, null);

        for (int i = 0; i < runwayIds.Count; i++)
            if (DesignatorsMatch(runwayIds[i], presetRunwayId))
                return new PresetRunwaySelection(i, true, null);

        return new PresetRunwaySelection(0, false,
            $"Runway {presetRunwayId.Trim()} is not in this airport's runway list. " +
            $"Showing runway {runwayIds[0]} instead — check the runway before you plan an exit.");
    }

    /// <summary>True when two runway designators name the same runway end after
    /// <see cref="RouteRunwayCrossings.NormalizeDesignator"/>: "09" equals "9", "30L" equals "30l".
    /// A blank designator matches nothing.</summary>
    public static bool DesignatorsMatch(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
        return string.Equals(RouteRunwayCrossings.NormalizeDesignator(a),
                             RouteRunwayCrossings.NormalizeDesignator(b),
                             StringComparison.Ordinal);
    }
}
