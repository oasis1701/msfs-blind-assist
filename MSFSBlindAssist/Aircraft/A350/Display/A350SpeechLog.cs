using System.Text.RegularExpressions;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Aircraft.A350.Display;

/// <summary>
/// What MSFSBA said while the A350 was loaded, in a350_speech.log: every sentence through the one announcer
/// (<see cref="MSFSBlindAssist.Accessibility.ScreenReaderAnnouncer.Trace"/>), and each background call-out it kept quiet,
/// with why, so "it never told me" and "it told me twice" can both be answered from a pilot's log. Nothing secret can reach
/// it: what is never spoken is never here, and a field's value that is spoken ("Set HOPPIE LOGON to ABC123", the OIS window's
/// list fallback with STREAMER MODE off) is left out ([A350-12]), as is the sign-in code the OIS's LOGIN WITH NAVIGRAPH pop-up
/// shows (spoken so the pilot can type it on Navigraph's site, never logged: plan 06), and the one the tablet's Navigraph pop-up
/// shows (final review 3, I3).
/// </summary>
public static class A350SpeechLog
{
    private static readonly LogChannel Channel = Log.Channel("a350_speech");

    /// <summary>The window's confirmation of a value set (<c>FbwEfbForm.FieldSetSpoken</c>).</summary>
    private static readonly Regex FieldSet = new(@"^(Set .+?) to .+$", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>The pop-up's code: the word after "User Code" and its colons, up to a space or a colon ("User Code: 0AAA000A: This
    /// window will close…", as the OIS window reads it).</summary>
    private static readonly Regex SignInCode = new(@"(User Code:+\s*)[^\s:]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>The tablet's Navigraph pop-up's code (final review 3, I3): the tablet agent reads its code element
    /// (<c>.navigraph-auth__code</c>) as its own part and says it last, after its own words "Sign-in code: "
    /// (<c>A.SIGN_IN_CODE_WORDS</c> in coherent-a350-efb-agent.js; keep the two alike). Everything after them goes, whatever the code
    /// looks like (what the tablet prints there is unmeasured), and so does any alert said after it in the same line.</summary>
    private static readonly Regex TabletSignInCode = new(@"(Sign-in code: ).*$", RegexOptions.Compiled | RegexOptions.Singleline);

    /// <summary>A sentence as the log may hold it: a field set keeps the field's name and loses its value; a sign-in code is replaced,
    /// the rest of its sentence kept (the tablet's: the rest of its line dropped).</summary>
    internal static string ForTheLog(string line) =>
        FieldSet.Match(line) is { Success: true } set
            ? set.Groups[1].Value + " to (value not logged)"
            : TabletSignInCode.Replace(SignInCode.Replace(line, "$1(not logged)"), "$1(not logged)");

    /// <summary>A sentence the announcer took: how (announce, immediate, queued, dropped) and what.</summary>
    public static void Said(string how, string line) => Channel.Info($"{how}: {ForTheLog(line)}");

    /// <summary>A call-out kept quiet: from what reader, why (muted, settling after a load, the pilot's own) and what.</summary>
    public static void Quiet(string reader, string why, string line) => Channel.Debug($"quiet ({reader}, {why}): {line}");
}
