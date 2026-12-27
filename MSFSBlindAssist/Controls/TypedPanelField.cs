using System.Windows.Forms;

namespace MSFSBlindAssist.Controls;

/// <summary>A panel's typed field, applied by Enter (MainForm's <c>_SET</c> rows).</summary>
internal static class TypedPanelField
{
    /// <summary>
    /// Applies the field with <paramref name="apply"/> on Enter. What stands in it is selected after Enter and on coming
    /// back to it, as in the entry windows, so that the next value typed replaces it: added to the old digits, "21" and then
    /// "5" would be heading 215.
    /// </summary>
    internal static void Wire(TextBox box, Action apply)
    {
        box.Enter += (_, _) => box.SelectAll();
        // A bare TextBox swallows Enter, so a blind pilot who typed a squawk and pressed Enter heard nothing at all and
        // flew on the old code (found in review 2026-09-07). SuppressKeyPress stops the WinForms ding.
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            e.Handled = true;
            apply();
            if (!box.IsDisposed) box.SelectAll();   // an entry can rebuild the panel
        };
    }
}
