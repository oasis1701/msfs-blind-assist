using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Settings;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Services;

public class HandFlyManager : IDisposable
{
    private readonly ScreenReaderAnnouncer announcer;
    private bool isActive = false;
    private double lastAnnouncedPitch = 0;
    private double lastAnnouncedBank = 0;
    private DateTime lastPitchAnnouncement = DateTime.MinValue;
    private DateTime lastBankAnnouncement = DateTime.MinValue;

    // Heading and VS tracking
    private double? lastAnnouncedHeading = null;
    private double? lastAnnouncedVS = null;
    private DateTime lastHeadingAnnouncement = DateTime.MinValue;
    private DateTime lastVSAnnouncement = DateTime.MinValue;

    // Audio tone generator
    private AudioToneGenerator? audioGenerator;
    private HandFlyFeedbackMode feedbackMode;
    private HandFlyWaveType waveType;
    private double volume;

    // When visual guidance is active, its dual tones use the same Hz/pan mappings as HandFly's
    // single tone; playing all three at once was reported as confusing by pilots ("which tone
    // do I follow?"). This flag tells HandFly to stay audio-silent while VG is running.
    // Announcements (if feedback mode includes them) still fire — only the tone is muted.
    private bool audioSuppressedByVG = false;

    // The frames ended with the connection ([SIM-27]): the tone is quiet until the next, whatever starts it meanwhile.
    private bool toneWaitsForFrame;
    private double ToneVolume => toneWaitsForFrame ? 0 : volume;
    internal double? ToneVolumeForTests => audioGenerator?.CommandedVolume;

    // Heading and VS monitoring settings
    private bool monitorHeading;
    private bool monitorVerticalSpeed;
    private int announcementIntervalMs;

    // Deadline until which the spoken pitch/bank/heading/VS callouts are muted
    // (the audio tone is never affected). Set via SuppressAnnouncementsFor by the
    // liftoff auto-handoff: the first post-activation samples all pass their
    // announce gates (thresholds reset to 0 / first-sample-always-announce), and
    // AnnounceImmediate interrupts — without a grace window the handoff's single
    // spoken breadcrumb is clipped after a syllable by the first attitude callout.
    // Same idea as VisualGuidanceManager's manual-query grace window.
    private DateTime announceGraceUntil = DateTime.MinValue;

    // Configuration constants
    private const int ANNOUNCEMENT_INTERVAL_MS = 500; // 500ms between announcements
    // 1° pitch threshold matches TakeoffAssistManager so the liftoff handoff is
    // seamless in the pilot's ears (the old 0.1° re-announced on sensor noise —
    // far too chatty, and pointless once the spoken value is whole degrees).
    private const double PITCH_THRESHOLD = 1.0; // Announce if pitch changes by >1 degree
    private const double BANK_THRESHOLD = 1.0; // Announce if bank changes by >1 degree
    private const double HEADING_THRESHOLD = 1.0; // Announce if heading changes by >1 degree

    public bool IsActive => isActive;
    public bool MonitorHeading => monitorHeading;
    public bool MonitorVerticalSpeed => monitorVerticalSpeed;

    /// <summary>
    /// True while this manager is actually SPEAKING attitude callouts. Note this is
    /// independent of <see cref="SuppressAudio"/>, which only stops the tone — the spoken
    /// callouts deliberately survive it, so HandFly can narrate attitude underneath another
    /// feature's tones.
    ///
    /// Exists so the manual-landing assist's own bank callouts can stand down when HandFly
    /// is already speaking them: one condition must never be announced by two sources.
    /// </summary>
    public bool IsAnnouncingAttitude =>
        isActive &&
        (feedbackMode == HandFlyFeedbackMode.AnnouncementsOnly ||
         feedbackMode == HandFlyFeedbackMode.Both) &&
        !AnnouncementsMuted;

    public event EventHandler<bool>? HandFlyModeActiveChanged;

    public HandFlyManager(ScreenReaderAnnouncer screenReaderAnnouncer)
    {
        announcer = screenReaderAnnouncer;

        // Load settings from SettingsManager
        var settings = SettingsManager.Current;
        feedbackMode = settings.HandFlyFeedbackMode;
        waveType = settings.HandFlyWaveType;
        volume = settings.HandFlyToneVolume;
        monitorHeading = settings.HandFlyMonitorHeading;
        monitorVerticalSpeed = settings.HandFlyMonitorVerticalSpeed;
        announcementIntervalMs = settings.HandFlyAnnouncementIntervalMs;
    }

