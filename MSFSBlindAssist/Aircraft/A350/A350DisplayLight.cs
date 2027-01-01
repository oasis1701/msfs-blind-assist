using System.Globalization;

namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>One brightness or contrast key of a display unit: its map control, its row's name and the variable holding the level it
/// moves (0.05 to 1).</summary>
internal sealed record A350DisplayLightKey(string Id, string Name, string Level)
{
    /// <summary>The row's MSFSBA key, which the map gives it too.</summary>
    public string RowKey => "A350_" + A350PanelLayout.Short(Id);
}

/// <summary>
/// The four keys beside each display unit's power key: brightness and contrast, up and down. The map lists them as controls nothing can
/// drive, for their code only sets a request (<c>(B:…_DOWN_BRT) 1 == if{ 1 (&gt;L:INI_DU_OUTER_L_BRT_DN) }</c>) and shows no state. Live
/// 2026-12-26 a key's own input event works it: 1 presses, 0 lets go. A step is 5 percent, one for a key held <see cref="KeyMs"/>; held
/// on it runs, 100 to 5 percent in about two seconds, and a key left at 1 never stops. The level is
/// <c>INI_BRIGHTNESS_DU_&lt;unit&gt;</c> or <c>INI_CONTRAST_DU_&lt;unit&gt;</c>, which the aircraft writes itself: a write to it does nothing. Pure.
/// </summary>
internal static class A350DisplayLight
{
    /// <summary>The keys' own panel, after the power keys' one.</summary>
    public const string Panel = "Display Brightness";

    /// <summary>How long a press holds the key: one step, now and then two (live: 18 of 20 presses of 100 or 150 ms moved one; 250 ms moved
    /// two or three). Never shorter: a key let go between two of the aircraft's frames may do nothing.</summary>
    public const int KeyMs = 100;

    /// <summary>A display unit: its keys' name in the cockpit, its variables' name, and what the Display Power panel calls it.</summary>
    private static readonly (string Keys, string Unit, string Name)[] Units =
    {
        ("OIS_LEFT", "OUTER_L", "Captain outer display"), ("OIS_RIGHT", "OUTER_R", "First officer outer display"),
        ("EFIS_LEFT", "INNER_L", "Captain inner display"), ("EFIS_RIGHT", "INNER_R", "First officer inner display"),
        ("PFDND_MFD", "CENTER_LOWER", "Center lower display"), ("SD", "CENTER_UPPER", "Center upper display"),
    };

    public static readonly IReadOnlyList<A350DisplayLightKey> Keys = (
        from unit in Units
        from kind in new[] { (Key: "BRT", Level: "BRIGHTNESS", Word: "brightness"), (Key: "CNST", Level: "CONTRAST", Word: "contrast") }
        from way in new[] { (Key: "UP", Word: "increase"), (Key: "DOWN", Word: "decrease") }
        select new A350DisplayLightKey($"AIRLINER_DISPLAY_{unit.Keys}_{way.Key}_{kind.Key}", $"{unit.Name} {kind.Word} {way.Word}",
            $"INI_{kind.Level}_DU_{unit.Unit}")).ToArray();

    private static readonly HashSet<string> Ids = new(Keys.Select(k => k.Id), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a map control is one of these keys.</summary>
    public static bool IsKey(string id) => Ids.Contains(id);

    /// <summary>A level as a key's label says it: "95 percent".</summary>
    public static string Percent(double level) => Math.Round(level * 100).ToString("0", CultureInfo.InvariantCulture) + " percent";
}
