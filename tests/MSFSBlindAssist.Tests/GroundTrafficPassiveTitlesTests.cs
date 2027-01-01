using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

/// <summary>Every "PassiveAircraft" title MSFS 2024 holds (sim 1.9.37, from SimConnect_EnumerateSimObjectsAndLiveries on
/// 2026-12-27: 275 of them), with the type it must be read as. An aircraft without a type is an airliner of 61 m, and
/// "Stop" comes for one that is not in the way.</summary>
public class GroundTrafficPassiveTitlesTests
{
    // "Title, title = TYPE", after "Asobo PassiveAircraft ".
    private const string Asobo = """
        A220-100 = BCS1; A220-300 = BCS3; A310-300, A310-300F = A310; A318 = A318; A319 CEO = A319
        A320 CEO, A320 NEO = A320; A321 CEO, A321 NEO = A321; A330-200, A330-200F = A332; A330-300, A330-300F = A333
        A330-900 = A339; A340-300 = A343; A340-600 = A346; A350-900, A350-900ULR = A359; A350-1000 = A35K; A380-800 = A388
        ATR42-300, ATR42-300F, ATR42-320, ATR42-500, ATR42-600 = AT45
        ATR72-200F, ATR72-300F, ATR72-500, ATR72-500F, ATR72-600, ATR72-600F = AT76
        B717-200 = B712; B737-300, B737-300F = B733; B737-400 = B734; B737-500 = B735; B737-600 = B736
        B737-700, B737-700F = B737; B737-800, B737-800F = B738; B737-900, B737-900ER = B739; B737-Max8 = B38M; B737-Max9 = B39M
        B747-400, B747-400BDSF, B747-400ERF, B747-400F = B744; B747-8F, B747-8i = B748
        B757-200, B757-200SF = B752; B757-300 = B753
        B767-200ER = B762; B767-300, B767-300BCF, B767-300ER, B767-300ERF = B763; B767-400ER = B764
        B777-200, B777-200ER = B772; B777-200LR, B777-F = B77L; B777-300 = B773; B777-300ER = B77W
        B787-08 = B788; B787-09 = B789; B787-10 = B78X
        MD10-10F, MD10-30F = DC10; MD11F = MD11; MD88 = MD88; MD90_30 = MD90
        E135 = E135; E140, E145 = E145; E170 = E170; E175 = E175; E190 = E190; E190-E2 = E290; E195 = E195; E195-E2 = E295
        DHC-8 100 = DH8A; DHC-8 200 = DH8B; DHC-8 300 = DH8C; DHC-8 400 = DH8D; S2000 = SB20
        Legacy 500, Praetor 600 = E550; Praetor 500 = E545; Phenom 100 = E50P; Phenom 300 = E55P; SF50 = SF50; DJET = DJET
        Citation CJ, Citation CJ1, Citation CJ1 Plus, Citation M2 = C525; Citation CJ2, Citation CJ2 Plus = C25A
        Citation CJ3, Citation CJ3 Plus = C25B; Citation CJ4 = C25C; Citation I = C500; Citation II = C550
        Citation III, Citation VI, Citation VII = C650; Citation V = C560; Citation X, Citation X Plus = C750
        Citation XLS, Citation XLS Plus = C56X; Citation Latitude = C68A; Citation Longitude = C700
        Citation Mustang = C510; Citation Sovereign, Citation Sovereign Plus = C680
        Baron 55 = BE55; Baron 56TC = BE56; Baron 58, Baron G58 = BE58; Beechcraft 19 = BE19; Beechcraft 1900 = B190
        Beechcraft 23 Musketeer, Beechcraft 23-24 Musketeer Super III = BE23; Beechcraft 24 Sierra = BE24
        Beechcraft AT-6 Wolverine, Beechcraft T-6 Texan 2 = TEX2
        Bonanza 33, Bonanza Debonair = BE33; Bonanza 35 = BE35; Bonanza A36, Bonanza G36 = BE36
        King Air 200, King Air 260 = BE20; King Air 350i, King Air 360 = B350
        Model 18 = BE18; Model 390 = PRM1; Model 400 = BE40; Model 45 = T34P; Model 50 = BE50; Model 60 = BE60; Model 65 = BE65
        Model 70 = BE70; Model 76 = BE76; Model 77 = BE77; Model 80 = BE80; Model 88 = BE88; Model 95 = BE95; Model 99 = BE99
        C120 = C120; C140 = C140; C150 = C150; C152, C152 Aerobat = C152; C162 = C162; C170, C170B = C170; C172, C172RG = C172
        C175 = C175; C177, C177RG = C177; C182, T182 = C182; R182, TR182 = C82R; C205 = C205
        C206 StationAir, C206 Super Skywagon, C206 Turbo StationAir = C206
        C208, C208 Floats, C208B, C208B Cargo, C208B Floats = C208; C210 Centurion, T210 Turbo Centurion = C210
        C303 = C303; C310, C310R = C310; C320 = C320; C336 = C336; C337 = C337; C340 = C340; C401, C402 = C402; C411 = C411
        C414 = C414; C421 = C421; C425 = C425; C441 = C441; T50 = T50
        P92 = ECHO; P2002 = SIRA; P2004 = BRAV; P2006 = P06T; P2008 = P208; P2010 = TWEN; P2012 = P212
        PC6 = PC6T; PC12 = PC12; PC24 = PC24; TBM930 = TBM9; Kodiak = KODI
        SR20 = SR20; SR22 = SR22; SR22T = S22T; DA20 = DV20; DA40 NG, DA40 TDI = DA40; DA42 = DA42; DA62 = DA62
        AA1 = AA1; AA5 = AA5; BL8 = BL8; CH7B = CH7B; Husky = HUSK; M7, M9, MT7 = M7; E330 NG = E300; Eagle = EAGL
        DG1001E, Generic Glider 1S15M, Generic Glider 1S18M, Generic Glider 2S18M, Generic Glider 2S20M = DG1T
        Generic Glider 11S18M, Generic Glider 11S20M = DG1T
        E2 = E2; FA18E = F18S; T38 = T38
        B204, B205 = UH1; B212 = B212; B214 = B214; B222 = B222; B230 = B230; B412 = B412; B427 = B427; B429, B429 WLG = B429
        B430 = B430; B505 = B505; R22 = R22; R44 = R44; R66 = R66
        """;

