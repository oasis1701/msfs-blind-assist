using System.Threading;
using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Database;

namespace MSFSBlindAssist.Forms;
/// <summary>
/// Progress dialog for building airport databases using navdatareader.
/// Displays real-time progress with accessible status updates.
/// </summary>
public partial class DatabaseBuildProgressForm : Form
{
    private ProgressBar progressBar = null!;
    private TextBox statusTextBox = null!;
    private TextBox detailsTextBox = null!;
    private Button cancelButton = null!;
    private Button closeButton = null!;

    private readonly NavdataReaderBuilder builder;
    private readonly string simulatorVersion;
    // Set for an airport update (the second constructor): the form then runs the updater instead
    // of a full build, with the same progress, cancel and close behaviour.
    private readonly IReadOnlyList<string>? airportIdents;
    private readonly PartialAirportUpdater? airportUpdater;
    private readonly string outputPath;
    private CancellationTokenSource cancellationTokenSource;
    private readonly ScreenReaderAnnouncer announcer;

    private bool buildCompleted;
    private bool buildSucceeded;
    private bool userCancelled;
    private string completionMessage = "";

    /// <summary>
    /// The builder's final message. The dialog is disposed as soon as it closes, so without
    /// this the failure text died with it — and DatabaseSettingsForm told the pilot to
    /// "check the error message for details" when no error message existed any more.
    /// </summary>
    public string CompletionMessage => completionMessage;

    public bool BuildSucceeded => buildSucceeded;

    /// <summary>The airport update this form ran, or null for a full build.</summary>
    public PartialAirportUpdater? AirportUpdater => airportUpdater;

    /// <summary>Updates only <paramref name="idents"/> in the existing database (<see cref="PartialAirportUpdater"/>).</summary>
    public DatabaseBuildProgressForm(string simulatorVersion, IReadOnlyList<string> idents, ScreenReaderAnnouncer announcer)
        : this(simulatorVersion, announcer, idents)
    {
    }

    public DatabaseBuildProgressForm(string simulatorVersion, ScreenReaderAnnouncer announcer)
        : this(simulatorVersion, announcer, null)
    {
    }

    private DatabaseBuildProgressForm(string simulatorVersion, ScreenReaderAnnouncer announcer, IReadOnlyList<string>? idents)
    {
        this.announcer = announcer;
        this.simulatorVersion = simulatorVersion;
        this.airportIdents = idents;
        if (idents != null) airportUpdater = new PartialAirportUpdater();
        this.builder = new NavdataReaderBuilder();
        // Always build to the canonical location, even if a legacy DB exists.
        // GetDefaultDatabasePath() now falls back to the legacy folder when the
        // canonical file is missing, which is correct for *reads* but wrong for
        // *writes* — we want every new build to land in MSFSBlindAssist\databases.
        this.outputPath = DatabasePathResolver.GetCanonicalDatabasePath(simulatorVersion);
        this.cancellationTokenSource = new CancellationTokenSource();

        InitializeComponent();
        SetupAccessibility();
        SetupBuilder();
    }

    private void InitializeComponent()
    {
        Text = airportIdents == null
            ? $"Building {simulatorVersion} Database"
            : $"Updating Airports in the {simulatorVersion} Database";
        Size = new Size(500, 250);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ControlBox = false; // Prevent closing during build

        int yPos = 20;

        // Status TextBox (read-only, single line, accessible)
        statusTextBox = new TextBox
        {
            Text = "Initializing...",
            Location = new Point(20, yPos),
            Size = new Size(450, 25),
            AccessibleName = "Build status",
            Font = new Font(Font, FontStyle.Bold),
            ReadOnly = true,
            TabStop = true,
            BorderStyle = BorderStyle.Fixed3D,
            BackColor = SystemColors.Control
        };
        yPos += 35;

        // Progress Bar
        progressBar = new ProgressBar
        {
            Location = new Point(20, yPos),
            Size = new Size(450, 30),
            Style = ProgressBarStyle.Continuous,
            Minimum = 0,
            Maximum = 100,
            AccessibleName = "Build progress"
        };
        yPos += 40;

        // Details TextBox (read-only, multiline, accessible) - show simulator-specific requirements
        string detailsText = airportIdents == null
            ? "This may take 2-5 minutes depending on your system and scenery complexity.\n\n"
            : $"Updating {string.Join(", ", airportIdents)}. Your database is only replaced if the update passes its checks.\n\n";
        if (simulatorVersion == "FS2024")
        {
            detailsText += "Requirement: FS2024 must be running (uses SimConnect API)";
        }
        else
        {
            detailsText += "Requirement: FS2020 should be closed (reads scenery files)";
        }

        detailsTextBox = new TextBox
        {
            Text = detailsText,
            Location = new Point(20, yPos),
            Size = new Size(450, 70),
            AccessibleName = "Build details",
            ReadOnly = true,
            TabStop = true,
            Multiline = true,
            BorderStyle = BorderStyle.Fixed3D,
            BackColor = SystemColors.Control,
            ScrollBars = ScrollBars.Vertical
        };
        yPos += 80;

        // Cancel Button
        cancelButton = new Button
        {
            Text = "Cancel",
            Location = new Point(300, yPos),
            Size = new Size(80, 30),
            AccessibleName = "Cancel build",
            AccessibleDescription = "Cancel the database build process"
        };
        cancelButton.Click += CancelButton_Click;

        // Close Button (initially hidden)
        closeButton = new Button
        {
            Text = "Close",
            Location = new Point(390, yPos),
            Size = new Size(80, 30),
            AccessibleName = "Close dialog",
            AccessibleDescription = "Close this dialog",
            Visible = false
        };
        closeButton.Click += CloseButton_Click;

        // Add controls
        Controls.AddRange(new Control[]
        {
            statusTextBox, progressBar, detailsTextBox, cancelButton, closeButton
        });
    }

