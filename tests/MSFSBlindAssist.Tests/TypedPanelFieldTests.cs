using System.Reflection;
using System.Windows.Forms;
using MSFSBlindAssist.Controls;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// A panel's typed field: what is typed next replaces what stood in it. Before, coming back to the field put the new digits
/// after the old ones: "7600" then "4000" was refused as 76004000, and "21" then "5" would have been heading 215 (A350,
/// 2026-12-27). Every dedicated entry window already selects its text after Enter.
/// </summary>
public class TypedPanelFieldTests
{
    private static void Raise(TextBox box, string method, EventArgs e) =>
        typeof(Control).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(box, new object[] { e });

    private static (Form Form, TextBox Box) Field(Action apply)
    {
        var form = new Form();
        var box = new TextBox();
        form.Controls.Add(box);
        TypedPanelField.Wire(box, apply);
        _ = form.Handle;
        _ = box.Handle;
        return (form, box);
    }

    [Fact]
    public void Coming_back_to_the_field_selects_what_stands_in_it()
    {
        var (form, box) = Field(() => { });
        using (form)
        {
            box.Text = "7600";
            box.Select(4, 0);
            Raise(box, "OnEnter", EventArgs.Empty);
            Assert.Equal("7600", box.SelectedText);
        }
    }

    [Fact]
    public void Enter_applies_the_entry_as_typed_then_selects_it()
    {
        string? applied = null;
        TextBox? field = null;
        var (form, box) = Field(() => applied = field!.Text);
        field = box;
        using (form)
        {
            box.Text = "21";
            box.Select(2, 0);
            var key = new KeyEventArgs(Keys.Enter);
            Raise(box, "OnKeyDown", key);
            Assert.Equal("21", applied);
            Assert.Equal("21", box.SelectedText);
            Assert.True(key.Handled);
            Assert.True(key.SuppressKeyPress);   // else Windows rings its bell
        }
    }

    [Fact]
    public void Other_keys_apply_nothing_and_keep_the_caret()
    {
        int applied = 0;
        var (form, box) = Field(() => applied++);
        using (form)
        {
            box.Text = "21";
            box.Select(2, 0);
            Raise(box, "OnKeyDown", new KeyEventArgs(Keys.D5));
            Assert.Equal(0, applied);
            Assert.Equal(0, box.SelectionLength);
        }
    }

    // An entry can rebuild the panel, and with it the field.
    [Fact]
    public void An_entry_that_disposes_the_field_does_no_harm()
    {
        TextBox? field = null;
        var (form, box) = Field(() => field!.Dispose());
        field = box;
        using (form)
        {
            box.Text = "21";
            Raise(box, "OnKeyDown", new KeyEventArgs(Keys.Enter));
            Assert.True(box.IsDisposed);
        }
    }
}