    // The same after "Microsoft PassiveAircraft ".
    private const string Microsoft = """
        C185 Amphibious, C185 Passenger, C185 Ski, C185 Tundra = C185; C188 Agtruck = C188; C195 Businessliner = C195
        C207 Cargo, C207 Passenger, C207 Skydive = C207; C400 Corvalis = COL4
        C404 Cargo, C404 Medic, C404 Passengers = C404; C408 Cargo, C408 Passenger = C408
        C90GTX Medic, C90GTX Passenger = BE9L; D17 = BE17; S340B Cargo, S340B Passenger = SF34
        """;

    private static IEnumerable<(string Title, string Icao)> Titles(string publisher, string list) =>
        from entry in list.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        let sides = entry.Split(" = ")
        from name in sides[0].Split(", ")
        select ($"{publisher} PassiveAircraft {name}", sides[1].Trim());

    [Fact]
    public void Every_passive_aircraft_of_the_simulator_has_its_type_a_size_and_a_name()
    {
        var titles = Titles("Asobo", Asobo).Concat(Titles("Microsoft", Microsoft)).ToList();
        Assert.Equal(272, titles.Select(t => t.Title).Distinct().Count());
        // With nothing but the title to go by: the ATC strings of these are keys, cut at 31 characters, or empty.
        var wrong = from t in titles
                    let size = GroundTrafficAircraftSizes.Resolve("", "", t.Title, 10.0)
                    let spoken = GroundTrafficLogic.SpokenType(size.Icao)
                    where size.Icao != t.Icao || size.Source != AircraftSizeSource.Table || spoken.Length == 0 || spoken == t.Icao && !SaidAsTheCode.Contains(t.Icao)
                    select $"{t.Title}: \"{size.Icao}\" ({size.Source}, \"{spoken}\"), not {t.Icao}";
        Assert.Empty(wrong);
    }

    // Their designator is what pilots say.
    private static readonly string[] SaidAsTheCode = ["A310", "A318", "A319", "A320", "A321"];

    [Theory]
    [InlineData("Asobo PassiveAircraft CO1")]
    [InlineData("Asobo PassiveAircraft Helicopter")]
    [InlineData("Asobo PassiveAircraft Hot Air Balloon")]
    public void The_three_that_name_no_type_are_not_guessed_at(string title)
        => Assert.Equal("", GroundTrafficAircraftSizes.ResolveIcao("", "", title));
}