    private void SetupAccessibility()
    {
        // Set tab order
        statusTextBox.TabIndex = 0;
        progressBar.TabIndex = 1;
        detailsTextBox.TabIndex = 2;
        cancelButton.TabIndex = 3;
        closeButton.TabIndex = 4;

        // Start build when form loads
        Load += async (sender, e) =>
        {
            BringToFront();
            Activate();
            TopMost = true;
            TopMost = false;

            // Start the build process
            await StartBuildAsync();
        };

        // Handle form closing
        FormClosing += DatabaseBuildProgressForm_FormClosing;
    }

    private void SetupBuilder()
    {
        if (airportUpdater != null)
        {
            airportUpdater.ProgressUpdated += Builder_ProgressUpdated;
            return;
        }
        builder.ProgressUpdated += Builder_ProgressUpdated;
        builder.BuildCompleted += Builder_BuildCompleted;
    }

    private async Task StartBuildAsync()
    {
        try
        {
            buildCompleted = false;
            buildSucceeded = false;

            if (airportUpdater != null && airportIdents != null)
            {
                var (ok, message) = await airportUpdater.UpdateAsync(simulatorVersion, airportIdents, cancellationTokenSource.Token);
                // The updater has no completion event of its own; finish through the same
                // handler a full build uses, so buttons, status and the failure announcement
                // behave the same. After a cancel the handler skips the failure wording.
                // A confirmed cancel closes (and disposes) this window while the updater is
                // still winding down, so there may be nothing left to update by now.
                if (IsDisposed) return;
                Builder_BuildCompleted(this, new BuildCompletedEventArgs { Success = ok, Message = message });
                return;
            }

            // Start the build
            bool result = await builder.BuildDatabaseAsync(
                simulatorVersion,
                outputPath,
                cancellationTokenSource.Token);

            buildSucceeded = result;
        }
        catch (Exception ex)
        {
            UpdateStatus(0, "Build failed", $"Error: {ex.Message}");
        }
    }

