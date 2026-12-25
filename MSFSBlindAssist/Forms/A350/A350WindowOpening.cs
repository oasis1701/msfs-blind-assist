using System.Runtime.InteropServices;

namespace MSFSBlindAssist.Forms.A350;

/// <summary>
/// How the A350's list windows (ND, MFD, RMP, mailbox) open, in one place (deferred 1: four near-copies of one ShowForm): shown, or
/// the open one brought forward, out of the taskbar's minimized state, in front of the simulator, focus on its list. The window to
/// hand the foreground back to on close is <see cref="A350FcuWindowBase.ReturnTo"/>'s: the one in front as the window opens, kept
/// while the window's key brings an open window forward.
/// </summary>
internal static class A350WindowOpening
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    /// <summary>Shows <paramref name="form"/> with focus on <paramref name="focus"/>; returns the window to give the foreground back
    /// to when it closes (<paramref name="previous"/> while it was already open).</summary>
    internal static IntPtr Show(Form form, IntPtr previous, Control focus)
    {
        IntPtr returnTo = A350FcuWindowBase.ReturnTo(form.Visible, previous, GetForegroundWindow());
        if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
        form.Show();
        form.BringToFront();
        form.Activate();
        // The key opens the window while the sim has the foreground, where Activate alone can leave it behind it.
        form.TopMost = true;
        form.TopMost = false;
        focus.Focus();
        return returnTo;
    }
}
