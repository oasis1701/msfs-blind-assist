using MSFSBlindAssist.Database;
using MSFSBlindAssist.Navigation.Surroundings;

namespace MSFSBlindAssist.Services;

public static class CurrentAirport
{
    /// <summary>
    /// Which airport the aircraft is at (<see cref="CurrentAirportResolver.Pick"/>). The legacy
    /// nearest-4-character-ident rule runs only when the provider supplied no candidates at all,
    /// never as a second opinion on candidates Pick declined: it has no true-distance filter and
    /// would hand back the corner-of-the-box airport Pick had just refused.
    /// </summary>
    public static string? Resolve(IAirportDataProvider provider, double lat, double lon)
    {
        if (provider is IAirportFacilitiesProvider facilities)
        {
            var candidates = facilities.GetNearbyAirportCandidates(lat, lon, CurrentAirportResolver.AnyKindNm);
            if (candidates.Count > 0)
                return CurrentAirportResolver.Pick(candidates, lat, lon) is { } picked ? FullestRecordOf(provider, candidates, picked, lat, lon) : null;
        }
        return provider.GetNearbyAirportICAOs(lat, lon, 5.0).FirstOrDefault(c => c != null && c.Length == 4);
    }

    /// <summary>
    /// Two airports in the database can be one field: the simulator's own WSAC (484 taxi paths) lies on the same
    /// runway as an add-on Singapore, WSSS (4,962), and its reference point is nearer on that whole side, so Where
    /// Am I said "Not on a known taxiway or ramp at WSAC." The record with more taxi paths answers, unless the
    /// aircraft is on the other's ground and not on its own. 41 pairs in the database measured 2026-12-29.
    /// </summary>
    private static string FullestRecordOf(IAirportDataProvider provider, IReadOnlyList<Database.Models.AirportCandidate> candidates, string picked, double lat, double lon)
    {
        foreach (var fuller in CurrentAirportResolver.FullerRecords(candidates, picked, lat, lon))
        {
            if (!CurrentAirportResolver.ShareARunway(provider.GetRunways(picked), provider.GetRunways(fuller.Ident))) continue;
            // The lesser record's rows straight from navdata: through the online layer they would fetch the names of an
            // airport nobody uses, again and again while that fails.
            var plain = (provider as TaxiAugment.AugmentingAirportDataProvider)?.Navdata ?? provider;
            static bool OnGroundOf(IAirportDataProvider from, string icao, double lat, double lon)
                => CurrentAirportResolver.OnItsGround(from.GetTaxiPaths(icao), from.GetParkingSpots(icao), lat, lon);
            if (OnGroundOf(provider, fuller.Ident, lat, lon) || !OnGroundOf(plain, picked, lat, lon)) return fuller.Ident;
        }
        return picked;
    }
}
