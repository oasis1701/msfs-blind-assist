using MSFSBlindAssist.Database;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The "Update these airports" input (<see cref="AirportUpdateRequest"/>), the filtered
/// navdatareader config (<see cref="NavdataReaderConfig"/>) and the summary the pilot reads.
/// </summary>
public sealed class AirportUpdateRequestTests
{
    [Theory]
    [InlineData("EGLL", new[] { "EGLL" })]
    [InlineData("ar0198", new[] { "AR0198" })]   // MSFS 2024 gives small fields 6 and 7 character idents
    [InlineData("egll lmml", new[] { "EGLL", "LMML" })]
    [InlineData(" EGLL, LMML;KJFK\tegll ", new[] { "EGLL", "LMML", "KJFK" })]
    [InlineData("1G4 RJTIH", new[] { "1G4", "RJTIH" })]
    public void Codes_are_split_upper_cased_and_deduplicated(string text, string[] expected)
    {
        var r = AirportUpdateRequest.Parse(text);
        Assert.True(r.IsValid, r.Error);
        Assert.Equal(expected, r.Idents);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Nothing_typed_is_an_error(string? text)
    {
        var r = AirportUpdateRequest.Parse(text);
        Assert.False(r.IsValid);
        Assert.Contains("at least one airport", r.Error);
    }

    [Theory]
    [InlineData("EG*")]        // a glob would turn the update into a whole-region read
    [InlineData("EGLL ?")]
    [InlineData("E")]
    [InlineData("EGLLXXXX")]   // 8 characters: longer than any ident in the database
    [InlineData("EG-LL")]
    public void Anything_that_is_not_an_airport_code_is_refused(string text)
    {
        var r = AirportUpdateRequest.Parse(text);
        Assert.False(r.IsValid);
        Assert.StartsWith("Not an airport code", r.Error);
    }

    [Fact]
    public void Too_many_airports_is_refused()
    {
        string text = string.Join(" ", Enumerable.Range(0, AirportUpdateRequest.MaxAirports + 1).Select(i => $"K{i:000}"));
        var r = AirportUpdateRequest.Parse(text);
        Assert.False(r.IsValid);
        Assert.Contains("at most", r.Error);
    }

    // ---- the filtered config ------------------------------------------------------------------

    private const string Config =
        "[Filter]\n" +
        "ExcludeFilenames=brx*.bgl,*_jetways.bgl\n" +
        "# Filter airports three or four letter ICAO ident\n" +
        "IncludeAirportIcaoFilter=\n" +
        "ExcludeAirportIcaoFilter=\n";

    [Fact]
    public void Only_the_airport_filter_line_changes()
    {
        string written = NavdataReaderConfig.WithAirportFilter(Config, new[] { "EGLL", "LMML" });
        Assert.Equal(Config.Replace("IncludeAirportIcaoFilter=\n", "IncludeAirportIcaoFilter=EGLL,LMML\n"), written);
    }

    [Fact]
    public void A_crlf_config_keeps_its_line_endings()
    {
        string crlf = Config.Replace("\n", "\r\n");
        string written = NavdataReaderConfig.WithAirportFilter(crlf, new[] { "EGLL" });
        Assert.Equal(crlf.Replace("IncludeAirportIcaoFilter=\r\n", "IncludeAirportIcaoFilter=EGLL\r\n"), written);
    }

    [Theory]
    [InlineData("[Filter]\nExcludeFilenames=\n")]
    [InlineData("IncludeAirportIcaoFilter=\nIncludeAirportIcaoFilter=\n")]
    public void A_config_that_cannot_be_filtered_exactly_once_is_refused(string config)
    {
        Assert.Throws<InvalidOperationException>(() => NavdataReaderConfig.WithAirportFilter(config, new[] { "EGLL" }));
    }

    [Fact]
    public void The_shipped_config_can_be_filtered()
    {
        string shipped = File.ReadAllText(FindRepoFile("MSFSBlindAssist", "Resources", "navdatareader.cfg"));
        string written = NavdataReaderConfig.WithAirportFilter(shipped, new[] { "EGLL" });
        Assert.Contains("IncludeAirportIcaoFilter=EGLL", written);
        Assert.Contains("*_jetways.bgl", written); // the World of Jetways exclusion still applies
    }

    // ---- the summary --------------------------------------------------------------------------

    [Fact]
    public void The_summary_says_what_happened_to_each_airport()
    {
        var result = new AirportMergeResult();
        result.Replaced.Add("EGLL");
        result.Added.Add("KJAC");
        result.NotInNewData.Add("ZZZZ");
        result.KeptOldIls.Add("EGLL");

        string text = PartialAirportUpdater.DescribeResult(result, backupKept: true);

        Assert.Equal(
            "Updated: EGLL.\n" +
            "Added, new to your database: KJAC.\n" +
            "Not found in the simulator's scenery, left as they were: ZZZZ.\n" +
            "The new data had no ILS for EGLL, so the ILS already in your database were kept.\n" +
            "The previous database was kept and can be restored from this window.",
            text);
        Assert.DoesNotContain("restored", PartialAirportUpdater.DescribeResult(result, backupKept: false));
    }

    private static string FindRepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            string candidate = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException(string.Join("/", parts));
    }
}
