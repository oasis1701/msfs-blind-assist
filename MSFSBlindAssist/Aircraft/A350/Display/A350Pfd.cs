using System.Globalization;
namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// The PFD read from its screen's own capture (pure: <see cref="A350ScreenReading"/>'s <c>Shown.Capture</c>, every record the display
/// drew, in the display's own coordinates; both sides and every unit and half draw the same ones, so no reader takes a side), by area:
/// the FMA strip across the top, the speed tape, the
/// altitude tape with its drum, QNH and target, the radio altitude under the aircraft symbol, the heading
/// scale and the line under it. Tape and drum labels are read as the values they show, never as text. What
/// fits no area (a red ATT flag) reads as drawn, with its colour.
/// 2.0.0 draws the tapes' numerals as texts; measured on the live aircraft: the
/// altitude from the tape's labels with the drum's tens, the speed from the speed tape's numerals, the heading from the scale's
/// labels. A text's own position is its <c>X</c> less the display's origin and its <c>Y</c>, never its <c>LocalX</c>/<c>LocalY</c>
/// (but the radio altitude, which turns with the bank, is told by them: <c>IsRadioAltitude</c>).
/// In flight (plan v2-04 Task 4b) pitch and bank come from the horizon's sky and ground fills, and the
/// speed tape's symbols from their shapes and letters (F and S letters, the green dot, VFE next, the selected speed's triangle), placed
/// against the tape's numerals; the localizer and glideslope deviation from the diamonds against the scales' dots
/// (<see cref="A350PfdDeviation"/>, Task F5). What else the PFD says with a symbol alone (the sidestick, slip index, gear, trim, track, the
/// flight director, the speed limits' strips, the managed speed target, the trend): <see cref="A350PfdSymbols"/>.
/// </summary>
public static class A350Pfd
{
    private const float PfdWidth = 836, FmaBottom = 125, BottomLine = 860;   // the FMA has three rows (live: A/THR at y 113)

    /// <summary>The altitude tape: 0.35 px a foot, labels of three digits in
    /// hundreds of feet, the index (the height at which a label's value is the altitude) at y 393.3 for a label's <c>Y</c>.</summary>
    private const float TapeIndexY = 393.3f, TapePxPerFoot = 0.35f;

    /// <summary>The altitude drum: exactly 1.0 px a foot, its window at y 390.9 for a label's <c>Y</c>, 2.4 px from the
    /// tape's index (one height for both made them disagree by about 10 ft).</summary>
    private const float DrumWindowY = 390.9f, DrumPxPerFoot = 1.0f;

    /// <summary>The heading scale: labels 72 px for 10 degrees, the index at own x 356.0.</summary>
    private const float HeadingIndexX = 356.0f, HeadingPxPerDegree = 7.2f;

    /// <summary>The speed tape: numerals "040", "060", "080" 4.8 px a knot apart, the index at the altitude
    /// tape's height; it rests at its 30 kt floor. Measured parked only: a speed above the floor is read by the same geometry, its
    /// capture in flight is owed.</summary>
    private const float SpeedPxPerKnot = 4.8f, SpeedIndexY = 393.3f;

    /// <summary>The speed the tape's numerals read at its 30 kt floor (29.9 on the stand).</summary>
    private const double SpeedFloorReads = 30;

    /// <summary>The speed tape's visible window, its grey background (x 41 to 127, y 180 to 585), and the height at which a symbol's middle
    /// reads the tape's speed: the speed index's triangle (yellow, y 375 to 389), 11.3 px above the height at which a numeral's
    /// <c>Y</c> does (in flight the selected speed's triangle reads 215, 195,
    /// 175, 160 and 145 kt at the FCU's 215 and the four approach speeds; VFE next 255, 212, 195 and 186 kt).</summary>
    internal const float SpeedTapeTop = 180, SpeedTapeBottom = 585, SpeedSymbolIndexY = 382f;

    /// <summary>The attitude: the sky and ground fills (0, 0.553, 1 and 0.486, 0.212, 0.094) are one rectangle
    /// each, turned with the bank about the attitude's centre (x 358.7, y 381.85, the pitch ladder's pivot), their common edge the
    /// horizon; the pitch ladder's labels 88 px for 10 degrees.</summary>
    private const float AttitudeCentreX = 358.7f, AttitudeCentreY = 381.85f, PitchPxPerDegree = 8.8f;

    /// <summary>The altitude tape's visible window: ScalesBackground.png's altitude column is opaque from y 177 to 584 (the
    /// drum's window cut out of it at 363 to 403). The tape's selected altitude symbol outside it is hidden by the clip.</summary>
    private const float AltitudeTapeTop = 177, AltitudeTapeBottom = 585;

    /// <summary>Where the tape's selected altitude symbol writes its value: x 676 on 2.0.0 (the captures in flight: in the tape's
    /// window and, clipped, far beyond it), or 646 in STD (1.2.8's place: STD is not yet captured on 2.0.0).</summary>
    private const float SymbolX = 676, StdSymbolX = 646;

    /// <summary>Where the linear deviation's figure is drawn beside the altitude tape while its dot is cut at the tape's edge.</summary>
    private const float LinearDeviationX = 580;

    /// <summary>The linear deviation's half dot at the altitude tape's edge (a green fill about 18 x 9 at x 585), or null where not
    /// exactly one is drawn.</summary>
    private static DrawnShape? LinearDeviationDot(A350DrawCapture capture) =>
        OnlyOne((capture.Shapes ?? Array.Empty<DrawnShape>()).Where(s => s.Kind == "fill" && A350Rgba.NameOf(s.Colour) == "green"
            && s.X0 is >= 580 and < 592 && Sized(s, 15, 21, 6, 12)));

    public const string GreenDot = "Green dot", SSpeed = "S speed", FSpeed = "F speed", VfeNext = "VFE next";

    /// <summary>The speed tape's characteristic speeds in reading order, with their colours.</summary>
    private static readonly (string Name, string Colour)[] TapeSymbolNames =
        { (GreenDot, "green"), (SSpeed, "green"), (FSpeed, "green"), (VfeNext, "amber") };

    /// <summary>A characteristic speed the tape shows as a symbol, in whole knots where its middle sits on the visible tape; drawn
    /// outside the tape's window, which way (+1 above, -1 below, Knots 0); null while the tape draws none, or no numeral to read it
    /// against. 2.0.0 (the captures in flight): S and F are green letters at x 151 (F at 137 kt with flaps 3; clipped below the tape
    /// with flaps 1 and 2); the green dot a green circle (a 14 px stroke at x 119 to 133, drawn clean only); VFE next an amber "="
    /// (16 x 8 at x 110 to 126; 255 kt clean, none with flaps FULL).</summary>
    public static (double Knots, int OffScale)? TapeSymbol(A350DrawCapture capture, string name)
    {
        var labels = SpeedLabels(OnScreenCells(capture));
        if (labels.Count == 0 || SymbolMiddle(capture, name) is not { } middle)
            return null;
        return middle < SpeedTapeTop ? (0, 1)
            : middle >= SpeedTapeBottom ? (0, -1)
            : (Math.Round(SymbolKnots(labels, middle), MidpointRounding.AwayFromZero), 0);
    }

