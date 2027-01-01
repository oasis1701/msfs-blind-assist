using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.DA40;

/// <summary>
/// Instrument Panel → Audio. Both variants.
///
/// The DA40's audio panel is the GMA 1347 between the two displays: the stock
/// ASOBO_AS1000_MID template with NO_AUX, NO_COM_3 and NO_NAV_3 (both variants' IN.xml). Its
/// keys are on neither SCREEN, so the display windows cannot press them and they live here
/// (DA40-22 covers what a display draws, not the bezel between them). The model gives a push
/// node to exactly these: COM1 MIC, COM2 MIC, COM1, COM2, NAV1, NAV2, DME, ADF, MKR/MUTE,
/// HI SENS and DISPLAY BACKUP. There is no SPKR, PA, AUX or MAN SQ node, and PILOT has its lamp
/// but no push node, so none of those is offered.
///
/// Every key is a push with a light (AS1000_MID_Push_*_Active_1), so every one is a button whose
/// name shows it: "NAV1: On". The two MIC keys show the Transmit Radio row, which is the one
/// that speaks and is on no panel. There is no "monitor both" key: with COM1 MIC lit, COM2
/// does it, and COM RECEIVE ALL moves with it.
///
/// ⚠️ EACH KEY IS WRITTEN THROUGH ITS OWN INPUT EVENT, BY VALUE. AS1000_MID_NAV_1 = 1 lights
/// the key and turns the NAV 1 ident audio on, = 0 turns it off; a second 1 changes nothing
/// (measured live on the NG, 2026-10-06, for every key here). The stock K events move the
/// same simvars and are the fallback before the input events are enumerated.
///
/// ⚠️ MKR/MUTE IS THE MARKER MUTE, NOT THE MARKER AUDIO. The cockpit key moves MARKER BEACON
/// TEST MUTE and leaves MARKER SOUND at 1 (measured: AS1000_MID_MKR 1, then 0).
///
/// The headset jacks are not on this panel: they are on the rearward side of the center console
/// (the aircraft's checklist: "Click the headset jacks behind the center console."), so they are
/// Center Console → Headset. They are the ONLY audio item COWS models itself: L:HEADSET is
/// referenced by exactly one file in the package, sound.xml. It changes what the pilot hears,
/// nothing else.
///
/// The volumes are the PFD's two VOL knobs, which act on whichever radio holds the tuning
/// box; here they are set per radio through COM1/COM2_VOLUME_SET and NAV1/NAV2_VOLUME_SET_EX1,
/// each measured to set and read back the percentage.
/// </summary>
public partial class CowsDA40Definition
{
    private const string AudioPanel = "Audio";
    private const string HeadsetPanel = "Headset";

