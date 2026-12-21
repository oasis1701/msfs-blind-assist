using System.Runtime.InteropServices;

namespace MSFSBlindAssist.Utils;

/// <summary>
/// Which window has the keyboard, and giving it to another. For a window that has to come up
/// over the simulator by itself (<c>GsxDialogForm</c>): Windows lets a background program do
/// that only sometimes, so the caller checks with <see cref="IsForeground"/> afterwards and
/// speaks instead when it did not work.
/// </summary>
internal static class WindowForeground
{
    /// <summary>How long <see cref="TryForceAsync"/> waits for its helper thread before giving up.</summary>
    private const int ForceTimeoutMs = 500;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool attach);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    /// <summary>The window that has the keyboard now; zero when none has.</summary>
    public static IntPtr Current() => GetForegroundWindow();

    public static bool IsForeground(IntPtr window) => window != IntPtr.Zero && GetForegroundWindow() == window;

    /// <summary>Gives the keyboard back to a window remembered with <see cref="Current"/>. Zero, or a window that is gone, does nothing.</summary>
    public static void Restore(IntPtr window)
    {
        if (window != IntPtr.Zero) SetForegroundWindow(window);
    }

    /// <summary>
    /// One stronger try at bringing <paramref name="window"/> to the front: join the input queue
    /// of the thread that has the keyboard, ask, leave. It runs on a short-lived thread of its
    /// own, because joining the queue of a program that is not answering (a simulator mid-load)
    /// can block the caller, and the UI thread must never wait on the simulator. Gives up after
    /// half a second. True only when the call itself reported success: check
    /// <see cref="IsForeground"/> a moment later for what really happened.
    /// </summary>
    public static async Task<bool> TryForceAsync(IntPtr window)
    {
        if (window == IntPtr.Zero) return false;
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var helper = new Thread(() =>
        {
            bool ok = false;
            try
            {
                // The first user32 call also gives this thread the message queue AttachThreadInput needs.
                IntPtr foreground = GetForegroundWindow();
                if (foreground == window)
                {
                    ok = true;
                }
                else
                {
                    uint self = GetCurrentThreadId();
                    uint other = foreground != IntPtr.Zero ? GetWindowThreadProcessId(foreground, out _) : 0;
                    bool attached = other != 0 && other != self && AttachThreadInput(self, other, true);
                    try { ok = SetForegroundWindow(window); }
                    finally { if (attached) AttachThreadInput(self, other, false); }
                }
            }
            catch (Exception)
            {
                ok = false;
            }
            done.TrySetResult(ok);
        })
        {
            IsBackground = true,
            Name = "WindowForeground.TryForce",
        };

        try { helper.Start(); }
        catch (Exception) { return false; }

        var first = await Task.WhenAny(done.Task, Task.Delay(ForceTimeoutMs)).ConfigureAwait(false);
        return first == done.Task && done.Task.Result;
    }
}
