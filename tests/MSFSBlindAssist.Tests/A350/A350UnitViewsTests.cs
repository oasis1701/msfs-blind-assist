using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

public class A350UnitViewsTests
{
    private const string Url = @"coui://html_ui/Pages/VCockpit/Instruments/WasmInstrument/WasmInstrument.html?wasm_module=SimObjects\Airplanes\A350\common\panel\inibuilds-A350.wasm&wasm_gauge=";

    private static string Answer(int guid, string gauge = "DU_A350", string module = null!, int w = 1644, int crash = 0)
    {
        string url = Url + gauge;
        if (module != null) url = url.Replace("inibuilds-A350.wasm", module);
        return $"{guid}|{url}|{w}|1024|{crash}";
    }

    private static (string Title, string FindResult)[] Six(int a, int b, int c, int d, int e, int f) => new[]
    {
        ("VCockpit40 - WasmInstrument", Answer(a)),
        ("VCockpit41 - WasmInstrument", Answer(b)),
        ("VCockpit42 - WasmInstrument - crashReportA380", Answer(c, crash: 1)),
        ("VCockpit43 - WasmInstrument", Answer(d, w: 1638)),
        ("VCockpit44 - WasmInstrument", Answer(e)),
        ("VCockpit45 - WasmInstrument", Answer(f)),
    };

    [Theory]
    [InlineData(157, 158, 159, 161, 162, 163)]
    [InlineData(145, 146, 147, 149, 150, 151)]
    public void Six_views_resolve_in_guid_order(int a, int b, int c, int d, int e, int f)
    {
        var views = A350UnitViews.Resolve(Six(a, b, c, d, e, f));
        Assert.NotNull(views);
        Assert.Equal(a, views![A350Unit.InnerLeft].Guid);
        Assert.Equal(b, views[A350Unit.InnerRight].Guid);
        Assert.Equal(c, views[A350Unit.CenterUpper].Guid);
        Assert.Equal(d, views[A350Unit.CenterLower].Guid);
        Assert.Equal(e, views[A350Unit.OuterLeft].Guid);
        Assert.Equal(f, views[A350Unit.OuterRight].Guid);
        Assert.Equal(A350Unit.CenterLower, views[A350Unit.CenterLower].Unit);
        Assert.Equal(1638f, views[A350Unit.CenterLower].Width);
        Assert.Equal(1024f, views[A350Unit.CenterLower].Height);
        Assert.Equal("VCockpit42 - WasmInstrument - crashReportA380", views[A350Unit.CenterUpper].Title);
    }

    [Fact]
    public void The_order_is_by_guid_not_by_the_order_the_pages_come_in()
    {
        var shuffled = Six(157, 158, 159, 161, 162, 163).Reverse();
        var views = A350UnitViews.Resolve(shuffled);
        Assert.NotNull(views);
        Assert.Equal(157, views![A350Unit.InnerLeft].Guid);
        Assert.Equal(163, views[A350Unit.OuterRight].Guid);
    }

    [Fact]
    public void Five_views_resolve_to_nothing() =>
        Assert.Null(A350UnitViews.Resolve(Six(157, 158, 159, 161, 162, 163).Take(5)));

    [Fact]
    public void Seven_views_resolve_to_nothing() =>
        Assert.Null(A350UnitViews.Resolve(Six(157, 158, 159, 161, 162, 163).Append(("VCockpit46 - WasmInstrument", Answer(170)))));

    [Fact]
    public void A_failed_cross_check_resolves_to_nothing()
    {
        var pages = Six(157, 158, 159, 161, 162, 163);
        pages[2] = (pages[2].Title, Answer(159));                       // no crash reporter in the third
        Assert.Null(A350UnitViews.Resolve(pages));
        pages = Six(157, 158, 159, 161, 162, 163);
        pages[3] = (pages[3].Title, Answer(161, crash: 1));             // it is in the fourth too
        Assert.Null(A350UnitViews.Resolve(pages));
        pages = Six(157, 158, 159, 161, 162, 163);
        pages[2] = (pages[2].Title, Answer(159, crash: 1));
        pages[0] = (pages[0].Title, Answer(157, crash: 1));             // it is in the first, not only the third
        Assert.Null(A350UnitViews.Resolve(pages));
    }

    [Fact]
    public void A_view_of_another_module_is_ignored()
    {
        var pages = Six(157, 158, 159, 161, 162, 163).ToList();
        pages.Add(("VCockpit50 - WasmInstrument", Answer(171, module: "other-aircraft.wasm")));
        foreach (var gauge in new[] { "HUD", "RMP", "FCU", "ISIS", "BAT", "REFUEL_PANEL", "SystemsGauge" })
            pages.Add(("VCockpit51 - WasmInstrument", Answer(172, gauge)));
        pages.Add(("VCockpit52 - WasmInstrument", ""));
        pages.Add(("VCockpit53 - WasmInstrument", "garbage"));
        var views = A350UnitViews.Resolve(pages);
        Assert.NotNull(views);
        Assert.Equal(6, views!.Count);
        Assert.Equal(162, views[A350Unit.OuterLeft].Guid);
    }

    [Fact]
    public void The_module_is_compared_without_case()
    {
        var pages = Six(157, 158, 159, 161, 162, 163);
        pages[0] = (pages[0].Title, Answer(157, module: "INIBUILDS-A350.WASM"));
        Assert.NotNull(A350UnitViews.Resolve(pages));
    }

    [Fact]
    public void Find_is_the_pinned_expression_and_picks_the_unit_instrument_not_the_first_element()
    {
        Assert.Equal(
            "(function(){var l=document.querySelectorAll('wasm-instrument'),e=null;" +
            "for(var i=0;i<l.length;i++){if((l[i].getAttribute('url')||'').indexOf('wasm_gauge=DU_A350')>=0){e=l[i];break}}" +
            "if(!e)return '';" +
            "return [e.getAttribute('guid'),e.getAttribute('url'),e.offsetWidth,e.offsetHeight," +
            "document.querySelector('ini-crash-report')?1:0].join('|')})()",
            A350UnitViews.Find);
    }
}
