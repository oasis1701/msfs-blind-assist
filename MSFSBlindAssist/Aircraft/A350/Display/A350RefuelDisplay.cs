using System.Globalization;
using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The refuel panel's own display (<c>REFUEL_PANEL</c>, 450 by 180; live 2026-12-25). Three tanks on top (left at x 72, center 225, right
/// 377), the fuel aboard and the preselected quantity below ("015800kg" at x 108, "059000kg" at 334), the mode at the foot with a turning
/// bar as its sixteenth character ("MODE OFF       -"). Always kilograms, whatever the aircraft's unit. The shutoff test draws "=" in
/// every place. It draws its background alone until Auto or Manual refuel has been chosen once in the flight: only then does the module
/// know the door as open, which its draw asks. Pure.
/// </summary>
public static class A350RefuelDisplay
{
    /// <summary>What a line says that needs the display while it draws nothing.</summary>
    public const string NotReadable = "Cannot be read until Auto or Manual refuel has been chosen once";

    private static readonly Regex Total = new(@"^(\d{6})kg$", RegexOptions.Compiled);
    private static readonly Regex Tank = new(@"^\d{5}$", RegexOptions.Compiled);

    private const float MiddleX = 225, TankWindow = 40;

    public static IReadOnlyList<string> Read(A350DrawCapture capture)
    {
        var texts = capture.Texts.Where(t => t.Text.Trim().Length > 0).ToList();
        if (texts.Count == 0) return new[] { "Refuel panel display: blank. " + NotReadable + "." };
        if (IsTest(texts)) return new[] { $"Shutoff test: every figure lit, {texts[0].ColourName}" };
        var lines = new List<string>();
        foreach (var t in texts.OrderBy(t => t.Y).ThenBy(t => t.X))
        {
            string text = t.Text.Trim();
            string said = Tank.IsMatch(text) ? $"{TankName(t.X)}: {Number(text)} kg"
                : Total.Match(text) is { Success: true } total ? $"{(t.X < MiddleX ? "Fuel aboard" : "Preselected quantity")}: {Number(total.Groups[1].Value)} kg"
                : t.Text.Length == 16 ? t.Text[..15].Trim() : text;
            lines.Add($"{said}, {t.ColourName}");
        }
        return lines;
    }

    /// <summary>The preselected quantity; null while the display draws none (blank, or its test).</summary>
    public static int? PreselectedKilograms(A350DrawCapture capture) =>
        capture.Texts.Where(t => t.X > MiddleX).Select(t => Total.Match(t.Text.Trim())).FirstOrDefault(m => m.Success) is { } total
            ? int.Parse(total.Groups[1].Value, CultureInfo.InvariantCulture) : null;

    /// <summary>Why a draw shows no preselected quantity: it is blank, or in its shutoff test; null for a draw that should have one.</summary>
    public static string? NoQuantity(A350DrawCapture capture)
    {
        var texts = capture.Texts.Where(t => t.Text.Trim().Length > 0).ToList();
        return texts.Count == 0 ? NotReadable : IsTest(texts) ? "Not shown during the shutoff test" : null;
    }

    private static bool IsTest(IReadOnlyList<DrawnText> texts) => texts.All(t => t.Text.Trim().All(c => c == '='));

    private static string TankName(float x) =>
        Math.Abs(x - MiddleX) < TankWindow ? "Center tank" : x < MiddleX ? "Left tank" : "Right tank";

    private static string Number(string digits) =>
        int.Parse(digits, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
}