    private void Builder_ProgressUpdated(object? sender, BuildProgressEventArgs e)
    {
        // Update UI on main thread. Must be a non-blocking BeginInvoke, never a blocking
        // Invoke: NavdataReaderBuilder's flush barrier (_process.WaitForExit(), hit right
        // after navdatareader's final output line) blocks the UI thread until the
        // redirected stdout/stderr reader callbacks finish delivering. A blocking Invoke
        // here would make the reader thread wait for the UI thread to pump this call
        // while the UI thread sits in that same non-pumping wait for the reader to
        // finish — deadlock, at the end of every build. An IsHandleCreated check alone
        // isn't a safe guard either (races a concurrent handle-destroy on dialog close),
        // so this is wrapped in try/catch instead.
        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(new Action(() => Builder_ProgressUpdated(sender, e)));
            }
            catch (InvalidOperationException)
            {
                // Handle was destroyed concurrently (dialog closing) — nothing to update.
            }
            return;
        }

        // Drop a progress line that arrives after the build has already finished. BeginInvoke
        // POSTS, while the completion handler runs directly on the UI thread (InvokeRequired is
        // false there), so a line published during the flush barrier is still queued when the
        // final status is written and would then overwrite it with a stale mid-build message.
        //
        // The guard belongs HERE, not in UpdateStatus: buildCompleted is set BEFORE the
        // completion handler's own UpdateStatus calls, so guarding there would suppress the
        // final status itself. userCancelled is checked for the same reason — CancelButton_Click
        // writes "Build cancelled" and a queued line must not paint over it either.
        if (buildCompleted || userCancelled)
            return;

        UpdateStatus(e.PercentComplete, e.StatusMessage, e.DetailMessage);
    }

    private void Builder_BuildCompleted(object? sender, BuildCompletedEventArgs e)
    {
        // Update UI on main thread
        if (InvokeRequired)
        {
            Invoke(new Action(() => Builder_BuildCompleted(sender, e)));
            return;
        }

        buildCompleted = true;
        buildSucceeded = e.Success;
        completionMessage = e.Message ?? "";

        // Success is announced by DatabaseSettingsForm once the dialog closes. A failure was
        // announced nowhere at all, so a blind pilot heard confirmation on the good path and
        // silence on the bad one. User-initiated cancellation is not a failure to announce —
        // the pilot already confirmed the cancel and the status box already says "Build cancelled".
        if (!userCancelled && !e.Success)
        {
            announcer?.AnnounceImmediate(completionMessage);
        }

        bool airportUpdate = airportIdents != null;
        if (e.Success)
        {
            UpdateStatus(100, airportUpdate ? "Airports updated." : "Build completed successfully!", e.Message);
        }
        else if (!userCancelled)
        {
            // Skip the "Build failed" relabel on user cancel; CancelButton_Click already set it to "Build cancelled".
            UpdateStatus(0, airportUpdate ? "Airports not updated" : "Build failed", e.Message);
        }

        // Enable close button, hide cancel button
        cancelButton.Visible = false;
        closeButton.Visible = true;
        closeButton.Focus();
        ControlBox = true; // Allow closing now
    }

    private void UpdateStatus(int percentage, string? status, string? details)
    {
        // Update progress bar (percentage -1 means don't update)
        if (percentage >= 0)
        {
            progressBar.Value = Math.Min(Math.Max(percentage, 0), 100);
        }

        // Update status text (if provided)
        if (status != null)
        {
            // A full Text assignment throws the screen reader's review cursor back to the
            // start. During a build this fires several times a second, which made the box
            // unreadable exactly while it was the only feedback available. There is also
            // nothing to scroll to — the text is replaced, never appended.
            DisplayText.SetPreserveCaret(statusTextBox, status);
        }

        // Update details text (if provided)
        if (details != null)
        {
            // A full Text assignment throws the screen reader's review cursor back to the
            // start. During a build this fires several times a second, which made the box
            // unreadable exactly while it was the only feedback available. There is also
            // nothing to scroll to — the text is replaced, never appended.
            DisplayText.SetPreserveCaret(detailsTextBox, details);
        }
    }

    private void CancelButton_Click(object? sender, EventArgs e)
    {
        bool airportUpdate = airportIdents != null;
        var result = MessageBox.Show(
            airportUpdate
                ? "Are you sure you want to cancel the airport update?"
                : "Are you sure you want to cancel the database build?",
            airportUpdate ? "Cancel Update" : "Cancel Build",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (result == DialogResult.Yes)
        {
            // The work can finish while this question is open (the message box keeps the window's
            // messages flowing). There is then nothing left to cancel, and going on would close
            // the window as "cancelled" over a database that has in fact been replaced.
            if (buildCompleted)
                return;

            // Cancellation is user-triggered, so don't announce it as a failure. The builder will
            // call OnBuildCompleted(false, ...) with the same channel as a genuine error, but we
            // suppress both the announcement and the "Build failed" relabel.
            userCancelled = true;

            cancellationTokenSource.Cancel();
            builder.CancelBuild();
            airportUpdater?.Cancel();

            if (airportUpdate)
                UpdateStatus(0, "Airport update cancelled", "The airport update was cancelled. Your database was not changed.");
            else
                UpdateStatus(0, "Build cancelled", "The database build was cancelled by the user.");

            cancelButton.Visible = false;
            closeButton.Visible = true;
            closeButton.Focus();
            ControlBox = true;

            DialogResult = DialogResult.Cancel;
        }
    }

    private void CloseButton_Click(object? sender, EventArgs e)
    {
        DialogResult = buildSucceeded ? DialogResult.OK : DialogResult.Cancel;
        Close();
    }

    private void DatabaseBuildProgressForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        // Prevent closing while build is in progress
        if (!buildCompleted && !cancellationTokenSource.IsCancellationRequested)
        {
            e.Cancel = true;
            MessageBox.Show(
                airportIdents != null
                    ? "Please wait for the airport update to finish or click Cancel to stop it."
                    : "Please wait for the build to complete or click Cancel to stop it.",
                airportIdents != null ? "Update in Progress" : "Build in Progress",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        // Cleanup
        if (builder != null)
        {
            builder.ProgressUpdated -= Builder_ProgressUpdated;
            builder.BuildCompleted -= Builder_BuildCompleted;
        }
        if (airportUpdater != null)
            airportUpdater.ProgressUpdated -= Builder_ProgressUpdated;

        cancellationTokenSource?.Dispose();
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        // Only allow Escape to close if build is complete
        if (keyData == Keys.Escape && buildCompleted)
        {
            DialogResult = buildSucceeded ? DialogResult.OK : DialogResult.Cancel;
            Close();
            return true;
        }

        return base.ProcessDialogKey(keyData);
    }
}
