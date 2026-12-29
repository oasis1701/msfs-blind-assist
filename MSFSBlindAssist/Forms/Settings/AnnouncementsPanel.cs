using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Settings;

namespace MSFSBlindAssist.Forms.Settings;

/// <summary>Announcements section of the unified Settings dialog. Extracted from the retired
/// standalone announcement-settings dialog — same controls, same AccessibleNames. The old
/// General/Weather inner TabControl was first replaced with two stacked GroupBoxes; the
/// Weather group has since moved to its own top-level Settings tab (WeatherPanel), leaving
/// this panel with only the General group.</summary>
public class AnnouncementsPanel : UserControl, ISettingsPanel
{
    // ── General group ────────────────────────────────────────────────────────
    private RadioButton _screenReaderRadio = null!;
    private RadioButton _sapiRadio = null!;
    private TextBox _statusBox = null!;
    private CheckBox _brailleCheck = null!;
    private ComboBox _nearestCityIntervalCombo = null!;
    private CheckBox _timeWithSecondsCheck = null!;
    private CheckBox _gsxBackgroundMonitoring = null!;
    private CheckBox _altitudeCalloutsCheck = null!;

    public string TabTitle => "Announcements";

    public AnnouncementsPanel()
    {
        InitializeComponent();
        UpdateScreenReaderStatus();
        // The box says whether the reader found is used, so it follows the radios (no new look, no speech).
        _screenReaderRadio.CheckedChanged += (_, _) => ShowScreenReaderStatus();
        _sapiRadio.CheckedChanged += (_, _) => ShowScreenReaderStatus();
    }

    private void InitializeComponent()
    {
        AutoScroll = true;

        var generalGroup = BuildGeneralGroup();

        Controls.Add(generalGroup);
    }