    private static Dictionary<string, SimVarDefinition> BuildAudioVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // Bound to COM 2's transmit flag rather than COM 1's so the encoding reads the
        // way the selection does: 0 is COM 1, 1 is COM 2.
        v["DA40_AUDIO_TRANSMIT"] = new SimVarDefinition
        {
            Name = "COM TRANSMIT:2",
            DisplayName = "Transmit Radio",
            Type = SimVarType.SimVar,
            Units = "bool",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [0] = "COM 1",
                [1] = "COM 2"
            }
        };

        foreach (string mic in new[] { Com1Mic, Com2Mic })
            v[mic] = new SimVarDefinition
            {
                Name = mic,
                DisplayName = mic == Com1Mic ? "COM1 MIC" : "COM2 MIC",
                Type = SimVarType.LVar,
                UpdateFrequency = UpdateFrequency.Never,
                RenderAsButton = true,
                StateVariables = new[] { "DA40_AUDIO_TRANSMIT" },
                IsAnnounced = false
            };

        v["DA40_AUDIO_HEADSET"] = new SimVarDefinition
        {
            Name = "HEADSET",
            DisplayName = "Headset",
            Type = SimVarType.LVar,
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [0] = "Unplugged",
                [1] = "Plugged in"
            }
        };

        // ---------- Status ----------

        // The active frequencies are the Radios panel's own keys (DA40_RADIO_COM1_ACTIVE /
        // _COM2_ACTIVE), listed in AudioDisplay. Never define COM ACTIVE FREQUENCY:n a second
        // time here: with two definitions of one SimVar the Radios panel's rows read "--". A
        // display row needs a key, not a definition of its own.

        // ---------- The GMA 1347 keys, named as printed ----------
        foreach (var key in GmaKeys)
            AddGmaKey(v, key.VarKey, key.SimVar, key.Placard);

        // ---------- The PFD's VOL knobs, per radio ----------
        AddVolume(v, "DA40_AUDIO_COM1_VOL_SET", "COM VOLUME:1", "COM1 VOL");
        AddVolume(v, "DA40_AUDIO_COM2_VOL_SET", "COM VOLUME:2", "COM2 VOL");
        AddVolume(v, "DA40_AUDIO_NAV1_VOL_SET", "NAV VOLUME:1", "NAV1 VOL");
        AddVolume(v, "DA40_AUDIO_NAV2_VOL_SET", "NAV VOLUME:2", "NAV2 VOL");

        // The COM audio rows move together (see ComAudioKeys), and a knock-on change MSFSBA
        // keeps quiet must still rename the button showing it.
        foreach (var key in ComAudioKeys)
            v[key].RefreshControlWhenDefHandled = _ => true;

        return v;
    }

    private const string Com1Mic = "DA40_AUDIO_COM1_MIC", Com2Mic = "DA40_AUDIO_COM2_MIC";

    /// <summary>1 or 2, the radio whose MIC key is lit; 0 until the sim has said.</summary>
    private int _transmitRadio;

    /// <summary>
    /// The transmitting radio, taken before the two MIC buttons are named again: MainForm's own
    /// relabel of a row's dependents runs before the definition sees the row, so on its own it left
    /// both buttons one change behind.
    /// </summary>
    private void NoteTransmitRadio(double com2Transmits)
    {
        int radio = com2Transmits >= 0.5 ? 2 : 1;
        if (radio == _transmitRadio) return;
        _transmitRadio = radio;
        RelabelControl?.Invoke(Com1Mic);
        RelabelControl?.Invoke(Com2Mic);
    }

    /// <summary>"On" or "Off" for a MIC key, "" for any other control and before the first reading.</summary>
    internal static string MicKeyState(string varKey, int transmitRadio)
    {
        int radio = varKey == Com1Mic ? 1 : varKey == Com2Mic ? 2 : 0;
        return radio == 0 || transmitRadio == 0 ? "" : radio == transmitRadio ? "On" : "Off";
    }

    /// <summary>
    /// The COM audio keys are one system in the sim: a MIC selection moves the receive flags,
    /// and the radio transmitted on is always received. After MSFSBA writes
    /// one, the others' changes are kept quiet for <see cref="ComAudioGraceMs"/>, or the pilot
    /// would hear a direct interaction as somebody else's change (CORE-7); a change from the
    /// cockpit or hardware, with no write of ours behind it, still speaks.
    /// </summary>
    internal static readonly string[] ComAudioKeys =
    {
        "DA40_AUDIO_TRANSMIT", "DA40_AUDIO_COM1_RECEIVE", "DA40_AUDIO_COM2_RECEIVE"
    };

    /// <summary>Outlasts the 1 s batch that delivers the knock-on change (DA40S-2).</summary>
    internal const int ComAudioGraceMs = 2500;

    private DateTime _comAudioOwnWriteAt = DateTime.MinValue;
    private string _comAudioOwnKey = "";

    private bool IsComAudioSideEffect(string varName)
        => IsComAudioSideEffect(varName, _comAudioOwnKey, DateTime.UtcNow - _comAudioOwnWriteAt);

    /// <summary>Whether <paramref name="varName"/> moved because MSFSBA just set another of them.</summary>
    internal static bool IsComAudioSideEffect(string varName, string ownKey, TimeSpan sinceOwnWrite)
        => ownKey.Length > 0 && varName != ownKey &&
           Array.IndexOf(ComAudioKeys, varName) >= 0 &&
           sinceOwnWrite.TotalMilliseconds < ComAudioGraceMs;

    /// <summary>One GMA 1347 key: its MSFSBA key, the simvar its lamp follows, its placard,
    /// its input event, and the stock event that moves the same simvar.</summary>
    internal readonly record struct GmaKey(string VarKey, string SimVar, string Placard,
        string InputEvent, string KEvent, bool KEventToggles);

    internal static readonly GmaKey[] GmaKeys =
    {
        new("DA40_AUDIO_COM1_RECEIVE", "COM RECEIVE:1", "COM1", "AS1000_MID_COM_1", "COM1_RECEIVE_SELECT", false),
        new("DA40_AUDIO_COM2_RECEIVE", "COM RECEIVE:2", "COM2", "AS1000_MID_COM_2", "COM2_RECEIVE_SELECT", false),
        new("DA40_AUDIO_NAV1_IDENT", "NAV SOUND:1", "NAV1", "AS1000_MID_NAV_1", "RADIO_VOR1_IDENT_TOGGLE", true),
        new("DA40_AUDIO_NAV2_IDENT", "NAV SOUND:2", "NAV2", "AS1000_MID_NAV_2", "RADIO_VOR2_IDENT_TOGGLE", true),
        new("DA40_AUDIO_DME_IDENT", "DME SOUND", "DME", "AS1000_MID_DME", "RADIO_DME1_IDENT_TOGGLE", true),
        new("DA40_AUDIO_ADF_IDENT", "ADF SOUND:1", "ADF", "AS1000_MID_ADF", "RADIO_ADF_IDENT_TOGGLE", true),
        new("DA40_AUDIO_MKR_MUTE", "MARKER BEACON TEST MUTE", "MKR/MUTE", "AS1000_MID_MKR", "MARKER_BEACON_TEST_MUTE", false),
        new("DA40_AUDIO_HI_SENS", "MARKER BEACON SENSITIVITY HIGH", "HI SENS", "AS1000_MID_HI", "MARKER_BEACON_SENSITIVITY_HIGH", false)
    };

    private static void AddGmaKey(Dictionary<string, SimVarDefinition> v, string key,
        string simvar, string placard)
    {
        // Settable, so Continuous and announced (DA40-9): a key pressed in the cockpit speaks,
        // and a press here marks the row as its own (NoteKeyPress).
        v[key] = new SimVarDefinition
        {
            Name = simvar,
            DisplayName = placard,
            Type = SimVarType.SimVar,
            Units = "bool",
            UpdateFrequency = UpdateFrequency.Continuous,
            IsAnnounced = true,
            RenderAsButton = true,
            ValueDescriptions = new Dictionary<double, string>
            {
                [0] = "Off",
                [1] = "On"
            }
        };
    }

    private static void AddVolume(Dictionary<string, SimVarDefinition> v, string key,
        string simvar, string display)
    {
        // A percentage, so a slider (DA40S-6); a numeric setting stays silent (DA40-9).
        v[key] = new SimVarDefinition
        {
            Name = simvar,
            DisplayName = display,
            Type = SimVarType.SimVar,
            Units = "percent",
            UpdateFrequency = UpdateFrequency.OnRequest,
            IsAnnounced = false,
            RenderAsSlider = true,
            SliderMin = 0,
            SliderMax = 100
        };
    }

    /// <summary>
    /// Frequencies, rendered here rather than by Format, which is not enough for these: with
    /// Format F3 the rows still read whole megahertz ("128"), as on the A380's RMP readouts.
    /// </summary>
    private bool TryGetAudioDisplayOverride(string varKey, double value, out string displayText)
    {
        displayText = "";
        if (varKey != "DA40_RADIO_COM1_ACTIVE" && varKey != "DA40_RADIO_COM2_ACTIVE") return false;

        displayText = FormattableString.Invariant($"{value:0.000} MHz");
        return true;
    }

    private static readonly List<string> AudioControls = new()
    {
        Com1Mic,
        Com2Mic,
        "DA40_AUDIO_COM1_RECEIVE",
        "DA40_AUDIO_COM2_RECEIVE",
        "DA40_AUDIO_NAV1_IDENT",
        "DA40_AUDIO_NAV2_IDENT",
        "DA40_AUDIO_DME_IDENT",
        "DA40_AUDIO_ADF_IDENT",
        "DA40_AUDIO_MKR_MUTE",
        "DA40_AUDIO_HI_SENS",
        "DA40_STBY_DISPLAY_BACKUP",
        "DA40_AUDIO_COM1_VOL_SET",
        "DA40_AUDIO_COM2_VOL_SET",
        "DA40_AUDIO_NAV1_VOL_SET",
        "DA40_AUDIO_NAV2_VOL_SET"
    };

    private static readonly List<string> HeadsetControls = new() { "DA40_AUDIO_HEADSET" };

    private static readonly List<string> AudioDisplay = new()
    {
        "DA40_RADIO_COM1_ACTIVE",
        "DA40_RADIO_COM2_ACTIVE"
    };

    private bool HandleAudioSet(string varKey, double value, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer)
    {
        string row = varKey is Com1Mic or Com2Mic ? "DA40_AUDIO_TRANSMIT" : varKey;
        if (Array.IndexOf(ComAudioKeys, row) >= 0)
        {
            _comAudioOwnWriteAt = DateTime.UtcNow;
            _comAudioOwnKey = row;
        }

        switch (varKey)
        {
            case Com1Mic:
            case Com2Mic:
                simConnect.ExecuteCalculatorCodeUnique(
                    varKey == Com2Mic ? "1 (>K:COM2_TRANSMIT_SELECT)" : "1 (>K:COM1_TRANSMIT_SELECT)");
                // The MIC moves the receive keys itself (DA40F-13), so a press of theirs still on its way is not judged.
                ForgetKeyPress("DA40_AUDIO_COM1_RECEIVE");
                ForgetKeyPress("DA40_AUDIO_COM2_RECEIVE");
                // A lit MIC key stays lit, as on the bezel. Its name does not change, so nothing
                // would be read: say it (CORE-7). With the other MIC's press still on its way, this one
                // takes its place, or that one would be called "no change".
                bool lit = MicKeyState(varKey, _transmitRadio) == "On";
                if (lit) announcer.AnnounceImmediate($"{GetVariables()[varKey].DisplayName}: On");
                if (!lit || AwaitedKeyPress(row) != null)
                    NoteKeyPress(varKey, row, varKey == Com2Mic ? 1 : 0, simConnect, announcer);
                return true;

            case "DA40_AUDIO_HEADSET":
                simConnect.SetLVar("HEADSET", value >= 0.5 ? 1 : 0);
                return true;

            case "DA40_AUDIO_COM1_VOL_SET":
            case "DA40_AUDIO_COM2_VOL_SET":
            case "DA40_AUDIO_NAV1_VOL_SET":
            case "DA40_AUDIO_NAV2_VOL_SET":
                simConnect.ExecuteCalculatorCodeUnique(VolumeWrite(varKey, value));
                return true;
        }

        foreach (var key in GmaKeys)
        {
            if (key.VarKey != varKey) continue;
            int on = (int)KeyPressTarget(varKey, simConnect);

            // The radio you transmit on is always heard. Turning COM1 off while COM1 MIC is
            // selected leaves COM RECEIVE:1 at 1 (measured on the XLS, 2026-10-06; COM2 the same
            // way round), as on a real GMA 1347, and choosing a MIC turns the other radio's
            // receive off. The write still goes out - the aeroplane decides - and the reason is
            // spoken, or the key reads as broken.
            if (on == 0 && _transmitRadio != 0 && ReceiveKeyRadio(varKey) == _transmitRadio)
                announcer.AnnounceImmediate($"COM{_transmitRadio} is the transmitting radio and is always heard.");
            else
                NoteKeyPress(varKey, varKey, on, simConnect, announcer);

            // The cockpit's own key, by value (see the class note).
            if (simConnect.HasInputEvent(key.InputEvent) && simConnect.TrySetInputEvent(key.InputEvent, on))
                return true;

            simConnect.ExecuteCalculatorCodeUnique(GmaFallbackWrite(key, on));
            return true;
        }

        return false;
    }

    /// <summary>1 or 2 for the COM1/COM2 receive keys, otherwise 0.</summary>
    internal static int ReceiveKeyRadio(string varKey) => varKey switch
    {
        "DA40_AUDIO_COM1_RECEIVE" => 1,
        "DA40_AUDIO_COM2_RECEIVE" => 2,
        _ => 0
    };

    /// <summary>The stock-event write for a GMA key when its input event is not available.
    /// A toggle event is sent only when the simvar is not already where the pilot asked.</summary>
    internal static string GmaFallbackWrite(GmaKey key, int on) => key.KEventToggles
        ? FormattableString.Invariant($"(A:{key.SimVar}, Bool) {on} != if{{ 1 (>K:{key.KEvent}) }}")
        : FormattableString.Invariant($"{on} (>K:{key.KEvent})");

    /// <summary>A VOL setting, as the whole percentage the four volume events take.</summary>
    internal static string VolumeWrite(string varKey, double percent)
    {
        double p = Math.Clamp(Math.Round(percent), 0, 100);
        string ev = varKey switch
        {
            "DA40_AUDIO_COM1_VOL_SET" => "COM1_VOLUME_SET",
            "DA40_AUDIO_COM2_VOL_SET" => "COM2_VOLUME_SET",
            "DA40_AUDIO_NAV1_VOL_SET" => "NAV1_VOLUME_SET_EX1",
            _ => "NAV2_VOLUME_SET_EX1"
        };
        return FormattableString.Invariant($"{p:0} (>K:{ev})");
    }
}
