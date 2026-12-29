using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

/// <summary>The screen model's contract as one check a filler's tests can call too (<see cref="MfdScreenContract.FirstViolation"/>),
/// and the JSON reader refusing what the writer cannot write or the contract does not allow.</summary>
public class A350MfdScreenContractTests
{
    private static readonly A350Rgba White = new(1, 1, 1, 1);
    private const MfdElementState On = MfdElementState.Shown | MfdElementState.Enabled;

    private static MfdScreenElement Button() => new("button", "BaseUIButton", 100, 200, 80, 40, On, 0, 0);

    private static MfdScreenElement Row(float y, MfdElementState extra = MfdElementState.None, float w = 80) =>
        new("menuitem", "DropdownButtonUI", 100, y, w, 32, On | extra, 2, 12);

    private static MfdScreenElement Bar() => new("popup", A350MfdPage.NotepadBar, 20, 950, 769, 59, On | MfdElementState.Open, 0, 0);

    /// <summary>A screen that keeps the contract: a text before every element, a key, an open list of two rows scrolled two rows down
    /// a list of twelve (the first boxed), the notepad's bar last, and a text made from a shape last of the texts.</summary>
    private static MfdScreen Valid() => new(0, "", true,
        new List<MfdScreenText>
        {
            new("PAGE", 10, 20, White, MfdScreenText.PageOwn, null),
            new("RWY", 110, 260, White, 1, null),
            new("SID", 110, 290, White, 2, null),
            new(MfdScreenText.GreenDot, 400, 500, White, MfdScreenText.FromShape, null),
        },
        new List<MfdScreenElement> { Button(), Row(240, MfdElementState.Highlighted), Row(272), Bar() });

    private static MfdScreen WithText(MfdScreen s, int i, Func<MfdScreenText, MfdScreenText> f) =>
        s with { Texts = s.Texts.Select((t, k) => k == i ? f(t) : t).ToList() };

    private static MfdScreen WithElement(MfdScreen s, int i, Func<MfdScreenElement, MfdScreenElement> f) =>
        s with { Elements = s.Elements.Select((e, k) => k == i ? f(e) : e).ToList() };

    private static MfdScreen WithRows(MfdScreen s, Func<MfdScreenElement, MfdScreenElement> f) =>
        s with { Elements = s.Elements.Select(e => e.Class == "DropdownButtonUI" ? f(e) : e).ToList() };

    private static MfdScreen WithElements(MfdScreen s, params MfdScreenElement[] elements) => s with { Elements = elements };

    /// <summary>One screen per rule, each breaking that rule alone, and a word the violation names.</summary>
    private static (MfdScreen Screen, string Word) Broken(string rule)
    {
        var s = Valid();
        return rule switch
        {
            "side" => (s with { Side = 2 }, "side"),
            "null list" => (s with { Texts = null! }, "Texts"),
            "null class" => (WithElement(s, 0, e => e with { Class = null! }), "class"),
            "null text" => (WithText(s, 1, t => t with { Text = null! }), "text"),
            "kind" => (WithElement(s, 0, e => e with { Kind = "slider" }), "slider"),
            "text x not finite" => (WithText(s, 1, t => t with { X = float.NaN }), "finite"),
            "text y not finite" => (WithText(s, 1, t => t with { Y = float.PositiveInfinity }), "finite"),
            "element w not finite" => (WithElement(s, 0, e => e with { W = float.NegativeInfinity }), "finite"),
            "element scroll not finite" => (WithRows(s, e => e with { Scroll = float.NaN }), "finite"),
            "negative total" => (WithRows(s, e => e with { Total = -1 }), "negative"),
            "negative scroll" => (WithRows(s, e => e with { Scroll = -1 }), "negative"),
            "owner past the elements" => (WithText(s, 2, t => t with { Owner = 4 }), "owner"),
            "owner below FromShape" => (WithText(s, 2, t => t with { Owner = -3 }), "owner"),
            "owner decreases" => (WithText(s, 2, t => t with { Owner = 0 }), "decreases"),
            "shape text not last" => (s with { Texts = new[] { s.Texts[0], s.Texts[3], s.Texts[1], s.Texts[2] } }, "shape"),
            "bar not last" => (WithElements(s, Button(), Row(240, MfdElementState.Highlighted), Row(272), Bar(), Button()), "NotepadBar"),
            "Open elsewhere" => (WithElement(s, 0, e => e with { State = e.State | MfdElementState.Open }), "Open"),
            "Scroll off a row" => (WithElement(s, 0, e => e with { Scroll = 1 }), "Scroll"),
            "Total off a row" => (WithElement(s, 0, e => e with { Total = 3 }), "Total"),
            "rows disagree" => (WithElement(s, 2, e => e with { Total = 11 }), "same"),
            "Scroll not whole" => (WithRows(s, e => e with { Scroll = 1.5f }), "whole"),
            "Total below the rows shown" => (WithRows(s, e => e with { Total = 1 }), "rows"),
            "Total 0 with rows shown" => (WithRows(s, e => e with { Scroll = 0, Total = 0 }), "rows"),
            "Highlighted on a key" => (WithElement(s, 0, e => e with { State = e.State | MfdElementState.Highlighted }), "Highlighted"),
            "two Highlighted" => (WithElement(s, 2, e => e with { State = e.State | MfdElementState.Highlighted }), "Highlighted"),
            "Highlighted on a second copy" => (WithElements(s, Button(), Row(240), Row(272), Row(240, MfdElementState.Highlighted), Bar()), "Highlighted"),
            "Highlighted on a zero-size row" => (WithElements(s, Button(), Row(240), Row(272), Row(300, MfdElementState.Highlighted, w: 0), Bar()), "Highlighted"),
            _ => throw new ArgumentException(rule),
        };
    }