    /// <summary>The speed the tape shows at a symbol's height.</summary>
    private static double SymbolKnots(List<DrawnCell> labels, float y) => KnotsAt(labels, y + (SpeedIndexY - SpeedSymbolIndexY));

    /// <summary>The alpha protection and alpha max speeds (Output Shift+5, <see cref="A350Hotkeys.AlphaSpeeds"/>): the tops of the speed
    /// tape's amber-and-black band and of its red band, where the tape's visible window shows them; a band whose top is beyond the window
    /// gives no speed. 2.0.0 keeps no variable for either (the bands: <see cref="A350PfdSymbols.Limits"/>).</summary>
    public static (double? Protection, double? Max) AlphaSpeeds(A350DrawCapture capture)
    {
        var labels = SpeedLabels(OnScreenCells(capture));
        if (labels.Count == 0)
            return (null, null);
        var (_, _, protection, max) = A350PfdSymbols.Limits(capture, y => SymbolKnots(labels, y));
        return (protection, max);
    }

    /// <summary>Where a tape symbol's middle is drawn, in the symbol's own heights (a text's <c>Y</c> moved to its middle). A symbol
    /// is read only where exactly one record matches it: two are no symbol the captures show, and a wrong speed is worse than none.</summary>
    private static float? SymbolMiddle(A350DrawCapture capture, string name)
    {
        static float Middle(DrawnShape s) => (s.Y0 + s.Y1) / 2;
        var shapes = capture.Shapes ?? Array.Empty<DrawnShape>();
        switch (name)
        {
            case SSpeed or FSpeed:
                string letter = name == SSpeed ? "S" : "F";
                return OnlyOne(capture.Texts.Where(t => t.Text.Trim() == letter && Math.Abs(t.X - SpeedLetterX) <= 3 && t.ColourName == "green"))
                    is { } text ? text.Y - (SpeedIndexY - SpeedSymbolIndexY) : null;
            case GreenDot:
                return OnlyOne(shapes.Where(s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "green" && s.X0 is >= 115 and < 125
                    && Sized(s, 12, 18, 12, 18))) is { } dot ? Middle(dot) : null;
            case VfeNext:
                return OnlyOne(shapes.Where(s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "amber" && s.X0 is >= 105 and < 115
                    && Sized(s, 13, 19, 5, 11))) is { } vfe ? Middle(vfe) : null;
            default:
                return null;
        }
    }

    private static bool Sized(DrawnShape s, float w0, float w1, float h0, float h1) =>
        s.X1 - s.X0 is var w && w >= w0 && w <= w1 && s.Y1 - s.Y0 is var h && h >= h0 && h <= h1;

    /// <summary>The one record that matches a symbol, or null where none or more than one does.</summary>
    private static T? OnlyOne<T>(IEnumerable<T> matches) where T : class
    {
        T? one = null;
        foreach (var m in matches)
        {
            if (one is not null)
                return null;
            one = m;
        }
        return one;
    }

    /// <summary>The selected heading's bug on the heading scale: a
    /// cyan stroke 32.5 x 30 above the scale (y 664.5 to 694.5), its box's middle 2.0 px right of the place on the scale of the
    /// heading it marks (in all 26 captures that draw it: 240, 284, 318, 320 and the track 323, the FCU's 318 and TRK 323). Off the
    /// scale the bug is not drawn: a cyan number at the scale's end says the value (read below). Its own x on the PFD, or null where
    /// not exactly one is drawn on the scale (x 185 to 531).</summary>
    private static float? SelectedHeadingBug(A350DrawCapture capture) =>
        OnlyOne((capture.Shapes ?? Array.Empty<DrawnShape>()).Where(s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "cyan"
            && s.Y0 is >= 655 and < 675 && Sized(s, 29, 36, 27, 33))) is { } bug
            && (bug.X0 + bug.X1) / 2 - HeadingBugOffset is var x && x is >= 185 and <= 531 ? x : null;

    private const float HeadingBugOffset = 2.0f;

    /// <summary>Where the selected heading's number stands while off the scale: its left end and its right end.</summary>
    private static readonly float[] OffScaleHeadingX = { 192, 534 };

    /// <summary>Where the speed tape draws its S and F letters.</summary>
    private const float SpeedLetterX = 151;

    /// <summary>The speed tape's numerals (white, three digits, at x 101).</summary>
    private static List<DrawnCell> SpeedLabels(IEnumerable<DrawnCell> cells) =>
        cells.Where(c => c.Colour == "white" && c.Y is >= FmaBottom and < 650 && c.X is >= 90 and < 120
            && c.Text.Length == 3 && c.Text.All(char.IsDigit)).ToList();

    /// <summary>The tape's speed at a numeral's height <paramref name="y"/>, from the numeral nearest the index (4.8 px a knot).</summary>
    private static double KnotsAt(List<DrawnCell> labels, float y)
    {
        var label = labels.OrderBy(c => Math.Abs(c.Y - SpeedIndexY)).First();
        return int.Parse(label.Text, CultureInfo.InvariantCulture) + (label.Y - y) / SpeedPxPerKnot;
    }

    /// <summary>The selected speed's triangle on the tape (a cyan stroke about 30 x 33 at x 126 to 156): its middle, or null.</summary>
    private static float? SelectedSpeedTriangle(A350DrawCapture capture) =>
        OnlyOne((capture.Shapes ?? Array.Empty<DrawnShape>()).Where(s => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "cyan"
            && s.X0 is >= 120 and < 132 && Sized(s, 25, 35, 28, 38))) is { } t ? (t.Y0 + t.Y1) / 2 : null;

