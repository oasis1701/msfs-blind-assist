namespace MSFSBlindAssist.Database.Models;

/// <summary>
/// One parking position parsed from a GSX profile .ini section
/// (e.g. [gate c 18]). Positions are WGS84 lat/lon; headings are degrees true.
/// </summary>
public sealed class GsxGate
{
    public string Category { get; set; } = string.Empty;    // section category: "gate"/"parking"/"none"/"dock"
    public string Concourse { get; set; } = string.Empty;   // e.g. "C", "P", "" (pure-numeric)
    public int Number { get; set; }                         // e.g. 18 (0 if none)
    public string Suffix { get; set; } = string.Empty;      // e.g. "L"/"R"/"A"
    public bool HasParkingPos { get; set; }                 // true if this_parking_pos was present
    public double Latitude { get; set; }                    // this_parking_pos lat (0 if absent)
    public double Longitude { get; set; }                   // this_parking_pos lon
    public double Heading { get; set; }                     // this_parking_pos heading (deg true)
    public double? StopLatitude { get; set; }               // parkingsystem_stopposition lat
    public double? StopLongitude { get; set; }              // parkingsystem_stopposition lon
    public double? StopHeading { get; set; }                // parkingsystem_stopposition heading
    public bool HasJetway { get; set; }
    public bool IgnorePreferredExit { get; set; }           // "ignorepreferredexit"
    public int GsxType { get; set; }                        // raw .ini "type" (fallback only)
    public double? MaxWingspanMeters { get; set; }          // "maxwingspan" — primary size source
    public string VdgsType { get; set; } = string.Empty;    // "parkingsystem" (e.g. SafeDockT42, Marshaller)
    public string AirlineCodes { get; set; } = string.Empty; // "airlinecodes" — comma-separated ICAO airline codes
    public string RawSectionName { get; set; } = string.Empty; // e.g. "gate c 18"
    public bool IsDeiceArea { get; set; }                      // true when section has is_deicearea = 1
    public string Uiname { get; set; } = string.Empty;          // raw "uiname" key value (always captured, used for deice labels)
    /// <summary>
    /// GSX "gatedistancethreshold" (metres) — the distance at which GSX activates
    /// the VDGS for this stand. Present only in .ini profiles; null when absent.
    /// Used by docking guidance as the engage range instead of the fixed 50 m default.
    /// </summary>
    public double? GateDistanceThreshold { get; set; }

    /// <summary>"rectlength" and "rectwidth" (metres): the rectangle in which GSX counts an aircraft as parked, used only when both are set ([DCK-18]).</summary>
    public double? RectLength { get; set; }
    public double? RectWidth { get; set; }

    /// <summary>
    /// The group a GSX <c>.py</c> profile lists this section's stand in: "GATE_E" for [gate e 4],
    /// "E_PARKING" for [e parking 200], "PARKING" for [parking 12]. <see cref="Concourse"/> alone does
    /// not tell them apart ([DCK-47]).
    /// </summary>
    public string ParkingGroup { get; set; } = string.Empty;

    /// <summary>The number in "stoptable" (0: none) and the table it names: where each aircraft type stops ([DCK-49]).</summary>
    public int StopTableNumber { get; set; }
    public Services.Gsx.GsxStopTable? StopTable { get; set; }
}
