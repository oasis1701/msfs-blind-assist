namespace MSFSBlindAssist.Aircraft.A350;

/// <summary>
/// An RMP audio panel's status display ([A350-48], the owner, 2026-12-21): two lines that name the lights lit, "Microphone:
/// VHF1" for its eleven microphone keys' lights and "Reception: VHF1, VHF2, INT" for its eleven volume knobs' lights, "none"
/// with none lit (<see cref="A350LightSummary"/>). Until then each light had a line of its own, 22 a panel, and each said again
/// what a row of the same panel says: a microphone key's label reads its own light, and a volume knob's light reads its
/// reception row's variable. Only the status display changes: each light still reads on its key's label and is still said as
/// it turns. Pure.
/// </summary>
public static class A350RmpAudioLights
{
    private const string MicrophoneLight = " microphone light", VolumeLight = " volume light";

    public static string MicrophoneKey(int rmp) => $"A350_RMP{rmp}_MICROPHONE_LIGHTS";

    public static string ReceptionKey(int rmp) => $"A350_RMP{rmp}_RECEPTION_LIGHTS";

    /// <summary>The line that names <paramref name="lamp"/> while it is lit, or null for a light that is no audio panel's
    /// microphone or volume light. Its name starts with the RMP's side as every RMP row's does.</summary>
    public static A350LightSummary.Line? LineFor(A350Lamp lamp)
    {
        for (int rmp = 1; rmp <= 3; rmp++)
        {
            if (lamp.Panel != A350RmpTuning.AudioPanel(rmp))
                continue;
            if (lamp.Name.EndsWith(MicrophoneLight, StringComparison.Ordinal))
                return new A350LightSummary.Line(MicrophoneKey(rmp), A350RmpTuning.Side(rmp) + " microphone");
            if (lamp.Name.EndsWith(VolumeLight, StringComparison.Ordinal))
                return new A350LightSummary.Line(ReceptionKey(rmp), A350RmpTuning.Side(rmp) + " reception");
        }
        return null;
    }

    /// <summary>The channel a light belongs to, as its rows name it on their panel: "VHF1" for "Captain VHF1 microphone light",
    /// "Voice" for "RMP 3 voice volume light".</summary>
    public static string Channel(string lampName)
    {
        string name = lampName;
        foreach (string light in new[] { MicrophoneLight, VolumeLight })
            if (name.EndsWith(light, StringComparison.Ordinal))
                name = name[..^light.Length];
        for (int rmp = 1; rmp <= 3; rmp++)
        {
            string side = A350RmpTuning.Side(rmp) + " ";
            if (name.StartsWith(side, StringComparison.Ordinal))
            {
                name = name[side.Length..];
                break;
            }
        }
        return name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];
    }
}
