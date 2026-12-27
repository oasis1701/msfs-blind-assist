// The Monitor Manager's list, driven by the messages Windows sends it: a typed letter moves, Space ticks.
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MSFSBlindAssist.Forms;

namespace MSFSBlindAssist.Tests;

public class MonitorManagerListBoxTests
{
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);

    private static void Type(Control list, char c) => SendMessage(list.Handle, 0x0102, c, 1);

    private static T Filled<T>(T list) where T : CheckedListBox
    {
        list.CheckOnClick = true;
        list.CreateControl();
        foreach (string row in new[] { "Altimeter", "Beacon", "Flaps", "Gear" }) list.Items.Add(row, isChecked: true);
        list.SelectedIndex = 0;
        return list;
    }

    [Fact]
    public void A_typed_letter_moves_and_ticks_nothing()
    {
        using var list = Filled(new MonitorManagerListBox());
        int events = 0;
        list.ItemCheck += (_, _) => events++;

        Type(list, 'f');

        Assert.Equal(2, list.SelectedIndex);
        Assert.Equal(4, list.CheckedItems.Count);
        Assert.Equal(0, events);
    }

    // Why the class exists: the plain list mutes the row. If this fails, Windows Forms has changed and the class may go.
    [Fact]
    public void The_plain_list_unticks_the_row_a_letter_finds()
    {
        using var list = Filled(new CheckedListBox());
        Type(list, 'f');
        Assert.Equal(2, list.SelectedIndex);
        Assert.False(list.GetItemChecked(2));
    }

    [Fact]
    public void Space_still_ticks_the_row_the_letter_found()
    {
        using var list = Filled(new MonitorManagerListBox());
        Type(list, 'f');
        Type(list, ' ');
        Assert.False(list.GetItemChecked(2));
        Type(list, ' ');
        Assert.True(list.GetItemChecked(2));
    }
}