    /// <summary>
    /// Toggles hand fly mode on/off
    /// </summary>
    public void Toggle()
    {
        isActive = !isActive;

        if (isActive)
        {
            // Activating - reset tracking
            lastAnnouncedPitch = 0;
            lastAnnouncedBank = 0;
            lastPitchAnnouncement = DateTime.MinValue;
            lastBankAnnouncement = DateTime.MinValue;
            lastAnnouncedHeading = null;
            lastAnnouncedVS = null;
            lastHeadingAnnouncement = DateTime.MinValue;
            lastVSAnnouncement = DateTime.MinValue;

            // A fresh activation must never inherit a still-open announcement
            // grace window from a previous handoff (Hand Fly toggled off and
            // back on within the window) — spoken callouts would stay muted for
            // the remainder for no reason. The liftoff handoff sets its grace
            // AFTER calling Toggle(), so this reset never erases a grace the
            // handoff is about to rely on.
            announceGraceUntil = DateTime.MinValue;

            // Start audio if tones are enabled — unless visual guidance has asked us to stay
            // silent. VG's two tones conflict audibly with HandFly's single tone (same Hz/pan
            // mappings, hard to tell which to follow), so when VG is active it suppresses
            // HandFly audio for the duration. Announcements still fire if the feedback mode
            // includes them; only the tone is muted.
            if ((feedbackMode == HandFlyFeedbackMode.TonesOnly ||
                 feedbackMode == HandFlyFeedbackMode.Both) &&
                !audioSuppressedByVG)
            {
                try
                {
                    audioGenerator = new AudioToneGenerator();
                    audioGenerator.Start(waveType, ToneVolume);
                    Log.Debug("Services", "Audio tone started");
                }
                catch (Exception ex)
                {
                    Log.Debug("Services", $"Failed to start audio: {ex.Message}");
                    audioGenerator?.Dispose();
                    audioGenerator = null;
                }
            }

            announcer.AnnounceImmediate("Hand fly mode active");
            Log.Debug("Services", "Activated");
        }
        else
        {
            // Deactivating - stop audio
            StopAudio();

            announcer.AnnounceImmediate("Hand fly mode off");
            Log.Debug("Services", "Deactivated");
        }

        HandFlyModeActiveChanged?.Invoke(this, isActive);
    }

    /// <summary>
    /// Ends the mode because the autopilot flies (<see cref="HandFlyAutoEnd"/>). Said in its turn, never
    /// interrupting: the engagement ("Autopilot 1 on", then "350 feet. Autopilot engaged.") is still being spoken.
    /// </summary>
    public void EndForAutopilot()
    {
        if (!isActive) return;
        isActive = false;
        StopAudio();
        announcer.Announce("Hand fly mode off");
        Log.Debug("Services", "Deactivated by the autopilot");
        HandFlyModeActiveChanged?.Invoke(this, false);
    }

    /// <summary>
    /// Mutes the spoken callouts (pitch/bank/heading/VS) for the given window;
    /// the audio tone keeps updating throughout. Used by the liftoff auto-handoff
    /// so its breadcrumb announcement can finish before the callout stream starts
    /// (or, when Hand Fly was pre-armed, before the running stream resumes).
    /// </summary>
    public void SuppressAnnouncementsFor(int milliseconds)
    {
        announceGraceUntil = DateTime.Now.AddMilliseconds(milliseconds);
    }

    /// <summary>True while the post-handoff announcement grace window is open —
    /// spoken callouts hold, the audio tone is never affected (see
    /// <see cref="SuppressAnnouncementsFor"/>). Same private-property idiom as
    /// VisualGuidanceManager.RoutineAnnouncementsSuppressed.</summary>
    private bool AnnouncementsMuted => DateTime.Now < announceGraceUntil;

