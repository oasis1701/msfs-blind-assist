namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// An ND as lines a pilot moves through (pure), as the MFD's are (<see cref="MfdLine"/>), read from the ND's own capture (plan v2-04
/// Task 5: its display's records in its own coordinates, whichever unit and half shows it, the same on both sides; click points in those
/// coordinates, which <see cref="A350NdInput"/> maps onto the unit showing it): a menu open on the map first, then the function panel (the
/// double-arrow button's MAP DATA, LANDING, ARPT SEL and STATUS tabs), then what the ND shows (<see cref="A350GroundDisplays.ReadNd"/>).
/// The ND's controls are the MFD's classes, and each control of every panel is in each draw, hidden or not, some over another
/// panel's texts: a control's own texts are those drawn between it and the next control (<see cref="DrawnElement.TextStart"/>),
/// and a hidden one draws none. Live at VCBI 2026-10-30.
/// </summary>
public static class A350NdPage
{
    /// <summary>The ND's width in its own coordinates (<see cref="A350DrawLayout.NdScreen"/>).</summary>
    private const float NdWidth = 836;

    /// <summary>The double-arrow button (BaseTexturedButton) at the bottom right of the ND: it has no text of its own.</summary>
    public const string FunctionButton = "Functions button";

    /// <summary>The aircraft on a range map: a click there says P.POS and DIR TO.</summary>
    public const string AircraftSymbol = "Aircraft symbol button";

    /// <summary>Where a range map (no ANF) has the aircraft and where a name is drawn from its point: ARC at 404,629; ROSE and PLAN at
    /// 404,379, the range rings' centre (their strokes, 120.5 to 637.5 and 243.5 to 514.5 across in v2_nd_cpt_nav_10). The name offset
    /// is 1.2.8's (live 2026-10-30, VCBI to OMDB against the F-PLN page); no 2.0.0 capture has a route yet.</summary>
    private const float MapCentreX = 404, ArcCentreY = 629, RoseCentreY = 379, NameOffsetX = 11, NameOffsetY = -1;

    /// <summary>One scale for the map's names in every mode, from what the display draws (fix round 1): ROSE's half-range ring label
    /// stands at 233,548, 240.4 px from the rings' centre, and its figure is half the range ("5" at 10 NM). The same pixels hold half the
    /// range in ARC and PLAN: the navaid ALF lies the same 399 px from the aircraft in ARC 10 and ROSE NAV 10 and 400 px from PLAN 10's
    /// centre (v2_nd_cpt_{arc,nav,plan}_10), 8.3 NM in each. (1.2.8's ROSE scale took 241 px for the whole range: twice the distance.)</summary>
    private static readonly float HalfRangePixels = MathF.Sqrt(MathF.Pow(233 - MapCentreX, 2) + MathF.Pow(548 - RoseCentreY, 2));

    /// <summary>The EFIS range knob's positions from 10 NM on, in NM (below them, the zoom).</summary>
    private static readonly int[] RangeNm = { 10, 20, 40, 80, 160, 320, 640 };

    /// <summary>The range knob's first position past the zoom (10 NM).</summary>
    internal const int FirstRangePosition = 5;

    private sealed record Control(string Class, float X, float Y, float W, float H)
    {
        public bool Holds(DrawnText t) => t.X >= X && t.X <= X + W && t.Y >= Y && t.Y <= Y + H;
        public float Cx => X + W / 2;
        public float Cy => Y + H / 2;
        public List<DrawnText> Own { get; } = new();
        public int Index { get; init; }
    }

    /// <summary>The map's marks by their sprites in the ND's 930 by 400 atlas (its image number differs per session), as MapMarkerLayer
    /// draws them. 2.0.0 moved the cross within the atlas (149,11 to 712,101; v2_nd_mapdata_cross) and kept its size; its flag stands at
    /// 679,100 (v2_nd_cross_flag).</summary>
    private static readonly (string Name, (float X, float Y) Atlas, float W, float H)[] Marks =
    {
        ("Flag", (679, 100), 18, 26), ("Cross", (712, 101), 23, 23),
    };

    private const float MarkAtlasW = 930, MarkAtlasH = 400;

    /// <summary>The mark a shape draws, or null for any other shape.</summary>
    private static string? MarkOf(DrawnShape s)
    {
        static bool Near(float a, float b) => Math.Abs(a - b) < 1.5f;
        if (s.Image <= 1 || s.PatternW != MarkAtlasW || s.PatternH != MarkAtlasH) return null;
        foreach (var (name, atlas, w, h) in Marks)
            if (Near(s.X1 - s.X0, w) && Near(s.Y1 - s.Y0, h)
                && Near(s.X0 - s.PatternX, atlas.X) && Near(s.Y0 - s.PatternY, atlas.Y))
                return name;
        return null;
    }

    /// <summary>The range rings' labels, cyan and untransformed (v2_nd_cpt_*: ARC's half and three-quarter range at 193,534 and
    /// 612,534, 98,460 and 708,460; ROSE's and PLAN's quarter and half range at 318,462 and 233,548).</summary>
    private static readonly (float X, float Y, bool Arc, float OfRange)[] RingPlaces =
    {
        (193, 534, true, 0.5f), (612, 534, true, 0.5f), (98, 460, true, 0.75f), (708, 460, true, 0.75f),
        (318, 462, false, 0.25f), (233, 548, false, 0.5f),
    };

    private const float RingReach = 3;

    private static bool IsRingLabel(DrawnText t, (float X, float Y, bool Arc, float OfRange) place) =>
        t.ColourName == "cyan" && Math.Abs(t.X - place.X) <= RingReach && Math.Abs(t.Y - place.Y) <= RingReach
        && Math.Abs(t.X - t.LocalX) < 0.5f && Math.Abs(t.Y - t.LocalY) < 0.5f && IsFigure(t.Text);

    private static bool IsFigure(string text) => text.Trim() is { Length: > 0 } s && s.All(ch => char.IsDigit(ch) || ch == '.');

    /// <summary>The range rings' labels a range map draws (none on the airport map, whose one scale label stands near ROSE's half range
    /// ring, alone): ARC's when its half range pair is drawn, ROSE's or PLAN's when both of its labels are.</summary>
    internal static IReadOnlyList<DrawnText> RangeRingLabels(IReadOnlyList<DrawnText> texts)
    {
        var arc = texts.Where(t => RingPlaces.Any(p => p.Arc && IsRingLabel(t, p))).ToList();
        if (arc.Count(t => RingPlaces.Any(p => p.Arc && p.OfRange == 0.5f && IsRingLabel(t, p))) >= 2) return arc;
        var rose = texts.Where(t => RingPlaces.Any(p => !p.Arc && IsRingLabel(t, p))).ToList();
        return rose.Count >= 2 ? rose : Array.Empty<DrawnText>();
    }

