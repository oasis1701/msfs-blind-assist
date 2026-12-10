using System.Globalization;
using System.Text.Json;

namespace MSFSBlindAssist.Aircraft.A220;

/// <summary>
/// The rows of the A220's display windows (PFD, navigation, engine and alerts, systems),
/// built from the aircraft's own data stores as the display agent's <c>stores()</c>
/// returns them: <c>{ ok, s: { af, fcp, fc, lnav, lctp, radio, pfdd, ads, irs, eng, fuel,
/// gear, air, hyd, doors, status, ice, atc } }</c>, each store whole or null.
///
/// These stores are what the display units draw FROM (src/avionics/lib/afdx/*), so a
/// row here is the value on the glass. A field the aircraft has not posted is null and
/// its row is left out, never filled with a zero; a store that is missing says so once.
/// Field meanings were read from the aircraft's own renderers, captured live
/// 2026-12-06 (tools/a220-gen/reference/commbus-stores-2026-12-06.json).
/// Pure; pinned by A220DisplayRowsTests.
/// </summary>
internal static class A220DisplayRows
{
    internal const string NoData = "No data from the aircraft yet. The displays may be off, or the link is still starting.";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---- JSON helpers --------------------------------------------------------

    private static JsonElement? Store(JsonElement s, string key)
        => s.ValueKind == JsonValueKind.Object && s.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Object ? v : null;

    private static double? Num(JsonElement? store, string field)
        => store is { } st && st.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    private static bool? Flag(JsonElement? store, string field)
        => store is { } st && st.TryGetProperty(field, out var v)
            ? v.ValueKind == JsonValueKind.True ? true : v.ValueKind == JsonValueKind.False ? false : null
            : null;

