using System.Runtime.InteropServices;

namespace MSFSBlindAssist.Controls;

/// <summary>A drop-down box or list that says whether <see cref="ListTypeAhead"/> may look for a typed word in it.</summary>
internal interface ITypedWordTarget
{
    /// <summary>False: every letter goes to the control as Windows sends it.</summary>
    bool TakesTypedWords { get; }
}

/// <summary>
/// Letters typed one after another in a drop-down box or a list choose the item that starts with all of them: "34L" lands
/// on runway 34L. Windows' own look at one letter at a time ("3", then nothing for "4" and "L"), so typing a runway chose
/// the first one of its number, 34C before 34L. Active for every <see cref="ComboBoxStyle.DropDownList"/> box and every
/// single-choice <see cref="ListBox"/> of the app, the A380's and A350's MFD pages included; the first letter, unless an item is named by it alone
/// (<see cref="WholeName"/>), and letters no item starts with, stay Windows' (the same letter again goes on to the next item).
/// <para>
/// A letter taken here never reaches the control's KeyPress, so a control whose letters mean something else says so with
/// <see cref="ITypedWordTarget"/>: the MCDU and CDU lists (<see cref="FirstLetterListBox"/>), the radio panels and the GSX
/// menu (<see cref="Forms.DisplayListBox.SuppressTypeAhead"/>), a locked 757 settings box. So does an aircraft panel's box
/// (<see cref="PanelComboBox"/>), whose every choice moves a switch. A <see cref="CheckedListBox"/> is
/// left alone: Windows changes the check mark of the row a letter goes to.
/// </para>
/// </summary>
internal sealed class ListTypeAhead : IMessageFilter
{
    /// <summary>A pause this long starts a new word, as in Windows' lists.</summary>
    internal const int PauseMs = 1000;

    private const int WmKeyDown = 0x0100, WmSysKeyDown = 0x0104, WmLButtonDown = 0x0201;
    private const int WmChar = 0x0102, WmReflectCommand = 0x2111, CbSetCurSel = 0x014E;
    private const int CbnSelChange = 1, CbnSelEndOk = 9;

    private readonly Func<long> _clock;
    private IntPtr _control;
    private string _typed = "";
    private long _at;
    private long? _pressed;

    public ListTypeAhead() : this(() => GetMessageTime()) { }

    /// <summary>A clock in milliseconds: when the message being read was sent, not when the app came to read it.</summary>
    internal ListTypeAhead(Func<long> clock) => _clock = clock;

    /// <summary>The item to choose for the letters typed: the chosen one while it still starts with them, else the next
    /// that does, round the end; -1 for none. An item that starts with the letters as typed comes before one that does so only
    /// without its spaces ("A5" for "A 5 - Gate", as the gate search reads it), and in each the whole name before a longer one:
    /// "A5" is stand A 5, not A 50.</summary>
    internal static int Find(IReadOnlyList<string> items, int current, string typed)
    {
        string bare = WithoutSpaces(typed);
        if (bare.Length == 0) return -1;
        int best = -1, bestRank = int.MaxValue;
        for (int i = 0; i < items.Count && bestRank > 0; i++)
        {
            int at = (Math.Max(current, 0) + i) % items.Count;
            string item = items[at].TrimStart();
            int rank = item.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? (EndsAt(item, typed.Length) ? 0 : 1)
                : LengthWithSpaces(item, bare) is int length and > 0 ? (EndsAt(item, length) ? 2 : 3)
                : int.MaxValue;
            if (rank < bestRank) (best, bestRank) = (at, rank);
        }
        return best;
    }

