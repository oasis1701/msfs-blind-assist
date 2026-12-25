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
    private const int FirstRangePosition = 5;

    private sealed record Control(string Class, float X, float Y, float W, float H)
    {
        public bool Holds(DrawnText t) => t.X >= X && t.X <= X + W && t.Y >= Y && t.Y <= Y + H;
        public float Cx => X + W / 2;
        public float Cy => Y + H / 2;
        public List<DrawnText> Own { get; } = new();
        public int Index { get; init; }
    }

    /// <summary>The map's marks by their sprites in ND's atlas (image number differs per session), as MapMarkerLayer draws them.</summary>
    private static readonly (string Name, float AtlasX, float AtlasY, float W, float H)[] Marks =
    {
        ("Flag", 115, 9, 18, 26), ("Cross", 149, 11, 23, 23),
    };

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
    public static IReadOnlyList<MfdLine> Read(A350DrawCapture capture, int? mode = null, int? range = null, bool trackSelected = false)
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
            int end = e + 1 < capture.Elements.Count ? capture.Elements[e + 1].TextStart : el.TextStart;
            for (int i = Math.Max(0, el.TextStart); i < end && i < texts.Count; i++)
                if (Plain(texts[i])) c.Own.Add(texts[i]);
            controls.Add(c);
        }

        var taken = new HashSet<DrawnText>();
        void Take(IEnumerable<DrawnText> shown)
        {
            foreach (var t in shown) taken.Add(t);
        }
        static string Words(IEnumerable<DrawnText> shown) => string.Join(" ", shown.Select(t => Word(t.Text)));

        var lines = new List<(float Y, float X, MfdLine Line)>();
        var menu = new List<MfdLine>();
        foreach (var c in controls.Where(c => c.Class == "DropdownButtonUI" && c.Own.Any(c.Holds)))
        {
            var own = c.Own.Where(c.Holds).ToList();
            Take(own);
            menu.Add(new MfdLine("menu", own[0].ColourName == "white" ? Words(own) : $"{Words(own)}, {own[0].ColourName}", c.Cx, c.Cy));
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

        // The option boxes: the name is the box's own text, just right of a small box. Cyan is the one chosen.
        foreach (var c in controls.Where(c => c.Class == "BaseUICheckbox" && c.Own.Count > 0))
        {
            Take(c.Own);
            lines.Add((c.Y, c.X, new MfdLine("option", c.Own[0].ColourName == "cyan" ? $"{Words(c.Own)}, selected" : Words(c.Own), c.Cx, c.Cy)));
        }

        // The title a waypoint's menu has above its items: its name, just above the first, its colour the waypoint's.
        if (menu.Count > 0 && tabs.Count == 0 && controls.FirstOrDefault(c => c.Class == "DropdownButtonUI" && c.Own.Any(c.Holds)) is { } first)
        {
            var title = nd.Where(t => Plain(t) && !taken.Contains(t))
                .FirstOrDefault(t => t.X >= first.X - 8 && t.X <= first.X + first.W && first.Y - t.Y is >= 0 and <= 30);
            if (title != null)
            {
                taken.Add(title);
                menu.Insert(0, new MfdLine("text", $"{Word(title.Text)}, {title.ColourName}", -1, -1));
            }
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
            string name = label.Count > 0 ? Words(label) : tab switch { "MAP DATA" => "Map item", "ARPT SEL" => "Airport", _ => "Field" };
            lines.Add((c.Y, c.X, new MfdLine("field", $"{name}: {Words(value.Concat(after))}, {value[0].ColourName}", c.Cx, c.Cy)));
            // A dropdown's box is wider than its text box: the part beyond it is the arrow, which opens the list a click in the
            // text box does not (live: it starts typing).
            if (c.Class == "BaseUITextBox" && controls.LastOrDefault(o => o.Class == "DropdownTextBox" && o.Index < c.Index && o.X <= c.X && o.X + o.W > c.X + c.W + 8) is { } box)
                lines.Add((c.Y + 0.5f, c.X, new MfdLine("button", $"{name} list button", (c.X + c.W + box.X + box.W) / 2, box.Cy)));
        }

        // What else the panel draws, by rows, under the tabs.
        if (tabs.Count > 0)
        {
            float top = tabs.Min(c => c.Y);
            var rest = nd.Where(t => Plain(t) && !taken.Contains(t) && t.Y >= top).ToList();
            foreach (var t in rest) taken.Add(t);
            // A white row of dashes under a figure is a placeholder the panel draws over, not a reading (RWY 04, TORA 3350).
            foreach (var row in A350DrawLayout.Rows(rest.Where(t => !(t.ColourName == "white" && Word(t.Text) == "none")).Select(t => t with { Text = Word(t.Text) })))
                lines.Add((row[0].Y, row[0].X, new MfdLine("text", A350DrawLayout.Speak(row), -1, -1)));
        }

        // A range map's names, as far as a click lands on them: the flight plan's and the navaids, untransformed in the map's
        // area. Red and amber are the ND's flags; a figure is a scale's. Each once, its nearest; the ANF's are its own (below).
        // On 2.0.0 a range map draws its compass as the airport map does (local -3,-517 and -3,-272): its range rings tell it apart.
        var rings = RangeRingLabels(nd);
        bool anfDrawn = tabs.Count > 0 || rings.Count == 0 && A350NdMap.FrameOf(nd) != null;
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
                float symbolY = t.Y + (t.Text.Trim()[0] == '+' ? A350NdMap.TrafficSymbolPixels : -A350NdMap.TrafficSymbolPixels);
                string place = rangeFrame is { } f ? A350NdMap.PlaceNm(f, t.X, symbolY) : "";
                var ident = A350NdMap.TrafficIdentOf(nd, t);
                foreach (var part in ident.Texts) taken.Add(part);
                var (head, tail) = A350NdMap.TrafficWords(ident, capture.Shapes, t);
                names.Add(new MfdLine("text", $"Traffic {head}{(place.Length > 0 ? ": " + place : "")}{tail}, {t.ColourName}", -1, -1));
            }
            // The flight path's symbols with no name of their own, where each lies (ReadNd says what each is: said once, here).
            if (rangeFrame is { } pathFrame)
                foreach (var p in A350NdMap.PathSymbolsOf(capture.Shapes))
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
                names.Add(new MfdLine("map", $"{string.Join(" ", label.Select(t => t.Text.Trim()))}, {at.ColourName}" + (place.Length > 0 ? $": {place}" : ""), at.X, at.Y));
            }
            // ROSE LS's and VOR's receiver block at the top right ("CRS" at 643,69) ends with the station's ident at y 101 (v2_nd_cpt_vor_10's
            // "ALF" at 780,101), inside the map's area: the receiver's, which ReadNd says, never a name on the map.
            bool receiverBlock = nd.Any(t => t.Text.Trim() == "CRS" && t.X >= 560 && Math.Abs(t.Y - 69) <= 8);
            // A bearing pointer's block at a bottom corner (VOR1, its frequency, its distance) is ReadNd's too.
            var pointers = nd.Where(t => t.ColourName == "white" && A350NdMap.IsPointerName(t.Text, t.Y)).ToList();
            foreach (var t in nd.Where(t => Plain(t) && !taken.Contains(t)))
            {
                if (OutsideMap(t) || t.ColourName is "red" or "amber" || rings.Contains(t)) continue;
                if (receiverBlock && t.X >= 560 && t.Y < ReceiverIdentBottom) continue;
                if (pointers.Contains(t) || pointers.Any(p => A350NdMap.InPointerBlock(p.X, p.Y, t.X, t.Y))) continue;
                string name = t.Text.Trim();
                // The cross-track error beside the aircraft symbol is no name: ReadNd says it.
                if (A350NdMap.IsCrossTrack(name, t.ColourName, t.X, t.Y)) continue;
                // POSITION/TIME's marker on the path, its time in brackets as a pseudo waypoint's name is: the rule below wants a letter.
                if (A350NdMap.TimeMarker.Match(name) is { Success: true } marker)
                    name = "Time marker " + marker.Groups[1].Value;
                else if (name.Length < 2 || name.Contains(' ') || !name.Any(char.IsLetter) || A350NdMap.IsRadarMode(name))
                    continue;
                if (names.Any(n => n.Spoken.StartsWith(name + ",", StringComparison.Ordinal))) continue;
                taken.Add(t);
                string place = rangeFrame is { } f ? A350NdMap.PlaceNm(f, t.X - NameOffsetX, t.Y - NameOffsetY) : "";
                names.Add(new MfdLine("map", $"{name}, {t.ColourName}" + (place.Length > 0 ? $": {place}" : ""), t.X, t.Y));
            }
        }

        var shown = A350GroundDisplays.ReadNd(capture, taken.Contains, trackSelected).ToList();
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
        if (button != null && (anf || tabs.Count > 0))
            o.Add(new MfdLine("button", FunctionButton, button.Cx, button.Cy));
        o.AddRange(shown.Select(l => new MfdLine("text", l, -1, -1)));
        if (!anfDrawn && mode is >= 0 and <= 3)
            o.Add(new MfdLine("button", AircraftSymbol, MapCentreX, mode == 3 ? ArcCentreY : RoseCentreY));
        o.AddRange(names);

        // The map's names, each where it lies and, on the ND's own screen, where a click lands on it: a menu of what can be
        // done there (a stand, a taxiway on the runway: SET BTV EXIT, a cross, a flag). A name under the function panel or
        // off the screen reads, and needs the map moved first.
        float bottom = tabs.Count > 0 ? tabs.Min(c => c.Y) : 1000;
        var map = A350DrawLayout.Region(texts, new A350Rect(-100000, -100000, 200000, 200000));
        // The landing runway, from the BTV block: its idents give the centreline a taxiway's name is measured along.
        string? landing = shown.FirstOrDefault(l => l.StartsWith("Landing runway: ", StringComparison.Ordinal))?["Landing runway: ".Length..].Split(',')[0];
        foreach (var item in A350NdMap.Items(map, landing))
        {
            bool onScreen = item.X is >= 0 and < NdWidth && item.Y is >= 0 && item.Y < bottom;
            string mark = item.Kind == "Runway" && item.Colour == "cyan" ? " (landing)" : item.IsBtvExit ? " (BTV exit)" : "";
            string said = $"{item.Kind} {item.Name}{mark}, {item.Colour}" + (item.Where is { } where ? $": {where}" : "");
            if (item.OnRunway is { } onRunway) said += $", {onRunway}";
            said += onScreen ? "" : ", off the screen";
            o.Add(onScreen ? new MfdLine("map", said, item.X, item.Y) : new MfdLine("text", said, -1, -1));
        }
        if (A350NdMap.FrameOf(map) is { } frame)
            foreach (var s in capture.Shapes ?? Array.Empty<DrawnShape>())
                foreach (var (name, atlasX, atlasY, w, h) in Marks)
                    if (s.Image > 1 && Mine(s.X0) && Math.Abs(s.X0 - s.PatternX - atlasX) < 1.5f && Math.Abs(s.Y0 - s.PatternY - atlasY) < 1.5f
                        && Math.Abs(s.X1 - s.X0 - w) < 1.5f && Math.Abs(s.Y1 - s.Y0 - h) < 1.5f)
                    {
                        float x = (s.X0 + s.X1) / 2, y = (s.Y0 + s.Y1) / 2;
                        o.Add(new MfdLine("map", A350NdMap.Place(frame, x, y) is { } where ? $"{name}: {where}" : name, x, y));
                    }
        return o;
    }

    /// <summary>Where the selection goes as the page changes, null to leave it: a menu just opened to its first item, an erase dialog to
    /// its question, where a sighted pilot looks.</summary>
    public static int? SelectionFor(IReadOnlyList<MfdLine> before, IReadOnlyList<MfdLine> now)
    {
        static int First(IReadOnlyList<MfdLine> lines, Func<MfdLine, bool> what)
        {
            for (int n = 0; n < lines.Count; n++)
                if (what(lines[n])) return n;
            return -1;
        }
        static bool IsMenu(MfdLine l) => l.Kind == "menu";
        static bool IsDialog(MfdLine l) => l.Kind == "text" && l.Spoken.StartsWith("ERASE ALL ", StringComparison.Ordinal);
        if (First(now, IsMenu) is >= 0 and var menu && First(before, IsMenu) < 0) return menu;
        if (First(now, IsDialog) is >= 0 and var dialog && First(before, IsDialog) < 0) return dialog;
        return null;
    }

    /// <summary>The range map's area: under the ND's top lines, above the vertical display. On 2.0.0 the map reaches the screen's top
    /// (ROSE NAV 10's navaid ALF at 626.54,39.96; PLAN 10's at 688.62,86.78): above y 100 a text the map places, at fractional pixels,
    /// is a name; the ND's fixed lines there (ground speed, wind, the TO box, the receiver block, its flags) stand at whole pixels.</summary>
    private const float MapTop = 100, MapBottom = 760;

    private static bool OutsideMap(DrawnText t) => t.Y < 0 || t.Y >= MapBottom || t.Y < MapTop && A350NdMap.AtWholePixels(t.X, t.Y);

    private static string Word(string text)
    {
        var t = A350MfdPage.Glyphs(text.Trim());
        return t.Length > 0 && t.All(ch => ch is '-' or '.' or ':') ? "none" : t;
    }
}
