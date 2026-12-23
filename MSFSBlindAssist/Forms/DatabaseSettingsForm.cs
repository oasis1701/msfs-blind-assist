using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Database;
using MSFSBlindAssist.Settings;

namespace MSFSBlindAssist.Forms;
public partial class DatabaseSettingsForm : Form
{
    private Label statusLabel = null!;
    private Button buildFs2020Button = null!;
    private Button buildFs2024Button = null!;
    private Button verifyButton = null!;
    private Label airportsLabel = null!;
    private TextBox airportsTextBox = null!;
    private Button updateAirportsButton = null!;
    private Button restoreBackupButton = null!;
    private Button closeButton = null!;
    private Label titleLabel = null!;
    private Label infoLabel = null!;

    private readonly ScreenReaderAnnouncer announcer;
    private readonly MainForm? mainForm;

    public DatabaseSettingsForm(ScreenReaderAnnouncer announcer, MainForm? mainForm = null)
    {
        this.announcer = announcer;
        this.mainForm = mainForm;
        InitializeComponent();
        SetupAccessibility();
        UpdateDatabaseStatus();
    }

    private void InitializeComponent()
    {
        Text = "Nav Database";
        Size = new Size(600, 520);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;

        int yPos = 20;

        // Title Label
        titleLabel = new Label
        {
            Text = "Nav Database",
            Location = new Point(20, yPos),
            Size = new Size(550, 25),
            AccessibleName = "Nav Database Title",
            Font = new Font(Font.FontFamily, 12, FontStyle.Bold)
        };
        yPos += 40;

        // Info Label
        infoLabel = new Label
        {
            Text = "The active database is automatically selected based on the running simulator.\n" +
                   "Use the buttons below to build or rebuild databases for each version.\n" +
                   "Databases are stored in: " + DatabasePathResolver.GetCanonicalDatabasesFolder(),
            Location = new Point(40, yPos),
            Size = new Size(520, 70),
            AccessibleName = "Database information",
            ForeColor = Color.Gray,
            Font = new Font(Font.FontFamily, 8)
        };
        yPos += 80;

        // Status Label
        statusLabel = new Label
        {
            Text = "Active Database: Checking...",
            Location = new Point(40, yPos),
            Size = new Size(520, 30),
            AccessibleName = "Active database status",
            Font = new Font(Font.FontFamily, 10, FontStyle.Bold),
            ForeColor = Color.DarkBlue
        };
        yPos += 45;

        // Build FS2020 Database Button
        buildFs2020Button = new Button
        {
            Text = "Build FS2020 Database",
            Location = new Point(40, yPos),
            Size = new Size(180, 35),
            AccessibleName = "Build Flight Simulator 2020 database",
            AccessibleDescription = "Build airport database for Flight Simulator 2020 using navdatareader",
            Font = new Font(Font.FontFamily, 9)
        };
        buildFs2020Button.Click += (s, e) => BuildDatabaseForSimulator("FS2020");

        // Build FS2024 Database Button
        buildFs2024Button = new Button
        {
            Text = "Build FS2024 Database",
            Location = new Point(230, yPos),
            Size = new Size(180, 35),
            AccessibleName = "Build Flight Simulator 2024 database",
            AccessibleDescription = "Build airport database for Flight Simulator 2024 using navdatareader",
            Font = new Font(Font.FontFamily, 9)
        };
        buildFs2024Button.Click += (s, e) => BuildDatabaseForSimulator("FS2024");
        yPos += 50;

        // Verify Button
        verifyButton = new Button
        {
            Text = "Verify Active Database",
            Location = new Point(40, yPos),
            Size = new Size(180, 35),
            AccessibleName = "Verify active database",
            AccessibleDescription = "Check which database is currently active and how many airports it contains",
            Font = new Font(Font.FontFamily, 9)
        };
        verifyButton.Click += VerifyButton_Click;
        yPos += 55;

        // Update only some airports — for one or two new sceneries, instead of a full rebuild.
        airportsLabel = new Label
        {
            Text = "Airports to update (ICAO codes, separated by spaces or commas):",
            Location = new Point(40, yPos),
            Size = new Size(520, 20),
            Font = new Font(Font.FontFamily, 9)
        };
        yPos += 22;

        airportsTextBox = new TextBox
        {
            Location = new Point(40, yPos),
            Size = new Size(370, 25),
            AccessibleName = "Airports to update",
            AccessibleDescription = "ICAO codes separated by spaces or commas, for example EGLL LMML. " +
                                    "Press Enter or use the Update These Airports button.",
            CharacterCasing = CharacterCasing.Upper
        };
        // Enter here runs the update (ProcessDialogKey) instead of the form's Close accept button.
        yPos += 32;

        updateAirportsButton = new Button
        {
            Text = "Update These Airports",
            Location = new Point(40, yPos),
            Size = new Size(250, 35),
            AccessibleName = "Update these airports",
            AccessibleDescription = "Re-read only the airports typed above from the simulator and replace them in the active database. " +
                                    "The rest of the database is kept.",
            Font = new Font(Font.FontFamily, 9)
        };
        updateAirportsButton.Click += (s, e) => UpdateAirports();

        restoreBackupButton = new Button
        {
            Text = "Restore Previous Database",
            Location = new Point(300, yPos),
            Size = new Size(250, 35),
            AccessibleName = "Restore previous database",
            AccessibleDescription = "Put back the database from before the last airport update.",
            Font = new Font(Font.FontFamily, 9)
        };
        restoreBackupButton.Click += (s, e) => RestorePreviousDatabase();
        yPos += 55;

        // Close Button
        closeButton = new Button
        {
            Text = "Close",
            Location = new Point(480, yPos),
            Size = new Size(80, 30),
            DialogResult = DialogResult.OK,
            AccessibleName = "Close window",
            AccessibleDescription = "Close database management window"
        };

        // Add all controls to form
        Controls.AddRange(new Control[]
        {
            titleLabel, infoLabel, statusLabel,
            buildFs2020Button, buildFs2024Button,
            verifyButton, airportsLabel, airportsTextBox,
            updateAirportsButton, restoreBackupButton, closeButton
        });

        AcceptButton = closeButton;
        CancelButton = closeButton;
    }