    private static string WithoutSpaces(string text) => string.Concat(text.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>The name ends there: no letter or digit follows.</summary>
    private static bool EndsAt(string item, int length) => length >= item.Length || !char.IsLetterOrDigit(item[length]);

    /// <summary>How much of the item the letters take up when its spaces are passed over; 0 when it does not start with them.</summary>
    private static int LengthWithSpaces(string item, string bare)
    {
        int matched = 0;
        for (int i = 0; i < item.Length; i++)
        {
            if (char.IsWhiteSpace(item[i])) continue;
            if (char.ToUpperInvariant(item[i]) != char.ToUpperInvariant(bare[matched])) return 0;
            if (++matched == bare.Length) return i + 1;
        }
        return 0;
    }

    public bool PreFilterMessage(ref Message m)
    {
        // Out of the box, pressed, or arrowed on: the next letter starts a new entry, also in the box last typed in. (Tab, Enter
        // and Escape reach a form as keys going down, never as characters.)
        if (m.Msg is WmSysKeyDown or WmLButtonDown
            || m.Msg == WmKeyDown && (m.HWnd != _control || (Keys)(int)m.WParam is Keys.Tab or Keys.Enter or Keys.Escape
                or (>= Keys.PageUp and <= Keys.Down)))
            _typed = "";
        // The character is made when the app reads the key, however busy it was: the pilot's own time is the key's.
        if (m.Msg == WmKeyDown) _pressed = _clock();
        if (m.Msg != WmChar) return false;
        long now = _pressed ?? _clock();
        _pressed = null;
        if (Control.FromHandle(m.HWnd) is not ListControl control || !TakesWords(control)) return false;
        char typed = (char)m.WParam;
        if (char.IsControl(typed)) { _typed = ""; return false; }
        bool goesOn = _typed.Length > 0 && _control == m.HWnd && now - _at is >= 0 and < PauseMs;
        bool again = _control == m.HWnd && _typed.Equals(typed.ToString(), StringComparison.OrdinalIgnoreCase);
        (_control, _at) = (m.HWnd, now);
        if (goesOn)
        {
            int found = Find(Texts(control), control.SelectedIndex, _typed + typed);
            if (found >= 0)
            {
                _typed += typed;
                if (found != control.SelectedIndex) Choose(control, found);
                return true;
            }
        }
        _typed = typed.ToString();
        // The same letter again, however late, is Windows' to go on with: so it still walks through every item that starts with it.
        if (again || WholeName(Texts(control), typed) is not (>= 0 and var named)) return false;
        if (named != control.SelectedIndex) Choose(control, named);
        return true;
    }

    /// <summary>The item whose whole name is the first letter typed, taxiway S where S1 stands before it; -1 for none.</summary>
    internal static int WholeName(IReadOnlyList<string> items, char typed)
    {
        string name = typed.ToString();
        for (int i = 0; i < items.Count; i++)
            if (items[i].Trim().Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private static bool TakesWords(ListControl control) =>
        control is not ITypedWordTarget { TakesTypedWords: false }
        && control is ComboBox { DropDownStyle: ComboBoxStyle.DropDownList }
            or ListBox { SelectionMode: SelectionMode.One } and not CheckedListBox;

    private static List<string> Texts(ListControl control) =>
        (control is ComboBox box ? box.Items.Cast<object>() : ((ListBox)control).Items.Cast<object>())
        .Select(item => control.GetItemText(item) ?? "").ToList();

    /// <summary>Chooses an item as Windows does for a letter. A list, and a box whose list is open, say only that the choice
    /// moved; a closed box also says that the pilot chose it (an open one says that when Enter closes it).</summary>
    private static void Choose(ListControl control, int index)
    {
        if (control is not ComboBox box)
        {
            // Outside the control's own window procedure nothing catches what a handler throws, and it would end the app. (A box's
            // handlers run inside it, by the messages below.)
            try { control.SelectedIndex = index; }
            catch (Exception ex) { Application.OnThreadException(ex); }
            return;
        }
        SendMessage(box.Handle, CbSetCurSel, index, 0);
        if (!box.DroppedDown) SendMessage(box.Handle, WmReflectCommand, CbnSelEndOk << 16, box.Handle);
        SendMessage(box.Handle, WmReflectCommand, CbnSelChange << 16, box.Handle);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetMessageTime();
}

/// <summary>A switch on an aircraft's panel: every choice in the closed box moves it, and a typed word chooses at each letter
/// on the way (Windows' pick for the first one, then the word), so the switch would move twice. A 787's flap handler counts its
/// steps from a state that the first move has made old: "15" typed at Up ended at 17. One letter at a time, as Windows does it.</summary>
internal sealed class PanelComboBox : ComboBox, ITypedWordTarget
{
    public PanelComboBox() => DropDownStyle = ComboBoxStyle.DropDownList;

    bool ITypedWordTarget.TakesTypedWords => false;
}

/// <summary>A list that keeps Windows' own way with letters, one at a time: the MCDU and CDU screens, the A380's
/// checklist (its selection follows the cockpit's own cursor) and the GSX choices (which take no letter at all).</summary>
internal sealed class FirstLetterListBox : ListBox, ITypedWordTarget
{
    bool ITypedWordTarget.TakesTypedWords => false;
}