    private GroupBox BuildGeneralGroup()
    {
        var group = new GroupBox
        {
            Text = "General",
            Location = new System.Drawing.Point(12, 12),
            Size = new System.Drawing.Size(460, 350),
            AccessibleName = "General",
            AccessibleDescription = "Announcement mode and location announcement settings",
        };

        var modeLabel = new Label
        {
            Text = "Choose how announcements are delivered:",
            Location = new System.Drawing.Point(12, 24),
            Size = new System.Drawing.Size(420, 20),
            AccessibleName = "Announcement mode"
        };

        _screenReaderRadio = new RadioButton
        {
            Text = "Screen Reader (NVDA, JAWS, ZDSR, etc.) - Recommended",
            Location = new System.Drawing.Point(12, 52),
            Size = new System.Drawing.Size(420, 25),
            AccessibleName = "Screen Reader Mode",
            AccessibleDescription = "Send announcements through your screen reader for natural speech integration",
        };

        _sapiRadio = new RadioButton
        {
            Text = "SAPI (Windows Speech) - Fallback",
            Location = new System.Drawing.Point(12, 80),
            Size = new System.Drawing.Size(420, 25),
            AccessibleName = "SAPI Mode",
            AccessibleDescription = "Use Windows built-in speech synthesis for announcements",
        };

        _statusBox = BuildStatusBox();

        // Braille of every announcement (UserSettings.BrailleAnnouncements, default on). Off for a pilot reading a
        // display such as the MCDU in braille, where an announcement arriving replaces the line being read.
        _brailleCheck = new CheckBox
        {
            Text = "Show announcements on the braille display",
            Location = new System.Drawing.Point(12, 180),
            Size = new System.Drawing.Size(420, 25),
            AccessibleName = "Show announcements on the braille display",
            AccessibleDescription = "When checked, every announcement your screen reader speaks also appears on your braille display. Uncheck it to keep the display for what you are reading, such as the MCDU. Speech is unchanged. Default is on."
        };

        var intervalLabel = new Label
        {
            Text = "Announce nearest city automatically:",
            Location = new System.Drawing.Point(12, 217),
            Size = new System.Drawing.Size(250, 20),
            AccessibleName = "Announce nearest city automatically label"
        };

        _nearestCityIntervalCombo = new ComboBox
        {
            Location = new System.Drawing.Point(270, 214),
            Size = new System.Drawing.Size(170, 25),
            DropDownStyle = ComboBoxStyle.DropDownList,
            AccessibleName = "Nearest city announcement interval",
            AccessibleDescription = "Choose how often to automatically announce the nearest city"
        };
        _nearestCityIntervalCombo.Items.AddRange(new object[]
        {
            "Off",
            "Every 1 minute",
            "Every 2 minutes",
            "Every 5 minutes",
            "Every 10 minutes",
            "Every 15 minutes",
            "Every 20 minutes"
        });

        // Time-of-day seconds toggle (controls Output Z / Output Shift+Z format).
        _timeWithSecondsCheck = new CheckBox
        {
            Text = "Include seconds in time announcements (Output Z / Shift+Z)",
            Location = new System.Drawing.Point(12, 257),
            Size = new System.Drawing.Size(420, 25),
            AccessibleName = "Include seconds in time announcements",
            AccessibleDescription = "When checked, the local-time and Zulu-time hotkeys speak hours, minutes, and seconds. Default is hours and minutes only."
        };

        // GSX background-monitoring toggle. When checked, GSX tooltip
        // updates are spoken even when the Access GSX window is closed.
        _gsxBackgroundMonitoring = new CheckBox
        {
            Text = "Announce GSX tooltips when Access GSX window is closed",
            Location = new System.Drawing.Point(12, 285),
            Size = new System.Drawing.Size(440, 30),
            AutoSize = false,
            AccessibleName = "Announce GSX tooltips in background",
            AccessibleDescription = "When checked, GSX tooltip updates (boarding, fuel, pushback) are read aloud by the screen reader even when the Access GSX window is hidden."
        };

        // 1,000-foot altitude crossing call-outs ("5000", "6000", ...). This is their only
        // switch: the Ctrl+M monitor deliberately lists no row for INDICATED_ALTITUDE, because
        // that row could never reach the announcer (BaseAircraftDefinition explains why).
        _altitudeCalloutsCheck = new CheckBox
        {
            Text = "Announce 1,000-foot altitude crossings",
            Location = new System.Drawing.Point(12, 317),
            Size = new System.Drawing.Size(440, 25),
            AccessibleName = "Announce 1,000-foot altitude crossings",
            AccessibleDescription = "When checked, each thousand feet crossed in a climb or descent is spoken. Default is on."
        };

        group.Controls.AddRange(new Control[]
        {
            modeLabel, _screenReaderRadio, _sapiRadio, _statusBox, _brailleCheck,
            intervalLabel, _nearestCityIntervalCombo,
            _timeWithSecondsCheck,
            _gsxBackgroundMonitoring,
            _altitudeCalloutsCheck
        });

        return group;
    }

    /// <summary>The screen reader status box. A read-only TextBox, never a Label (VAT-13): a Label is not in the
    /// tab order, so with a screen reader it has to be hunted for with the review cursor. BackColor is set on
    /// purpose: a read-only TextBox ignores ForeColor until it is, and the status colour would not show. Three
    /// lines high: the second sentence of a status wraps (the test Every_status_fits_in_the_status_box measures
    /// each one). The controls under it in the General group are placed for this height.</summary>
    internal static TextBox BuildStatusBox() => new()
    {
        Location = new System.Drawing.Point(12, 112),
        Size = new System.Drawing.Size(420, 60),
        Multiline = true,
        ReadOnly = true,
        BackColor = SystemColors.Control,
        AccessibleName = "Screen Reader Status",
        Text = "Checking screen reader status..."
    };

    // What the last look found, so a mode change can reword the box without looking again.
    private string? _detectedReader;
    private bool _readerSpeaking;
    private bool _prismStarted;
    private bool _detectionFailed;