    private static string? Text(JsonElement? store, string field)
    {
        if (store is not { } st || !st.TryGetProperty(field, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.String => string.IsNullOrWhiteSpace(v.GetString()) ? null : v.GetString(),
            JsonValueKind.Number => v.GetDouble().ToString("0.##", Inv),
            _ => null
        };
    }

    private static string F(double v, string fmt = "0") => v.ToString(fmt, Inv);

    /// <summary>The aircraft's colour index beside a value (0 red, 1 amber, 2 white, 3 green,
    /// 4 cyan, 5 grey): only the two that mean something is wrong are said.</summary>
    private static string Caution(JsonElement? store, string colorField) => Num(store, colorField) switch
    {
        0 => ", red",
        1 => ", amber",
        _ => ""
    };

    private static void Add(List<string> rows, string label, double? value, string unit, string fmt = "0", string suffix = "")
    {
        if (value is { } v) rows.Add($"{label}: {F(v, fmt)}{(unit.Length > 0 ? " " + unit : "")}{suffix}");
    }

    private static string Heading(double deg)
    {
        int h = (int)Math.Round(deg) % 360;
        if (h <= 0) h += 360;
        return h.ToString("000", Inv);
    }

    internal static readonly string[] NavSources = { "FMS1", "FMS2", "VOR1", "VOR2", "LOC1", "LOC2" };

    private static string? NavSource(double? source)
        => source is { } s && s >= 0 && s < NavSources.Length ? NavSources[(int)s] : null;

    // ---- PFD -----------------------------------------------------------------

    internal static List<string> Pfd(JsonElement s)
    {
        var rows = new List<string>();
        var afEl = Store(s, "af");
        if (afEl is { } a)
        {
            try
            {
                var af = a.Deserialize<A220Afdx.AutoflightBlock>();
                if (af != null) rows.AddRange(A220Fma.Rows(af));
            }
            catch (JsonException) { }
        }

        var ads = Store(s, "ads"); var fcp = Store(s, "fcp"); var pfd = Store(s, "pfdd"); var irs = Store(s, "irs");
        if (afEl == null && ads == null && pfd == null) { rows.Add(NoData); return rows; }

        // Speed.
        if (Num(ads, "airspeed_indicated") is { } ias)
        {
            string line = $"Speed: {F(ias)} knots";
            if (Num(ads, "airspeed_mach") is { } mach && mach >= 0.4) line += $", Mach {F(mach, "0.00")}";
            if (Flag(fcp, "spd_fms") == true) line += ", FMS speed";
            else if (Flag(fcp, "spd_in_mach") == true && Num(fcp, "spd_sel_mach") is { } sm) line += $", selected Mach {F(sm, "0.00")}";
            else if (Num(fcp, "spd_sel_ias") is { } si) line += $", selected {F(si)}";
            rows.Add(line);
        }

        // Altitude, in the unit the FCP is set to (the PFD shows both in metres mode).
        bool metres = Flag(fcp, "alt_in_m") == true;
        if (Num(ads, "altitude") is { } alt)
        {
            string line = metres && Num(ads, "altitude_m") is { } am
                ? $"Altitude: {F(am)} metres ({F(alt)} feet)" : $"Altitude: {F(alt)} feet";
            if (metres && Num(fcp, "alt_sel_m") is { } selM) line += $", selected {F(selM)} metres";
            else if (Num(fcp, "alt_sel_ft") is { } selFt) line += $", selected {F(selFt)}";
            rows.Add(line);
        }
        if (Num(ads, "altitude_rate") is { } vs)
            rows.Add(Math.Abs(vs) < 50 ? "Vertical speed: level" : $"Vertical speed: {F(Math.Abs(vs))} feet per minute {(vs > 0 ? "up" : "down")}");
        if (Num(pfd, "ra_alt") is { } ra && ra <= 2500) rows.Add($"Radio height: {F(ra)} feet");

        // Altimeter setting.
        if (Flag(ads, "qnh_std") == true) rows.Add("Altimeter: standard");
        else if (Num(ads, "qnh_hpa") is { } hpa && Num(ads, "qnh_inhg") is { } inhg)
            rows.Add($"Altimeter: {F(inhg, "0.00")} inches ({F(hpa)} hPa)");

        // Attitude and heading. irs.roll is left-positive (MSFS convention; see A220Afdx).
        if (Num(irs, "heading") is { } hdg)
        {
            string line = $"Heading: {Heading(hdg)}";
            if (Num(irs, "track") is { } trk) line += $", track {Heading(trk)}";
            if (Num(fcp, "hdg_sel") is { } hs) line += $", selected {Heading(hs)}";
            rows.Add(line);
        }
        if (Num(irs, "pitch") is { } pitch && Num(irs, "roll") is { } roll)
            rows.Add($"Attitude: pitch {F(Math.Abs(pitch), "0.0")} {(pitch >= 0 ? "up" : "down")}, "
                + (Math.Abs(roll) < 0.5 ? "wings level" : $"bank {F(Math.Abs(roll))} {(roll > 0 ? "left" : "right")}"));

        // Minimums and the V-speed bugs the FMS posted.
        if (Num(pfd, "minimums") is { } mins)
            rows.Add($"Minimums: {(Num(pfd, "minimums_mode") == 1 ? "radio" : "baro")} {F(mins)} feet"
                + (Flag(pfd, "minimums_alert") == true ? ", minimums reached" : ""));
        var vs1 = new List<string>();
        foreach (var (field, name) in new[] { ("v1", "V1"), ("vr", "VR"), ("v2", "V2"), ("vref", "VREF") })
            if (Num(pfd, field) is { } v) vs1.Add($"{name} {F(v)}");
        if (vs1.Count > 0) rows.Add("V speeds: " + string.Join(", ", vs1));

        // What the HSI is following.
        var nav = Store(s, "lnav");
        if (NavSource(Num(nav, "source")) is { } src)
        {
            string line = $"Navigation source: {src}";
            if (Num(nav, "course") is { } crs) line += $", course {Heading(crs)}";
            rows.Add(line);
        }

        // The PFD's own warning flags: said only while they are showing.
        foreach (var (field, text) in new[]
        {
            ("stall_warn", "STALL"), ("pull_up_warn", "PULL UP"), ("windshear_warn", "WINDSHEAR"),
            ("windshear_ahead_warn", "WINDSHEAR AHEAD"), ("windshear_caut", "Windshear caution"),
            ("windshear_ahead_caut", "Windshear ahead caution"), ("gnd_prox_caut", "Ground proximity caution"),
        })
            if (Flag(pfd, field) == true) rows.Add("Warning: " + text);
        return rows;
    }

    // ---- Navigation display --------------------------------------------------

    internal static List<string> Navigation(JsonElement s)
    {
        var rows = new List<string>();
        var nav = Store(s, "lnav"); var irs = Store(s, "irs"); var ads = Store(s, "ads");
        var radio = Store(s, "radio"); var atc = Store(s, "atc");
        if (nav == null && irs == null) { rows.Add(NoData); return rows; }

        if (NavSource(Num(nav, "source")) is { } src) rows.Add($"Source: {src}");
        if (Text(nav, "to") is { } to)
        {
            string line = $"To: {to}";
            if (Num(nav, "course") is { } dtk) line += $", track {Heading(dtk)}";
            if (Num(nav, "dtg") is { } dtg) line += $", {F(dtg, "0.0")} nautical miles";
            if (Num(nav, "ttg") is { } ttg) line += $", {F(ttg, "0.0")} minutes";
            rows.Add(line);
        }
        else if (nav != null) rows.Add("To: no active waypoint");
        if (Num(nav, "frequency") is { } freq && freq > 0)
            rows.Add($"Tuned: {F(freq > 1000 ? freq / 1e6 : freq, "0.00")} MHz");
        if (Num(nav, "rnp") is { } rnp) rows.Add($"RNP: {F(rnp, "0.00")}");
        if (Text(nav, "marker") is { } marker) rows.Add($"Marker: {marker}");

        if (Num(irs, "heading") is { } hdg)
        {
            string line = $"Heading: {Heading(hdg)}";
            if (Num(irs, "track") is { } trk) line += $", track {Heading(trk)}";
            rows.Add(line);
        }
        if (Num(irs, "ground_speed") is { } gs)
        {
            string line = $"Ground speed: {F(gs)} knots";
            if (Num(ads, "airspeed_true") is { } tas) line += $", true airspeed {F(tas)}";
            rows.Add(line);
        }
        if (Num(irs, "wind_speed") is { } ws && Num(irs, "wind_dir") is { } wd)
        {
            string line = $"Wind: {Heading(wd)} at {F(ws)} knots";
            if (Num(irs, "wind_head") is { } head && Math.Abs(head) >= 1) line += $", {F(Math.Abs(head))} {(head > 0 ? "headwind" : "tailwind")}";
            if (Num(irs, "wind_cross") is { } cross && Math.Abs(cross) >= 1) line += $", {F(Math.Abs(cross))} crosswind";
            rows.Add(line);
        }
        else if (irs != null) rows.Add("Wind: not shown");
        if (Num(ads, "sat") is { } sat)
            rows.Add($"Outside air: {F(sat)} degrees" + (Num(ads, "isa_dev") is { } isa ? $", ISA {(isa >= 0 ? "plus" : "minus")} {F(Math.Abs(isa))}" : ""));

        for (int i = 1; i <= 2; i++)
        {
            if (Text(nav, $"brg{i}_source") is not { } bsrc) continue;
            string line = $"Bearing pointer {i}: source {bsrc}";
            if (Num(nav, $"brg{i}_course") is { } bc) line += $", bearing {Heading(bc)}";
            if (Num(nav, $"brg{i}_distance") is { } bd) line += $", {F(bd, "0.0")} nautical miles";
            rows.Add(line);
        }

        if (radio is { } r && r.TryGetProperty("vhf", out var vhf) && vhf.ValueKind == JsonValueKind.Object)
        {
            foreach (var (key, name) in new[] { ("nav_1", "NAV 1"), ("nav_2", "NAV 2") })
            {
                if (!vhf.TryGetProperty(key, out var n) || n.ValueKind != JsonValueKind.Object) continue;
                if (Num(n, "active") is not { } act) continue;
                string line = $"{name}: {F(act / 1e6, "0.00")}";
                if (Text(n, "ident") is { } ident) line += $" {ident}";
                if (Flag(n, "autotune") == true) line += ", auto tune";
                rows.Add(line);
            }
        }
        if (Num(atc, "code") is { } code) rows.Add($"Transponder: {F(code, "0000")}" + (Flag(atc, "ident") == true ? ", ident" : ""));
        if (Num(irs, "latitude") is { } lat && Num(irs, "longitude") is { } lon)
            rows.Add($"Position: {F(Math.Abs(lat), "0.0000")} {(lat >= 0 ? "north" : "south")}, {F(Math.Abs(lon), "0.0000")} {(lon >= 0 ? "east" : "west")}");
        return rows;
    }

    // ---- Engine and alerts (EICAS) ------------------------------------------

    /// <param name="alerts">The CAS column as "severity: text" lines, newest scrape, top first.</param>
    internal static List<string> Engine(JsonElement s, IReadOnlyList<string> alerts)
    {
        var rows = new List<string>();
        var eng = Store(s, "eng"); var fuel = Store(s, "fuel"); var fc = Store(s, "fc");
        var gear = Store(s, "gear"); var air = Store(s, "air"); var ice = Store(s, "ice");

        rows.Add(alerts.Count == 0 ? "Alerts: none" : $"Alerts: {alerts.Count}");
        rows.AddRange(alerts);
        if (eng == null && fuel == null) { rows.Add(NoData); return rows; }

        for (int i = 1; i <= 2; i++)
        {
            if (Num(eng, $"eng{i}_n1") is not { } n1) continue;
            string line = $"Engine {i}: N1 {F(n1, "0.0")}";
            if (Num(eng, $"eng{i}_n1_ref") is { } nref) line += $" of {F(nref, "0.0")} limit";
            if (Num(eng, $"eng{i}_egt") is { } egt) line += $", EGT {F(egt)}";
            if (Num(eng, $"eng{i}_n2") is { } n2) line += $", N2 {F(n2, "0.0")}";
            if (Num(eng, $"eng{i}_fuel_flow") is { } ff) line += $", fuel flow {F(ff)}";
            if (Num(eng, $"eng{i}_rev") is { } rev && rev > 0) line += ", reverser out";
            if (Flag(eng, $"eng{i}_start") == true) line += ", starting";
            rows.Add(line);
            if (Num(eng, $"eng{i}_oil_press") is { } op && Num(eng, $"eng{i}_oil_temp") is { } ot)
                rows.Add($"Engine {i} oil: pressure {F(op)}{Caution(eng, $"eng{i}_oil_press_color")}, temperature {F(ot)}{Caution(eng, $"eng{i}_oil_temp_color")}");
            if (Num(ice, $"eng{i}_cai") is { } cai && cai != 0) rows.Add($"Engine {i} cowl anti-ice: on");
            if (Num(ice, $"eng{i}_wai") is { } wai && wai != 0) rows.Add($"Wing anti-ice {(i == 1 ? "left" : "right")}: on");
        }
        if (Num(eng, "thrust_flex") is { } flex) rows.Add($"Flex temperature: {F(flex)}");

        string unit = Flag(fuel, "metric") == false ? "pounds" : "kilograms";
        if (Num(fuel, "total_qty") is { } tot)
        {
            string line = $"Fuel: {F(tot)} {unit}{Caution(fuel, "total_qty_color")}";
            if (Num(fuel, "l_qty") is { } lq && Num(fuel, "r_qty") is { } rq)
                line += $", left {F(lq)}, centre {F(Num(fuel, "c_qty") ?? 0)}, right {F(rq)}";
            rows.Add(line);
        }

        if (Num(fc, "slat_flap") is { } lever) rows.Add($"Flap lever: {F(lever)}{Caution(fc, "slat_flap_color")}");
        string GearWord(string side) => Num(gear, side + "_icon") switch { 2 => "down", 1 => "up", 0 => "in transit", _ => "unknown" };
        if (gear != null)
            rows.Add($"Gear: nose {GearWord("nose")}, left {GearWord("left")}, right {GearWord("right")}");
        if (Num(fc, "pitch_trim") is { } trim)
        {
            string line = $"Stabilizer trim: {F(trim, "0.0")}";
            if (Num(fc, "pitch_trim_dn") is { } dn && Num(fc, "pitch_trim_up") is { } up) line += $", takeoff band {F(dn, "0.0")} to {F(up, "0.0")}";
            rows.Add(line);
        }
        if (Num(fc, "spoiler") is { } sp && sp > 0) rows.Add($"Spoilers: {F(sp)}{Caution(fc, "spoiler_color")}");

        if (Num(air, "cabin_alt") is { } cab)
        {
            string line = $"Cabin: altitude {F(cab)} feet{Caution(air, "cabin_alt_color")}";
            if (Num(air, "cabin_rate") is { } rate) line += $", rate {F(rate)}";
            if (Num(air, "cabin_diff") is { } diff) line += $", differential {F(diff, "0.0")}{Caution(air, "cabin_diff_color")}";
            rows.Add(line);
        }
        return rows;
    }

    // ---- Systems (the synoptic pages, as headed groups) ----------------------

    internal static List<string> Systems(JsonElement s)
    {
        var rows = new List<string>();
        var st = Store(s, "status"); var hyd = Store(s, "hyd"); var fuel = Store(s, "fuel"); var air = Store(s, "air");
        var doors = Store(s, "doors"); var gear = Store(s, "gear"); var fc = Store(s, "fc"); var ads = Store(s, "ads");
        if (st == null && hyd == null && fuel == null && air == null && doors == null) { rows.Add(NoData); return rows; }

        if (st != null)
        {
            rows.Add("Status");
            Add(rows, "Total air temperature", Num(st, "tat"), "degrees", suffix: Caution(st, "tat_color"));
            Add(rows, "Static air temperature", Num(st, "sat"), "degrees", suffix: Caution(st, "sat_color"));
            foreach (var (p, name) in new[] { ("l_eng", "Left engine"), ("r_eng", "Right engine") })
                if (Num(st, p + "_oil_qty") is { } q)
                    rows.Add($"{name} oil quantity: {F(q, "0.0")}{Caution(st, p + "_oil_qty_color")}");
            if (Num(st, "apu_rpm") is { } rpm)
                rows.Add($"APU: {F(rpm)} percent{Caution(st, "apu_rpm_color")}, EGT {F(Num(st, "apu_egt") ?? 0)}{Caution(st, "apu_egt_color")}"
                    + (Num(st, "apu_oil_qty") is { } aq ? $", oil quantity {F(aq, "0.0")}{Caution(st, "apu_oil_qty_color")}" : ""));
            Add(rows, "Crew oxygen", Num(air, "crew_oxy"), "psi");
        }

        if (hyd != null)
        {
            rows.Add("Hydraulics");
            for (int i = 1; i <= 3; i++)
                if (Num(hyd, $"hyd{i}_press") is { } p)
                    rows.Add($"System {i}: {F(p)} psi{Caution(hyd, $"hyd{i}_press_color")}"
                        + (Num(hyd, $"hyd{i}_qty") is { } q ? $", quantity {F(q)} percent{Caution(hyd, $"hyd{i}_qty_color")}" : "")
                        + (Num(hyd, $"hyd{i}_temp") is { } t ? $", temperature {F(t)}{Caution(hyd, $"hyd{i}_temp_color")}" : ""));
            if (Flag(hyd, "rat_show") == true) rows.Add("Ram air turbine: deployed");
        }

        if (fuel != null)
        {
            rows.Add("Fuel");
            string unit = Flag(fuel, "metric") == false ? "pounds" : "kilograms";
            Add(rows, "Total", Num(fuel, "total_qty"), unit, suffix: Caution(fuel, "total_qty_color"));
            Add(rows, "Used", Num(fuel, "total_used"), unit);
            foreach (var (p, name) in new[] { ("l", "Left tank"), ("c", "Centre tank"), ("r", "Right tank") })
                if (Num(fuel, p + "_qty") is { } q)
                    rows.Add($"{name}: {F(q)} {unit}{Caution(fuel, p + "_qty_color")}"
                        + (Num(fuel, p + "_temp") is { } t ? $", {F(t)} degrees{Caution(fuel, p + "_temp_color")}" : ""));
        }

        if (air != null)
        {
            rows.Add("Air");
            if (Num(air, "l_press") is { } lp && Num(air, "r_press") is { } rp)
                rows.Add($"Bleed pressure: left {F(lp)}{Caution(air, "l_press_color")}, right {F(rp)}{Caution(air, "r_press_color")} psi");
            foreach (var (p, name) in new[] { ("ckpt", "Flight deck"), ("fwd", "Forward cabin"), ("aft", "Aft cabin") })
                if (Num(air, p + "_temp_act") is { } act)
                    rows.Add($"{name}: {F(act)} degrees" + (Num(air, p + "_temp_sel") is { } sel ? $", selected {F(sel)}" : ""));
            Add(rows, "Cargo", Num(air, "cargo_temp"), "degrees");
            if (Num(air, "cabin_alt") is { } cab)
                rows.Add($"Cabin altitude: {F(cab)} feet{Caution(air, "cabin_alt_color")}"
                    + (Num(air, "cabin_rate") is { } rate ? $", rate {F(rate)}" : "")
                    + (Num(air, "cabin_diff") is { } diff ? $", differential {F(diff, "0.0")}{Caution(air, "cabin_diff_color")}" : ""));
            if (Num(air, "landing_elev") is { } le)
                rows.Add($"Landing elevation: {F(le)} feet{(Flag(air, "landing_elev_man") == true ? ", manual" : "")}");
        }

        if (doors != null)
        {
            rows.Add("Doors");
            // The door's value is its colour on the synoptic (Door.tsx): green is closed
            // (the label is not even drawn), anything else is drawn as not closed.
            string DoorWord(string id) => Num(doors, id) switch
            {
                3 => "closed", 2 => "open", 1 => "open, amber", 0 => "open, red", _ => "no data"
            };
            foreach (var (id, name, slide) in new[]
            {
                ("fwd_pax", "Forward passenger", true), ("fwd_srv", "Forward service", true),
                ("aft_pax", "Aft passenger", true), ("aft_srv", "Aft service", true),
                ("l_owee", "Left overwing exit", false), ("r_owee", "Right overwing exit", false),
                ("fwd_cargo", "Forward cargo", false), ("aft_cargo", "Aft cargo", false),
                ("fwd_equip", "Forward equipment bay", false), ("mid_equip", "Mid equipment bay", false),
                ("aft_equip", "Aft equipment bay", false),
            })
            {
                if (!doors.Value.TryGetProperty(id, out _)) continue;
                string line = $"{name}: {DoorWord(id)}";
                if (slide && Flag(doors, id + "_armed") is { } armed) line += armed ? ", slide armed" : ", slide disarmed";
                rows.Add(line);
            }
        }

        if (gear != null)
        {
            rows.Add("Gear and brakes");
            foreach (var (p, name) in new[] { ("left", "Left main"), ("right", "Right main") })
            {
                if (Num(gear, p + "_outb_tire_press") is { } to && Num(gear, p + "_inbd_tire_press") is { } ti)
                    rows.Add($"{name} tyres: outboard {F(to)}{Caution(gear, p + "_outb_tire_color")}, inboard {F(ti)}{Caution(gear, p + "_inbd_tire_color")} psi");
                if (Num(gear, p + "_outb_brake_temp") is { } bo && Num(gear, p + "_inbd_brake_temp") is { } bi)
                    rows.Add($"{name} brakes: outboard {F(bo)}{Caution(gear, p + "_outb_brake_color")}, inboard {F(bi)}{Caution(gear, p + "_inbd_brake_color")}");
            }
            if (Num(gear, "nose_l_tire_press") is { } nl && Num(gear, "nose_r_tire_press") is { } nr)
                rows.Add($"Nose tyres: left {F(nl)}{Caution(gear, "nose_l_tire_color")}, right {F(nr)}{Caution(gear, "nose_r_tire_color")} psi");
        }

        if (fc != null)
        {
            rows.Add("Flight controls");
            Add(rows, "Flap lever", Num(fc, "slat_flap"), "", suffix: Caution(fc, "slat_flap_color"));
            if (Num(fc, "pitch_trim") is { } trim) rows.Add($"Stabilizer trim: {F(trim, "0.0")}");
            if (Num(fc, "rudder_trim") is { } rt)
                rows.Add(Math.Abs(rt) < 0.005 ? "Rudder trim: centred" : $"Rudder trim: {F(Math.Abs(rt) * 100)} percent nose {(rt > 0 ? "right" : "left")}");
            if (Num(fc, "spoiler") is { } sp) rows.Add(sp > 0 ? $"Spoilers: {F(sp)}" : "Spoilers: retracted");
            foreach (var (field, name) in new[] { ("pfcc1_off", "PFCC 1"), ("pfcc2_off", "PFCC 2"), ("pfcc3_off", "PFCC 3") })
                if (Flag(fc, field) == true) rows.Add($"{name}: off");
        }
        _ = ads;
        return rows;
    }
}