    private void SetupAccessibility()
    {
        // Set tab order
        int tabIndex = 0;
        titleLabel.TabIndex = tabIndex++;
        infoLabel.TabIndex = tabIndex++;
        statusLabel.TabIndex = tabIndex++;
        buildFs2020Button.TabIndex = tabIndex++;
        buildFs2024Button.TabIndex = tabIndex++;
        verifyButton.TabIndex = tabIndex++;
        airportsLabel.TabIndex = tabIndex++;
        airportsTextBox.TabIndex = tabIndex++;
        updateAirportsButton.TabIndex = tabIndex++;
        restoreBackupButton.TabIndex = tabIndex++;
        closeButton.TabIndex = tabIndex++;

        // Focus on load
        Load += (sender, e) =>
        {
            BringToFront();
            Activate();
            TopMost = true;
            TopMost = false;
            buildFs2020Button.Focus();
        };
    }

    private void UpdateDatabaseStatus()
    {
        var settings = SettingsManager.Current;
        string activeVersion = settings.SimulatorVersion ?? "FS2020";
        string navdataPath = NavdataReaderBuilder.GetDefaultDatabasePath(activeVersion);

        // Only offered when there is something to restore.
        restoreBackupButton.Visible = PartialAirportUpdater.BackupExists(activeVersion);

        // The airport update always works on the ACTIVE database. Name its simulator on every
        // control, so the pilot hears which one before starting rather than only in the
        // confirmation that follows.
        airportsLabel.Text = $"Airports to update in the {activeVersion} database (ICAO codes, separated by spaces or commas):";
        airportsTextBox.AccessibleName = $"Airports to update in the {activeVersion} database";
        updateAirportsButton.Text = $"Update These Airports ({activeVersion})";
        updateAirportsButton.AccessibleName = $"Update these airports in the {activeVersion} database";
        restoreBackupButton.Text = $"Restore Previous {activeVersion} Database";
        restoreBackupButton.AccessibleName = $"Restore previous {activeVersion} database";

        if (!File.Exists(navdataPath))
        {
            statusLabel.Text = $"Active Database: {activeVersion} (Not Built)";
            statusLabel.ForeColor = Color.DarkOrange;
            return;
        }

        try
        {
            var provider = new LittleNavMapProvider(navdataPath, activeVersion);
            int airportCount = provider.GetAirportCount();
            var metadata = provider.GetMetadata();

            // Build status message with NAVDATA information
            string statusMessage = FormattableString.Invariant($"Active Database: {activeVersion} - {airportCount:N0} airports");

            if (metadata != null)
            {
                string navdataInfo = metadata.GetAiracDisplayString();
                statusMessage += $" - {navdataInfo}";
            }

            statusLabel.Text = statusMessage;
            statusLabel.ForeColor = Color.DarkGreen;
        }
        catch (Exception ex)
        {
            statusLabel.Text = $"Active Database: {activeVersion} (Error: {ex.Message})";
            statusLabel.ForeColor = Color.Red;
        }
    }

