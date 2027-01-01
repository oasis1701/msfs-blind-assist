namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// One read of the G3000 autopilot's FMA data from the MFD view (coherent-c680-mfd-agent.js,
/// <c>fma()</c>): each mode as the NAME the page's own WT enum gives it ("GPSS", "ALTS", "PathArmed"),
/// never a number, so a renumbered enum in another WT version still reads. A number the enum does
/// not name arrives as "#n" (the vendor's own CWS directors). Null strings never occur: a blank mode
/// is "NONE" or "".
/// </summary>
public sealed record C680FmaData(
    string Session,
    string LateralActive, string LateralArmed,
    string VerticalActive, string VerticalArmed, string VerticalApproachArmed,
    string AltitudeArmed, bool AltitudeCaptureArmed,
    string VnavState, string VnavPathMode,
    string AtActive, string AtArmed, bool AtAvailable,
    bool Cws)
{
    /// <summary>
    /// The agent's "key=value" rows → the data, or null with the reason when the page has no FMA
    /// (no MFD instrument, no autopilot, no enums: another WT version, a reload in progress).
    /// </summary>
    public static C680FmaData? Parse(IReadOnlyList<string> rows, out string? unavailable)
    {
        var kv = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            int i = row.IndexOf('=');
            if (i > 0) kv[row.Substring(0, i)] = row.Substring(i + 1);
        }
        string Get(string k) => kv.TryGetValue(k, out var v) ? v : "";
        if (Get("state") != "ok")
        {
            unavailable = kv.Count == 0 ? "no reply" : Get("why") is { Length: > 0 } why ? why : "no FMA data";
            return null;
        }
        unavailable = null;
        bool atAvailable = Get("atStatus") != "unavailable";
        return new C680FmaData(Get("session"),
            Get("lateralActive"), Get("lateralArmed"),
            Get("verticalActive"), Get("verticalArmed"), Get("verticalApproachArmed"),
            Get("verticalAltitudeArmed"), Get("altitudeCaptureArmed") == "1",
            Get("vnavState"), Get("vnavPathMode"),
            atAvailable ? Get("atActive") : "", atAvailable ? Get("atArmed") : "", atAvailable,
            Get("cws") == "1");
    }
}

/// <summary>
/// The FMA as the pilot would hear it: each slot's text as the PFD draws it, "" when the slot is
/// blank. What the announcer compares ([FNX-42]'s rule, here): two readings that sound the same are
/// the same, whatever the raw modes did.
/// </summary>
public sealed record C680FmaReading(
    string AtActive, string AtArmed,
    string LateralActive, string LateralArmed,
    string VerticalActive, string VerticalArmed, string ApproachArmed,
    bool Cws)
{
    public static readonly C680FmaReading Blank = new("", "", "", "", "", "", "", false);
}