    /// <summary>
    /// Process pitch update during hand fly mode
    /// </summary>
    /// <param name="currentPitch">Current pitch in degrees</param>
    public void ProcessPitchUpdate(double currentPitch)
    {
        if (!isActive) return;

        // Update audio tone frequency in real-time
        audioGenerator?.UpdatePitch(currentPitch);
        if (toneWaitsForFrame)
        {
            toneWaitsForFrame = false;
            audioGenerator?.UpdateVolume(ToneVolume);
        }

        // Handle announcements based on feedback mode (muted during the
        // post-handoff grace window so the breadcrumb isn't interrupted)
        bool shouldAnnounce = (feedbackMode == HandFlyFeedbackMode.AnnouncementsOnly ||
                             feedbackMode == HandFlyFeedbackMode.Both) &&
                             !AnnouncementsMuted;

        if (shouldAnnounce)
        {
            double pitchChange = Math.Abs(currentPitch - lastAnnouncedPitch);
            TimeSpan timeSinceLastAnnouncement = DateTime.Now - lastPitchAnnouncement;

            // Check if we should announce
            if (pitchChange >= PITCH_THRESHOLD &&
                timeSinceLastAnnouncement.TotalMilliseconds >= ANNOUNCEMENT_INTERVAL_MS)
            {
                string announcement = FormatPitchAnnouncement(currentPitch);
                announcer.AnnounceImmediate(announcement);

                lastAnnouncedPitch = currentPitch;
                lastPitchAnnouncement = DateTime.Now;

                Log.Debug("Services", $"Pitch: {currentPitch:F1}° → {announcement}");
            }
        }
    }

    /// <summary>
    /// Process bank angle update during hand fly mode
    /// </summary>
    /// <param name="currentBank">Current bank angle in degrees (SimConnect convention: positive = left, negative = right)</param>
    public void ProcessBankUpdate(double currentBank)
    {
        if (!isActive) return;

        // Update audio stereo panning in real-time
        // Negate to convert SimConnect convention (positive=left, negative=right) to standard convention (positive=right, negative=left)
        audioGenerator?.UpdateBank(-currentBank);

        // Handle announcements based on feedback mode (muted during the
        // post-handoff grace window so the breadcrumb isn't interrupted)
        bool shouldAnnounce = (feedbackMode == HandFlyFeedbackMode.AnnouncementsOnly ||
                             feedbackMode == HandFlyFeedbackMode.Both) &&
                             !AnnouncementsMuted;

        if (shouldAnnounce)
        {
            double bankChange = Math.Abs(currentBank - lastAnnouncedBank);
            TimeSpan timeSinceLastAnnouncement = DateTime.Now - lastBankAnnouncement;

            // Check if we should announce
            if (bankChange >= BANK_THRESHOLD &&
                timeSinceLastAnnouncement.TotalMilliseconds >= ANNOUNCEMENT_INTERVAL_MS)
            {
                string announcement = FormatBankAnnouncement(currentBank);
                announcer.AnnounceImmediate(announcement);

                lastAnnouncedBank = currentBank;
                lastBankAnnouncement = DateTime.Now;

                Log.Debug("Services", $"Bank: {currentBank:F1}° → {announcement}");
            }
        }
    }

    /// <summary>
    /// Process heading update during hand fly mode
    /// </summary>
    /// <param name="currentHeading">Current magnetic heading in degrees (0-360)</param>
    public void ProcessHeadingUpdate(double currentHeading)
    {
        if (!isActive || !monitorHeading) return;

        // Post-handoff grace: skip BEFORE the first-sample-always-announce logic
        // below (which ignores feedback mode entirely), so nothing is marked
        // announced during the window and the first heading lands right after it.
        if (AnnouncementsMuted) return;

        // Check if we should announce
        bool shouldAnnounce = false;
        TimeSpan timeSinceLastAnnouncement = DateTime.Now - lastHeadingAnnouncement;

        if (lastAnnouncedHeading == null)
        {
            // First announcement - always announce
            shouldAnnounce = true;
        }
        else if (timeSinceLastAnnouncement.TotalMilliseconds >= announcementIntervalMs)
        {
            // Check if heading changed by threshold
            double headingChange = Math.Abs(currentHeading - lastAnnouncedHeading.Value);

            // Handle wraparound (359° to 1° should be 2° change, not 358°)
            if (headingChange > 180)
            {
                headingChange = 360 - headingChange;
            }

            if (headingChange >= HEADING_THRESHOLD)
            {
                shouldAnnounce = true;
            }
        }

        if (shouldAnnounce)
        {
            string announcement = FormatHeadingAnnouncement(currentHeading);
            announcer.AnnounceImmediate(announcement);

            lastAnnouncedHeading = currentHeading;
            lastHeadingAnnouncement = DateTime.Now;

            Log.Debug("Services", $"Heading: {currentHeading:F0}° → {announcement}");
        }
    }