    /// <summary>The mode the ND draws, as the mode knob numbers it (0 ROSE LS, 1 ROSE VOR, 2 ROSE NAV, 3 ARC, 4 PLAN), or null where its
    /// draw does not say (the airport map loading draws no compass): ARC's compass labels at local -3,-517, PLAN's N, E, S and W, ROSE's
    /// compass at local -3,-272 with the receiver's own name at the top right on LS ("ILS2") and VOR ("VOR1"), none on NAV
    /// (v2_nd_cpt_{ls,vor,nav,arc,plan}_10).</summary>
    public static int? ModeOf(A350DrawCapture capture)
    {
        var texts = capture.Texts.Where(t => !string.IsNullOrWhiteSpace(t.Text) && A350DrawLayout.NdScreen.Contains(t.X, t.Y)).ToList();
        if (texts.Any(t => t.ColourName == "white" && Math.Abs(t.LocalX + 3) < 0.5f && Math.Abs(t.LocalY + 517) < 0.5f)) return 3;
        if (texts.Any(t => A350NdMap.IsPlanLetter(t) && t.Text.Trim() == "N") && texts.Any(t => A350NdMap.IsPlanLetter(t) && t.Text.Trim() == "S")) return 4;
        if (!texts.Any(t => t.ColourName == "white" && Math.Abs(t.LocalX + 3) < 0.5f && Math.Abs(t.LocalY + 272) < 0.5f)) return null;
        var receiver = texts.FirstOrDefault(t => t.ColourName == "white" && Math.Abs(t.X - ReceiverX) <= 12 && Math.Abs(t.Y - ReceiverY) <= 8)?.Text.Trim();
        return receiver switch
        {
            { } r when r.StartsWith("VOR", StringComparison.Ordinal) => 1,
            { } r when r.StartsWith("ILS", StringComparison.Ordinal) || r.StartsWith("GLS", StringComparison.Ordinal)
                || r.StartsWith("FLS", StringComparison.Ordinal) || r.StartsWith("MLS", StringComparison.Ordinal) => 0,
            _ => 2,
        };
    }

    /// <summary>Where ROSE LS and ROSE VOR name their receiver: "ILS2", "VOR1" at 586,36; the block's last row, the ident, ends above
    /// y 110.</summary>
    private const float ReceiverX = 586, ReceiverY = 36, ReceiverIdentBottom = 110;

