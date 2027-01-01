using MSFSBlindAssist.Aircraft.A350;

namespace MSFSBlindAssist.Tests.A350;

// Tuning on an RMP (manual p. 75, live 2026-10-28): the page key, the frequency typed on the keypad (the leading 1 and
// the point optional: 2 1 9 is 121.900), the line select key loads it as standby, the activation key swaps it in.
// Each key is one Set of 1 on its input event; the window sends them through the calculator, one unique string each.
public class A350RmpTests
{
    [Theory]
    [InlineData('0', "0")]
    [InlineData('9', "9")]
    public void A_typed_character_is_a_keypad_key(char c, string key)
    {
        Assert.Equal(key, A350Rmp.KeyFor(c));
    }

    [Fact]
    public void A_character_with_no_key_has_none()
    {
        Assert.Null(A350Rmp.KeyFor('A'));
        Assert.Null(A350Rmp.KeyFor(' '));
        Assert.Null(A350Rmp.KeyFor('.'));   // the keypad has one, which the aircraft never takes
    }

    [Fact]
    public void A_key_is_pressed_on_its_own_rmp()
    {
        Assert.Equal("1 (>B:AIRLINER_RMP_LSK1_1_Set)", A350Rmp.Press(1, "LSK1"));
        Assert.Equal("1 (>B:AIRLINER_RMP_9_3_Set)", A350Rmp.Press(3, "9"));
        Assert.Equal("1 (>B:AIRLINER_RMP_ADK2_2_Set)", A350Rmp.Press(2, A350Rmp.ActivationKey(2)));
        Assert.Equal("LSK3", A350Rmp.LineSelectKey(3));
    }

    // What the cockpit model's own press code sets (2.0.0's behavior file, all 84 keys): the aircraft puts it back to 0 as it takes the key.
    [Theory]
    [InlineData(1, "0", "RMP_CPT_NUM_0_KEY")]
    [InlineData(2, "9", "RMP_FO_NUM_9_KEY")]
    [InlineData(3, "PERIOD", "RMP_OVHD_PERIOD_KEY")]
    [InlineData(1, "CLR", "RMP_CPT_NUM_CLR_KEY")]
    [InlineData(1, "LSK1", "RMP_CPT_RSK_1_KEY")]
    [InlineData(2, "ADK3", "RMP_FO_LSK_3_KEY")]
    [InlineData(3, "MSG_CLR", "RMP_OVHD_CLR_INFO_KEY")]
    [InlineData(1, "VHF", "RMP_CPT_VHF_KEY")]
    [InlineData(1, "DOWN", "RMP_CPT_DOWN_KEY")]
    public void Each_key_has_the_variable_its_press_sets(int rmp, string key, string lvar)
    {
        Assert.Equal(lvar, A350Rmp.KeyVar(rmp, key));
    }

    [Fact]
    public void Every_page_key_is_an_rmp_key()
    {
        Assert.Equal(new[] { "VHF", "HF", "TEL", "SQWK", "MENU", "NAV" }, A350Rmp.Pages);
    }

    // A squawk is set with the stock XPNDR_SET (BCD), as the A380 window sets it: the A350 keeps TRANSPONDER CODE:1 and
    // its RMPs in step (live: 8192 put SQUAWK : 2000 on RMP 1), whatever the keypad's entry state.
    [Theory]
    [InlineData("2000", 0x2000)]
    [InlineData("7700", 0x7700)]
    [InlineData("1234", 0x1234)]
    public void A_squawk_is_four_octal_digits_in_bcd(string code, int bcd)
    {
        Assert.Equal(bcd, A350Rmp.SquawkBcd(code));
    }

    [Theory]
    [InlineData("2080")]   // 8 is no transponder digit
    [InlineData("200")]
    [InlineData("20000")]
    [InlineData("2a00")]
    public void An_invalid_squawk_has_no_code(string code)
    {
        Assert.Null(A350Rmp.SquawkBcd(code));
    }

    [Fact]
    public void Every_alt_letter_page_key_of_the_window_is_an_rmp_page_key()
    {
        Assert.All(MSFSBlindAssist.Forms.A350.A350RmpWindow.PageKeys.Values, k => Assert.Contains(k, A350Rmp.Pages));
        Assert.Equal("VHF", MSFSBlindAssist.Forms.A350.A350RmpWindow.PageKeys[System.Windows.Forms.Keys.V]);   // the A380's letter
        Assert.DoesNotContain(System.Windows.Forms.Keys.T, MSFSBlindAssist.Forms.A350.A350RmpWindow.PageKeys.Keys);   // T is the squawk
    }

    // A page key's result is what its fresh draw changed; iniBuilds 1.2.7's RMP draws only its VHF page, so the other
    // page keys change nothing, which is said rather than left silent.
    [Fact]
    public void A_page_key_reads_the_lines_it_changed()
    {
        var before = new[] { "VHF1: active 121.900, white; standby 118.700, cyan", "SQUAWK : 2000 - STBY, white" };
        var after = new[] { "VHF1: active 121.900, white; standby 122.800, cyan", "SQUAWK : 2000 - STBY, white" };
        Assert.Equal("VHF1: active 121.900, white; standby 122.800, cyan", A350Rmp.PageReadBack("VHF", before, after));
    }

    [Fact]
    public void A_page_key_that_changed_nothing_says_so()
    {
        var lines = new[] { "VHF1: active 121.900, white; standby 118.700, cyan" };
        Assert.Equal("HF page: screen unchanged", A350Rmp.PageReadBack("HF", lines, lines));
    }

    [Fact]
    public void A_page_key_reads_at_most_three_changed_lines()
    {
        var after = new[] { "a", "b", "c", "d" };
        Assert.Equal("a. b. c", A350Rmp.PageReadBack("NAV", Array.Empty<string>(), after));
    }

    [Fact]
    public void Each_rmp_draws_on_its_own_gauge()
    {
        Assert.Equal(("RMP", 0), A350Rmp.Gauge(1));
        Assert.Equal(("RMP", 2), A350Rmp.Gauge(3));
    }

    // Plan 10 Task 1 (live 2026-11-03, 1.2.8): the RMP's IDENT (manual p. 75, "transmitting the IDENT") is the SQWK page's
    // "*IDENT", its third left-hand key: TRANSPONDER IDENT went on for about 18 s and the RMP showed TRANSMITTING IDENT until
    // MSG CLR. The window's Alt+I (the A380 window's) takes the cockpit's way: the SQWK page, then that key; ADK3 on another
    // page is VHF3's swap.
    [Fact]
    public void Ident_presses_the_sqwk_page_then_its_left_key_3()
    {
        Assert.Equal(new[] { "SQWK", "ADK3" }, A350Rmp.IdentKeys);
    }

    [Fact]
    public void Ident_reads_back_the_rmps_message()
    {
        var after = new[] { "AUTO, grey", "SQWK: 2000, cyan", "IDENT, cyan", "TRANSMITTING IDENT, white" };
        Assert.Equal("TRANSMITTING IDENT, white", A350Rmp.IdentReadBack(after));
    }

    [Fact]
    public void Ident_with_no_message_says_it_was_pressed()
    {
        Assert.Equal("IDENT pressed", A350Rmp.IdentReadBack(new[] { "AUTO, grey", "SQWK: 2000, cyan", "*IDENT, cyan" }));
    }
}