    /// <summary>
    /// Process vertical speed update during hand fly mode
    /// </summary>
    /// <param name="currentVS">Current vertical speed in feet per minute</param>
    public void ProcessVerticalSpeedUpdate(double currentVS)
    {
        if (!isActive || !monitorVerticalSpeed) return;

        // Post-handoff grace — same reasoning as ProcessHeadingUpdate.
        if (AnnouncementsMuted) return;

        // Check if we should announce
        bool shouldAnnounce = false;
        TimeSpan timeSinceLastAnnouncement = DateTime.Now - lastVSAnnouncement;

        if (lastAnnouncedVS == null)
        {
            // First announcement - always announce
            shouldAnnounce = true;
        }
        else if (timeSinceLastAnnouncement.TotalMilliseconds >= announcementIntervalMs)
        {
            // Announce if VS changed (any change threshold)
            if (Math.Abs(currentVS - lastAnnouncedVS.Value) > 0.1) // Small threshold to avoid floating point noise
            {
                shouldAnnounce = true;
            }
        }

        if (shouldAnnounce)
        {
            string announcement = FormatVSAnnouncement(currentVS);
            announcer.AnnounceImmediate(announcement);

            lastAnnouncedVS = currentVS;
            lastVSAnnouncement = DateTime.Now;

            Log.Debug("Services", $"VS: {currentVS:F0} fpm → {announcement}");
        }
    }

    /// <summary>
    /// Formats pitch announcement in whole degrees — mirrors
    /// TakeoffAssistManager.FormatPitchAnnouncement exactly, so the spoken pitch
    /// style doesn't change across the liftoff handoff. Decimals were dropped
    /// deliberately: a 0.5° distinction is meaningless to fly by ear and made
    /// the callout stream unbearably wordy.
    /// </summary>
    internal static string FormatPitchAnnouncement(double pitch)
    {
        int pitchDegrees = (int)Math.Round(pitch);

        if (pitchDegrees > 0)
        {
            return $"+{pitchDegrees}";
        }
        else if (pitchDegrees < 0)
        {
            return $"{pitchDegrees}";
        }
        else
        {
            return "level";
        }
    }

    /// <summary>
    /// Formats bank angle announcement in whole degrees — same no-decimals
    /// rationale as pitch. "Wings level" replaces the confusing "left 0".
    /// </summary>
    internal static string FormatBankAnnouncement(double bank)
    {
        // Note: SimConnect convention is positive = left, negative = right
        int bankDegrees = (int)Math.Round(Math.Abs(bank));
        if (bankDegrees == 0)
        {
            return "wings level";
        }

        string direction = bank >= 0 ? "left" : "right";
        return $"{direction} {bankDegrees}";
    }

    /// <summary>
    /// Formats heading announcement
    /// </summary>
    private string FormatHeadingAnnouncement(double heading)
    {
        // Round to nearest whole degree
        int roundedHeading = (int)Math.Round(heading);

        // Ensure heading is in 0-360 range
        if (roundedHeading < 0) roundedHeading += 360;
        if (roundedHeading >= 360) roundedHeading -= 360;

        return $"{roundedHeading}";
    }

    /// <summary>
    /// Formats vertical speed announcement
    /// </summary>
    private string FormatVSAnnouncement(double vs)
    {
        // Round to nearest whole number for exact VS reporting
        int vsValue = (int)Math.Round(vs);

        // Format as +/- number (e.g., "+2347", "-487", "+0")
        if (vsValue >= 0)
        {
            return $"+{vsValue}";
        }
        else
        {
            return $"{vsValue}";
        }
    }

    /// <summary>
    /// Resets the hand fly manager state
    /// </summary>
    public void Reset()
    {
        if (isActive)
        {
            isActive = false;
            StopAudio();
            HandFlyModeActiveChanged?.Invoke(this, false);
            Log.Debug("Services", "Reset");
        }
    }

