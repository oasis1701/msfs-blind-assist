namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// DA40 V-speeds, from the COWS POH section IV (Important Speeds and Operating
/// Limitations) and cross-checked against AFM section 2.
///
/// These exist because the Airbus characteristic speeds the output-mode keys were built
/// for — green dot, S, F, VLS — have no meaning on a DA40. The same keys carry these
/// instead, so the pilot gets the speeds this aeroplane is actually flown on.
///
/// Approach, manoeuvring and the climb with the flaps up go by the weight, from the AFM's tables. The others are at
/// maximum mass; the keys take those the airspeed tape shows from the tape (<see cref="DA40SpeedWords"/>).
/// </summary>
public sealed record DA40Speeds
{
    public double Vr { get; init; }
    public double VyFlapsTakeoff { get; init; }
    public required DA40SpeedByWeight VyFlapsUp { get; init; }
    public required DA40SpeedByWeight Vref { get; init; }
    public double VbestGlide { get; init; }
    /// <summary>The short-field approach, light and heavy: the POH has the two ends and no table between them.</summary>
    public double VrefShortFieldLight { get; init; }
    public double VrefShortField { get; init; }
    public required DA40SpeedByWeight Va { get; init; }

    /// <summary>Whether the G1000's Vy marker is the climb with the flaps up (NG) or with take-off flap (XLS).</summary>
    public bool TapeVyIsFlapsUp { get; init; }
    public double VfeTakeoff { get; init; }
    public double VfeLanding { get; init; }
    public double Vno { get; init; }
    public double Vne { get; init; }

    /// <summary>The stall with landing flap and with the flaps up: where the airspeed tape's white and green bands begin
    /// (DESIGN SPEED VS0 and VS1, from each airframe's flight_model.cfg). Wings level at maximum mass; a turn raises both.</summary>
    public double VsLanding { get; init; }
    public double VsClean { get; init; }

    /// <summary>DA40-NG, 2888 lb. AFM section 2 "Limitations".</summary>
    private static readonly DA40Speeds Ng = new()
    {
        Vr = 67,
        VyFlapsTakeoff = 72,
        VyFlapsUp = new(false, (1310, 88)),
        TapeVyIsFlapsUp = true,
        // The landing checklist's table (AFM 4A), which the landing and go-around performance agree with (72 at 1100 kg).
        // The table in 4A.2 has 72 at 1000 kg and 76 at 1100.
        Vref = new(false, (940, 66), (1000, 68), (1100, 72), (1200, 76), (1280, 77)),
        VbestGlide = 88,
        VrefShortFieldLight = 63,
        VrefShortField = 69,
        Va = new(true, (1080, 101), (1180, 108), (1310, 113)),   // AFM 2.2; the POH's table misprints 101 as 111
        VfeTakeoff = 110,
        VfeLanding = 98,
        Vno = 130,
        Vne = 172,
        VsLanding = 60,
        VsClean = 66
    };

    /// <summary>DA40-XLS, 2646 lb. POH sections 2, 4 and 5 of the AFM.</summary>
    private static readonly DA40Speeds Xls = new()
    {
        Vr = 59,
        VyFlapsTakeoff = 67,     // POH range 66-67
        VyFlapsUp = new(false, (850, 60), (1000, 68), (1150, 73), (1200, 76)),   // AFM 4A.2
        TapeVyIsFlapsUp = false,
        Vref = new(false, (850, 58), (1000, 63), (1150, 71), (1200, 73)),
        VbestGlide = 76,         // POH range 73-76
        VrefShortFieldLight = 62,
        VrefShortField = 64,
        Va = new(true, (1036, 94), (1200, 111)),   // AFM 2.2 with MÄM 40-227, the 1200 kg aeroplane
        VfeTakeoff = 108,
        VfeLanding = 91,
        Vno = 129,
        Vne = 178,
        VsLanding = 49,
        VsClean = 52
    };

    public static DA40Speeds For(DA40Variant variant)
        => variant == DA40Variant.NG ? Ng : Xls;

    /// <summary>The flaps as set with their limit, and the next setting with its own: "Flaps T/O, limit 110 knots. Next LDG,
    /// 98." Null is a position not read yet, which is no flaps up: only the limits are said.</summary>
    public string FlapLimitWords(double? flapIndex) => flapIndex is not { } f || double.IsNaN(f)
        ? FormattableString.Invariant($"Flap limits: T/O {VfeTakeoff:0} knots, LDG {VfeLanding:0}.")
        : Math.Round(f) switch
        {
            1 => FormattableString.Invariant($"Flaps T/O, limit {VfeTakeoff:0} knots. Next LDG, {VfeLanding:0}."),
            2 => FormattableString.Invariant($"Flaps LDG, limit {VfeLanding:0} knots."),
            _ => FormattableString.Invariant($"Flaps up. Next T/O, limit {VfeTakeoff:0} knots, then LDG, {VfeLanding:0}."),
        };

    /// <summary>True when the airframe's never-exceed speed has been passed.</summary>
    public bool ExceedsVne(double kias) => kias > Vne;

    /// <summary>
    /// True when the current flap setting's limit speed has been passed. Flap index
    /// follows SimConnect FLAPS HANDLE INDEX: 0 = UP, 1 = T/O, 2 = LDG.
    /// </summary>
    public bool ExceedsVfe(double kias, int flapIndex) => flapIndex switch
    {
        1 => kias > VfeTakeoff,
        2 => kias > VfeLanding,
        _ => false
    };
}