/// <summary>
/// Turns <see cref="C680FmaData"/> into the PFD's slot texts, the way the Sovereign PFD plugin's FMA
/// does (SovereignPfdPlugins.js, a copy of WT's G3000 <c>Fma</c> in PFD.js with the vendor's CWS
/// modes added): <c>getLateralActiveString</c>, <c>getLateralArmedString</c>,
/// <c>getVerticalActiveString</c>, <c>getVerticalArmedString</c>,
/// <c>getVerticalApproachArmedString</c>, and the VNAV "V" slots drawn beside the vertical ones.
/// Pure and culture independent: no numbers.
/// </summary>
/// <remarks>
/// <para>WHY A TABLE: the mode NAMES come from the page at run time, but four of them are drawn
/// abbreviated, and that mapping exists only as methods of the FMA component inside the PFD view
/// (WT's PFD.js and the vendor's obfuscated plugin), in a module closure no global reaches: a
/// read-only search of the PFD instrument's whole object graph (13,450 objects, 2026-12-05) found no
/// FMA instance, and the MFD view, where the autopilot and its data live, does not load that code.
/// Reading the PFD's FMA text instead would tie the speech to PFD 1's power and the slot's flash.
/// So <see cref="Abbreviation"/> holds the abbreviations only, keyed by the enum NAME; every other
/// mode is spoken as its own name ("LOC", "VS", "ALTS").</para>
/// <para>Modes the PFD draws blank (NONE, and NAV, ROLLOUT, TRACK… which the G3000 never uses) are
/// left to their names: the G3000 never engages them, so nothing is said that the PFD would not show.</para>
/// </remarks>
public static class C680FmaText
{
    /// <summary>
    /// The PFD's abbreviations, from SovereignPfdPlugins.js 1.0.7 (and WT PFD.js 1.2.3, identical).
    /// "#898" and "#899" are the vendor's own pitch and roll hold directors (0x382 / 0x383, used while
    /// CWS is held), which the enums do not name; the plugin draws them PIT and ROL.
    /// </summary>
    internal static readonly IReadOnlyDictionary<string, string> Abbreviation = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["GPSS"] = "FMS", ["ROLL"] = "ROL", ["LEVEL"] = "LVL", ["HEADING"] = "HDG", ["PITCH"] = "PIT",
        ["#899"] = "ROL", ["#898"] = "PIT",
    };

    private static bool IsNone(string name) => name.Length == 0 || name == "NONE";

    /// <summary>A mode name as the PFD draws it: its abbreviation, else the name with underscores as spaces; "" for none.</summary>
    public static string Mode(string name)
        => IsNone(name) ? "" : Abbreviation.TryGetValue(name, out var abbr) ? abbr : name.Replace('_', ' ');

    /// <summary>The altitude capture as drawn: ALTS or ALTV from the armed altitude mode's name, else ALT.</summary>
    private static string Capture(string altitudeMode) => IsNone(altitudeMode) ? "ALT" : altitudeMode;

    /// <summary>The armed lateral slot: as the active one, except that TO and GA are never drawn armed.</summary>
    public static string LateralArmed(C680FmaData d)
        => d.LateralArmed is "TO" or "GA" ? "" : Mode(d.LateralArmed);

    public static string VerticalActive(C680FmaData d)
        => d.VerticalActive == "CAP" ? Capture(d.AltitudeArmed) : Mode(d.VerticalActive);

    public static string VerticalArmed(C680FmaData d)
    {
        if (d.AltitudeCaptureArmed || d.VerticalActive == "PATH") return Capture(d.AltitudeArmed);
        return d.VerticalArmed switch
        {
            "ALT" or "FLC" => d.VerticalArmed,
            "PATH" => d.VnavPathMode == "PathArmed" ? "PATH" : "",
            _ => "",
        };
    }

    public static string ApproachArmed(C680FmaData d)
    {
        bool pathBehindCapture = d.AltitudeCaptureArmed && d.VerticalArmed == "PATH";
        if (IsNone(d.VerticalApproachArmed)) return pathBehindCapture ? "PATH" : "";
        string mode = Mode(d.VerticalApproachArmed);
        return pathBehindCapture ? mode + "/V" : mode;
    }

    /// <summary>The PFD's slot texts. VNAV's "V" sits beside the active or the armed vertical slot and reads with it ("VPATH").</summary>
    public static C680FmaReading Read(C680FmaData d)
    {
        string vActive = d.VnavState == "ACTIVE" ? "V" : "", vArmed = d.VnavState == "ARMED" ? "V" : "";
        return new C680FmaReading(
            d.AtActive.Trim(), d.AtArmed.Trim(),
            Mode(d.LateralActive), LateralArmed(d),
            vActive + VerticalActive(d), vArmed + VerticalArmed(d), ApproachArmed(d),
            d.Cws);
    }
}

/// <summary>
/// What is said and shown for the C680 FMA. Speaks only what changed, in the PFD's own words: an
/// active mode by its name ("LOC"), an armed one with "armed" ("GS armed"), an armed mode that
/// becomes active once, as active; changes that land together are one line ("LOC, GS armed"), in
/// the order autothrottle, lateral, vertical, approach, CWS. AP, YD and the autothrottle's on/off
/// are their own rows and never in this line. Pure.
/// </summary>
public static class C680FmaSpeech
{
    private const string None = "none";

