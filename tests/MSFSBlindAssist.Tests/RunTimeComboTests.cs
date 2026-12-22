using System.Windows.Forms;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// A panel combo whose items its aircraft gives at run time (SimVarDefinition.RunTimeComboItems; first user: the A350's
/// runway condition, empty while the cockpit's menu is closed): MainForm.FillRunTimeCombo puts the items and the selection
/// on the combo, MainForm.RunTimeComboValue reads the pick back. A combo that already holds the same items is not rebuilt
/// (a screen reader would lose its place in it), and an unchanged selection is not set again (it would be read again).
/// </summary>
public class RunTimeComboTests
{
    private static readonly KeyValuePair<double, string>[] Six =
    {
        new(6, "6, dry"), new(5, "5, wet, good"), new(4, "4, compacted snow, good to medium"),
        new(3, "3, snow or slippery when wet, medium"), new(2, "2, standing water or slush, medium to poor"), new(1, "1, ice, poor"),
    };

    private static readonly KeyValuePair<double, string>[] None = Array.Empty<KeyValuePair<double, string>>();

    private static ComboBox Combo() => new() { DropDownStyle = ComboBoxStyle.DropDownList };

    [Fact]
    public void An_empty_list_leaves_the_combo_with_no_item_and_no_pick()
    {
        using var combo = Combo();
        Assert.False(MainForm.FillRunTimeCombo(combo, None, null));   // nothing to change
        Assert.Empty(combo.Items);
        Assert.Equal(-1, combo.SelectedIndex);
        Assert.Null(MainForm.RunTimeComboValue(combo));
    }

    [Fact]
    public void The_items_stand_in_the_order_given_and_the_combo_on_the_selected_value()
    {
        using var combo = Combo();
        Assert.True(MainForm.FillRunTimeCombo(combo, Six, 5));
        Assert.Equal(Six.Select(i => i.Value), combo.Items.Cast<string>());
        Assert.Equal("5, wet, good", combo.SelectedItem);
        Assert.Equal(5, MainForm.RunTimeComboValue(combo));
    }

    [Fact]
    public void The_pick_is_read_back_as_the_items_value_not_its_place()
    {
        using var combo = Combo();
        MainForm.FillRunTimeCombo(combo, Six, 6);
        combo.SelectedIndex = 5;   // the pilot arrowed to the last item
        Assert.Equal(1, MainForm.RunTimeComboValue(combo));
    }

    [Fact]
    public void The_same_items_again_are_not_rebuilt_and_only_a_changed_selection_is_set()
    {
        using var combo = Combo();
        MainForm.FillRunTimeCombo(combo, Six, 6);
        var first = combo.Items[0];
        int moves = 0;
        combo.SelectedIndexChanged += (_, _) => moves++;
        Assert.False(MainForm.FillRunTimeCombo(combo, Six.ToList(), 6));   // the same, in another list
        Assert.Same(first, combo.Items[0]);
        Assert.Equal(0, moves);
        Assert.True(MainForm.FillRunTimeCombo(combo, Six, 4));   // put back on what the aircraft holds
        Assert.Equal(1, moves);
        Assert.Equal(4, MainForm.RunTimeComboValue(combo));
    }

    [Fact]
    public void Emptying_the_combo_drops_its_items_and_its_pick()
    {
        using var combo = Combo();
        MainForm.FillRunTimeCombo(combo, Six, 3);
        Assert.True(MainForm.FillRunTimeCombo(combo, None, null));
        Assert.Empty(combo.Items);
        Assert.Equal(-1, combo.SelectedIndex);
        Assert.Null(MainForm.RunTimeComboValue(combo));
    }

    [Fact]
    public void A_selected_value_the_items_lack_leaves_the_combo_on_no_item()
    {
        using var combo = Combo();
        MainForm.FillRunTimeCombo(combo, Six, 9);
        Assert.Equal(-1, combo.SelectedIndex);
        Assert.Null(MainForm.RunTimeComboValue(combo));
    }

    // Opt-in: no definition offers a run-time combo unless it sets the delegate, so every other aircraft's rows build as before.
    [Fact]
    public void A_definition_offers_no_run_time_combo_unless_it_sets_one() =>
        Assert.Null(new MSFSBlindAssist.SimConnect.SimVarDefinition().RunTimeComboItems);

    // ---- what the combo's SelectionChangeCommitted does (MainForm.RunTimeComboPicked: no test can build MainForm, so the
    // handler's decision is the static it calls) ----

    private readonly List<double> _picked = new();
    private int _refills;

    private void Committed(ComboBox combo, bool filling = false, bool buildingPanel = false) =>
        MainForm.RunTimeComboPicked(combo, filling, buildingPanel, () => _refills++, _picked.Add);

    [Fact]
    public void A_pick_goes_to_the_aircraft_as_the_picked_items_value()
    {
        using var combo = Combo();
        MainForm.FillRunTimeCombo(combo, Six, 6);
        combo.SelectedIndex = 2;
        Committed(combo);
        Assert.Equal(new double[] { 4 }, _picked);
        Assert.Equal(0, _refills);
    }

    [Fact]
    public void A_fill_is_no_pick()
    {
        using var combo = Combo();
        MainForm.FillRunTimeCombo(combo, Six, 6);
        Committed(combo, filling: true);
        Assert.Empty(_picked);
        Assert.Equal(0, _refills);
    }

    // Review 2026-12-20: a pick made while the panel is still being built is not sent, and the aircraft, which never got
    // it, has no change of its own to fill the combo for: the combo is put back at once.
    [Fact]
    public void A_pick_made_while_the_panel_is_still_being_built_is_not_sent_and_the_combo_is_put_back()
    {
        using var combo = Combo();
        MainForm.FillRunTimeCombo(combo, Six, 6);
        combo.SelectedIndex = 3;
        MainForm.RunTimeComboPicked(combo, filling: false, buildingPanel: true,
            refill: () => { _refills++; MainForm.FillRunTimeCombo(combo, Six, 6); }, pick: _picked.Add);
        Assert.Empty(_picked);
        Assert.Equal(1, _refills);
        Assert.Equal(6, MainForm.RunTimeComboValue(combo));
    }

    [Fact]
    public void A_combo_on_no_item_picks_nothing()
    {
        using var combo = Combo();
        Committed(combo);
        Assert.Empty(_picked);
        Assert.Equal(0, _refills);
    }
}
