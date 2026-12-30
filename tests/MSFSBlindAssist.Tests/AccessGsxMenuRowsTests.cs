using MSFSBlindAssist.Forms;

namespace MSFSBlindAssist.Tests;

/// <summary>Access GSX's menu list always has a row selected, so the pilot who comes to it hears a row and not "not selected".</summary>
public class AccessGsxMenuRowsTests
{
    [Fact]
    public void The_first_row_is_selected_and_a_chosen_row_is_kept()
    {
        using var list = new DisplayListBox();
        AccessGSXForm.ShowRows(list, "GSX Menu hidden. Press F5 to open it.");
        Assert.Equal(0, list.SelectedIndex);

        AccessGSXForm.ShowRows(list, "Activate Services\n1. Request Deboarding\n2. Request Catering service");
        list.SelectedIndex = 2;
        AccessGSXForm.ShowRows(list, "Activate Services\n1. Deboarding, 12 left\n2. Request Catering service");
        Assert.Equal(2, list.SelectedIndex);
    }
}
