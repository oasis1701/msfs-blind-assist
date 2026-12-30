namespace MSFSBlindAssist.Database.Models;

/// <summary>
/// Represents a taxi path segment from the navdatareader database.
/// Each row defines a segment with start and end coordinates plus metadata.
/// </summary>
public class TaxiPath
{
    public int TaxiPathId { get; set; }
    public int AirportId { get; set; }

    /// <summary>Type: "P" (parking to taxiway), "PT" (parking/taxiway connector), "T" (taxiway)</summary>
    public string Type { get; set; } = "";

    /// <summary>Surface type string from database (e.g., "CONCRETE", "ASPHALT")</summary>
    public string Surface { get; set; } = "";

    /// <summary>Width of the taxi path in feet</summary>
    public double Width { get; set; }

    /// <summary>Taxiway name/designator (e.g., "A", "B", "K2"). Empty for unnamed paths.</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// Alternative names for this segment observed in online sources whose normalized
    /// form differs from Name. Populated by TaxiDataMerger during augmentation and
    /// copied by AugmentingAirportDataProvider.MergeOnto. Not persisted to the DB —
    /// in-memory only. Defaults to empty list so non-augmented airports are unaffected.
    /// </summary>
    public List<string> Aliases { get; set; } = new();

    /// <summary>
    /// True when <see cref="Name"/> did not come from navdata but was adopted from an
    /// online source (OpenStreetMap / X-Plane apt.dat) for a segment navdata left
    /// unnamed. Set by AugmentingAirportDataProvider.ApplyMergedNames at the one place
    /// that adoption happens. Not persisted to the DB - in-memory only, like
    /// <see cref="Aliases"/> - and false for every non-augmented airport.
    ///
    /// It exists so TaxiGraph.BuildCanonicalTaxiwayNames can honour "navdata is
    /// AUTHORITATIVE" when it folds case variants together. TaxiDataMerger enforces that
    /// rule by refusing to overwrite a named segment; the fold sits a layer above and,
    /// without this, could hand a whole taxiway an online spelling on a majority of
    /// online-filled segments.
    /// </summary>
    public bool NameFromOnlineSource { get; set; }

    /// <summary>
    /// The installed scenery paints a closing cross on this segment. Set only on the taxiways
    /// SceneryTaxiwayCompleter adds ([AUG-6]); in-memory only, like <see cref="Aliases"/>.
    /// </summary>
    public bool MarkedClosed { get; set; }

    /// <summary>SceneryTaxiwayCompleter added this segment; navdata does not have it ([AUG-5]). In-memory only.</summary>
    public bool FromScenery { get; set; }

    // Start point
    public string StartType { get; set; } = "";
    public string StartDir { get; set; } = "";
    public double StartLat { get; set; }
    public double StartLon { get; set; }

    // End point
    public string EndType { get; set; } = "";
    public string EndDir { get; set; } = "";
    public double EndLat { get; set; }
    public double EndLon { get; set; }
}