    /// <summary>The line to speak for a change from <paramref name="before"/> to <paramref name="after"/>, or null when nothing heard changed.</summary>
    public static string? Change(C680FmaReading before, C680FmaReading after)
    {
        var parts = ChangeParts(before, after);
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>
    /// <see cref="Change"/> less the parts that only echo a button the pilot just pressed in the Ctrl+P window,
    /// whose own name change the screen reader has already read ("HDG: On"): the pressed mode becoming active or
    /// armed under its own name. Everything else stays ("ROL" when HDG goes off, "ALTS disarmed" beside ALT).
    /// <paramref name="removed"/> says whether the echo took anything, so the caller consumes it once.
    /// </summary>
    public static string? Change(C680FmaReading before, C680FmaReading after, string? pressedEcho, out bool removed)
    {
        string? text = Change(before, after, string.IsNullOrEmpty(pressedEcho) ? Array.Empty<string>() : new[] { pressedEcho }, out var used);
        removed = used.Count > 0;
        return text;
    }

    /// <summary>
    /// <see cref="Change"/> less the echo of every button in <paramref name="pressedEchoes"/> (two quick presses each
    /// leave out their own mode). <paramref name="used"/> holds the labels that took something, so the caller consumes
    /// only those. A button in <paramref name="turnedOn"/> was pressed ON: its new name reads the FMA's own words for its
    /// mode ("APR: LOC armed, GS armed", "NAV: FMS armed", <see cref="C680ModeButtons.EchoParts"/>), so those parts are
    /// its echo too (2026-12-17: an APR press said "LOC armed, GS armed", then the reader read the button). A button
    /// pressed off keeps the name match only: what took the mode's place ("ROL") is the FMA's to say.
    /// </summary>
    public static string? Change(C680FmaReading before, C680FmaReading after, IReadOnlyCollection<string> pressedEchoes, out IReadOnlyCollection<string> used,
        IReadOnlyCollection<string>? turnedOn = null)
        => Change(before, after, pressedEchoes, out used, turnedOn, out _);

    /// <summary>As the overload above; <paramref name="echoed"/> holds the parts the echoes took ("HDG", "LOC armed"),
    /// which a line held through the flare leaves out again when it is put together at release (<see cref="ChangeWithout"/>).</summary>
    public static string? Change(C680FmaReading before, C680FmaReading after, IReadOnlyCollection<string> pressedEchoes, out IReadOnlyCollection<string> used,
        IReadOnlyCollection<string>? turnedOn, out IReadOnlyList<string> echoed)
    {
        var parts = ChangeParts(before, after);
        var took = new List<string>();
        var removed = new List<string>();
        foreach (var echo in pressedEchoes)
        {
            if (string.IsNullOrEmpty(echo)) continue;
            var words = turnedOn?.Contains(echo) == true ? C680ModeButtons.EchoParts(echo, after) : Array.Empty<string>();
            var mine = parts.Where(p => p == echo || p == echo + " armed" || words.Contains(p)).ToList();
            if (mine.Count == 0) continue;
            parts.RemoveAll(mine.Contains);
            removed.AddRange(mine);
            took.Add(echo);
        }
        used = took;
        echoed = removed;
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    /// <summary>
    /// <see cref="Change(C680FmaReading, C680FmaReading)"/> less the parts in <paramref name="alreadySaid"/>: the line a
    /// held FMA change becomes at release, without the modes the pilot pressed meanwhile, whose buttons already said
    /// them (a Ctrl+P press during the flare hold was said again in the combined line). A part that reads otherwise
    /// now ("LOC" after "LOC armed") is still said. Null when nothing is left.
    /// </summary>
    public static string? ChangeWithout(C680FmaReading before, C680FmaReading after, IReadOnlyCollection<string> alreadySaid)
    {
        var parts = ChangeParts(before, after);
        parts.RemoveAll(alreadySaid.Contains);
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    private static List<string> ChangeParts(C680FmaReading before, C680FmaReading after)
    {
        var parts = new List<string>();
        Active(parts, before.AtActive, after.AtActive);
        Armed(parts, before.AtArmed, after.AtArmed, after.AtActive);
        Active(parts, before.LateralActive, after.LateralActive);
        Armed(parts, before.LateralArmed, after.LateralArmed, after.LateralActive);
        Active(parts, before.VerticalActive, after.VerticalActive);
        Armed(parts, before.VerticalArmed, after.VerticalArmed, after.VerticalActive);
        Armed(parts, before.ApproachArmed, after.ApproachArmed, after.VerticalActive);
        if (before.Cws != after.Cws) parts.Add(after.Cws ? "CWS" : "CWS off");
        return parts;
    }

    private static void Active(List<string> parts, string before, string after)
    {
        if (before == after) return;
        parts.Add(after.Length > 0 ? Spoken(after) : Spoken(before) + " off");
    }

    /// <summary>
    /// A slot as spoken: its PFD text, except VNAV's "V" drawn alone (VNAV armed with no vertical mode armed beside it,
    /// PFD.js <c>vnavArmedText</c>), which reads "VNAV": a lone letter means nothing heard. Only the words change; the
    /// slots compared stay the PFD's ([C680-20]).
    /// </summary>
    internal static string Spoken(string slot) => slot == "V" ? "VNAV" : slot;

    /// <summary>
    /// An armed slot: a new mode says "X armed"; a mode that clears says "X disarmed", unless the
    /// active slot beside it now shows it (with or without VNAV's V, or GS/V's slash part), where the
    /// active change has already said it.
    /// </summary>
    private static void Armed(List<string> parts, string before, string after, string activeAfter)
    {
        if (before == after) return;
        if (after.Length > 0) { parts.Add(Spoken(after) + " armed"); return; }
        if (BecameActive(before, activeAfter)) return;
        parts.Add(Spoken(before) + " disarmed");
    }

    internal static bool BecameActive(string armed, string active)
    {
        if (active.Length == 0) return false;
        int slash = armed.IndexOf('/');
        foreach (var candidate in slash > 0 ? new[] { armed, armed.Substring(0, slash) } : new[] { armed })
            if (active == candidate || active == "V" + candidate || (candidate.Length > 1 && candidate[0] == 'V' && active == candidate.Substring(1)))
                return true;
        return false;
    }

    /// <summary>
    /// The whole FMA, one row per slot, as the 757's window lists its columns (<c>Bbs757FmaSpeech.Rows</c>):
    /// "Autothrottle: SPD", "Lateral: FMS, LOC armed", "Vertical: VPATH, ALTV armed", then "CWS" while held.
    /// The Ctrl+P window shows one line each.
    /// </summary>
    public static IReadOnlyList<string> Rows(C680FmaReading r)
    {
        var rows = new List<string> { AutothrottleRow(r), LateralRow(r), VerticalRow(r) };
        if (r.Cws) rows.Add("CWS");
        return rows;
    }

    /// <summary>"Autothrottle: SPD": the autothrottle slot, as in <see cref="Rows"/>.</summary>
    public static string AutothrottleRow(C680FmaReading r) => Slot("Autothrottle", r.AtActive, r.AtArmed);

    /// <summary>"Lateral: FMS, LOC armed": the lateral slots, as in <see cref="Rows"/>.</summary>
    public static string LateralRow(C680FmaReading r) => Slot("Lateral", r.LateralActive, r.LateralArmed);

    /// <summary>"Vertical: VPATH, ALTV armed": the vertical slots, approach included, as in <see cref="Rows"/>.</summary>
    public static string VerticalRow(C680FmaReading r) => Slot("Vertical", r.VerticalActive, r.VerticalArmed, r.ApproachArmed);

    private static string Slot(string label, string active, params string[] armed)
    {
        var bits = new List<string> { active.Length > 0 ? Spoken(active) : None };
        bits.AddRange(armed.Where(a => a.Length > 0).Select(a => Spoken(a) + " armed"));
        return $"{label}: {string.Join(", ", bits)}";
    }

    /// <summary>
    /// A target readout (Shift+H, V, S, A) with the FMA row it belongs to, the PFD's own slot texts: "Heading bug 270
    /// degrees. Lateral: FMS, LOC armed". <paramref name="fma"/> null (the FMA not read) says so instead. Pure.
    /// </summary>
    public static string WithMode(string target, C680FmaReading? fma, Func<C680FmaReading, string> row)
        => $"{target}. {(fma is null ? "FMA not available" : row(fma))}";

    /// <summary>The rows as the panel's one readable row: sentences, as the 737's whole-FMA read joins its columns.</summary>
    public static string Line(C680FmaReading r) => string.Join(". ", Rows(r));
}
