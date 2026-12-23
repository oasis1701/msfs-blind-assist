namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// The OIS's cover banners, heard with its window closed (X6): the OIS shows "Engine covers are still in place." while
/// <c>L:INI_COVERS_ENABLED</c> is set (in MSFS 2024) and "Pitot covers are still in place." while <c>A:COVER ON:2</c> is set
/// and the aircraft is on the ground (its decoded bundle, 2026-10-30: the <c>covers</c> and <c>pitot</c> handlers; 1.2.8's OIS
/// GROUND &gt; COVERS set both live, on 2.0.0 the EFB tablet's ground page sets them). They are said only for a flight that LOADS
/// with the covers on: at the first look after <see cref="Reset"/> (a flight load or a reconnect) or after the definition is made (an
/// aircraft switch, an app start with the aircraft loaded). A cover fitted later is said by its own state call-out alone ("Engine and
/// pitot covers: Fitted", the tablet's Covers key's row): owner check 22, 2026-12-20, "One sentence", where one press said that and
/// both banners. Nothing as they go. Pure.
/// </summary>
public sealed class A350CoverAlerts
{
    /// <summary>The engine covers' key, which is the call-out's Ctrl+M row; the pitot covers' (no row).</summary>
    public const string EnginesKey = "A350_COVERS_ENGINES", PitotKey = "A350_COVERS_PITOT";
    public const string MuteLabel = "OIS cover alerts";

    public const string Engine = "Engine covers are still in place.";
    public const string Pitot = "Pitot covers are still in place.";

    private bool _looked;   // the first look since the load has been taken

    /// <summary>The banners showing at the first look since the load, engines first; nothing at any later look.</summary>
    public IReadOnlyList<string> Observe(bool engines, bool pitot, bool onGround)
    {
        if (_looked)
            return Array.Empty<string>();
        _looked = true;
        var said = new List<string>();
        if (engines) said.Add(Engine);
        if (pitot && onGround) said.Add(Pitot);
        return said;
    }

    /// <summary>A flight load: the banners the new flight shows are said at its first look.</summary>
    public void Reset() => _looked = false;
}