    /// <summary>
    /// Updates hand fly settings while active (can be called from settings form)
    /// </summary>
    public void UpdateSettings(HandFlyFeedbackMode newFeedbackMode, HandFlyWaveType newWaveType, double newVolume,
        bool newMonitorHeading, bool newMonitorVerticalSpeed)
    {
        feedbackMode = newFeedbackMode;
        waveType = newWaveType;
        volume = newVolume;
        monitorHeading = newMonitorHeading;
        monitorVerticalSpeed = newMonitorVerticalSpeed;

        // If active, update or restart audio based on new settings — but honour the VG
        // suppression flag. If VG is currently muting our tone, settings changes update the
        // stored mode/wave/volume (so ResumeAudio uses the new values when VG ends) without
        // resurrecting the audio generator.
        if (isActive)
        {
            bool needsAudio = feedbackMode == HandFlyFeedbackMode.TonesOnly ||
                            feedbackMode == HandFlyFeedbackMode.Both;

            if (needsAudio && !audioSuppressedByVG)
            {
                // Update existing audio or start if not running
                if (audioGenerator != null)
                {
                    audioGenerator.UpdateWaveType(waveType);
                    audioGenerator.UpdateVolume(ToneVolume);
                }
                else
                {
                    // Start audio if it wasn't running before
                    try
                    {
                        audioGenerator = new AudioToneGenerator();
                        audioGenerator.Start(waveType, ToneVolume);
                        Log.Debug("Services", "Audio tone started via settings update");
                    }
                    catch (Exception ex)
                    {
                        Log.Debug("Services", $"Failed to start audio: {ex.Message}");
                    }
                }
            }
            else
            {
                // Either feedback mode no longer wants tones, or VG is currently suppressing
                // our audio. Either way, ensure no leftover generator is running.
                StopAudio();
            }
        }

        Log.Debug("Services", $"Settings updated: Mode={feedbackMode}, Wave={waveType}, Volume={volume:F2}");
    }

    /// <summary>
    /// Stops and disposes audio generator
    /// </summary>
    private void StopAudio()
    {
        if (audioGenerator != null)
        {
            audioGenerator.Stop();
            audioGenerator.Dispose();
            audioGenerator = null;
            Log.Debug("Services", "Audio tone stopped");
        }
    }

    /// <summary>The connection is gone and with it the pitch and bank the tone tells: quiet until they come again.</summary>
    public void OnConnectionLost()
    {
        toneWaitsForFrame = true;
        audioGenerator?.UpdateVolume(ToneVolume);
    }

    /// <summary>
    /// Mute the HandFly tone for the duration of a visual-guidance session. Visual guidance
    /// runs two tones with the same Hz/pan mapping as HandFly's single tone; playing all three
    /// confused pilots about which tone to follow. While suppressed, HandFly's announcements
    /// (if its feedback mode includes them) continue to fire — only the audio tone is muted.
    /// Idempotent; safe to call when no audio is playing.
    /// </summary>
    public void SuppressAudio()
    {
        audioSuppressedByVG = true;
        StopAudio();
        Log.Debug("Services", "Audio suppressed by visual guidance");
    }

    /// <summary>
    /// Counterpart to <see cref="SuppressAudio"/>. If HandFly is still active and its feedback
    /// mode wants tones, restart the audio generator. Idempotent; safe to call when audio was
    /// never suppressed.
    /// </summary>
    public void ResumeAudio()
    {
        audioSuppressedByVG = false;
        if (isActive &&
            (feedbackMode == HandFlyFeedbackMode.TonesOnly ||
             feedbackMode == HandFlyFeedbackMode.Both) &&
            audioGenerator == null)
        {
            try
            {
                audioGenerator = new AudioToneGenerator();
                audioGenerator.Start(waveType, ToneVolume);
                Log.Debug("Services", "Audio resumed after visual guidance");
            }
            catch (Exception ex)
            {
                Log.Debug("Services", $"Failed to resume audio: {ex.Message}");
                audioGenerator?.Dispose();
                audioGenerator = null;
            }
        }
    }

    /// <summary>
    /// Disposes resources
    /// </summary>
    public void Dispose()
    {
        StopAudio();
        GC.SuppressFinalize(this);
    }
}