    private void UpdateScreenReaderStatus()
    {
        try
        {
            // The announcer's own reader, looked for again now: the same instance it speaks through, in the
            // same order (NVDA, then PC-Talker, ZDSR and Boy PC Reader, then JAWS and the rest).
            var readers = ScreenReaderOutput.Shared;
            _detectedReader = readers.DetectNow();
            _readerSpeaking = readers.ActiveReaderHasSpoken;
            _prismStarted = readers.Started;
            ShowScreenReaderStatus();
        }
        catch (Exception ex)
        {
            _detectionFailed = true;
            _statusBox.Text = $"Error checking screen reader: {ex.Message}{Environment.NewLine}BA speaks with Windows speech.";
            _statusBox.ForeColor = Color.Red;
        }
    }

    // The status for the mode now chosen in this panel (the saved one until a radio changes it).
    private void ShowScreenReaderStatus()
    {
        if (_detectionFailed) return;
        bool sapiChosen = _sapiRadio.Checked
            || (!_screenReaderRadio.Checked && SettingsManager.Current.AnnouncementMode == nameof(AnnouncementMode.SAPI));
        bool sapiAvailable = !ScreenReaderAnnouncer.WindowsSpeechFailedToStart;
        _statusBox.Text = ScreenReaderAnnouncer.DetectionStatusText(_detectedReader, _prismStarted, sapiChosen, sapiAvailable, _readerSpeaking);
        // Green: the reader found is the voice. Orange: Windows speech is. Red: nothing can look, or nothing speaks.
        _statusBox.ForeColor = _detectedReader != null
            ? (ScreenReaderAnnouncer.SpeaksThroughReader(sapiChosen, sapiAvailable, _readerSpeaking) ? Color.DarkGreen : Color.DarkOrange)
            : _prismStarted && sapiAvailable ? Color.DarkOrange : Color.Red;
    }

    private static int IntervalToIndex(int seconds) => seconds switch
    {
        60 => 1,
        120 => 2,
        300 => 3,
        600 => 4,
        900 => 5,
        1200 => 6,
        _ => 0
    };

    private static int IndexToInterval(int index) => index switch
    {
        1 => 60,
        2 => 120,
        3 => 300,
        4 => 600,
        5 => 900,
        6 => 1200,
        _ => 0
    };

    public void LoadFrom(UserSettings settings)
    {
        var mode = Enum.TryParse(settings.AnnouncementMode, out AnnouncementMode parsed)
            ? parsed
            : AnnouncementMode.ScreenReader;
        _screenReaderRadio.Checked = mode == AnnouncementMode.ScreenReader;
        _sapiRadio.Checked = mode == AnnouncementMode.SAPI;
        _brailleCheck.Checked = settings.BrailleAnnouncements;

        _nearestCityIntervalCombo.SelectedIndex = IntervalToIndex(settings.NearestCityAnnouncementInterval);
        _timeWithSecondsCheck.Checked = settings.AnnounceTimeWithSeconds;
        _gsxBackgroundMonitoring.Checked = settings.GsxBackgroundMonitoring;
        _altitudeCalloutsCheck.Checked = settings.AltitudeCalloutsEnabled;
    }

    public bool Validate(out string error, out Control? focus)
    {
        error = "";
        focus = null;
        return true;
    }

    public void ApplyTo(UserSettings settings)
    {
        settings.AnnouncementMode = (_screenReaderRadio.Checked
            ? AnnouncementMode.ScreenReader
            : AnnouncementMode.SAPI).ToString();
        settings.BrailleAnnouncements = _brailleCheck.Checked;
        settings.NearestCityAnnouncementInterval = IndexToInterval(_nearestCityIntervalCombo.SelectedIndex);
        settings.AnnounceTimeWithSeconds = _timeWithSecondsCheck.Checked;
        settings.GsxBackgroundMonitoring = _gsxBackgroundMonitoring.Checked;
        settings.AltitudeCalloutsEnabled = _altitudeCalloutsCheck.Checked;
    }

    public void OnLeaving()
    {
    }
}
