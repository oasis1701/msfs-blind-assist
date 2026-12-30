namespace MSFSBlindAssist.Services.Gsx;

/// <summary>
/// A GSX per-aircraft parking stop offset in metres.
/// <c>LongitudinalMetres</c> is forward-positive along the gate lead-in;
/// <c>LateralMetres</c> is the perpendicular shift (negative = left, per GSX's
/// <c>(longitudinal, lateral)</c> tuple convention). <see cref="Zero"/> = the nosewheel on the stop position,
/// <see cref="ByDoor"/> = a door on it.
/// </summary>
public readonly record struct GsxOffset(double LongitudinalMetres, double LateralMetres)
{
    /// <summary>The profile's stop function gives this aircraft no offset: its nosewheel stops on the stop position itself.</summary>
    public static GsxOffset Zero => new(0.0, 0.0);

    /// <summary>
    /// The profile gives the stand no stop function and no stop table. GSX then puts one of the aircraft's DOORS on the stop
    /// position, not its nosewheel ([DCK-50]). No offset either, and not equal to <see cref="Zero"/>.
    /// </summary>
    public static GsxOffset ByDoor => new(0.0, 0.0) { AlignsDoor = true };

    public bool AlignsDoor { get; private init; }
}
