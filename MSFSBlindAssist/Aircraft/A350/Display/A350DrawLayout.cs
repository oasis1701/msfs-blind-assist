namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>One drawn text as read: trimmed, with its colour's name and its screen position.</summary>
public sealed record DrawnCell(string Text, string Colour, float X, float Y);

/// <summary>A screen rectangle, right and bottom exclusive.</summary>
public readonly record struct A350Rect(float X0, float Y0, float X1, float Y1)
{
    public bool Contains(float x, float y) => x >= X0 && x < X1 && y >= Y0 && y < Y1;
}

/// <summary>
/// Reading order for what a gauge drew: texts grouped into rows (a row is the texts within half a row height of
/// its top text) and read left to right, and the rectangles that cut a gauge into the displays it draws
/// (docs/inibuilds-a350.md "The display units"). A row is spoken with its colours, because on
/// the A350 a colour carries meaning (amber caution, red warning, cyan action, green normal).
/// </summary>
public static class A350DrawLayout
{
    private const float Far = float.MaxValue;

    /// <summary>The center upper unit on 2.0.0 (plan v2-05), each region in its own display's coordinates (measured, every v2_ewd and
    /// v2_sd capture): the engine display at the top of the engine and warning display (class EWD,
    /// above its divider at y 264 to 268), its permanent data line at the bottom (TAT and GW at y 957, FOB at 1015; the system page
    /// ends by y 915), and the warning display on the system display (class SD) under its mailbox.</summary>
    public static readonly A350Rect CtrEngineDisplay = new(0, 0, Far, 270);
    public static readonly A350Rect CtrPermanentData = new(0, 930, Far, Far);
    public static readonly A350Rect CtrWarningDisplay = new(0, 270, Far, Far);

    /// <summary>The system page on the engine and warning display (class EWD), in its own coordinates: under the engine display (to y
    /// 300) and above the permanent data (from y 940), left of x 822 (its title at (40, 307), its content to about y 915).</summary>
    public static readonly A350Rect SystemPage = new(0, 300, 822, 940);

    /// <summary>The ND's screen in its own coordinates (plan v2-04 Task 5, every v2_nd_ capture: the captain's ND at origin 841 of its
    /// inner unit, the first officer's at its unit's left, both drawing the same own coordinates): 836 px wide, 1024 px tall (its
    /// background). The draw also puts texts far off it (the ETP's "(ETP)" at 4446, 78572 at 20 NM) and names below it, which the
    /// screen clips: only what lies on it is read.</summary>
    public static readonly A350Rect NdScreen = new(0, 0, 836, 1024);

    /// <summary>The ND's vertical display at its bottom, in the ND's own coordinates: its range labels at y 789, its altitude labels
    /// from y 800 down, "VIEW ALONG ACFT TRK" at (440, 960) (v2_nd_cpt_arc_10).</summary>
    public static readonly A350Rect NdVerticalDisplay = new(0, 770, 836, 1024);

    public static IReadOnlyList<DrawnText> Region(IEnumerable<DrawnText> texts, A350Rect r) =>
        texts.Where(t => r.Contains(t.X, t.Y)).ToList();

    /// <summary>Non-blank texts as rows in reading order: a row is the texts within half a row height of its top
    /// text, read left to right (live: MFD IRS 3's texts at y 430 and 432 straddled a fixed bucket's edge).</summary>
    public static IReadOnlyList<IReadOnlyList<DrawnCell>> Rows(IEnumerable<DrawnText> texts, float rowHeight = 12)
    {
        var rows = new List<List<DrawnCell>>();
        List<DrawnCell>? row = null;
        float top = 0;
        foreach (var t in texts.Where(t => !string.IsNullOrWhiteSpace(t.Text)).OrderBy(t => t.Y).ThenBy(t => t.X))
        {
            if (row == null || t.Y - top > rowHeight / 2) { row = new List<DrawnCell>(); rows.Add(row); top = t.Y; }
            row.Add(new DrawnCell(t.Text.Trim(), t.ColourName, t.X, t.Y));
        }
        foreach (var r in rows)
        {
            r.Sort((a, b) => a.X.CompareTo(b.X));
            JoinDecimals(r);
        }
        return rows;
    }

    /// <summary>Cells as rows, read exactly as <see cref="Rows(IEnumerable{DrawnText}, float)"/> reads texts: each cell as a text drawn at
    /// its place in its color's name.</summary>
    public static IReadOnlyList<IReadOnlyList<DrawnCell>> Rows(IEnumerable<DrawnCell> cells, float rowHeight = 12) =>
        Rows(cells.Select(c => new DrawnText(c.Text, c.X, c.Y, c.X, c.Y, 0, A350Rgba.Of(c.Colour))), rowHeight);

    /// <summary>A number with a decimal is drawn as two texts, "58." and a smaller "1" anchored a few pixels
    /// away (live: the SD ENG page, the E/WD engine block; 2.0.0's THR "3." and "4" are 5 px apart); they read as one, "58.1".</summary>
    private const float DecimalReach = 5;

    private static void JoinDecimals(List<DrawnCell> row)
    {
        for (int i = 0; i < row.Count; i++)
        {
            var a = row[i];
            if (!a.Text.EndsWith('.') || a.Text.Length < 2 || !char.IsDigit(a.Text[^2])) continue;
            int j = row.FindIndex(b => !ReferenceEquals(b, a) && b.Text.Length <= 2 && b.Text.All(char.IsDigit)
                && Math.Abs(b.X - a.X) <= DecimalReach && b.Colour == a.Colour);
            if (j < 0) continue;
            row[i] = a with { Text = a.Text + row[j].Text };
            row.RemoveAt(j);
            if (j < i) i--;
        }
    }

    /// <summary>A row as spoken: each run of one colour, then that colour ("PARK BRK, green; ON, amber").</summary>
    public static string Speak(IReadOnlyList<DrawnCell> row)
    {
        var parts = new List<string>();
        int i = 0;
        while (i < row.Count)
        {
            int j = i;
            while (j + 1 < row.Count && row[j + 1].Colour == row[i].Colour) j++;
            parts.Add(string.Join(" ", row.Skip(i).Take(j - i + 1).Select(c => c.Text)) + ", " + row[i].Colour);
            i = j + 1;
        }
        return string.Join("; ", parts);
    }
}