    /// <summary>The airport map's scale labels (ARC's; ROSE and PLAN draw half of each: <see cref="A350NdMap"/>) by the range knob's
    /// zoom position (v2_nd_cpt_arc_anf_{0_5,1,2,5}: positions 1 to 4; v2_nd_cpt_plan_zoom_airport's "0.1" is position 0).</summary>
    private static readonly IReadOnlyDictionary<string, int> ZoomPositions = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["0.2"] = 0, ["0.5"] = 1, ["1"] = 2, ["2"] = 3, ["5"] = 4,
    };

    private static readonly IReadOnlyDictionary<string, string> HalfZoomLabel = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["0.1"] = "0.2", ["0.25"] = "0.5", ["0.5"] = "1", ["1"] = "2", ["2.5"] = "5",
    };

    /// <summary>The range the ND draws, as the range knob numbers it (0 to 4 the zoom, then 10 NM up), or null where its draw does not
    /// say (the airport map loading): a range map's from its rings' labels (ARC's half range at 193,534, ROSE's and PLAN's at 233,548:
    /// "5" at 10 NM, v2_nd_cpt_arc_{10..320}), the airport map's from its scale label left of the map.</summary>
    public static int? RangeOf(A350DrawCapture capture)
    {
        var texts = capture.Texts.Where(t => !string.IsNullOrWhiteSpace(t.Text) && A350DrawLayout.NdScreen.Contains(t.X, t.Y)).ToList();
        var rings = RangeRingLabels(texts);
        var half = rings.FirstOrDefault(t => RingPlaces.Any(p => p.OfRange == 0.5f && IsRingLabel(t, p)));
        if (half != null && MSFSBlindAssist.Utils.NumberParsing.TryParseExternal(half.Text.Trim(), out double halfNm))
        {
            int at = Array.IndexOf(RangeNm, (int)Math.Round(halfNm * 2));
            return at >= 0 ? FirstRangePosition + at : null;
        }
        if (rings.Count > 0) return null;
        // The airport map: its scale label, cyan and untransformed left of the map (52,320.5 in ARC; 232,541 in PLAN).
        bool halfLabels = ModeOf(capture) is 0 or 1 or 2 or 4;
        foreach (var t in texts.Where(t => t.ColourName == "cyan" && Math.Abs(t.X - t.LocalX) < 0.5f && t.X < 300 && t.Y is >= 250 and < 760))
        {
            string label = t.Text.Trim();
            if (halfLabels) label = HalfZoomLabel.TryGetValue(label, out var arc) ? arc : "";
            if (ZoomPositions.TryGetValue(label, out int position)) return position;
        }
        return null;
    }

    /// <param name="capture">The ND's own capture (<see cref="A350ShownDisplay.Capture"/>).</param>
    /// <param name="mode">The side's ND mode knob (0 to 2 rose, 3 arc, 4 plan), taken only where the display does not say the mode
    /// (<see cref="ModeOf"/>); null while unread.</param>
    /// <param name="range">The side's ND range knob (0 to 4 the zoom, then 10 NM up), taken only where the display does not say the
    /// range (<see cref="RangeOf"/>); null while unread.</param>
    /// <param name="trackSelected">The FCU in TRK/FPA (L:INI_TRACK_FPA_STATE): the selected mark reads "Selected track"
    /// (<see cref="A350GroundDisplays.ReadNd"/>).</param>
    /// <param name="beams">Where the ND's bars and bearing pointers stand (<see cref="A350NdBeams"/>); null leaves them out.</param>
    public static IReadOnlyList<MfdLine> Read(A350DrawCapture capture, int? mode = null, int? range = null, bool trackSelected = false, A350NdBeams? beams = null) =>
        ReadAll(capture, mode, range, trackSelected, beams).Lines;

    /// <summary>An ND as its status display and its read-out say it: what it shows (<see cref="A350GroundDisplays.ReadNd"/>), and an open
    /// function panel after it in the words of the ND window. (Read as plain rows, its tabs ran together, its fields fell apart and one
    /// of its captions was called the vertical display's: OTHH arrival, 2026-12-24.)</summary>
    public static IReadOnlyList<string> Panel(A350DrawCapture capture, bool trackSelected = false, A350NdBeams? beams = null) =>
        ReadAll(capture, null, null, trackSelected, beams).Panel ?? A350GroundDisplays.ReadNd(capture, trackSelected: trackSelected, beams: beams);

    /// <summary>The window's lines, and with the function panel open the status display's (else null).</summary>
    private static (IReadOnlyList<MfdLine> Lines, IReadOnlyList<string>? Panel) ReadAll(A350DrawCapture capture, int? mode, int? range, bool trackSelected, A350NdBeams? beams)
    {
        mode = ModeOf(capture) ?? mode;
        range = RangeOf(capture) ?? range;
        static bool Mine(float x) => x is >= 0 and < NdWidth;
        var texts = capture.Texts;
        // What lies on the ND's screen: the draw puts texts far off it too ("(ETP)" at 4446, 78572).
        var nd = texts.Where(t => A350DrawLayout.NdScreen.Contains(t.X, t.Y)).ToList();
        // The map's own names go through its transform, never a control's: untransformed, they would stand where they say.
        static bool Plain(DrawnText t) => Math.Abs(t.X - t.LocalX) < 0.5f && Math.Abs(t.Y - t.LocalY) < 0.5f && !string.IsNullOrWhiteSpace(t.Text);

        var controls = new List<Control>();
        for (int e = 0; e < capture.Elements.Count; e++)
        {
            var el = capture.Elements[e];
            if (!Mine(el.X) || el.RectW <= 0 || el.RectH <= 0) continue;
            var c = new Control(el.Class, el.X, el.Y, el.RectW, el.RectH) { Index = e };
            // The draw's last control has no next one to end its texts: of what follows it, what stands in its box (a point's menu is
            // drawn last, its last item the draw's last control: OMDB, 2026-12-25).
            bool last = e + 1 == capture.Elements.Count;
            int end = last ? texts.Count : capture.Elements[e + 1].TextStart;
            for (int i = Math.Max(0, el.TextStart); i < end && i < texts.Count; i++)
                if (Plain(texts[i]) && (!last || c.Holds(texts[i]))) c.Own.Add(texts[i]);
            controls.Add(c);
        }

        var taken = new HashSet<DrawnText>();
        void Take(IEnumerable<DrawnText> shown)
        {
            foreach (var t in shown) taken.Add(t);
        }
        static string Words(IEnumerable<DrawnText> shown) => string.Join(" ", shown.Select(t => Word(t.Text)));

        var lines = new List<(float Y, float X, MfdLine Line)>();
        var menus = MenusOf(controls);
        var menuItems = new List<List<MfdLine>>();
        foreach (var items in menus)
        {
            var read = new List<MfdLine>();
            foreach (var c in items)
            {
                var own = c.Own.Where(c.Holds).ToList();
                Take(own);
                read.Add(new MfdLine("menu", own[0].ColourName == "white" ? Words(own) : $"{Words(own)}, {own[0].ColourName}", FreeX(c, items, menus), c.Cy)
                    { Highlighted = (capture.Shapes ?? Array.Empty<DrawnShape>()).Any(s => IsBoxRound(s, own[0])) });
            }
            menuItems.Add(read);
        }

        var tabs = controls.Where(c => c.Class == "WidgetSwitcherTab" && c.Own.Any(c.Holds)).ToList();
        foreach (var c in tabs)
        {
            var own = c.Own.Where(c.Holds).ToList();
            Take(own);
            lines.Add((c.Y, c.X, new MfdLine("tab", c == tabs[^1] ? $"{Words(own)} tab, selected" : $"{Words(own)} tab", c.Cx, c.Cy)));
        }
        string tab = tabs.Count > 0 ? Words(tabs[^1].Own.Where(tabs[^1].Holds)) : "";

        // A DualTextButton holds its two lines and the star between them, drawn out of order ("ERASE", "TMPY", "*").
        foreach (var c in controls.Where(c => c.Class is "BaseUIButton" or "DualTextButton" && c.Own.Any(c.Holds)))
        {
            var own = c.Own.Where(c.Holds).OrderBy(t => c.Class == "DualTextButton" ? t.Y : 0).ToList();
            Take(own);
            // ARPT SEL's three at the right hold the flight plan's airports once there is one: ORIGIN, DEST and ALTN, top down.
            string word = Words(own);
            if (tab == "ARPT SEL" && c.X > 640)
                word = (c.Y < 870 ? "Origin" : c.Y < 930 ? "Destination" : "Alternate") is var place && word is "ORIGIN" or "DEST" or "ALTN" ? word : $"{place} {word}";
            lines.Add((c.Y, c.X, new MfdLine("button", own[0].ColourName == "white" ? $"{word} button" : $"{word} button, {own[0].ColourName}", c.Cx, c.Cy)));
        }

        // The option boxes: the name is the box's own text, just right of a small box. Cyan is the one chosen, yellow in a temporary plan
        // (the DIR TO panel's, live 2026-12-25). A figure's box after an option is drawn with the option's texts: none of its name.
        // The DIR TO panel is drawn over the function panel's (live 2026-12-25, both at once in the cockpit): its lines come before the tabs.
        float tabsTop = tabs.Count > 0 ? tabs.Min(c => c.Y) : 0;
        float InDirTo(float y) => tabs.Count > 0 ? tabsTop - 200 + y / 10 : y;
        (string Name, float Y)? chosen = null;
        foreach (var c in controls.Where(c => c.Class == "BaseUICheckbox" && c.Own.Count > 0))
        {
            var own = c.Own.Where(t => !controls.Any(b => b.Class == "BaseUITextBox" && b.Holds(t))).ToList();
            if (own.Count == 0) continue;
            Take(own);
            bool temporary = own[0].ColourName == "yellow";
            string option = Words(own);
            bool dirTo = option.StartsWith("DIRECT", StringComparison.Ordinal) || option.StartsWith("CRS ", StringComparison.Ordinal);
            if (dirTo && own[0].ColourName != "white") chosen = (option, c.Y);
            lines.Add((dirTo ? InDirTo(c.Y) : c.Y, c.X, new MfdLine("option", Words(own) + (temporary ? ", selected, yellow" : own[0].ColourName == "cyan" ? ", selected"
                : own[0].ColourName != "grey" ? "" : (capture.Shapes ?? Array.Empty<DrawnShape>()).Any(s => IsDotOf(s, own[0])) ? ", selected, grey" : ", grey"), c.Cx, c.Cy)));
        }

        // The title a point's menu has above its items: its name, just above the first, its colour the waypoint's. With the function panel
        // open it is the point's own button's text (NDButton), never a text of the panel's over its list. Of two menus over each other
        // the map's own, which draws no title, is named too.
        var menu = new List<MfdLine>();
        for (int n = 0; n < menus.Count; n++)
        {
            var first = menus[n][0];
            // A box's own list has none: over the DIR TO panel's lay DB410 of the map, "Menu of DB410" (live 2026-12-25).
            bool boxList = controls.Any(c => c.Class == "DropdownTextBox" && Math.Abs(c.Y + c.H - first.Y) <= 4 && Math.Abs(c.X - first.X) <= 4);
            var title = boxList ? null : nd.Where(t => Plain(t) && !taken.Contains(t))
                .FirstOrDefault(t => t.X >= first.X - 8 && t.X <= first.X + first.W && first.Y - t.Y is >= 0 and <= 30
                    && (tabs.Count == 0 || controls.Any(c => c.Class == "NDButton" && c.Own.Contains(t))));
            if (title != null)
            {
                taken.Add(title);
                menu.Add(new MfdLine("text", $"{MenuOf}{Word(title.Text)}, {title.ColourName}", -1, -1));
            }
            else if (menus.Count > 1 && menuItems[n].Any(i => i.Spoken.Split(',')[0] == MapMenuItem)) menu.Add(new MfdLine("text", MenuOf + "the map", -1, -1));
            menu.AddRange(menuItems[n]);
        }

        // The fields: what is in the box is the value, a white text left of it the name, a text right of it the rest of the
        // reading ("M FROM THRESHOLD"). A dropdown's box holds a smaller text box, which draws the texts.
        foreach (var c in controls.Where(c => c.Class is "DropdownTextBox" or "BaseUITextBox" && c.Own.Any(t => c.Holds(t))))
        {
            var value = c.Own.Where(c.Holds).OrderBy(t => t.X).ToList();
            var label = c.Own.Where(t => !c.Holds(t) && t.X < c.X).OrderBy(t => t.X).ToList();
            var after = c.Own.Where(t => !c.Holds(t) && t.X >= c.X).ToList();
            Take(c.Own);
            // A unit or a word drawn after the panel's next control can still end the field's row ("FROM THRESHOLD").
            if (label.Count > 0 && value.Count > 0)
            {
                var row = nd.Where(t => Plain(t) && !taken.Contains(t) && Math.Abs(t.Y - value[0].Y) <= 12 && t.X >= c.X + c.W).ToList();
                Take(row);
                after.AddRange(row);
            }
            after = after.OrderBy(t => t.X).ToList();
            float top = c.Y;
            string reads = Words(value.Concat(after));
            string name = label.Count > 0 ? Words(label) : tab switch { "MAP DATA" => "Map item", "ARPT SEL" => "Airport", _ => "Field" };
            // The DIR TO panel: its waypoint's box has its name on the row, drawn before the box; its course's box is the chosen option's,
            // CRS IN's or CRS OUT's, though it always stands beside CRS IN.
            if (chosen is { } option && label.Count == 0)
            {
                if (nd.FirstOrDefault(t => t.Text.Trim() == DirectTo && Math.Abs(t.Y - value[0].Y) <= 12 && t.X < c.X + c.W) is { } its)
                {
                    taken.Add(its);
                    name = DirectTo;
                    top = InDirTo(c.Y);
                }
                else if (option.Name.StartsWith("CRS ", StringComparison.Ordinal) && c.X >= CourseBoxLeft)
                {
                    name = option.Name;
                    top = InDirTo(option.Y) + 0.5f;
                    reads = CourseSign.Replace(reads, "°");
                }
            }
            // With a temporary plan the DIR TO panel's course box stays on the screen, over the vertical display, though the panel is closed
            // (EMER2F not inserted yet, OMDB, 2026-12-25: "244°").
            else if (name == "Field" && c.X >= CourseBoxLeft && CourseSign.IsMatch(reads))
            {
                name = "DIR TO course";
                reads = CourseSign.Replace(reads, "°");
            }
            lines.Add((top, c.X, new MfdLine("field", $"{name}: {reads}, {value[0].ColourName}", c.Cx, c.Cy)));
            // A dropdown's box is wider than its text box: the part beyond it is the arrow, which opens the list a click in the
            // text box does not (live: it starts typing).
            if (c.Class == "BaseUITextBox" && controls.LastOrDefault(o => o.Class == "DropdownTextBox" && o.Index < c.Index && o.X <= c.X && o.X + o.W > c.X + c.W + 8) is { } box)
                lines.Add((top + 0.5f, c.X, new MfdLine("button", $"{name} list button", (c.X + c.W + box.X + box.W) / 2, box.Cy)));
        }

        // What else the panel draws, by rows, under the tabs.
        if (tabs.Count > 0)
        {
            float top = tabs.Min(c => c.Y);
            var rest = nd.Where(t => Plain(t) && !taken.Contains(t) && t.Y >= top).ToList();
            foreach (var t in rest) taken.Add(t);
            // A white row of dashes under a figure is a placeholder the panel draws over, not a reading (RWY 04, TORA 3350).
            var rows = A350DrawLayout.Rows(rest.Where(t => !(t.ColourName == "white" && Word(t.Text) == "none")).Select(t => t with { Text = Word(t.Text) }));
            for (int r = 0; r < rows.Count; r++)
            {
                if (r + 1 < rows.Count && IsHeadings(rows[r], rows[r + 1]))
                {
                    // STATUS's databases: each heading with the value drawn under it, in the heading's place.
                    foreach (var (heading, value) in rows[r].Zip(rows[r + 1]))
                        lines.Add((heading.Y, heading.X, new MfdLine("text", $"{heading.Text}: {value.Text}, {value.Colour}", -1, -1)));
                    r++;
                }
                else lines.Add((rows[r][0].Y, rows[r][0].X, new MfdLine("text", PanelRow(rows[r]), -1, -1)));
            }
        }

        // A range map's names, as far as a click lands on them: the flight plan's and the navaids, untransformed in the map's
        // area. Red and amber are the ND's flags; a figure is a scale's. Each once, its nearest; the ANF's are its own (below).
        // On 2.0.0 a range map draws its compass as the airport map does (local -3,-517 and -3,-272): its range rings tell it apart.
        var rings = RangeRingLabels(nd);
        bool anfDrawn = tabs.Count > 0 || rings.Count == 0 && (A350NdMap.FrameOf(nd) != null || A350NdMap.HasAirportTitle(nd));
        var names = new List<MfdLine>();
        var placedPath = new List<string>();
        if (!anfDrawn)
        {
            bool roseOrPlan = mode is >= 0 and <= 2 or 4;
            float cy = roseOrPlan ? RoseCentreY : ArcCentreY;
            float? nm = range is int r && r >= FirstRangePosition && r - FirstRangePosition < RangeNm.Length ? RangeNm[r - FirstRangePosition] : null;
            var rangeFrame = mode != null && nm != null ? new A350NdMap.NdMapFrame(MapCentreX, cy, mode == 4, HalfRangePixels / (nm.Value / 2)) : (A350NdMap.NdMapFrame?)null;
            foreach (var t in nd.Where(t => !taken.Contains(t) && A350NdMap.TrafficText.IsMatch(t.Text.Trim())))
            {
                taken.Add(t);
                string place = rangeFrame is { } f ? A350NdMap.PlaceNm(f, t.X, A350NdMap.TrafficSymbolY(t)) : "";
                var ident = A350NdMap.TrafficIdentOf(capture.Texts, t);   // its speed can lie below the screen's edge
                foreach (var part in ident.Texts) taken.Add(part);
                if (A350GroundDisplays.TrafficHidden(nd, t)) continue;   // behind the vertical display: not on the screen
                var (head, tail) = A350NdMap.TrafficWords(ident, capture.Shapes, t);
                names.Add(new MfdLine("text", $"Traffic {head}{(place.Length > 0 ? ": " + place : "")}{tail}, {t.ColourName}", -1, -1));
            }
            foreach (var (line, parts) in A350NdMap.TrafficAtEdge(capture.Texts))
            {
                foreach (var part in parts) taken.Add(part);
                if (line != null) names.Add(new MfdLine("text", line, -1, -1));
            }
            // The flight path's symbols with no name of their own, where each lies (ReadNd says what each is: said once, here).
            if (rangeFrame is { } pathFrame)
                foreach (var p in A350NdMap.PathSymbolsOf(capture.Shapes).Concat(A350NdMap.CircledOnMap(nd, capture.Shapes)))
                {
                    names.Add(new MfdLine("text", $"{p.Name}, {p.Colour}: {A350NdMap.PlaceNm(pathFrame, p.X, p.Y)}", -1, -1));
                    placedPath.Add($"{p.Name}, {p.Colour}");
                }
            // The plan's runway, the airport's name over the runway's, through a transform of its own.
            foreach (var label in nd.Where(t => !taken.Contains(t) && A350NdMap.IsPlanRunwayLabel(t))
                         .GroupBy(t => (int)MathF.Round(t.X)).Select(g => g.OrderBy(t => t.Y).ToList()))
            {
                var at = label[0];
                if (OutsideMap(at)) continue;
                foreach (var t in label) taken.Add(t);
                string place = rangeFrame is { } f ? A350NdMap.PlaceNm(f, at.X - NameOffsetX, at.Y - NameOffsetY) : "";
                // (A temporary plan draws its runway over the active one's, the same words in the same place.)
                names.Add(new MfdLine("map", $"{string.Join(" ", label.Select(t => t.Text.Trim()).Distinct())}, {at.ColourName}" + (place.Length > 0 ? $": {place}" : ""), at.X, at.Y));
            }
            // ROSE LS's and VOR's receiver block at the top right ("CRS" at 643,69) ends with the station's ident at y 101 (v2_nd_cpt_vor_10's
            // "ALF" at 780,101), inside the map's area: the receiver's, which ReadNd says, never a name on the map.
            bool receiverBlock = nd.Any(t => t.Text.Trim() == "CRS" && t.X >= 560 && Math.Abs(t.Y - 69) <= 8);
            // A bearing pointer's block at a bottom corner (VOR1, its frequency, its distance) is ReadNd's too.
            var pointers = nd.Where(t => A350NdMap.IsPointerName(t.Text, t.Y, t.ColourName)).ToList();
            // What the vertical display or the DIR TO panel covers is no name to press.
            int cover = A350GroundDisplays.CoverOf(capture.Texts);
            var hidden = capture.Texts.Where((t, at) => A350GroundDisplays.NameHidden(t, at, cover)).ToHashSet(ReferenceEqualityComparer.Instance);
            foreach (var t in nd.Where(t => Plain(t) && !taken.Contains(t)))
            {
                if (OutsideMap(t) || hidden.Contains(t) || t.ColourName is "red" or "amber" || rings.Contains(t)) continue;
                if (receiverBlock && t.X >= 560 && t.Y < ReceiverIdentBottom) continue;
                if (pointers.Contains(t) || pointers.Any(p => A350NdMap.InPointerBlock(p.X, p.Y, t.X, t.Y))) continue;
                string name = t.Text.Trim();
                // The cross-track error beside the aircraft symbol is no name: ReadNd says it.
                if (A350NdMap.IsCrossTrack(name, t.ColourName, t.X, t.Y)) continue;
                // POSITION/TIME's marker on the path, its time in brackets as a pseudo waypoint's name is: the rule below wants a letter.
                if (A350NdMap.TimeMarker.Match(name) is { Success: true } marker)
                    name = "Time marker " + marker.Groups[1].Value;
                // A plan's point named by digits alone ("460", the departure's first leg) is one by its symbol.
                else if (name.All(char.IsDigit) && A350NdMap.HasWaypointSymbol(t.X, t.Y, t.ColourName, capture.Shapes, false))
                    name = "Waypoint " + name;
                else if (name.Length < 2 || name.Contains(' ') || !name.Any(char.IsLetter) || A350NdMap.IsRadarMode(name))
                    continue;
                if (A350NdMap.IsNavaid(name, t.X, t.Y, t.ColourName, capture.Shapes)) name = "Navaid " + name;
                if (names.Any(n => n.Spoken.StartsWith(name + ",", StringComparison.Ordinal))) continue;
                taken.Add(t);
                string place = rangeFrame is { } f ? A350NdMap.PlaceNm(f, t.X - NameOffsetX, t.Y - NameOffsetY) : "";
                names.Add(new MfdLine("map", $"{name}, {t.ColourName}" + (place.Length > 0 ? $": {place}" : ""), t.X, t.Y));
            }
        }

        var shown = A350GroundDisplays.ReadNd(capture, taken.Contains, trackSelected, beams).ToList();
        foreach (var path in placedPath)
            shown.Remove(path);
        bool anf = shown.Any(l => l.StartsWith("Map range:", StringComparison.Ordinal));
        var button = controls.LastOrDefault(c => c.Class == "BaseTexturedButton");

        var o = new List<MfdLine>(menu);
        // The erase dialog's question, drawn above its two buttons in the middle of the map, before them.
        if (shown.FirstOrDefault(l => l.StartsWith("ERASE ALL ", StringComparison.Ordinal)) is { } question)
        {
            o.Add(new MfdLine("text", question, -1, -1));
            shown = shown.Where(l => l != question).ToList();
        }
        o.AddRange(lines.OrderBy(l => l.Y).ThenBy(l => l.X).Select(l => l.Line));
        var panel = tabs.Count > 0 ? shown.Concat(o.Select(l => l.Spoken)).ToList() : null;
        if (button != null && (anf || tabs.Count > 0))
            o.Add(new MfdLine("button", FunctionButton, button.Cx, button.Cy));
        o.AddRange(shown.Select(l => new MfdLine("text", l, -1, -1)));
        if (!anfDrawn && mode is >= 0 and <= 3)
            o.Add(new MfdLine("button", AircraftSymbol, MapCentreX, mode == 3 ? ArcCentreY : RoseCentreY));
        o.AddRange(names);

        // The map's names, each where it lies and, on the ND's own screen, where a click lands on it: a menu of what can be
        // done there (a stand, a taxiway on the runway: SET BTV EXIT, a cross, a flag). A name under the function panel or
        // off the screen reads, and needs the map moved first. The airport map ends at the foot of
        // the messages' boxes while the panel is open: a click under it opens nothing (M4 at y 740, OTHH), one on a name behind the boxes
        // does (Taxiway U at y 730, OMDB; both live 2026-12-25).
        float bottom = tabs.Count > 0 ? MapFootOverPanel : 1000;
        var map = A350DrawLayout.Region(texts, new A350Rect(-100000, -100000, 200000, 200000));
        // The landing runway, from the BTV block: its idents give the centreline a taxiway's name is measured along.
        string? landing = shown.FirstOrDefault(l => l.StartsWith("Landing runway: ", StringComparison.Ordinal))?["Landing runway: ".Length..].Split(',')[0];
        foreach (var item in A350NdMap.Items(map, landing))
        {
            bool onScreen = item.X is >= 0 and < NdWidth && item.Y is >= 0 && item.Y < bottom;
            string mark = item.Kind == "Runway" && item.Colour == "cyan" ? " (landing)" : item.IsBtvExit ? " (BTV exit)" : "";
            string said = $"{item.Said}{mark}, {item.Colour}" + (item.Where is { } where ? $": {where}" : "");
            if (item.OnRunway is { } onRunway) said += $", {onRunway}";
            said += onScreen ? "" : ", off the screen";
            o.Add(onScreen ? new MfdLine("map", said, item.X, item.Y) : new MfdLine("text", said, -1, -1));
        }
        if (A350NdMap.FrameOf(map) is { } frame)
            foreach (var s in capture.Shapes ?? Array.Empty<DrawnShape>())
                if (MarkOf(s) is { } name)
                {
                    // "Cross on runway 16R/34L: 6 o'clock, 2.7 km, off the screen": the item it marks, then as a name's own line.
                    float x = (s.X0 + s.X1) / 2, y = (s.Y0 + s.Y1) / 2;
                    bool onScreen = Mine(x) && y >= 0 && y < bottom;
                    string said = name + (A350NdMap.MarkedItem(map, x, y) is { } marked ? $" on {marked}" : "")
                        + (A350NdMap.Place(frame, x, y) is { } where ? $": {where}" : "") + (onScreen ? "" : ", off the screen");
                    o.Add(onScreen ? new MfdLine("map", said, x, y) : new MfdLine("text", said, -1, -1));
                }
        return (o, panel);
    }

    /// <summary>A row of the function panel as named values, as its fields read: white names what follows it, in its value's colour
    /// ("RWY 34L TORA: 4250 M, green"; "RWY: none, green; ROW LDG DIST: 1490 M, green"). A value of dashes alone is "none", without
    /// its unit; a row that starts with no name, or is a name alone, reads as drawn (ARPT SEL's "HAMAD INTL, green").</summary>
    internal static string PanelRow(IReadOnlyList<DrawnCell> row)
    {
        if (row[0].Colour != "white" || row.All(c => c.Colour == "white")) return A350DrawLayout.Speak(row);
        var parts = new List<string>();
        for (int i = 0; i < row.Count;)
        {
            var name = row.Skip(i).TakeWhile(c => c.Colour == "white").ToList();
            var value = row.Skip(i + name.Count).TakeWhile(c => c.Colour != "white").ToList();
            i += name.Count + value.Count;
            if (value.Count == 0) { parts.Add(A350DrawLayout.Speak(name)); continue; }
            // The figures stand in the value's first colour, the unit after them in its own.
            bool empty = value.TakeWhile(c => c.Colour == value[0].Colour).All(c => c.Text == "none");
            string figure = empty ? "none" : string.Join(" ", value.Select(c => c.Text));
            parts.Add($"{string.Join(" ", name.Select(c => c.Text)).TrimEnd(':', ' ')}: {figure}, {value[0].Colour}");
        }
        return string.Join("; ", parts);
    }

    /// <summary>How far under its heading a value is drawn, and how far beside it (STATUS: 34 down, 6 and 28 across).</summary>
    private const float HeadingDrop = 40, HeadingReach = 40;

    /// <summary>Whether a row is headings alone, each with its value under it in the next row.</summary>
    private static bool IsHeadings(IReadOnlyList<DrawnCell> row, IReadOnlyList<DrawnCell> next) =>
        row.Count == next.Count && row.All(c => c.Colour == "white") && next.All(c => c.Colour != "white")
        && row.Zip(next).All(p => p.Second.Y - p.First.Y <= HeadingDrop && Math.Abs(p.Second.X - p.First.X) <= HeadingReach);

    /// <summary>An item only the map's own menu has.</summary>
    private const string MapMenuItem = "MAP DATA";

    /// <summary>The open menus, the one on top first: each is a run of items the draw holds one after the other in one column. One click
    /// can open two, the map's and over it a point's (v2_nd_two_menus); on the arc the open menu is in the draw twice, at one place
    /// (v2_nd_arc_wpt_menu).</summary>
    private static List<List<Control>> MenusOf(IReadOnlyList<Control> controls)
    {
        var menus = new List<List<Control>>();
        Control? last = null;
        foreach (var c in controls.Where(c => c.Class == "DropdownButtonUI" && c.Own.Any(c.Holds)))
        {
            if (last is { } l && c.Index == l.Index + 1 && c.X == l.X && c.Y > l.Y) menus[^1].Add(c);
            else menus.Add(new List<Control> { c });
            last = c;
        }
        menus.Reverse();
        for (int n = menus.Count - 1; n > 0; n--)
            if (menus.Take(n).Any(over => over.Count == menus[n].Count && over.Zip(menus[n]).All(p => p.First.X == p.Second.X && p.First.Y == p.Second.Y))) menus.RemoveAt(n);
        return menus;
    }

    /// <summary>Where across an item a click lands on it alone: its middle, or beside the box of another open menu it shares its height with,
    /// as a click on both could work both. An item another menu covers whole takes no click (-1), unless its own menu is the one on top.</summary>
    private static float FreeX(Control item, List<Control> own, List<List<Control>> menus)
    {
        const float enough = 16;
        var free = new List<(float From, float To)> { (item.X, item.X + item.W) };
        foreach (var o in menus.Where(m => m != own).SelectMany(m => m).Where(o => item.Cy >= o.Y && item.Cy <= o.Y + o.H))
            free = free.SelectMany(f => new[] { (f.From, To: Math.Min(f.To, o.X)), (From: Math.Max(f.From, o.X + o.W), f.To) }).Where(f => f.To - f.From >= enough).ToList();
        if (free.Count == 0) return own == menus[0] ? item.Cx : -1;
        var (from, to) = free.MaxBy(f => f.To - f.From);
        return (from + to) / 2;
    }

    /// <summary>The DIR TO panel's label of its waypoint's box, and where its course's box starts (603, live): right of the function panel's
    /// own boxes.</summary>
    private const string DirectTo = "DIRECT TO";
    private const float CourseBoxLeft = 580;

    /// <summary>The course box's small "d", the degree sign of the aircraft's font, after its figure.</summary>
    private static readonly System.Text.RegularExpressions.Regex CourseSign = new(@"(?<=\d) ?d$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>What a point's menu begins with, its name after it: which point DIR TO or DELETE takes.</summary>
    private const string MenuOf = "Menu of ";

    /// <summary>The window's own last row of a menu on the map, which closes it without choosing.</summary>
    public const string CloseMenu = "Close menu";

    /// <summary>The kind of the <see cref="CloseMenu"/> row.</summary>
    public const string CloseKind = "close";

    /// <summary>The lines with <see cref="CloseMenu"/> after a menu on the map. The function panel's list gets none: the list button that
    /// opened it closes it.</summary>
    public static IReadOnlyList<MfdLine> WithClose(IReadOnlyList<MfdLine> lines)
    {
        if (!MenuOnMap(lines)) return lines;
        var o = lines.ToList();
        o.Insert(o.FindLastIndex(IsMenu) + 1, new MfdLine(CloseKind, CloseMenu, -1, -1));
        return o;
    }

    /// <summary>Whether a menu is open on the map: a list of the function panel hangs under its field, in line with it.</summary>
    public static bool MenuOnMap(IReadOnlyList<MfdLine> lines) =>
        First(lines, IsMenu) is >= 0 and var item && !lines.Any(l => IsFieldOver(l, lines[item]));

    private static bool IsFieldOver(MfdLine l, MfdLine item) => l.Kind == "field" && Math.Abs(l.ClickX - item.ClickX) < 2 && l.ClickY < item.ClickY;

    /// <summary>Where a click closes a menu on the map, best first: beside the menu, clear of every name and of the aircraft, whose clicks
    /// open a menu of their own, and above an open function panel, whose clicks leave the menu open (live 2026-11-21). With the panel
    /// closed 300,860 comes first, below the airport map, where no menu opens.</summary>
    public static IReadOnlyList<(float X, float Y)> PointsBesideMenu(A350DrawCapture capture)
    {
        const float around = 30, step = 40, top = 140, bottom = 700;
        // The items' boxes, and the button of the point whose menu it is: a click there works its menu, too.
        var boxes = capture.Elements.Where(e => e.Class is "DropdownButtonUI" or "NDButton" && e.X is >= 0 and < NdWidth && e.Y is >= 0 and < 1000 && e.RectW > 0 && e.RectH > 0).ToList();
        if (boxes.Count == 0) return Array.Empty<(float, float)>();
        float x0 = boxes.Min(e => e.X) - around, x1 = boxes.Max(e => e.X + e.RectW) + around;
        float y0 = boxes.Min(e => e.Y) - around, y1 = boxes.Max(e => e.Y + e.RectH) + around;
        bool Outside(float x, float y) => x < x0 || x > x1 || y < y0 || y > y1;

        var busy = capture.Texts.Where(t => !string.IsNullOrWhiteSpace(t.Text) && A350DrawLayout.NdScreen.Contains(t.X, t.Y)).Select(t => (t.X, t.Y))
            .Append((MapCentreX, ArcCentreY)).Append((MapCentreX, RoseCentreY)).ToList();
        float Room(float x, float y) => busy.Min(b => MathF.Sqrt(MathF.Pow(b.Item1 - x, 2) + MathF.Pow(b.Item2 - y, 2)));

        var points = new List<(float X, float Y)>();
        for (float y = top; y <= bottom; y += step)
            for (float x = step; x < NdWidth; x += step)
                if (Outside(x, y)) points.Add((x, y));
        var o = points.OrderByDescending(p => Room(p.X, p.Y)).ToList();
        if (!Read(capture).Any(l => l.Kind == "tab") && Outside(300, 860)) o.Insert(0, (300, 860));
        return o;
    }

    /// <summary>How far a menu moves between two readings and is still the same one: the map moves under the aircraft.</summary>
    private const float SameMenuPixels = 40;

    /// <summary>Whether <paramref name="now"/> shows a menu that <paramref name="before"/> did not: none was open, or another one, by its
    /// name, its items or its place. An item turned grey is the same menu's, and so is what a list of the function panel is turned to.</summary>
    private static bool AnotherMenu(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now)
    {
        var a = before.Where(IsMenu).ToList();
        var b = now.Where(IsMenu).ToList();
        if (b.Count == 0 || a.Count == 0) return b.Count > 0;
        if (MenuOnMap(before) != MenuOnMap(now)) return true;
        if (!MenuOnMap(now)) return false;
        return Name(before) != Name(now) || !a.Select(Item).SequenceEqual(b.Select(Item))
            || Math.Abs(a[0].ClickX - b[0].ClickX) > SameMenuPixels || Math.Abs(a[0].ClickY - b[0].ClickY) > SameMenuPixels;

        static string? Name(IReadOnlyList<MfdLine> lines) => lines.FirstOrDefault(IsMenuName)?.Spoken;
        static string Item(MfdLine l) => l.Spoken.Split(", ")[0];
    }

    private static bool IsMenuName(MfdLine l) => l.Kind == "text" && l.Spoken.StartsWith(MenuOf, StringComparison.Ordinal);

    /// <summary>Where the selection goes as the page changes, null to leave it: a menu that comes, the first or another, to its name or
    /// first item, an erase dialog to its question, where a sighted pilot looks. One just closed under the pilot (<paramref name="on"/>, their line in
    /// <paramref name="before"/>): from the function panel's list its field, which shows the pick; else the line it was opened from
    /// (<paramref name="openedFrom"/>), or its nearest neighbour still there.</summary>
    public static int? SelectionFor(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now, int? on = null, A350LinePlace? openedFrom = null)
    {
        if (AnotherMenu(before, now) && First(now, IsMenu) is var menu) return menu > 0 && IsMenuName(now[menu - 1]) ? menu - 1 : menu;
        // A question just asked, or the one left alone once the menu that came over it is closed (OMDB30R's, live 2026-12-25).
        if (First(now, IsDialog) is >= 0 and var dialog && (First(before, IsDialog) < 0 || First(before, IsMenu) >= 0 && First(now, IsMenu) < 0)) return dialog;
        if (IsOver(now) || !IsOver(before) || on is not int i || i < 0 || i >= before.Count || now.Any(l => A350LinePlace.Same(before[i], l)))
            return null;
        // The panel's list hangs under its field, in line with it; a menu on the map has no field above it.
        if (First(before, IsMenu) is >= 0 and var item && First(before, IsField) is >= 0 and var field && First(now, IsField) is >= 0 and var shows
            && A350LinePlace.Same(before[field], now[shows]))
            return shows;
        return openedFrom?.In(now);

        bool IsField(MfdLine l) => IsFieldOver(l, before[item]);
    }

    /// <summary>The line a menu or an erase dialog was opened from, kept while either is shown (the dialog follows the menu);
    /// <paramref name="kept"/> is the one kept so far, until another menu is opened from a line of the page. Null with neither shown.</summary>
    public static A350LinePlace? OpenedFrom(A350LinePlace? kept, IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now, int? on) =>
        !IsOver(now) ? null
        : IsOver(before) && !(AnotherMenu(before, now) && on is int i && i >= 0 && i < before.Count && before[i].ClickX >= 0 && !IsMenu(before[i])) ? kept
        : A350LinePlace.Of(before, on);

    /// <summary>The ND's own messages of <paramref name="now"/> that <paramref name="before"/> did not show (SET PLAN MODE after an airport
    /// was asked for in ARC, ARPT MAP LOADING, FOR BTV:SELECT EXIT): words in capitals, with no value; and the BTV exit just set.</summary>
    public static IReadOnlyList<string> NewMessages(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now) =>
        now.Where(l => l.Kind == "text" && l.ClickX < 0 && (MessageLine.IsMatch(l.Spoken) || A350BtvArming.IsExitRow(l.Spoken))).Select(l => l.Spoken)
            .Except(before.Select(l => l.Spoken)).ToList();

    /// <summary>The airport whose map has just come up where <paramref name="before"/> said ARPT MAP LOADING (a minute and a half at OTHH, live
    /// 2026-12-25), or null.</summary>
    public static string? MapLoaded(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now) =>
        before.Any(IsLoading) && !now.Any(IsLoading) ? now.LastOrDefault(l => l.Kind == "text" && l.Spoken.StartsWith("Airport: ", StringComparison.Ordinal))?.Spoken : null;

    private static bool IsLoading(MfdLine l) => l.Spoken.StartsWith("ARPT MAP LOADING", StringComparison.Ordinal);

    /// <summary>The line the KCCU's arrows stand on in the function panel's open list, or null.</summary>
    public static int? HighlightedOf(IReadOnlyList<MfdLine> lines) => First(lines, l => l.Highlighted) is >= 0 and var at ? at : null;

    /// <summary>Where the airport map ends over the open function panel: the foot of the messages' boxes.</summary>
    private const float MapFootOverPanel = 735;

    // The cyan box round the entry the KCCU's arrows stand on, as wide as the list (ICE-1 of LDG PERF CODE, 2026-12-25: 250 by 37).
    private static bool IsBoxRound(DrawnShape s, DrawnText entry) => s.Kind == "stroke" && A350Rgba.NameOf(s.Colour) == "cyan"
        && s.X1 - s.X0 >= 100 && s.Y1 - s.Y0 is >= 30 and <= 45 && s.X0 < entry.X && s.X1 > entry.X && entry.Y > s.Y0 + 10 && entry.Y < s.Y1;

    // The filled dot before the chosen option, grey with it while the airport's map loads (v2_nd_arpt_loading).
    private static bool IsDotOf(DrawnShape s, DrawnText option) => s.Kind == "fill" && Math.Abs(s.X1 - s.X0 - 20) <= 3
        && s.X0 > option.X - 35 && s.X1 < option.X && Math.Abs((s.Y0 + s.Y1) / 2 - option.Y) <= 14;

    private static readonly System.Text.RegularExpressions.Regex MessageLine = new("^[A-Z]{2,}( [A-Z/:-]+)+, (white|amber|cyan|red)$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static bool IsMenu(MfdLine l) => l.Kind == "menu";
    private static bool IsDialog(MfdLine l) => l.Kind == "text" && l.Spoken.StartsWith("ERASE ALL ", StringComparison.Ordinal);
    private static bool IsOver(IReadOnlyList<MfdLine> lines) => lines.Any(l => IsMenu(l) || IsDialog(l));

    private static int First(IReadOnlyList<MfdLine> lines, Func<MfdLine, bool> what)
    {
        for (int n = 0; n < lines.Count; n++)
            if (what(lines[n])) return n;
        return -1;
    }

    /// <summary>The range map's area: under the ND's top lines, above the vertical display. On 2.0.0 the map reaches the screen's top
    /// (ROSE NAV 10's navaid ALF at 626.54,39.96; PLAN 10's at 688.62,86.78): above y 100 a text the map places, at fractional pixels,
    /// is a name; the ND's fixed lines there (ground speed, wind, the TO box, the receiver block, its flags) stand at whole pixels, the
    /// landing line with an autobrake armed half a pixel off across ("LDG 34L" at 248.5,62, "WET-5" at 372.5,62: it read as a place 47 NM
    /// ahead, OTHH arrival, 2026-12-25).</summary>
    private const float MapTop = 100, MapBottom = 760;

    private static bool OutsideMap(DrawnText t) => t.Y < 0 || t.Y >= MapBottom || t.Y < MapTop
        && (A350NdMap.AtWholePixels(t.X, t.Y) || A350NdMap.AtWholePixels(t.X + 0.5f, t.Y));

    private static string Word(string text)
    {
        var t = A350MfdPage.Glyphs(text.Trim());
        return t.Length > 0 && t.All(ch => ch is '-' or '.' or ':') ? "none" : t;
    }
}
