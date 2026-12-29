using System.Windows.Forms;

namespace MSFSBlindAssist.Forms;

/// <summary>
/// The Monitor Manager's check list. Space and a click tick a row; a typed letter only moves to one ([MON-12]).
/// </summary>
/// <remarks>
/// <see cref="CheckedListBox"/> with <see cref="CheckedListBox.CheckOnClick"/> ticks on EVERY selection change Windows reports to
/// it except the arrow, Home, End and page keys'. The row a typed letter jumps to is one of them: looking for a variable by its
/// first letter muted or unmuted it, unasked.
/// </remarks>
internal sealed class MonitorManagerListBox : CheckedListBox
{
    private const int WM_CHAR = 0x0102;

    private bool _typing;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg != WM_CHAR || (char)m.WParam == ' ') { base.WndProc(ref m); return; }
        _typing = true;
        try { base.WndProc(ref m); }
        finally { _typing = false; }
    }

    protected override void OnItemCheck(ItemCheckEventArgs e)
    {
        if (_typing) { e.NewValue = e.CurrentValue; return; }   // no event either: nothing was ticked
        base.OnItemCheck(e);
    }
}