    public static IEnumerable<object[]> Rules() => new[]
    {
        "side", "null list", "null class", "null text", "kind", "text x not finite", "text y not finite", "element w not finite",
        "element scroll not finite", "negative total", "negative scroll", "owner past the elements", "owner below FromShape",
        "owner decreases", "shape text not last", "bar not last", "Open elsewhere", "Scroll off a row", "Total off a row",
        "rows disagree", "Scroll not whole", "Total below the rows shown", "Total 0 with rows shown", "Highlighted on a key",
        "two Highlighted", "Highlighted on a second copy", "Highlighted on a zero-size row",
    }.Select(r => new object[] { r });

    [Fact]
    public void A_screen_that_keeps_the_contract_passes() => Assert.Null(MfdScreenContract.FirstViolation(Valid()));

    [Fact]
    public void A_screen_with_no_list_and_no_bar_passes() => Assert.Null(MfdScreenContract.FirstViolation(new MfdScreen(1, "", false,
        new[] { new MfdScreenText("", 0, 0, null, MfdScreenText.PageOwn, null) }, new[] { new MfdScreenElement("other", "Unknown", 0, 0, 0, 0, MfdElementState.None, 0, 0) })));

    [Theory]
    [MemberData(nameof(Rules))]
    public void A_screen_breaking_a_rule_is_named(string rule)
    {
        var (screen, word) = Broken(rule);
        string? violation = MfdScreenContract.FirstViolation(screen);
        Assert.NotNull(violation);
        Assert.Contains(word, violation, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(A350MfdScreenFixtureTests.Cases), MemberType = typeof(A350MfdScreenFixtureTests))]
    public void Every_screen_fixture_keeps_the_contract(string file, int side)
    {
        string path = Path.Combine(A350Fixtures.Dir, "screens", Path.GetFileNameWithoutExtension(file) + "." + side + ".screen.json");
        var screen = MfdScreenJson.Read(File.ReadAllText(path));
        Assert.Null(MfdScreenContract.FirstViolation(screen));
    }

    [Theory]
    [MemberData(nameof(A350MfdScreenFixtureTests.Cases), MemberType = typeof(A350MfdScreenFixtureTests))]
    public void Every_capture_turns_into_a_screen_that_keeps_the_contract(string file, int side) =>
        Assert.Null(MfdScreenContract.FirstViolation(A350MfdShapes.ToScreen(A350MfdFixtures.Own(Path.GetFileNameWithoutExtension(file), side), side)));

    // The reader refuses a screen the check refuses, naming the violation.
    [Fact]
    public void Read_refuses_a_screen_that_breaks_the_contract()
    {
        string valid = MfdScreenJson.Write(Valid());
        string json = ReplaceFirst(valid, "\"owner\": 2", "\"owner\": 0");
        Assert.NotEqual(valid, json);
        var ex = Assert.Throws<FormatException>(() => MfdScreenJson.Read(json));
        Assert.Contains("decreases", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"side\": 0,", "\"side\": 0,\n  \"page\": 1,", "page")]
    [InlineData("\"text\": \"RWY\",", "\"text\": \"RWY\",\n      \"color\": 1,", "color")]
    [InlineData("\"kind\": \"button\",", "\"kind\": \"button\",\n      \"hidden\": true,", "hidden")]
    [InlineData("\"R\": 1,", "\"R\": 1,\n        \"Alpha\": 1,", "Alpha")]
    public void Read_refuses_an_unknown_member_and_names_it(string find, string replace, string name)
    {
        string json = MfdScreenJson.Write(Valid());
        string changed = ReplaceFirst(json, find, replace);
        Assert.NotEqual(json, changed);
        var ex = Assert.Throws<FormatException>(() => MfdScreenJson.Read(changed));
        Assert.Contains("\"" + name + "\"", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"x\": 110,", "\"x\": 1e999,")]
    [InlineData("\"x\": 110,", "\"x\": -1e999,")]
    [InlineData("\"w\": 80,", "\"w\": 1e39,")]
    [InlineData("\"R\": 1,", "\"R\": 1e999,")]
    public void Read_refuses_a_number_no_float_holds(string find, string replace)
    {
        foreach (var culture in new[] { CultureInfo.InvariantCulture, new CultureInfo("de-DE") })
        {
            var before = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = culture;
                string json = MfdScreenJson.Write(Valid());
                string changed = ReplaceFirst(json, find, replace);
                Assert.NotEqual(json, changed);
                var ex = Assert.Throws<FormatException>(() => MfdScreenJson.Read(changed));
                Assert.Contains("finite", ex.Message, StringComparison.Ordinal);
            }
            finally { CultureInfo.CurrentCulture = before; }
        }
    }

    // A number that fits is still read, whatever the PC's culture (the reader and the check never see "1,5").
    [Fact]
    public void Read_keeps_a_fractional_position_under_a_comma_decimal_culture()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var s = WithText(Valid(), 1, t => t with { X = 110.25f });
            var back = MfdScreenJson.Read(MfdScreenJson.Write(s));
            Assert.Equal(110.25f, back.Texts[1].X);
            Assert.Null(MfdScreenContract.FirstViolation(back));
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    private static string ReplaceFirst(string s, string find, string replace)
    {
        int at = s.IndexOf(find, StringComparison.Ordinal);
        return at < 0 ? s : s[..at] + replace + s[(at + find.Length)..];
    }
}
