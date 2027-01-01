using System.Xml.Linq;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Settings the installed aircraft gives its G3000 in its own <c>panel\PANEL.XML</c>, read once from the package so a
/// vendor update reaches BA with the aircraft and nothing is copied into code. Today: the PFD airspeed box's Mach
/// threshold (<c>AirspeedIndicator/BottomDisplay mach-threshold</c>, 0.4 in package 1.0.7), the Mach the PFD starts
/// showing at.
/// </summary>
public static class C680PanelFile
{
    /// <summary>The file inside the package.</summary>
    private static readonly string[] RelativePath = { "SimObjects", "Airplanes", "cessna-citation-c680", "panel", "PANEL.XML" };

    private static readonly Lazy<double?> Threshold = new(() =>
    {
        string? file = Find(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if (file == null) return null;
        try { return ReadMachThreshold(File.ReadAllText(file)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            Log.Warn("C680", $"PANEL.XML not read from {file}: {ex.Message}");
            return null;
        }
    });

    /// <summary>The Mach the PFD's airspeed box starts showing at, or null when the package's file is not found or holds none.</summary>
    public static double? MachThreshold() => Threshold.Value;

    /// <summary>The first package, Community before Official, that holds the file (test seam: the two roots).</summary>
    internal static string? Find(string roamingAppData, string localAppData)
    {
        foreach (string folder in NativeChecklistReader.PackageRoots(roamingAppData, localAppData))
        {
            if (!Directory.Exists(folder)) continue;
            IEnumerable<string> packages;
            try { packages = Directory.EnumerateDirectories(folder).ToList(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (string package in packages)
            {
                string file = Path.Combine(new[] { package }.Concat(RelativePath).ToArray());
                if (File.Exists(file)) return file;
            }
        }
        return null;
    }

    /// <summary>The first <c>BottomDisplay</c> under an <c>AirspeedIndicator</c> with a Mach threshold. Pure.</summary>
    internal static double? ReadMachThreshold(string xml)
    {
        var doc = XDocument.Parse(xml);
        foreach (var bottom in doc.Descendants("AirspeedIndicator").Elements("BottomDisplay"))
            if ((string?)bottom.Attribute("mach-threshold") is { } s && Utils.NumberParsing.TryParseExternal(s, out double v)) return v;
        return null;
    }
}
