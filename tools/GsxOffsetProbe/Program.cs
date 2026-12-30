using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MSFSBlindAssist.Services.Gsx;

// GsxOffsetProbe — verifies the GSX .py per-aircraft stop-offset evaluator against the
// REAL installed GSX profiles. Run:
//   dotnet run --project tools/GsxOffsetProbe -p:Platform=x64        (golden + unit asserts)
//   dotnet run --project tools/GsxOffsetProbe -p:Platform=x64 -- --sweep   (all-profiles guard)

string gsxDir = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
    "Virtuali", "GSX", "MSFS");

int failures = 0;

void Assert(bool cond, string label)
{
    if (cond) { Console.WriteLine($"  PASS  {label}"); }
    else { Console.WriteLine($"  FAIL  {label}"); failures++; }
}

void AssertNear(double actual, double expected, double tol, string label)
    => Assert(Math.Abs(actual - expected) <= tol,
        $"{label}  (got {actual.ToString("0.###", CultureInfo.InvariantCulture)}, " +
        $"expected {expected.ToString("0.###", CultureInfo.InvariantCulture)})");

bool sweep = args.Contains("--sweep");

if (sweep)
{
    RunSweep(gsxDir);
    return failures == 0 ? 0 : 1;
}

// ---------------------------------------------------------------------------
// 1) GOLDEN: EDDF gate 66 (no suffix), B77W (777/300) -> longitudinal 5.3 m.
// ---------------------------------------------------------------------------
Console.WriteLine("== GOLDEN: EDDF A66 / B77W (777-300) ==");
string eddfPath = Path.Combine(gsxDir, "eddf-Aerosoft.py");
Assert(File.Exists(eddfPath), $"EDDF profile present at {eddfPath}");

var eddf = GsxPyProfileReader.Load(eddfPath);

Assert(GsxAircraftIdMap.TryResolve("B77W", out var b77w), "resolve B77W");
Assert(b77w.IdMajor == 777 && b77w.IdMinor == 300, $"B77W -> idMajor=777 idMinor=300 (got {b77w.IdMajor}/{b77w.IdMinor})");

string f66 = Function(eddf, 66, "");
Assert(f66 == "customOffsetA54A58A62A66", $"gate 66 -> customOffsetA54A58A62A66 (got '{f66}')");

var off66 = GsxPyOffsetEvaluator.Evaluate(eddf, 66, "", b77w)!.Value;
AssertNear(off66.LongitudinalMetres, 5.3, 0.01, "EDDF 66 B77W longitudinal == 5.3 m");
AssertNear(off66.LateralMetres, 0.0, 0.01, "EDDF 66 B77W lateral == 0 m");

// Full runtime path: locator (find eddf*.py) -> cache+parse -> evaluate. This is exactly
// what TaxiAssistForm.ApplyGsxStopOffset calls — at BOTH .ini and navdata/.py gates. EDDF
// has an EDDF-Aerosoft.ini, so A66 is .ini-sourced; the fix that applies the per-aircraft
// offset to .ini gates too relies on this chain returning 5.3 m at runtime, not just the
// direct-Load golden above. Skips cleanly if the GSX profile dir isn't present (CI).
if (Directory.Exists(gsxDir))
{
    var resolver = new GsxStopOffsetResolver();
    var rOff = resolver.Resolve("EDDF", "GATE_A", "A", 66, "", b77w)!.Value;
    AssertNear(rOff.LongitudinalMetres, 5.3, 0.01, "RESOLVER EDDF 66 B77W == 5.3 m (locator+parse+eval)");

    // Suffix DOES change the function: A66A -> customOffsetA54586266A, whose table has NO 777
    // entry (only A220/A320-family/Embraer + a 737 sub-table), so the 777 correctly falls to the
    // base 0. This is the live-verified case: the pilot picked A66A and GSX applies 0 to the 777.
    var rOffA = resolver.Resolve("EDDF", "GATE_A", "A", 66, "A", b77w)!.Value;
    AssertNear(rOffA.LongitudinalMetres, 0.0, 0.01, "RESOLVER EDDF 66A B77W == 0 m (no 777 entry -> base)");
    // Proof the A66A function is actually evaluated (not a parse miss): an A320 DOES get its
    // generic-table value of -2.5 m at A66A. If this were a parse failure both would read 0.
    GsxAircraftIdMap.TryResolve("A320", 34.1, out var a320b);
    var rOffA320 = resolver.Resolve("EDDF", "GATE_A", "A", 66, "A", a320b)!.Value;
    AssertNear(rOffA320.LongitudinalMetres, -2.5, 0.01, "RESOLVER EDDF 66A A320 == -2.5 m (generic[320], proves eval)");
}

// ---------------------------------------------------------------------------
// 2) Suffix dispatch: 66 vs 66A vs 66B map to different functions.
// ---------------------------------------------------------------------------
Console.WriteLine("== EDDF gate 66 suffix dispatch ==");
string f66a = Function(eddf, 66, "A");
Assert(f66a == "customOffsetA54586266A", $"66A -> customOffsetA54586266A (got '{f66a}')");
Assert(f66a != f66, "66A function differs from 66");

string f66b = Function(eddf, 66, "B");
Assert(f66b == "customOffsetA66B", $"66B -> customOffsetA66B (got '{f66b}')");
Assert(f66b != f66 && f66b != f66a, "66B function differs from 66 and 66A");

// Cross-check: A388 (380) -> generic table 380 -> 6.3 (not in specificTables).
Assert(GsxAircraftIdMap.TryResolve("A388", out var a388), "resolve A388");
var offA388 = GsxPyOffsetEvaluator.Evaluate(eddf, 66, "", a388)!.Value;
AssertNear(offA388.LongitudinalMetres, 6.3, 0.01, "EDDF 66 A388 -> 6.3 m (generic 380)");

// ---------------------------------------------------------------------------
// 3c) UNIVERSAL DERIVER — never-seen designators still resolve sanely (Part 1).
//     The exception table is a thin list; the PRIMARY path is derivation from the
//     ICAO pattern + wingspan, so aircraft MSFSBA has never heard of still work.
// ---------------------------------------------------------------------------
Console.WriteLine("== Universal aircraft-id derivation (no hardcoding) ==");

// B77W derives to 777/300 even though it's NOT in the (now-thin) exception table.
GsxAircraftIdMap.TryResolve("B77W", 0, out var dB77W);
Assert(dB77W.IdMajor == 777 && dB77W.IdMinor == 300, $"B77W derives 777/300 (got {dB77W.IdMajor}/{dB77W.IdMinor})");

// A359: idMinor 900, as GSX itself logs it (the A350-1000 is 1000).
GsxAircraftIdMap.TryResolve("A359", 64.75, out var dA359);
Assert(dA359.IdMajor == 350, $"A359 -> idMajor 350 (got {dA359.IdMajor})");
Assert(dA359.IdMinor == 900, $"A359 -> idMinor 900 (got {dA359.IdMinor})");

// Invented B79X: never-seen, but the B7X family pattern must derive idMajor 797 (707+9*10).
Assert(GsxAircraftIdMap.TryDeriveFromIcao("B79X", out int b79xMajor, out _), "B79X derives (family pattern)");
Assert(b79xMajor == 797, $"B79X -> idMajor 797 (707+9*10) (got {b79xMajor})");

// 737 MAX: the 'B3xM' designators break the B7xx family pattern, so they MUST resolve via the
// exception table to the 737 family (idMajor 737) with the closest-gauge minor — not idMajor 0.
GsxAircraftIdMap.TryResolve("B38M", 35.9, out var b38m);
Assert(b38m.IdMajor == 737 && b38m.IdMinor == 800, $"B38M -> 737/800 (got {b38m.IdMajor}/{b38m.IdMinor})");
GsxAircraftIdMap.TryResolve("B39M", 35.9, out var b39m);
Assert(b39m.IdMajor == 737 && b39m.IdMinor == 900, $"B39M -> 737/900 (got {b39m.IdMajor}/{b39m.IdMinor})");

// Invented widebody A37X: A3YZ widebody rule -> 300 + 7*10 = 370 (Y=7 is in the widebody set? no:
// our set is {3,4,5,6,8}; 7 is unknown -> idMajor 0). Assert the KNOWN families derive non-zero.
Assert(GsxAircraftIdMap.TryDeriveFromIcao("A332", out int a332Major, out int a332Minor), "A332 derives");
Assert(a332Major == 330 && a332Minor == 200, $"A332 -> 330/200 (got {a332Major}/{a332Minor})");
Assert(GsxAircraftIdMap.TryDeriveFromIcao("A320", out int a320Major, out _), "A320 derives");
Assert(a320Major == 320, $"A320 -> idMajor 320 (got {a320Major})");
Assert(GsxAircraftIdMap.TryDeriveFromIcao("E190", out int e190Major, out _), "E190 derives");
Assert(e190Major == 190, $"E190 -> idMajor 190 (got {e190Major})");

// Wingspan -> ARC code boundaries (metres).
Assert(GsxAircraftIdMap.ArcFromWingspanMetres(64.8) == "ARC-E", $"64.8 m -> ARC-E (got '{GsxAircraftIdMap.ArcFromWingspanMetres(64.8)}')");
Assert(GsxAircraftIdMap.ArcFromWingspanMetres(79.75) == "ARC-F", $"79.75 m -> ARC-F (got '{GsxAircraftIdMap.ArcFromWingspanMetres(79.75)}')");
Assert(GsxAircraftIdMap.ArcFromWingspanMetres(34.0) == "ARC-C", $"34 m -> ARC-C (got '{GsxAircraftIdMap.ArcFromWingspanMetres(34.0)}')");

Assert(GsxAircraftIdMap.ArcFromWingspanMetres(80.5) == "ARC-F", $"80.5 m (>=80) -> ARC-F (got '{GsxAircraftIdMap.ArcFromWingspanMetres(80.5)}')");

// ---------------------------------------------------------------------------
// 3d) UNIVERSAL INSTALLED-AIRCRAFT SCAN — zero hardcoded fleet. Reads whatever
//     aircraft.cfg ICAOs exist on THIS machine via AircraftCfgCatalog and asserts
//     GsxAircraftIdMap.TryResolve does not throw and yields a usable id for each
//     DISTINCT ICAO. idMajor 0 is NOT a failure (those rely on ICAO-keyed profile
//     tables — safe); it's listed as info. SKIP cleanly if no packages root (CI).
// ---------------------------------------------------------------------------
Console.WriteLine("== Universal installed-aircraft scan (this machine's real fleet) ==");
if (MSFSBlindAssist.Services.AircraftCfgCatalog.FindInstalledPackagesPath() == null)
{
    Console.WriteLine("  SKIP  no MSFS packages root found (UserCfg.opt / InstalledPackagesPath) — CI or no sim installed");
}
else
{
    var catalog = new MSFSBlindAssist.Services.AircraftCfgCatalog();
    var installed = catalog.EnumerateInstalled();
    var distinctIcaos = installed
        .Select(p => p.Icao)
        .Where(i => !string.IsNullOrWhiteSpace(i))
        .Select(i => i.Trim().ToUpperInvariant())
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(i => i, StringComparer.OrdinalIgnoreCase)
        .ToList();

    Console.WriteLine($"  (catalog found {installed.Count} title->icao entries, {distinctIcaos.Count} distinct ICAOs)");

    int derivedNonZero = 0;
    var idMajorZero = new List<string>();
    foreach (var icao in distinctIcaos)
    {
        GsxAircraftId id = default!;
        bool threw = false;
        try { GsxAircraftIdMap.TryResolve(icao, 0, out id); }
        catch { threw = true; }
        Assert(!threw, $"TryResolve('{icao}') did not throw");
        if (threw) continue;

        // A usable id: the raw ICAO is always preserved (so ICAO-keyed tables hit).
        Assert(!string.IsNullOrEmpty(id.Icao), $"'{icao}' yields a usable id (raw ICAO preserved)");

        if (id.IdMajor != 0) derivedNonZero++;
        else idMajorZero.Add(icao);
    }

    Console.WriteLine("  ---- INSTALLED-SCAN SUMMARY ----");
    Console.WriteLine($"  Distinct installed ICAOs : {distinctIcaos.Count}");
    Console.WriteLine($"  Resolve to derived idMajor != 0 : {derivedNonZero}");
    Console.WriteLine($"  Fall to idMajor 0 (ICAO-keyed tables; SAFE) : {idMajorZero.Count}");
    if (idMajorZero.Count > 0)
        Console.WriteLine($"     idMajor-0 ICAOs (info, not failure): {string.Join(", ", idMajorZero)}");
    if (distinctIcaos.Count > 0)
        Console.WriteLine($"     all installed ICAOs: {string.Join(", ", distinctIcaos)}");
}

// Resolve with wingspan populates ArcCode + Group; resolve without leaves them empty.
GsxAircraftIdMap.TryResolve("B77W", 64.8, out var b77wWs);
Assert(b77wWs.ArcCode == "ARC-E", $"B77W @64.8m -> ARC-E (got '{b77wWs.ArcCode}')");
Assert(!string.IsNullOrEmpty(b77wWs.Group), "B77W @64.8m -> non-empty group");
GsxAircraftIdMap.TryResolve("B77W", 0, out var b77wNoWs);
Assert(b77wNoWs.ArcCode.Length == 0, "B77W @0 wingspan -> empty ARC (group is last-resort only)");

// ---------------------------------------------------------------------------
// 4) ICAO-style profile (SKBO): real gates, sane evaluation.
// ---------------------------------------------------------------------------
Console.WriteLine("== SKBO ICAOAircraftOffsets gates ==");
string skboPath = Directory.Exists(gsxDir)
    ? Directory.GetFiles(gsxDir, "SKBO*.py").FirstOrDefault() ?? ""
    : "";
if (File.Exists(skboPath))
{
    var skbo = GsxPyProfileReader.Load(skboPath);

    // Gate 29: TableIcao["B77W"] = 8.1 (ICAO hit precedes idMajor/group).
    string s29 = Function(skbo, 29, "");
    Assert(s29 == "Gate_29", $"SKBO 29 -> Gate_29 (got '{s29}')");
    var s29off = GsxPyOffsetEvaluator.Evaluate(skbo, 29, "", b77w)!.Value;
    AssertNear(s29off.LongitudinalMetres, 8.1, 0.01, "SKBO 29 B77W -> 8.1 m (TableIcao B77W)");

    // Gate 29 with A320 (320/0): no ICAO/aircraftValues entry for 320 except 0:0; group "Medium"
    // isn't in ARC-* TableGroup, so falls to base 0.
    Assert(GsxAircraftIdMap.TryResolve("A320", out var a320), "resolve A320");
    var s29a320 = GsxPyOffsetEvaluator.Evaluate(skbo, 29, "", a320)!.Value;
    AssertNear(s29a320.LongitudinalMetres, 0.0, 0.01, "SKBO 29 A320 -> 0 m (base)");

    // Gate 34/35: tuple value. TableIcao["B77W"] = (13.6, -3.5).
    var s34off = GsxPyOffsetEvaluator.Evaluate(skbo, 34, "", b77w)!.Value;
    AssertNear(s34off.LongitudinalMetres, 13.6, 0.01, "SKBO 34 B77W longitudinal == 13.6 m");
    AssertNear(s34off.LateralMetres, -3.5, 0.01, "SKBO 34 B77W lateral == -3.5 m");
}
else
{
    Console.WriteLine("  SKIP  SKBO profile not found");
}

// ---------------------------------------------------------------------------
// 5) Plain ICAO-only table idiom: TableIcao.get(icaoTypeDesignator, 0).
// ---------------------------------------------------------------------------
Console.WriteLine("== ICAO-only TableIcao.get idiom (ELLX) ==");
string ellxPath = Directory.Exists(gsxDir)
    ? Directory.GetFiles(gsxDir, "ellx*.py").FirstOrDefault() ?? ""
    : "";
if (File.Exists(ellxPath))
{
    var ellx = GsxPyProfileReader.Load(ellxPath);
    var t1 = ellx.Offset("customOffsetType1", b77w)!.Value;
    AssertNear(t1.LongitudinalMetres, 9.6, 0.01, "ELLX customOffsetType1 B77W -> 9.6 m (ICAO table)");
}
else
{
    Console.WriteLine("  SKIP  ELLX profile not found");
}

Console.WriteLine();
Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILURE(S)");
return failures == 0 ? 0 : 1;

// The one function a stand names; empty for none.
static string Function(GsxPyProfileReader profile, int number, string suffix)
    => string.Join(", ", profile.OffsetFunctions(number, suffix));

// ===========================================================================
void RunSweep(string dir)
{
    Console.WriteLine("== SWEEP: every installed .py profile ==");
    if (!Directory.Exists(dir))
    {
        Console.WriteLine($"  GSX dir not found: {dir}");
        failures++;
        return;
    }

    string[] testIcaos = { "B77W", "A320", "B738" };
    var acs = testIcaos.Select(i => { GsxAircraftIdMap.TryResolve(i, out var a); return a; }).ToArray();

    int profilesScanned = 0;
    int gatesEvaluated = 0;
    int unreadable = 0;
    var unreadableSamples = new List<string>();
    int outOfBand = 0;
    var outOfBandSamples = new List<string>();
    var throwingProfiles = new List<string>();

    foreach (string path in Directory.GetFiles(dir, "*.py"))
    {
        GsxPyProfileReader profile;
        try { profile = GsxPyProfileReader.Load(path); }
        catch (Exception ex) { throwingProfiles.Add($"{Path.GetFileName(path)}: load {ex.GetType().Name}"); failures++; continue; }
        profilesScanned++;

        foreach (var kv in profile.GateMap)
        {
            // Split normalized key "66A" -> number 66, suffix "A".
            string key = kv.Key;
            int i = 0;
            while (i < key.Length && char.IsDigit(key[i])) i++;
            if (i == 0) continue;
            int number = int.Parse(key.Substring(0, i), CultureInfo.InvariantCulture);
            string suffix = key.Substring(i);

            foreach (var ac in acs)
            {
                GsxOffset? found;
                try
                {
                    found = GsxPyOffsetEvaluator.Evaluate(profile, number, suffix, ac);
                }
                catch (Exception ex)
                {
                    throwingProfiles.Add($"{Path.GetFileName(path)} gate {key} {ac.Icao}: {ex.GetType().Name}");
                    failures++;
                    continue;
                }
                gatesEvaluated++;
                if (found is not { } off)
                {
                    unreadable++;
                    if (unreadableSamples.Count < 40) unreadableSamples.Add($"{Path.GetFileName(path)} gate {key} {ac.Icao} via {string.Join(", ", kv.Value)}");
                    continue;
                }

                if (Math.Abs(off.LongitudinalMetres) > 30 || Math.Abs(off.LateralMetres) > 30)
                {
                    outOfBand++;
                    if (outOfBandSamples.Count < 20)
                        outOfBandSamples.Add(
                            $"{Path.GetFileName(path)} gate {key} {ac.Icao} -> " +
                            $"({off.LongitudinalMetres:0.##}, {off.LateralMetres:0.##}) via {string.Join(", ", kv.Value)}");
                }
            }
        }
    }

    Assert(throwingProfiles.Count == 0, "no profile/gate threw during evaluation");
    Assert(outOfBand == 0, "no offset exceeded |30| m");

    Console.WriteLine();
    Console.WriteLine("---- SWEEP SUMMARY ----");
    Console.WriteLine($"Profiles scanned : {profilesScanned}");
    Console.WriteLine($"Gates evaluated  : {gatesEvaluated}  (x{testIcaos.Length} aircraft)");
    // Docking says so at these and guides to the parking position.
    Console.WriteLine($"Offsets that cannot be read: {unreadable}");
    foreach (var s in unreadableSamples) Console.WriteLine($"   {s}");

    if (outOfBandSamples.Count > 0)
    {
        Console.WriteLine($"Out-of-band (>|30| m) samples ({outOfBand} total):");
        foreach (var s in outOfBandSamples) Console.WriteLine($"   {s}");
    }
    if (throwingProfiles.Count > 0)
    {
        Console.WriteLine("Throwing profiles/gates:");
        foreach (var s in throwingProfiles.Take(20)) Console.WriteLine($"   {s}");
    }

    Console.WriteLine();
    Console.WriteLine(failures == 0 ? "SWEEP ALL PASS" : $"SWEEP {failures} FAILURE(S)");
}
