using System.Globalization;
using MSFSBlindAssist.Aircraft.A350.Display;

namespace MSFSBlindAssist.Tests.A350;

public class A350UnitClickTests
{
    private static readonly A350DrawCapture Empty = new("DU_A350", [], [], [], null, 0);

    private static A350ShownDisplay Shown(float ox, float oy, float scale, A350Unit unit = A350Unit.CenterLower) =>
        new(A350Screen.CaptainMfd, unit, A350Half.Left, Empty, ox, oy, scale);

    private static A350UnitView View(A350Unit unit = A350Unit.CenterLower, float w = 1638) => new(unit, "VCockpit43 - WasmInstrument", 149, w, 1024);

    [Fact]
    public void A_left_display_point_maps_by_its_origin() =>
        Assert.Equal((299f, 77f), A350UnitClick.ToView(Shown(-9, 0, 1), View(), 308, 77));

    [Fact]
    public void A_right_display_point_maps_by_its_origin() =>
        Assert.Equal((1149f, 86f), A350UnitClick.ToView(Shown(841, 0, 1), View(), 308, 86));

    [Fact]
    public void A_scaled_display_maps_by_its_scale() =>
        Assert.Equal((2 * 100f + 10f, 2 * 50f + 5f), A350UnitClick.ToView(Shown(10, 5, 2), View(), 100, 50));

    // The three clicks that landed on the live aircraft, 2026-12-19.
    [Theory]
    [InlineData(116, 86, -9, 0, 1, 107, 86, A350Unit.CenterLower, 1638)]
    [InlineData(308, 86, 841, 0, 1, 1149, 86, A350Unit.CenterLower, 1638)]
    [InlineData(692, 86, 841, 0, 1, 1533, 86, A350Unit.OuterLeft, 1644)]
    public void The_measured_clicks_land(float x, float y, float ox, float oy, float scale, float vx, float vy, A350Unit unit, float width) =>
        Assert.Equal((vx, vy), A350UnitClick.ToView(Shown(ox, oy, scale, unit), View(unit, width), x, y));

    [Fact]
    public void The_views_size_plays_no_part() =>
        Assert.Equal(A350UnitClick.ToView(Shown(841, 0, 1), View(w: 1638), 5, 6), A350UnitClick.ToView(Shown(841, 0, 1), View(w: 1644), 5, 6));

    [Fact]
    public void A_click_moves_presses_then_releases_and_clicks_120_ms_later()
    {
        string js = A350UnitClick.ClickJs(149, 1149, 86);
        int move = js.IndexOf("Coherent.call('WASM_MOUSE_MOVE',149,1149,86,0)", StringComparison.Ordinal);
        int down = js.IndexOf("Coherent.call('WASM_MOUSE_DOWN',149,1149,86,0)", StringComparison.Ordinal);
        int wait = js.IndexOf("setTimeout(function(){", StringComparison.Ordinal);
        int up = js.IndexOf("Coherent.call('WASM_MOUSE_UP',149,1149,86,0)", StringComparison.Ordinal);
        int click = js.IndexOf("Coherent.call('WASM_CLICK',149,1149,86,0)", StringComparison.Ordinal);
        Assert.True(0 < move && move < down && down < wait && wait < up && up < click, js);
        Assert.Contains("},120);return 'ok'", js);
    }

    [Fact]
    public void A_click_answers_moved_when_the_unit_instrument_has_another_guid()
    {
        string js = A350UnitClick.ClickJs(149, 1, 2);
        Assert.Contains("wasm_gauge=DU_A350", js);
        Assert.Contains("e.getAttribute('guid')!=='149')return 'moved'", js);
        Assert.True(js.IndexOf("return 'moved'", StringComparison.Ordinal) < js.IndexOf("WASM_MOUSE_MOVE", StringComparison.Ordinal));
    }

    [Fact]
    public void A_drag_presses_at_the_first_point_moves_and_releases_at_the_second_with_no_click()
    {
        string js = A350UnitClick.DragJs(149, 10, 20, 110.5f, 220);
        int move = js.IndexOf("Coherent.call('WASM_MOUSE_MOVE',g,x0,y0,0)", StringComparison.Ordinal);
        int down = js.IndexOf("Coherent.call('WASM_MOUSE_DOWN',g,x0,y0,0)", StringComparison.Ordinal);
        int move2 = js.IndexOf("Coherent.call('WASM_MOUSE_MOVE',g,x,y,0)", StringComparison.Ordinal);
        int up = js.IndexOf("Coherent.call('WASM_MOUSE_UP',g,x1,y1,0)", StringComparison.Ordinal);
        Assert.True(0 < move && move < down && down < move2 && move2 < up, js);
        Assert.Contains("x0=10,y0=20,x1=110.5,y1=220,n=8", js);
        Assert.DoesNotContain("WASM_CLICK", js);
        Assert.Contains("return 'moved'", js);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Numbers_are_written_with_the_invariant_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            string click = A350UnitClick.ClickJs(149, 1149.5f, 86.25f);
            string drag = A350UnitClick.DragJs(149, 1.5f, 2.5f, 3.5f, 4.5f);
            Assert.Contains("149,1149.5,86.25,0", click);
            Assert.Contains("x0=1.5,y0=2.5,x1=3.5,y1=4.5", drag);
            Assert.DoesNotContain("1149,5", click);
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
