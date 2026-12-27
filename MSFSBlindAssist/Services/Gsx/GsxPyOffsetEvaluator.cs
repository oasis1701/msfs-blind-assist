using System.Collections.Generic;

namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// The stop offset a GSX <c>.py</c> profile gives a stand and an aircraft. <see cref="GsxOffset.ByDoor"/>
/// when the stand has no stop function, <see cref="GsxOffset.Zero"/> when it has one that gives this aircraft
/// none; null when it gives one that cannot be read. Never throws.
/// </summary>
public static class GsxPyOffsetEvaluator
{
    public static GsxOffset? Evaluate(
        GsxPyProfileReader profile, int number, string? suffix, GsxAircraftId ac)
        => Evaluate(profile, null, null, number, suffix, ac);

    /// <summary>
    /// The offset for a stand of a profile group (<paramref name="group"/>, <c>ParkingSpot.GsxParkingGroup</c>,
    /// with the stand's letter for when that is not known): several groups share stand numbers.
    /// </summary>
    public static GsxOffset? Evaluate(
        GsxPyProfileReader profile, string? group, string? concourse, int number, string? suffix, GsxAircraftId? ac)
    {
        var functions = profile?.OffsetFunctions(group, concourse, number, suffix);
        if (functions is not { Count: > 0 }) return GsxOffset.ByDoor;
        // An aircraft of unknown type: the function may give it an offset, so not zero ([DCK-48]).
        return ac == null ? null : Evaluate(profile!, functions, ac);
    }

    /// <summary>
    /// Several functions at one stand (17 of EDDL's, the only installed profile of 135 that did it) share the
    /// aircraft between them: a general one lists the narrowbodies, the next the heavies, and each answers
    /// zero for a type it does not list. So the last one that gives this aircraft an offset counts. GSX's
    /// manual does not say what it does with a second function; at those stands this puts the datum by the
    /// parking position, where the first function alone left it up to 18 m behind ([DCK-47]).
    /// </summary>
    private static GsxOffset? Evaluate(GsxPyProfileReader profile, IReadOnlyList<string> functions, GsxAircraftId ac)
    {
        for (int i = functions.Count - 1; i >= 0; i--)
        {
            var offset = profile.Offset(functions[i], ac);
            if (offset != GsxOffset.Zero) return offset;
        }
        return GsxOffset.Zero;
    }
}