    /// <summary>The attitude the PFD draws: pitch (degrees, up positive) and bank (degrees, right positive), from the sky and ground
    /// fills (see <see cref="AttitudeCentreX"/>); null where it draws no horizon (the ATT flag).</summary>
    internal static (double Pitch, double BankRight)? Horizon(A350DrawCapture capture)
    {
        static bool Is(DrawnShape s, float r, float g, float b) => s.Kind == "fill" && s.Colour is { } c
            && Math.Abs(c.R - r) < 0.03f && Math.Abs(c.G - g) < 0.03f && Math.Abs(c.B - b) < 0.03f;
        var fills = capture.Shapes ?? Array.Empty<DrawnShape>();
        var sky = fills.Where(s => Is(s, 0, 0.553f, 1)).OrderByDescending(s => (s.X1 - s.X0) * (s.Y1 - s.Y0)).FirstOrDefault();
        if (sky is null || sky.X1 - sky.X0 < 700)
            return null;
        // The ground's rectangle is the sky's size (the other brown fill under it is not).
        var ground = fills.FirstOrDefault(s => Is(s, 0.486f, 0.212f, 0.094f)
            && Math.Abs((s.X1 - s.X0) - (sky.X1 - sky.X0)) < 3 && Math.Abs((s.Y1 - s.Y0) - (sky.Y1 - sky.Y0)) < 3);
        if (ground is null)
            return null;
        // A turned rectangle's box has the rectangle's centre: the two centres lie either side of the horizon, across it.
        double sx = (sky.X0 + sky.X1) / 2.0, sy = (sky.Y0 + sky.Y1) / 2.0, gx = (ground.X0 + ground.X1) / 2.0, gy = (ground.Y0 + ground.Y1) / 2.0;
        double dx = gx - sx, dy = gy - sy, length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 1)
            return null;
        double mx = (sx + gx) / 2, my = (sy + gy) / 2;
        // How far the horizon lies below the attitude's centre, across it: nose up puts the horizon below.
        double below = ((mx - AttitudeCentreX) * dx + (my - AttitudeCentreY) * dy) / length;
        return (below / PitchPxPerDegree, Math.Atan2(dx, dy) * 180 / Math.PI);
    }

    /// <summary>The pitch ladder's labels (white "10" to "90" either side of the attitude's centre, turned with the bank): marks,
    /// never values.</summary>
    private static bool IsLadderLabel(DrawnCell c) =>
        c.Colour == "white" && c.Text.Length == 2 && c.Text[0] is >= '1' and <= '9' && c.Text[1] == '0'
        && c.X is >= 160 and < 560 && c.Y is >= FmaBottom and < 650;

    private static string Knots(double knots) => knots.ToString("0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Whether a baro's drawn digits read a setting of 0: no altimeter reads 0, so it is a sim value the display
    /// component asked for that MSFSBA had not answered yet (review 2026-10-29: "QNH: 0, cyan" after a load). Such a baro is not
    /// available, never spoken as a setting. The digits are read together, as a value may be drawn a cell per digit.</summary>
    internal static bool UnansweredBaro(IEnumerable<string> texts) =>
        string.Concat(texts.Select(t => t.Trim()).Where(t => t.Any(char.IsDigit))) is { Length: > 0 } digits
        && MSFSBlindAssist.Utils.NumberParsing.TryParseExternal(digits, out double setting) && setting == 0;

    /// <summary>Where V1 is drawn above the speed tape while off its scale, under the speed target (live: 142 at x 129,
    /// y 207; the target at x 153, y 174).</summary>
    private const float V1X = 129, V1Y = 207;

    /// <summary>The LS block's rows, lower left (live 2026-10-28): ident, frequency, DME.</summary>
    private const float LsIdentY = 689, LsFrequencyY = 717, LsDmeY = 745;

    /// <summary>Where the LS block's type is drawn, right of the attitude (the flight to EDDB: "ILS", magenta).</summary>
    private const float LsTypeX = 550, LsTypeY = 600;

    /// <summary>The FMA's five columns: A/THR, vertical, lateral, approach capability (its third row is the minimum, read
    /// apart), and the AP/FD/A/THR engagement column (live: "1 FD 2" at x 685-761).</summary>
    private static readonly (string Name, float X0, float X1)[] FmaColumns =
    {
        ("autothrust", 0, 170), ("vertical", 170, 340), ("lateral", 340, 510), ("approach", 510, 670), ("engagement", 670, PfdWidth),
    };

    /// <summary>The altitude at a window (y <paramref name="windowY"/>) of another display (the HUD, the standby display): the tape's
    /// label nearest it gives it roughly (<paramref name="tapePxPerFoot"/>), the drum's tens label exactly; the reading is the value with
    /// the drum's last two digits nearest the tape's. The tape's labels carry no sign: below zero they grow downward ("000" over "005" over
    /// "010") and so does the drum (OTHH with 1012 and 1000 hPa set, 2026-12-25: -260 and -590 ft, read as 40 and 410 before). Null with
    /// no label of either. The PFD's own is <see cref="PfdAltitude"/>.</summary>
    internal static int? Altitude(IEnumerable<DrawnCell> tape, IEnumerable<DrawnCell> drum, float windowY, float tapePxPerFoot, float drumPxPerFoot)
    {
        static int Of(DrawnCell c) => int.Parse(c.Text, CultureInfo.InvariantCulture);
        var labels = tape.OrderBy(c => Math.Abs(c.Y - windowY)).ToList();
        if (labels.Count == 0 || drum.OrderBy(c => Math.Abs(c.Y - windowY)).FirstOrDefault() is not { } tens) return null;
        var near = labels[0];
        bool negative = labels.Any(c => c.Y < near.Y && Of(c) < Of(near)) || labels.Any(c => c.Y > near.Y && Of(c) > Of(near) && Of(near) > 0);
        double rough = (negative ? -1 : 1) * Of(near) * 100 + (near.Y - windowY) / tapePxPerFoot;
        double magnitude = Math.Abs(rough), offset = (tens.Y - windowY) / drumPxPerFoot;
        double last = Of(tens) + (rough < 0 ? -offset : offset);
        double value = Math.Round((magnitude - last) / 100) * 100 + last;
        return (int)Math.Round(rough < 0 ? -value : value, MidpointRounding.AwayFromZero);
    }

    /// <summary>The PFD's altitude in feet from its tape and drum: <paramref name="tapeValue"/> the tape's own reading from a label (its
    /// signed value plus the label's offset from the index), the drum's tens label <paramref name="tens"/> at <paramref name="tensY"/>.
    /// Above zero the drum's numbers rise upward; below zero (<paramref name="below"/>, the screen drawing NEG) they rise downward and
    /// the figure is the magnitude's, negated.</summary>
    internal static int PfdAltitude(double tapeValue, bool below, int tens, float tensY)
    {
        double rough = below ? -tapeValue : tapeValue;
        double last = below ? tens - (tensY - DrumWindowY) / DrumPxPerFoot : tens + (tensY - DrumWindowY) / DrumPxPerFoot;
        double value = Math.Round((rough - last) / 100) * 100 + last;
        // The drum gives the last two digits exactly but its window is measured to a tenth: a value within 0.1 of a half foot
        // (370.48 on the capture at 370.6) rounds as the tape says.
        int magnitude = (int)Math.Round(Math.Abs(value - Math.Floor(value) - 0.5) < 0.1 ? rough : value, MidpointRounding.AwayFromZero);
        return below ? -magnitude : magnitude;
    }

    /// <summary>Pitch (degrees, up positive) and bank (degrees, left positive) as the PFD and the SFD say them: the pitch to a
    /// tenth, the bank to a degree, under a degree wings level.</summary>
    internal static IEnumerable<string> Attitude(double pitch, double bank)
    {
        yield return $"Pitch: {Math.Abs(pitch).ToString("0.0", CultureInfo.InvariantCulture)} degrees {(pitch >= 0 ? "up" : "down")}";
        yield return Math.Abs(bank) < 1 ? "Bank: wings level"
            : string.Create(CultureInfo.InvariantCulture, $"Bank: {Math.Abs(Math.Round(bank)):0} degrees {(bank > 0 ? "left" : "right")}");
    }

    public static IReadOnlyList<string> Read(A350DrawCapture own) => ReadParts(own).Lines;

    /// <summary>A read of the PFD: all its lines, the last of them (from <paramref name="RestFrom"/>) what fits no area,
    /// which is where the PFD's flags and warnings land (<see cref="A350PfdFlagAnnouncer"/>).</summary>
    public readonly record struct PfdRead(IReadOnlyList<string> Lines, int RestFrom)
    {
        public IEnumerable<string> Rest => Lines.Skip(RestFrom);
    }

    /// <summary>Letters drawn one under another make one flag: the T C A S at x 700, y 480 to 563, amber (live 2026-10-30).</summary>
    private const float StackedLetterX = 3, StackedLetterGap = 36;

    /// <summary>The rest's cells as the pilot sees them: a text drawn twice in one place is the one on top (PULL UP, green
    /// and then red at x 359, y 400, live 2026-10-30), letters stacked in one colour are one word, and the font's small
    /// capitals, lowercase letters, read as capitals (the red RA flag is "ra").</summary>
    private static List<DrawnCell> AsSeen(List<DrawnCell> cells)
    {
        var top = new List<DrawnCell>();
        foreach (var drawn in cells)
        {
            var c = drawn with { Text = drawn.Text.ToUpperInvariant() };
            top.RemoveAll(t => t.Text == c.Text && Math.Abs(t.X - c.X) < 1 && Math.Abs(t.Y - c.Y) < 1);
            top.Add(c);
        }
        var seen = new List<DrawnCell>();
        foreach (var c in top.OrderBy(c => c.Y))
        {
            string letter = c.Text.Trim();
            // A letter or the slash of V/S (2.0.0 draws its three glyphs one under another, the slash between).
            if (letter.Length == 1 && (char.IsLetter(letter[0]) || letter[0] == '/') && seen.LastOrDefault(s => Math.Abs(s.X - c.X) <= StackedLetterX
                    && s.Colour == c.Colour && s.Text.All(ch => char.IsLetter(ch) || ch == '/')) is { } above && c.Y - above.Y <= StackedLetterGap * above.Text.Length)
                seen[seen.IndexOf(above)] = above with { Text = above.Text + letter };
            else
                seen.Add(c);
        }
        return seen;
    }

    /// <summary>The PFD's own screen: the texts the display draws on it, nothing below it (the capture holds names below the screen
    /// too, which the screen clips).</summary>
    private static readonly A350Rect PfdScreen = new(0, 0, PfdWidth, 1024);

    /// <summary>The PFD's texts as cells, those on its own screen.</summary>
    private static List<DrawnCell> CellsOf(IReadOnlyList<DrawnText> drawn) =>
        A350DrawLayout.Rows(A350DrawLayout.Region(drawn, PfdScreen)).SelectMany(r => r).ToList();

    /// <summary>A text drawn outside the clip is not on the screen (live 2026-10-30: the altitude tape's labels and its held
    /// selected altitude, beyond the tape's clip, were read in the FMA's fourth column on final).</summary>
    private static List<DrawnCell> OnScreenCells(A350DrawCapture capture) => CellsOf(capture.Texts.Where(t => !t.Clipped).ToList());

    /// <summary>The radio altitude, drawn under the aircraft symbol below 2500 ft (green, amber near the ground), known by its own
    /// coordinates: it is drawn turned with the bank, so in a turn its place on the screen is another (55 px aside at 16 degrees of
    /// bank, 2026-12-24, where it read as a bare "2500, green" and as no radio altitude). The pitch ladder's white labels pass through
    /// that place: never a radio altitude (a "20" read as one held the ND's waypoint call-outs as below 400 ft).</summary>
    private static bool IsRadioAltitude(DrawnText t) =>
        !t.Clipped && Math.Abs(t.LocalX - 359) < 1 && Math.Abs(t.LocalY - 574) < 1 && t.ColourName != "white" && t.Text.Trim().Length > 0
        && t.Text.Trim().All(ch => char.IsDigit(ch) || ch == '-');

    /// <summary>The radio altitude in feet as the PFD draws it, or null when it draws none (above 2500 ft).</summary>
    public static int? RadioAltitude(A350DrawCapture capture) =>
        capture.Texts.FirstOrDefault(IsRadioAltitude) is { } t
        && int.TryParse(t.Text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int feet) ? feet : null;

    private static bool IsTapeLabel(DrawnCell c) =>
        c.X is >= 585 and < 610 && c.Colour == "white" && c.Text.Length == 3 && c.Text.All(char.IsDigit);

    /// <summary>The altitude tape's NEG, three letters one under another at x 590 (y 355 to 435) while the altitude is below zero.</summary>
    private static bool IsNegLetter(DrawnCell c) =>
        c.X is >= 585 and < 600 && c.Colour == "white" && c.Text.Trim() is "N" or "E" or "G";

    public static PfdRead ReadParts(A350DrawCapture capture)
    {
        // The tape's altitude symbol alone is taken wherever it is drawn, below.
        var cells = OnScreenCells(capture);
        var used = new HashSet<DrawnCell>();
        var o = new List<string>();

        // The altitude tape's scale labels reach up into the FMA strip: never read as text.
        used.UnionWith(cells.Where(IsTapeLabel));
        // Below zero the tape draws NEG, a letter at a time: it says the altitude is negative and is read in the altitude's line.
        var negLetters = cells.Where(IsNegLetter).ToList();
        bool below = negLetters.Select(c => c.Text.Trim()).Distinct().Count() == 3;
        if (below) used.UnionWith(negLetters);

        // 2.0.0 draws the other scales' numerals as texts too (the ground captures: the speed tape's "040" "060" "080" at x 101, the
        // pitch ladder's 10, 20, 30 either side of the attitude's centre, the vertical speed scale's 1, 2, 6 at x 721): scale
        // marks, never read as values, as the altitude tape's labels above (the speed tape's give the speed below). The vertical
        // speed's own value is the pointer's text at x 747.
        var speedLabels = SpeedLabels(cells);
        used.UnionWith(speedLabels);
        used.UnionWith(cells.Where(c => IsLadderLabel(c)
            || c.Colour == "white" && c.Y is >= FmaBottom and < 650 && c.X is >= 712 and < 735 && c.Text.Length == 1 && char.IsDigit(c.Text[0])));
        // The tape's S and F letters (green, x 151) are its symbols, read by name with the speed below.
        used.UnionWith(cells.Where(c => c.Colour == "green" && Math.Abs(c.X - SpeedLetterX) <= 3 && c.Text.Trim() is "S" or "F"));

        // The tape's selected altitude symbol (a box, its value at x 597; "400" at x 646 in STD) is drawn where the altitude
        // puts it even outside the tape's visible window, where the tape's clip hides it: on its way out it crosses the FMA
        // strip above or the baro and the heading scale's band below, and beyond the tape's range it is held at the screen's
        // top (y 38) or bottom (y 742) (live 2026-10-28; review 2026-10-29: moved along the tape it read as an FMA column,
        // the baro and the selected heading). Taken first and never read where it lies. Cyan, it is the selected altitude,
        // which the readout at the tape's edge shows while it is hidden; magenta, the constraint the vertical mode levels
        // at (at the hold, the SID's 5000), which the readout does not show. Clipped or not (review 2026-10-30): hidden, it
        // still says the constraint and backs up a missing readout. White in the approach modes (the flight to EDDB, G/S and
        // LOC: "4000" at x 676, the FCU's 4000 above the aircraft), it is still the selected altitude, said in its color.
        var altitudeSymbol = CellsOf(capture.Texts).Where(c => (Math.Abs(c.X - SymbolX) <= 3 || Math.Abs(c.X - StdSymbolX) <= 3)
            && c.Colour is "cyan" or "magenta" or "white" && Digits(c.Text)).ToList();
        used.UnionWith(altitudeSymbol);
        static bool Hidden(DrawnCell c) => c.Y < AltitudeTapeTop || c.Y >= AltitudeTapeBottom;

        // The selected altitude, read after the FMA: beyond the tape's range the readout at the tape's top or bottom, "FL"
        // at 587 and its number at 688 (live 2026-10-28: y 172 above, 615 below), one value; in range the tape's symbol.
        // The readout is white on its rows after an autoland, the APs off (live 2026-10-30, "3000" at y 172).
        static bool ReadoutRow(float y) => Math.Abs(y - 172) <= 8 || Math.Abs(y - 615) <= 8;
        var selectedAltitude = cells.Where(c => !used.Contains(c) && (c.Colour == "cyan" || c.Colour == "white" && ReadoutRow(c.Y))
                && c.X is >= 585 and < 720 && c.Y is >= FmaBottom and < 640 && !MetricText.IsMatch(c.Text.Trim()))
            .OrderBy(c => c.Y).ThenBy(c => c.X).ToList();
        used.UnionWith(selectedAltitude);
        if (selectedAltitude.Count == 0)
            selectedAltitude = altitudeSymbol.Where(c => c.Colour is "cyan" or "white").OrderBy(Hidden).Take(1).ToList();
        var constraint = altitudeSymbol.Where(c => c.Colour == "magenta").ToList();

        // The minimum set on PERF APPR, on the FMA's fourth column's third row: "RADIO" or "BARO", white, and its height in
        // cyan (live 2026-10-28, RADIO 50); the column's top rows are the approach capability.
        var minimum = cells.Where(c => !used.Contains(c) && c.X is >= 510 and < 670 && Math.Abs(c.Y - 113) <= 8).OrderBy(c => c.X).ToList();
        if (minimum.Any(c => c.Text.Trim() is "RADIO" or "BARO")) used.UnionWith(minimum);
        else minimum.Clear();

        // The FMA strip, one column at a time.
        foreach (var (name, x0, x1) in FmaColumns)
        {
            var col = cells.Where(c => !used.Contains(c) && c.Y < FmaBottom && c.X >= x0 && c.X < x1).ToList();
            if (col.Count == 0) continue;
            used.UnionWith(col);
            // The font's small capitals are lowercase letters ("ap1" for AP1, "man flx" for MAN FLX): read as capitals.
            var rows = A350DrawLayout.Rows(col.Select(c => ToText(c with { Text = c.Text.ToUpperInvariant() })));
            o.Add($"FMA {name}: " + (rows.SelectMany(r => r).Select(c => c.Colour).Distinct().Count() == 1
                ? string.Join("; ", rows.Select(r => string.Join(" ", r.Select(c => c.Text)))) + ", " + rows[0][0].Colour
                : string.Join("; ", rows.Select(A350DrawLayout.Speak))));
        }

        if (minimum.Count > 0)
            o.Add($"Minimum: {string.Join(" ", minimum.Select(c => c.Text.Trim()))}, "
                + (minimum.LastOrDefault(c => c.Text.Trim() is not ("RADIO" or "BARO")) ?? minimum[0]).Colour);
        if (selectedAltitude.Count > 0)
            o.Add($"Selected altitude: {string.Join(" ", selectedAltitude.Select(c => c.Text))}, {selectedAltitude[^1].Colour}");
        // METRIC ALT (live 2026-10-30): the selected altitude in meters above the altitude tape ("30M" at x 547 y 175 with
        // 100 ft selected, "1520M" with 5000), cyan; white as the figure in feet is on the approach ("910M", OTHH, 2026-12-25).
        foreach (var c in cells.Where(c => !used.Contains(c) && c.Colour is "cyan" or "white" && c.X is >= 500 and < 720
                     && c.Y is >= FmaBottom and < BottomLine && MetricText.IsMatch(c.Text.Trim())))
        {
            used.Add(c);
            o.Add($"Selected altitude in meters: {c.Text.Trim()[..^1]}, {c.Colour}");
        }
        foreach (var c in constraint)
            o.Add($"Altitude constraint: {c.Text.Trim()}, magenta");

        // The speed, from the tape's numerals: the one nearest the index gives it (4.8 px a knot). At the 30 kt floor the tape rests
        // and reads "30 knots or less", as 1.2.8's did. No numerals (the SPD flag up) is no speed line.
        if (speedLabels.Count > 0)
        {
            double knots = Math.Round(KnotsAt(speedLabels, SpeedIndexY), MidpointRounding.AwayFromZero);
            o.Add(knots <= SpeedFloorReads ? "Speed: 30 knots or less" : string.Create(CultureInfo.InvariantCulture, $"Speed: {knots:0} knots"));
            // The tape's symbols as the pilot sees them: only inside its visible window.
            foreach (var (name, colour) in TapeSymbolNames)
                if (TapeSymbol(capture, name) is { OffScale: 0 } symbol)
                    o.Add($"{name}: {Knots(symbol.Knots)}, {colour}");
            // The selected speed's triangle on the visible tape (off the scale the aircraft writes it as a number, read below).
            if (SelectedSpeedTriangle(capture) is { } triangle && triangle >= SpeedTapeTop && triangle < SpeedTapeBottom)
                o.Add($"Selected speed: {Knots(Math.Round(SymbolKnots(speedLabels, triangle), MidpointRounding.AwayFromZero))}, cyan");
            // V1 on the tape: a cyan dash across it and a "1" beside it (139 kt in the take-off of 2026-12-24); off the scale its number, below.
            foreach (var one in cells.Where(c => !used.Contains(c) && c.Colour == "cyan" && c.Text.Trim() == "1" && Math.Abs(c.X - SpeedLetterX) <= 3
                         && c.Y is >= FmaBottom and < 650).Take(1).ToList())
            {
                used.Add(one);
                o.Add($"V1: {Knots(Math.Round(KnotsAt(speedLabels, one.Y), MidpointRounding.AwayFromZero))}, cyan");
            }
            o.AddRange(A350PfdSymbols.SpeedTape(capture, y => SymbolKnots(speedLabels, y)));
        }
        // The Mach number under the speed tape (live in the climb: ".681", green).
        foreach (var c in cells.Where(c => !used.Contains(c) && c.X < 140 && c.Y is >= 640 and < 680 && MachText.IsMatch(c.Text.Trim())))
        {
            used.Add(c);
            o.Add($"Mach: 0{c.Text.Trim()}, {c.Colour}");
        }
        // The attitude, from the horizon's sky and ground (the bank said left positive).
        if (Horizon(capture) is { } attitude)
            o.AddRange(Attitude(attitude.Pitch, -attitude.BankRight));
        o.AddRange(A350PfdSymbols.Attitude(capture));
        // Alternate law: the protections' marks at the pitch and bank limits become amber crosses, an "X" each (1.2.8,
        // 2026-11-03: six, at x 163 to 538, y 145 to 499). One line with the attitude, never flags: the ECAM says the law.
        var crosses = cells.Where(c => !used.Contains(c) && c.Colour == "amber" && c.Text.Trim() == "X"
            && c.X is >= 140 and < 580 && c.Y is >= FmaBottom and < 540).ToList();
        if (crosses.Count > 0)
        {
            used.UnionWith(crosses);
            o.Add("Protections: lost, amber");
        }

        // The LS block, lower left (LS on): ident (none until it decodes), frequency (drawn "109." and "90"), DME and
        // its "nm", magenta; and the course pointer, a magenta number at the heading scale's end while off it. Taken
        // before the speed tape, whose targets share the band; read after the deviation.
        var ls = new List<string>();
        // The landing system's type, a magenta word right of the attitude (the flight to EDDB: "ILS" at x 550, y 600, beside the
        // LS block of 109.70): it names the block's type, so it leads the LS line.
        var lsType = cells.Where(c => !used.Contains(c) && c.Colour == "magenta" && Math.Abs(c.X - LsTypeX) <= 10
            && Math.Abs(c.Y - LsTypeY) <= 10 && c.Text.Trim() is { Length: > 1 } t && t.All(char.IsLetter)).Take(1).ToList();
        used.UnionWith(lsType);
        // Its units are texts of their own over the figures: "nm", and "d", the degree sign of an FLS's slope.
        static bool IsUnit(DrawnCell c) => c.Text.Trim() is "nm" or "d";
        var lsBlock = cells.Where(c => c.X < 140 && c.Y is >= 670 and < 760 && (c.Colour == "magenta" || IsUnit(c)))
            .OrderBy(c => c.Y).ThenBy(c => c.X).ToList();   // the heading scale's labels share the band, white
        if (lsBlock.Any(c => c.Colour == "magenta") || lsType.Count > 0)
        {
            // Each row on its own line (live: ident y 689, frequency 717, DME 745): an ident with digits (FLS, GLS) is
            // still the ident. A text on none of them is no part of the block and reads as drawn.
            static bool OnLine(DrawnCell c) => new[] { LsIdentY, LsFrequencyY, LsDmeY }.Any(y => Math.Abs(c.Y - y) <= 8);
            used.UnionWith(lsBlock.Where(OnLine));
            string Row(float y) => string.Concat(lsBlock.Where(c => !IsUnit(c) && Math.Abs(c.Y - y) <= 8)
                .OrderBy(c => c.X).Select(c => c.Text.Trim()));
            string type = lsType.Select(c => c.Text.Trim()).FirstOrDefault() ?? "";
            // With no ident known the ident's row holds the frequency too (110.10 twice at 13 NM, live 2026-10-30, when MSFSBA did not
            // answer the display's NAV IDENT:3): one is enough.
            string head = string.Join(" ", new[] { Row(LsIdentY), A350PfdDeviation.BlockText(type, Row(LsFrequencyY)) }.Where(s => s.Length > 0).Distinct());
            head = string.Join(", ", new[] { type, head }.Where(s => s.Length > 0));
            string dme = Row(LsDmeY) is { Length: > 0 } d ? $", {d} NM" : "";
            ls.Add($"LS: {head}{dme}, magenta");
        }
        foreach (var c in cells.Where(c => !used.Contains(c) && c.Colour == "magenta" && c.Y is >= 725 and < 760 && c.X is >= 140 and < 600
                     && c.Text.Length == 3 && c.Text.All(char.IsDigit)))
        {
            used.Add(c);
            ls.Add($"LS course: {c.Text}, magenta");
        }

        // The selected heading while off the heading scale: a cyan number at the scale's end. At its left end it sits inside
        // the speed tape's band and was read as a speed too (live 2026-10-28 "Selected speed: 305" with the speed managed):
        // taken before the speed tape, read with the heading.
        // 2.0.0 draws it at one of two places only (the captures in flight: "240" at x 192 and "320" at x 534, y 690, both sides):
        // a cyan three-figure number elsewhere on that line is no selected heading, and never replaces the bug's reading.
        var offScaleHeading = cells.Where(c => !used.Contains(c) && c.Colour == "cyan" && c.Y is >= 675 and < 705
            && OffScaleHeadingX.Any(x => Math.Abs(c.X - x) <= 4) && c.Text.Length == 3 && c.Text.All(char.IsDigit)).ToList();
        used.UnionWith(offScaleHeading);

        // The speed tape: its target while off the scale, magenta managed (the V2 before takeoff), cyan selected; V1 in
        // cyan under it. In Mach mode the target is a Mach number ("0.62" at x 144, y 621, 2026-12-27).
        static bool IsMach(string text) => text.Length == 4 && text.StartsWith("0.", StringComparison.Ordinal) && text[2..].All(char.IsDigit);
        foreach (var c in cells.Where(c => !used.Contains(c) && c.X < 250 && c.Y >= FmaBottom && c.Y < BottomLine
                     && (c.Colour == "cyan" || c.Colour == "magenta" && (Digits(c.Text) || IsMach(c.Text)))))
        {
            used.Add(c);
            string speed = IsMach(c.Text) ? "Mach " + c.Text : c.Text;
            o.Add(c.Colour == "magenta" ? $"Speed target: {speed}, magenta"
                : Math.Abs(c.X - V1X) <= 8 && Math.Abs(c.Y - V1Y) <= 8 ? $"V1: {c.Text}, cyan"
                : $"Selected speed: {speed}, cyan");
        }

        // The altitude: the tape's label nearest the index with the drum's tens label nearest its window; the drum's big
        // digits only repeat it. The drum is green, amber below the BARO minimum (review 2026-10-29: only green was
        // read, so the altitude went unread there), and the line says which.
        static bool Drum(string colour) => colour is "green" or "amber";
        var tapeLabels = cells.Where(IsTapeLabel).ToList();
        var drumTens = cells.Where(c => c.X is >= 658 and < 676 && c.Y is >= 300 and < 480 && Drum(c.Colour)
            && c.Text.Length == 2 && c.Text.All(char.IsDigit)).ToList();
        used.UnionWith(drumTens);
        used.UnionWith(cells.Where(c => c.X is >= 605 and < 658 && c.Y is >= 330 and < 460 && Drum(c.Colour)));
        if (tapeLabels.Count > 0 && drumTens.Count > 0)
        {
            // A label's signed value: below the "000" label the tape's labels are negative (and with no "000" drawn, as NEG says).
            float? zeroY = tapeLabels.FirstOrDefault(c => c.Text == "000")?.Y;
            double Signed(DrawnCell c) => (zeroY is { } z ? c.Y > z : below) ? -int.Parse(c.Text, CultureInfo.InvariantCulture) * 100.0
                : int.Parse(c.Text, CultureInfo.InvariantCulture) * 100.0;
            var tape = tapeLabels.OrderBy(c => Math.Abs(c.Y - TapeIndexY)).First();
            var tens = drumTens.OrderBy(c => Math.Abs(c.Y - DrumWindowY)).First();
            double tapeValue = Signed(tape) + (tape.Y - TapeIndexY) / TapePxPerFoot;
            int feet = PfdAltitude(tapeValue, below, int.Parse(tens.Text, CultureInfo.InvariantCulture), tens.Y);
            o.Add(string.Create(CultureInfo.InvariantCulture, $"Altitude: {feet} feet, {tens.Colour}"));
        }
        // The linear deviation off the scale (the flight to EDDB, level below the vertical profile on the approach): a green half dot
        // at the altitude tape's edge (x 585 to 603, 9 px high: at its top, the profile above the scale) and its figure beside it, green
        // at x 580 ("28", "07"), in hundreds of feet. Which way from the half dot's edge, or, in a draw that holds its shapes away from its
        // texts (1 of 189 on the flight to OTHH), from the end of the tape the figure stands at.
        foreach (var c in cells.Where(c => !used.Contains(c) && c.Colour == "green" && Math.Abs(c.X - LinearDeviationX) <= 4
                     && c.Y is >= FmaBottom and < 640 && Digits(c.Text)).Take(1))
        {
            used.Add(c);
            string side = LinearDeviationDot(capture) is { } dot
                ? dot.Y0 < AltitudeTapeTop + 15 ? "below" : dot.Y1 > AltitudeTapeBottom - 15 ? "above" : ""
                : c.Y < AltitudeTapeTop + 60 ? "below" : c.Y > AltitudeTapeBottom - 60 ? "above" : "";
            o.Add(A350PfdSymbols.DeviationFigure(c.Text.Trim(), side));
        }
        if (A350PfdSymbols.LinearDeviation(capture, TapePxPerFoot) is { } deviation) o.Add(deviation);
        // METRIC ALT: the altitude in meters in the box under the tape ("20" at x 692 y 696 with the field at 81 ft), in the
        // drum's colour.
        foreach (var c in cells.Where(c => !used.Contains(c) && Drum(c.Colour) && c.X is >= 660 and < 720 && c.Y is >= 680 and < 715
                     && c.Text.Trim() is { Length: > 0 } m && m.TrimStart('-').All(char.IsDigit)))
        {
            used.Add(c);
            o.Add($"Altitude in meters: {c.Text.Trim()}, {c.Colour}");
        }

        // The vertical speed, in hundreds of feet a minute beside the altitude tape: above the index climbing. Its value is the
        // pointer's text at x 747 (the scale's numerals at x 721 are marks, above).
        foreach (var c in cells.Where(c => !used.Contains(c) && c.X >= 740 && c.Y is >= FmaBottom and < BottomLine && c.Text.All(char.IsDigit) && c.Text.Length is 1 or 2))
        {
            used.Add(c);
            o.Add($"Vertical speed: {int.Parse(c.Text, CultureInfo.InvariantCulture) * 100} feet per minute {(c.Y < TapeIndexY ? "up" : "down")}, {c.Colour}");
        }
        var baro = cells.Where(c => !used.Contains(c) && c.X is >= 580 and < 720 && c.Y is >= 640 and < 680).ToList();
        if (baro.Count > 0)
        {
            used.UnionWith(baro);
            var label = baro.FirstOrDefault(c => c.Text is "QNH" or "QFE");
            var value = baro.Where(c => c != label).ToList();
            o.Add(label != null && value.Count > 0
                ? UnansweredBaro(value.Select(c => c.Text)) ? $"{label.Text}: not available" : $"{label.Text}: {A350DrawLayout.Speak(value)}"
                : "Baro: " + A350DrawLayout.Speak(baro));
        }

        // The localizer and glideslope deviation (A350PfdDeviation: each scale's diamond against its dots), then the LS block, as 1.2.8
        // read them.
        o.AddRange(A350PfdDeviation.Lines(capture));
        o.AddRange(ls);

        // The radio altitude, under the aircraft symbol.
        foreach (var t in capture.Texts.Where(IsRadioAltitude))
        {
            used.UnionWith(cells.Where(c => c.X == t.X && c.Y == t.Y));
            o.Add($"Radio altitude: {t.Text.Trim()}, {t.ColourName}");
        }

        // The heading scale: labels every 10 degrees, 7.2 px a degree, the index at x 356.
        // With TRK/FPA selected on the FCU the scale's target is a track (the FMA's TRACK or FPA; the captures: the bug at 323 with
        // the FCU's TRK 323 and the heading 318), else the selected heading.
        string target = o.Any(l => l.StartsWith("FMA lateral: TRACK", StringComparison.Ordinal) || l.StartsWith("FMA vertical: FPA", StringComparison.Ordinal))
            ? "Selected track" : "Selected heading";
        var scale = cells.Where(c => c.Y is >= 725 and < 750 && c.Colour == "white" && c.Text.Length <= 2 && c.Text.All(char.IsDigit)).ToList();
        if (scale.Count > 0)
        {
            used.UnionWith(scale);
            double At(float x) => scale.OrderBy(c => Math.Abs(c.X - x)).First() is var l
                ? (int.Parse(l.Text, CultureInfo.InvariantCulture) * 10 + (x - l.X) / HeadingPxPerDegree + 360) % 360 : 0;
            // With every IR failed the scale is the GPS's track, "GPS TRK" and "TRUE" drawn over it (OTHH, 2026-12-25).
            bool gps = Word("GPS TRK"), trueNorth = Word("TRUE");
            o.Add($"{(gps ? "GPS track" : "Heading")}: {Degrees(At(HeadingIndexX))}{(trueNorth ? ", true" : "")}");   // three digits, as the selected heading

            bool Word(string word)
            {
                var drawn = cells.Where(c => !used.Contains(c) && c.Text.Trim() == word && c.Y is >= 650 and < 690).ToList();
                used.UnionWith(drawn);
                return drawn.Count > 0;
            }

            static string Degrees(double d) => ((int)Math.Round(d) % 360 + 360) % 360 is var h ? h.ToString("000", CultureInfo.InvariantCulture) : "";
            // The selected heading: its bug on the scale, or the cyan number beside the scale while the target is off it (taken above).
            if (offScaleHeading.Count > 0)
                o.Add($"{target}: {offScaleHeading[0].Text}, cyan");
            else if (SelectedHeadingBug(capture) is { } bug)
                o.Add($"{target}: {Degrees(At(bug))}, cyan");
            if (A350PfdSymbols.Track(capture, At) is { } track)
                o.Add($"Track: {Degrees(track)}, green");
            // The LS course's pin; where its number is drawn too it is read above, with the LS block.
            if (!ls.Any(l => l.StartsWith("LS course:", StringComparison.Ordinal)) && A350PfdSymbols.LsCourse(capture, At) is { } course)
                o.Add($"LS course: {Degrees(course)}, magenta");
        }
        else if (offScaleHeading.Count > 0)
            o.Add($"{target}: {offScaleHeading[0].Text}, cyan");

        // The flap indication at the bottom: "S" and "F" labels and the configuration, cyan while moving.
        // 2.0.0 draws the parking brake as the memo "PARK BRK" in green at the bottom left (five spaces between its words): a line
        // of its own, said once.
        var parkMemo = cells.Where(c => c.X < 330 && c.Y >= 900 && ParkBrakeMemo.IsMatch(c.Text)).ToList();
        used.UnionWith(parkMemo);
        // The indicator's own letters (white "S" at x 46, y 919 and "F" at x 255, y 1000) are labels the Flaps line covers: never a
        // line, also once the position is gone (the flight to EDDB: "S, white" and "F, white" with the flaps up after the landing).
        used.UnionWith(cells.Where(c => c.X < 330 && c.Y >= 900 && c.Text.Trim() is "S" or "F"));
        var flaps = cells.Where(c => c.X < 330 && c.Y >= 900 && !used.Contains(c)).ToList();
        if (flaps.Count > 0)
        {
            used.UnionWith(flaps);
            o.Add("Flaps: " + A350DrawLayout.Speak(flaps));
        }
        // The same symbol's speed brake pointer and ground spoiler arrow, shapes with no text.
        if (A350PfdSpeedBrake.Line(capture) is { } brake)
            o.Add(brake);
        if (parkMemo.Count > 0)
            o.Add("Parking brake: on");
        o.AddRange(A350PfdSymbols.LowerPart(capture));

        // The take-off trim reminder and the FMS's CG beside the trim scale: their lines are taken here and said with the rest, so the
        // amber reminder is still a flag, said as it appears.
        var trimLines = TakeOffTrim(cells, used);

        // Everything else as drawn: flags, messages, the line under the heading scale. A two-line message there is one
        // text (OUT OF over RANGE, red, beside the white T.O THS), placed between its lines so it reads in its row; so is one
        // at the attitude's centre (AUTO EMER DES over ENGAGED or IN 12 S, red, 30 px apart at x 359; 2026-11-03).
        var rest = AsSeen(cells.Where(c => !used.Contains(c)).ToList());
        foreach (var upper in rest.Where(c => c.Y >= BottomLine || Math.Abs(c.X - HeadingIndexX) <= 6).OrderBy(c => c.Y).ToList())
            if (rest.Contains(upper) && rest.FirstOrDefault(c => c != upper && c.Colour == upper.Colour && Math.Abs(c.X - upper.X) <= 6
                    && c.Y - upper.Y is >= 12 and <= 30) is { } lower)
            {
                rest.Remove(lower);
                rest[rest.IndexOf(upper)] = upper with { Text = upper.Text + " " + lower.Text, Y = (upper.Y + lower.Y) / 2 };
            }
        // The speed's source over "SPD", on two lines beside its tape (with every ADR failed "ISIS", then "BKUP"): one text.
        foreach (var source in rest.Where(c => c.Text.Trim() is "ISIS" or "BKUP").ToList())
            if (rest.FirstOrDefault(c => c.Text.Trim() == "SPD" && c.Colour == source.Colour && Math.Abs(c.X - source.X) <= 6 && c.Y - source.Y is > 0 and <= 40) is { } speed)
            {
                rest.Remove(speed);
                rest[rest.IndexOf(source)] = source with { Text = source.Text.Trim() + " SPD" };
            }
        // The red RA is the radio altimeter's flag; heard alone it is the TCAS's word.
        for (int i = 0; i < rest.Count; i++)
            if (rest[i] is { Colour: "red" } ra && ra.Text.Trim() == "RA")
                rest[i] = ra with { Text = "Radio altimeter flag: RA" };
        int restFrom = o.Count;
        foreach (var row in A350DrawLayout.Rows(rest.Select(ToText)))
            foreach (var line in FlagsApart(row))
                o.Add(A350DrawLayout.Speak(line));
        o.AddRange(trimLines);
        return new PfdRead(o, restFrom);
    }

    /// <summary>Where the take-off trim reminder's row is drawn ("T.O", "THS", "FOR" at x 352 to 455, its figure and "%" at x 573).</summary>
    private const float TrimRowY = 896;

    /// <summary>The take-off trim reminder at the bottom (the flight to EDDB: "T.O" "THS" "FOR" white, the trim's figure, "%" cyan): one
    /// line in the cockpit's words, in the figure's color (amber while it disagrees with the FMS, green once it agrees, white after the
    /// landing). Beside the trim scale on the right the FMS's CG, a magenta figure and a cyan "%" at x 750 to 780 that moves with the
    /// scale (y 810 with the trim at 41.1 %, y 892 at 26.3 %): its own line. The cells read are taken.</summary>
    private static List<string> TakeOffTrim(List<DrawnCell> cells, HashSet<DrawnCell> used)
    {
        var lines = new List<string>();
        var row = cells.Where(c => !used.Contains(c) && Math.Abs(c.Y - TrimRowY) <= 8 && c.X is >= 340 and < 620).OrderBy(c => c.X).ToList();
        var words = row.Where(c => c.Colour == "white").ToList();
        // The figure: its own cell, or the white words' last when drawn in their color (after the landing "T.O THS FOR 41.1").
        string label = string.Join(" ", words.Select(c => c.Text.Trim()));
        if (label.StartsWith(TrimWords, StringComparison.Ordinal))
        {
            var figure = row.FirstOrDefault(c => c.Colour != "white" && TrimFigure.IsMatch(c.Text.Trim()));
            string value = figure?.Text.Trim() ?? label[TrimWords.Length..].Trim();
            if (TrimFigure.IsMatch(value))
            {
                var percent = row.FirstOrDefault(c => c.Text.Trim() == "%");
                used.UnionWith(words);
                if (figure != null) used.Add(figure);
                if (percent != null) used.Add(percent);
                lines.Add($"{TrimWords}: {value}{(percent != null ? " %" : "")}, {figure?.Colour ?? "white"}");
            }
        }
        foreach (var cg in cells.Where(c => !used.Contains(c) && c.Colour == "magenta" && c.X is >= 735 and < 775 && c.Y >= 760
                     && TrimFigure.IsMatch(c.Text.Trim())).ToList())
        {
            var percent = cells.FirstOrDefault(c => !used.Contains(c) && c.Text.Trim() == "%" && Math.Abs(c.Y - cg.Y) <= 8 && c.X - cg.X is > 0 and < 45);
            used.Add(cg);
            if (percent != null) used.Add(percent);
            lines.Add($"FMS CG: {cg.Text.Trim()}{(percent != null ? " %" : "")}, magenta");
        }
        return lines;
    }

    private const string TrimWords = "T.O THS FOR";

    private static readonly System.Text.RegularExpressions.Regex TrimFigure = new(@"^\d+(\.\d+)?$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Flags that share a row but not a place are each their own line: SPD, ATT and ALT at x 117, 327 and 660 are three
    /// flags, one going when its system aligns (red or amber cells more than <see cref="FlagGap"/> px from the one before).</summary>
    private static IEnumerable<IReadOnlyList<DrawnCell>> FlagsApart(IReadOnlyList<DrawnCell> row)
    {
        static bool Warning(DrawnCell c) => c.Colour is "red" or "amber";
        var line = new List<DrawnCell>();
        foreach (var c in row)
        {
            if (line.Count > 0 && Warning(c) && Warning(line[^1]) && c.X - line[^1].X > FlagGap)
            {
                yield return line;
                line = new List<DrawnCell>();
            }
            line.Add(c);
        }
        if (line.Count > 0) yield return line;
    }

    private const float FlagGap = 100;

    private static DrawnText ToText(DrawnCell c) => new(c.Text, c.X, c.Y, c.X, c.Y, 0, A350Rgba.Of(c.Colour));

    private static bool Digits(string s) => s.Trim() is { Length: > 0 } t && t.All(char.IsDigit);

    private static readonly System.Text.RegularExpressions.Regex ParkBrakeMemo = new(@"^PARK\s+BRK$", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    private static readonly System.Text.RegularExpressions.Regex MachText = new(@"^\.\d{2,3}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>A metric altitude box's text: meters, then "M" ("1520M").</summary>
    private static readonly System.Text.RegularExpressions.Regex MetricText = new(@"^-?\d+M$", System.Text.RegularExpressions.RegexOptions.Compiled);

}
