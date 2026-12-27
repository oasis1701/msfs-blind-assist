using System.Text.RegularExpressions;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>A line of a display's reading that says a value and nothing that names it ("2, white", "1150, green"): a pilot hears a
/// number and not what it is.</summary>
internal static class A350UnlabelledLine
{
    private const RegexOptions Fixed = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    /// <summary>Colours and the words the readers add for one: no name of a value.</summary>
    private static readonly Regex ColourWords = new(@",? \b(green|amber|cyan|white|red|magenta|yellow|grey|gray|black|blue|required|temporary|constraint)\b", Fixed);

    /// <summary>Units: no name of a value either.</summary>
    private static readonly Regex UnitWords = new(@"°C|°|%|\b(KG|LBS|PSI|FT|QT|HZ|KT|KTS|NM|MHz|kHz|hPa|feet|foot|knots?|degrees?|percent|kilograms?|pounds?)\b", Fixed);

    private static readonly Regex TrailingParenthesis = new(@"\s*\([^()]*\)\s*$", Fixed);

    /// <summary>Digits, and no letter once the colour, the units and a trailing remark are gone.</summary>
    public static bool Is(string line)
    {
        var rest = UnitWords.Replace(ColourWords.Replace(TrailingParenthesis.Replace(line, ""), ""), "");
        return rest.Any(char.IsDigit) && !rest.Any(char.IsLetter);
    }
}

public class A350UnlabelledLineTests
{
    [Theory]
    [InlineData("2, white", true)]
    [InlineData("1 2, white", true)]
    [InlineData("250 KT, green", true)]
    [InlineData("1150, green (blinking)", true)]
    [InlineData("Flaps 2 point, white", false)]
    [InlineData("Ground speed: 0, green", false)]
    [InlineData("06R, white", false)]
    [InlineData("TEBGO, green", false)]
    [InlineData("---, green", false)]
    public void A_value_nothing_names_is_told_from_a_named_one(string line, bool unlabelled) => Assert.Equal(unlabelled, A350UnlabelledLine.Is(line));
}
