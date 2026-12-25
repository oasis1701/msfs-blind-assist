namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// The three Radio Management Panels (iniBuilds' RMPS group: 53 input events each, suffixed _1, _2, _3; manual p. 23: RMP 1
/// the captain's, RMP 2 the first officer's, RMP 3 aft). Each RMP is two pedestal panels (plan 28, D4): its tuning panel
/// (<see cref="A350RmpTuning"/>: a typed standby frequency and a swap for VHF 1 to 3) and its audio panel, the audio part's
/// microphone keys, volume and reception knobs, brightness, RAD NAV and INT/RAD, named as the manual names them (p. 74). The
/// keypad, the line select keys, the activation keys and the page keys (<see cref="IsRmpScreenKey"/>) are no rows: the RMP
/// window presses them.
/// </summary>
public static partial class A350PanelLayout
{
    private const string RmpGroup = "RMPS";

    /// <summary>The RMP an RMP control belongs to, by its number suffix (before a reception knob's _BUTTON).</summary>
    private static int RmpNumber(string shortId) => WithoutButton(shortId)[^1] switch
    {
        '1' => 1,
        '2' => 2,
        _ => 3,
    };

    /// <summary>The panel an RMP control is on: its RMP's audio panel (a screen key is not placed).</summary>
    private static string RmpPanel(string shortId) => A350RmpTuning.AudioPanel(RmpNumber(shortId));

    /// <summary>The keys of an RMP's screen part, pressed by the RMP window only: the digits, the point, CLR, the arrows, LOAD,
    /// MSG CLR, the line select keys, the activation keys and the six page keys.</summary>
    private static readonly HashSet<string> RmpScreenKeys = new(StringComparer.Ordinal)
    {
        "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "PERIOD", "CLR", "UP", "DOWN", "LOAD", "MSG_CLR",
        "LSK1", "LSK2", "LSK3", "ADK1", "ADK2", "ADK3", "VHF", "HF", "TEL", "SQWK", "MENU", "NAV",
    };

    /// <summary>Whether an RMP control (its id without <c>AIRLINER_</c>, <c>RMP_&lt;key&gt;_&lt;n&gt;</c>) is a key of the RMP's
    /// screen part (<see cref="RmpScreenKeys"/>) of any RMP; such a control is not placed.</summary>
    internal static bool IsRmpScreenKey(string shortId)
    {
        if (!shortId.StartsWith("RMP_", StringComparison.Ordinal) || shortId.Length < 7
            || shortId[^2] != '_' || shortId[^1] is not ('1' or '2' or '3'))
            return false;
        return RmpScreenKeys.Contains(shortId[4..^2]);
    }

    private const string ButtonSuffix = "_BUTTON";

    private static string WithoutButton(string shortId) =>
        shortId.EndsWith(ButtonSuffix, StringComparison.Ordinal) ? shortId[..^ButtonSuffix.Length] : shortId;

    /// <summary>An RMP control's spoken name, by its RMP first, as the EFIS panels' twins ("Captain LS"): Ctrl+M is one
    /// flat list, where three "VHF1 reception" rows could not be told apart [VAR-1]. A word after the side is lowercased
    /// ("Captain brightness"), a placard kept ("Captain VHF1 reception").</summary>
    private static string RmpName(string shortId, string title)
    {
        string name = RmpBaseName(shortId, title);
        if (name.Length > 1 && char.IsUpper(name[0]) && char.IsLower(name[1]))
            name = char.ToLowerInvariant(name[0]) + name[1..];
        return A350RmpTuning.Side(RmpNumber(shortId)) + " " + name;
    }

    /// <summary>An RMP control's name from its id without the RMP_ prefix and the _n suffix. A reception knob's
    /// push-pull (its _BUTTON, INI_RMPn_m_RECEIVE_SEL) is its radio's reception: pulled out, the radio is heard. The screen keys'
    /// names (the digits, the line select and activation keys, the arrows, Clear, Point, Load, Message clear and the pages) name no
    /// placed row since plan 28 (D4: <see cref="IsRmpScreenKey"/>, the RMP window presses them); they stay so the names are
    /// unchanged should a screen key ever be placed again.</summary>
    private static string RmpBaseName(string shortId, string title)
    {
        bool reception = shortId.EndsWith(ButtonSuffix, StringComparison.Ordinal);
        string id = WithoutButton(shortId);
        string key = id.StartsWith("RMP_", StringComparison.Ordinal) ? id[4..^2] : id;
        if (reception && key.EndsWith("_VOL", StringComparison.Ordinal))
            return (key == "VOICE_VOL" ? "Voice" : key[..^4]) + " reception";
        if (key.Length == 1 && char.IsDigit(key[0])) return "Key " + key;
        if (key.StartsWith("LSK", StringComparison.Ordinal)) return "Line select key " + key[3..];
        if (key.StartsWith("ADK", StringComparison.Ordinal)) return "Activation key " + key[3..];
        if (key.EndsWith("_CALL", StringComparison.Ordinal))
            return (key == "VOICE_CALL" ? "Voice" : key[..^5]) + " microphone";   // iniBuilds names VOICE "VHF1" too
        if (key.EndsWith("_VOL", StringComparison.Ordinal))
            return (key == "VOICE_VOL" ? "Voice" : key[..^4]) + " volume";
        return key switch
        {
            "UP" => "Up arrow",
            "DOWN" => "Down arrow",
            "CLR" => "Clear",
            "PERIOD" => "Point",
            "LOAD" => "Load",
            "MSG_CLR" => "Message clear",
            "VHF" or "HF" or "TEL" or "SQWK" or "MENU" or "NAV" => key + " page",
            "BRT" => "Brightness",
            "RAD_NAV_MODE" => "RAD NAV",
            "INT_RAD" => "INT/RAD",
            _ => SpokenWord(string.IsNullOrWhiteSpace(title) ? key.Replace('_', ' ') : title),
        };
    }

    /// <summary>The RMP selectors' positions, as the manual's words (iniBuilds' tooltip reads "ADF2").</summary>
    private static Dictionary<double, string>? RmpPositions(string shortId) =>
        shortId.StartsWith("RMP_RAD_NAV_MODE_", StringComparison.Ordinal)
            ? new() { [0] = "ADF 1", [1] = "ADF 2", [2] = "LS", [3] = "VOR 1", [4] = "VOR 2", [5] = "MKR" }
            : shortId.StartsWith("RMP_INT_RAD_", StringComparison.Ordinal)
                ? new() { [0] = "Radio", [1] = "Off", [2] = "Interphone" }
                : null;
}