    private void VerifyButton_Click(object? sender, EventArgs e)
    {
        UpdateDatabaseStatus();
        // Announce the status directly without extra prefix
        announcer?.AnnounceImmediate(statusLabel.Text);
    }

    private void BuildDatabaseForSimulator(string simulatorVersion)
    {
        // Build simulator-specific warning message
        string requirementMessage;
        if (simulatorVersion == "FS2024")
        {
            requirementMessage =
                "IMPORTANT: Flight Simulator 2024 MUST be running and loaded to the main menu.\n" +
                "Navdatareader uses SimConnect to retrieve scenery data from the running simulator.\n\n";
        }
        else // FS2020
        {
            requirementMessage =
                "IMPORTANT: Flight Simulator 2020 should be CLOSED.\n" +
                "Navdatareader reads scenery files directly from disk.\n\n";
        }

        // Confirm with user
        var result = MessageBox.Show(
            requirementMessage +
            $"This will build the {simulatorVersion} airport database using navdatareader.\n\n" +
            "This process may take 2-5 minutes depending on your system.\n\n" +
            "Do you want to continue?",
            $"Build {simulatorVersion} Database",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (result != DialogResult.Yes)
            return;

        // Close database connections before building to avoid file locking
        mainForm?.CloseDatabaseConnections();

        try
        {
            // Show progress dialog
            using (var progressForm = new DatabaseBuildProgressForm(simulatorVersion, announcer))
            {
                var dialogResult = progressForm.ShowDialog(this);

                if (dialogResult == DialogResult.OK)
                {
                    // Build succeeded. The builder's own success message can carry a
                    // warning appended (e.g. "...but the GSX World of Jetways exclusion
                    // did not take effect") — that text must be spoken and shown verbatim
                    // rather than replaced with a fixed string, or the one signal designed
                    // to warn the pilot about default stand names never reaches them. Fall
                    // back to the generic wording only when the builder gave us nothing.
                    string completionText = string.IsNullOrWhiteSpace(progressForm.CompletionMessage)
                        ? $"{simulatorVersion} database built successfully"
                        : progressForm.CompletionMessage;

                    // A database kept from before an earlier airport update is now older than
                    // the one just built. Left in place, Restore Previous Database would put it
                    // back over this build.
                    PartialAirportUpdater.DeleteBackup(simulatorVersion);

                    announcer?.AnnounceImmediate(completionText);
                    MessageBox.Show(
                        completionText,
                        "Build Complete",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                else
                {
                    // Show what actually went wrong. The old text told the pilot to "check
                    // the error message for details" while the only copy of that message was
                    // being disposed along with the progress dialog.
                    string detail = string.IsNullOrWhiteSpace(progressForm.CompletionMessage)
                        ? "The database build was cancelled."
                        : progressForm.CompletionMessage;

                    MessageBox.Show(
                        detail,
                        "Build Not Completed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }

                // Refresh status
                UpdateDatabaseStatus();
            }
        }
        finally
        {
            // Reopen database connections after build completes (success or failure)
            mainForm?.ReopenDatabaseConnections();
        }
    }

    /// <summary>
    /// Re-reads only the typed airports and swaps them into the active database
    /// (<see cref="PartialAirportUpdater"/>). The database stays in use while navdatareader runs and
    /// is replaced only after the updated copy passes its checks. Every outcome is a message box,
    /// which the screen reader reads; nothing is announced on top of it.
    /// </summary>
    private void UpdateAirports()
    {
        var request = AirportUpdateRequest.Parse(airportsTextBox.Text);
        if (!request.IsValid)
        {
            MessageBox.Show(request.Error, "Update Airports", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            airportsTextBox.Focus();
            return;
        }

        string simulatorVersion = SettingsManager.Current.SimulatorVersion ?? "FS2020";
        if (!File.Exists(NavdataReaderBuilder.GetDefaultDatabasePath(simulatorVersion)))
        {
            MessageBox.Show($"There is no {simulatorVersion} database yet. Build the whole database once first.",
                "Update Airports", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        string requirement = simulatorVersion == "FS2024"
            ? "Flight Simulator 2024 must be running and loaded to the main menu.\n\n"
            : "Flight Simulator 2020 must be closed.\n\n";
        var confirm = MessageBox.Show(
            requirement +
            $"Update {string.Join(", ", request.Idents)} in the {simulatorVersion} database?\n\n" +
            "Only these airports are read again; the rest of the database is kept. " +
            "Your database is replaced only if the update passes its checks, and the previous one is kept so you can restore it.",
            "Update Airports",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
            return;

        bool replaced;
        string message;
        using (var progressForm = new DatabaseBuildProgressForm(simulatorVersion, request.Idents, announcer))
        {
            progressForm.ShowDialog(this);
            replaced = progressForm.AirportUpdater?.DatabaseReplaced == true;
            message = progressForm.CompletionMessage;
        }

        if (replaced)
        {
            // The file changed under the app: reload exactly as after a full build. That reload
            // also disposes the taxi window, so nothing built from the old data survives it.
            mainForm?.ReopenDatabaseConnections();
        }

        UpdateDatabaseStatus();
        // A confirmed cancel closes the progress window before the updater has reported back,
        // so there is no message yet. The updater checks for the cancel before every attempt
        // to put the new file in place, so "not changed" is certain here.
        if (!replaced && string.IsNullOrWhiteSpace(message))
            message = "Airport update cancelled. Your database was not changed.";
        if (!string.IsNullOrWhiteSpace(message))
        {
            MessageBox.Show(message,
                replaced ? "Airports Updated" : "Airports Not Updated",
                MessageBoxButtons.OK,
                replaced ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
        if (replaced) airportsTextBox.Clear();
        airportsTextBox.Focus();
    }

    private void RestorePreviousDatabase()
    {
        string simulatorVersion = SettingsManager.Current.SimulatorVersion ?? "FS2020";
        var confirm = MessageBox.Show(
            $"Put back the {simulatorVersion} database from before the last airport update?\n\n" +
            "Every airport goes back to how it was before that update.",
            "Restore Previous Database",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);
        if (confirm != DialogResult.Yes)
            return;

        var (ok, message) = PartialAirportUpdater.RestoreBackup(simulatorVersion);
        if (ok)
        {
            mainForm?.ReopenDatabaseConnections();
        }
        UpdateDatabaseStatus();
        MessageBox.Show(message, "Restore Previous Database", MessageBoxButtons.OK,
            ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        // The button hides once the backup is used up; keep focus somewhere sensible.
        (restoreBackupButton.Visible ? (Control)restoreBackupButton : updateAirportsButton).Focus();
    }

    protected override bool ProcessDialogKey(Keys keyData)
    {
        // A single-line text box does not take Enter itself, so without this it would press the
        // form's accept button (Close) and throw away what was typed.
        if (keyData == Keys.Enter && airportsTextBox.Focused)
        {
            UpdateAirports();
            return true;
        }

        if (keyData == Keys.Escape)
        {
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }

        return base.ProcessDialogKey(keyData);
    }
}
