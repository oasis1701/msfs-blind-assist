namespace MSFSBlindAssist
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null;
        private System.Windows.Forms.MenuStrip menuStrip = null!;
        private System.Windows.Forms.ToolStripMenuItem fileMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem databaseSettingsMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem settingsMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem fmcSettingsMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem hotkeyListMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem simPerformanceMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem suspendHotkeysMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem updateApplicationMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem aboutMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem aircraftMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem flyByWireA320MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem fenixA320MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem pmdg777MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem firstOfficerMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem flyByWireA380MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem pmdg737MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem horizonSim787MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem headwindA330MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem cowsDA40NGMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem cowsDA40XLSMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem ifly737MaxMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem tfdiMd11MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem iniBuildsA350MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem bbs757MenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem extrasMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem volantaMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem simTabletMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem simToolbarMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem helpMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem userGuideMenuItem = null!;
        private System.Windows.Forms.ToolStripMenuItem projectWebsiteMenuItem = null!;
        private System.Windows.Forms.ListBox sectionsListBox = null!;
        private System.Windows.Forms.ListBox panelsListBox = null!;
        private System.Windows.Forms.Panel controlsContainer = null!;
        private System.Windows.Forms.Label statusLabel = null!;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            this.menuStrip = new System.Windows.Forms.MenuStrip();
            this.fileMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.databaseSettingsMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.settingsMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.fmcSettingsMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.hotkeyListMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.simPerformanceMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.suspendHotkeysMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.updateApplicationMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.aboutMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.aircraftMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.flyByWireA320MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.fenixA320MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.pmdg777MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.firstOfficerMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.flyByWireA380MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.pmdg737MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.horizonSim787MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.headwindA330MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.cowsDA40NGMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.cowsDA40XLSMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.ifly737MaxMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.tfdiMd11MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.iniBuildsA350MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.bbs757MenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.extrasMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.volantaMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.simTabletMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.simToolbarMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.helpMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.userGuideMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.projectWebsiteMenuItem = new System.Windows.Forms.ToolStripMenuItem();
            this.sectionsListBox = new System.Windows.Forms.ListBox();
            this.panelsListBox = new System.Windows.Forms.ListBox();
            this.controlsContainer = new System.Windows.Forms.Panel();
            this.statusLabel = new System.Windows.Forms.Label();
            this.menuStrip.SuspendLayout();
            this.SuspendLayout();
            //
            // menuStrip
            //
            this.menuStrip.AccessibleName = "Main menu";
            this.menuStrip.AccessibleDescription = "Main application menu";
            this.menuStrip.Items.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.fileMenuItem,
            this.aircraftMenuItem,
            this.extrasMenuItem,
            this.helpMenuItem});
            this.menuStrip.Location = new System.Drawing.Point(0, 0);
            this.menuStrip.Name = "menuStrip";
            this.menuStrip.Size = new System.Drawing.Size(870, 28);
            this.menuStrip.TabIndex = 0;
            this.menuStrip.Text = "menuStrip";
            //
            // fileMenuItem
            //
            this.fileMenuItem.AccessibleName = "File menu";
            this.fileMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.databaseSettingsMenuItem,
            this.settingsMenuItem,
            this.firstOfficerMenuItem,
            this.fmcSettingsMenuItem,
            this.hotkeyListMenuItem,
            this.simPerformanceMenuItem,
            this.suspendHotkeysMenuItem,
            this.updateApplicationMenuItem});
            this.fileMenuItem.Name = "fileMenuItem";
            this.fileMenuItem.Size = new System.Drawing.Size(46, 24);
            this.fileMenuItem.Text = "&File";
            //
            // databaseSettingsMenuItem
            //
            this.databaseSettingsMenuItem.AccessibleName = "Nav Database";
            this.databaseSettingsMenuItem.AccessibleDescription = "Configure database provider and paths for FS2020 and FS2024";
            this.databaseSettingsMenuItem.Name = "databaseSettingsMenuItem";
            this.databaseSettingsMenuItem.Size = new System.Drawing.Size(220, 26);
            this.databaseSettingsMenuItem.Text = "&Nav Database…";
            this.databaseSettingsMenuItem.Click += new System.EventHandler(this.DatabaseSettingsMenuItem_Click);
            //
            // settingsMenuItem
            //
            this.settingsMenuItem.AccessibleName = "Settings";
            this.settingsMenuItem.AccessibleDescription = "Open the unified Settings dialog";
            this.settingsMenuItem.Name = "settingsMenuItem";
            this.settingsMenuItem.Size = new System.Drawing.Size(220, 26);
            this.settingsMenuItem.Text = "&Settings…";
            this.settingsMenuItem.Click += new System.EventHandler(this.SettingsMenuItem_Click);
            //
            // fmcSettingsMenuItem
            //
            // Shown when AircraftCode starts with "PMDG_" or "FENIX_". Visibility
            // is toggled in MainForm.UpdateAircraftSpecificMenuItems() each time
            // the loaded aircraft changes; the item is invisible (and so
            // unreachable by the screen reader) when another aircraft is loaded.
            this.fmcSettingsMenuItem.AccessibleName = "FMC Settings";
            this.fmcSettingsMenuItem.AccessibleDescription = "FMC settings: alternate line select keys (PMDG and Fenix) and enhanced distance announcements (PMDG only)";
            this.fmcSettingsMenuItem.Name = "fmcSettingsMenuItem";
            this.fmcSettingsMenuItem.Size = new System.Drawing.Size(280, 26);
            this.fmcSettingsMenuItem.Text = "F&MC Settings";
            this.fmcSettingsMenuItem.Visible = false;
            this.fmcSettingsMenuItem.Click += new System.EventHandler(this.FMCSettingsMenuItem_Click);
            //
            // hotkeyListMenuItem
            //
            this.hotkeyListMenuItem.AccessibleName = "Hotkey List";
            this.hotkeyListMenuItem.AccessibleDescription = "View complete list of all available hotkeys";
            this.hotkeyListMenuItem.Name = "hotkeyListMenuItem";
            this.hotkeyListMenuItem.Size = new System.Drawing.Size(220, 26);
            this.hotkeyListMenuItem.Text = "&Hotkey List";
            this.hotkeyListMenuItem.Click += new System.EventHandler(this.HotkeyListMenuItem_Click);
            //
            // simPerformanceMenuItem
            //
            this.simPerformanceMenuItem.AccessibleName = "Sim Performance";
            this.simPerformanceMenuItem.AccessibleDescription = "Show the simulator's frame rate and its CPU, memory and GPU usage, like the in-sim developer FPS display";
            this.simPerformanceMenuItem.Name = "simPerformanceMenuItem";
            this.simPerformanceMenuItem.Size = new System.Drawing.Size(220, 26);
            this.simPerformanceMenuItem.Text = "Sim &Performance";
            this.simPerformanceMenuItem.Click += new System.EventHandler(this.SimPerformanceMenuItem_Click);
            //
            // suspendHotkeysMenuItem
            //
            this.suspendHotkeysMenuItem.AccessibleName = "Suspend Hotkeys";
            this.suspendHotkeysMenuItem.AccessibleDescription = "Temporarily disable bracket key hotkeys to free them for other use";
            this.suspendHotkeysMenuItem.Name = "suspendHotkeysMenuItem";
            this.suspendHotkeysMenuItem.Size = new System.Drawing.Size(280, 26);
            // K, not S: Settings… already has S in this menu, and two items on one letter only
            // highlight in turn instead of opening.
            this.suspendHotkeysMenuItem.Text = "Suspend Hot&keys";
            this.suspendHotkeysMenuItem.CheckOnClick = true;
            this.suspendHotkeysMenuItem.Click += new System.EventHandler(this.SuspendHotkeysMenuItem_Click);
            //
            // updateApplicationMenuItem
            //
            this.updateApplicationMenuItem.AccessibleName = "Update Application";
            this.updateApplicationMenuItem.AccessibleDescription = "Check for and install application updates from GitHub";
            this.updateApplicationMenuItem.Name = "updateApplicationMenuItem";
            this.updateApplicationMenuItem.Size = new System.Drawing.Size(220, 26);
            this.updateApplicationMenuItem.Text = "&Update Application";
            this.updateApplicationMenuItem.Click += new System.EventHandler(this.UpdateApplicationMenuItem_Click);
            //
            // aboutMenuItem
            //
            this.aboutMenuItem.AccessibleName = "About";
            this.aboutMenuItem.AccessibleDescription = "Show application version and information";
            this.aboutMenuItem.Name = "aboutMenuItem";
            this.aboutMenuItem.Size = new System.Drawing.Size(220, 26);
            this.aboutMenuItem.Text = "&About";
            this.aboutMenuItem.Click += new System.EventHandler(this.AboutMenuItem_Click);
            //
            // firstOfficerMenuItem
            //
            // Shown only for an aircraft with a First Officer; MainForm.UpdateAircraftSpecificMenuItems()
            // sets Visible and the AccessibleName ("Fenix A320 First Officer" ...) from
            // FirstOfficerWindows.NameFor on every aircraft change (FO-24).
            this.firstOfficerMenuItem.AccessibleName = "First Officer";
            this.firstOfficerMenuItem.AccessibleDescription = "Open the First Officer checklists and flows window";
            this.firstOfficerMenuItem.Name = "firstOfficerMenuItem";
            this.firstOfficerMenuItem.Size = new System.Drawing.Size(280, 26);
            this.firstOfficerMenuItem.Text = "&First Officer";
            this.firstOfficerMenuItem.Click += new System.EventHandler(this.FirstOfficerMenuItem_Click);
            //
            // aircraftMenuItem
            //
            this.aircraftMenuItem.AccessibleName = "Aircraft menu";
            this.aircraftMenuItem.AccessibleDescription = "Select aircraft model";
            this.aircraftMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.flyByWireA320MenuItem,
            this.flyByWireA380MenuItem,
            this.headwindA330MenuItem,
            this.cowsDA40NGMenuItem,
            this.cowsDA40XLSMenuItem,
            this.fenixA320MenuItem,
            this.pmdg737MenuItem,
            this.pmdg777MenuItem,
            this.horizonSim787MenuItem,
            this.ifly737MaxMenuItem,
            this.tfdiMd11MenuItem,
            this.bbs757MenuItem,
            this.iniBuildsA350MenuItem});
            this.aircraftMenuItem.Name = "aircraftMenuItem";
            this.aircraftMenuItem.Size = new System.Drawing.Size(75, 24);
            this.aircraftMenuItem.Text = "&Aircraft";
            //
            // flyByWireA320MenuItem
            //
            this.flyByWireA320MenuItem.AccessibleName = "FlyByWire Airbus A320neo";
            this.flyByWireA320MenuItem.AccessibleDescription = "Switch to FlyByWire Airbus A320neo";
            this.flyByWireA320MenuItem.Name = "flyByWireA320MenuItem";
            this.flyByWireA320MenuItem.Size = new System.Drawing.Size(240, 26);
            this.flyByWireA320MenuItem.Text = "FlyByWire Airbus &A320neo";
            this.flyByWireA320MenuItem.Checked = true;
            this.flyByWireA320MenuItem.Click += new System.EventHandler(this.FlyByWireA320MenuItem_Click);
            //
            // fenixA320MenuItem
            //
            this.fenixA320MenuItem.AccessibleName = "Fenix A320 CEO";
            this.fenixA320MenuItem.AccessibleDescription = "Switch to Fenix A320 CEO";
            this.fenixA320MenuItem.Name = "fenixA320MenuItem";
            this.fenixA320MenuItem.Size = new System.Drawing.Size(240, 26);
            this.fenixA320MenuItem.Text = "Fenix A320 &CEO";
            this.fenixA320MenuItem.Checked = false;
            this.fenixA320MenuItem.Click += new System.EventHandler(this.FenixA320MenuItem_Click);
            //
            // pmdg777MenuItem
            //
            this.pmdg777MenuItem.AccessibleName = "PMDG Boeing 777";
            this.pmdg777MenuItem.AccessibleDescription = "Switch to PMDG Boeing 777";
            this.pmdg777MenuItem.Name = "pmdg777MenuItem";
            this.pmdg777MenuItem.Size = new System.Drawing.Size(240, 26);
            this.pmdg777MenuItem.Text = "PMDG Boeing &777";
            this.pmdg777MenuItem.Checked = false;
            this.pmdg777MenuItem.Click += new System.EventHandler(this.PMDG777MenuItem_Click);
            //
            // flyByWireA380MenuItem
            //
            this.flyByWireA380MenuItem.AccessibleName = "FlyByWire Airbus A380X";
            this.flyByWireA380MenuItem.AccessibleDescription = "Switch to FlyByWire Airbus A380X";
            this.flyByWireA380MenuItem.Name = "flyByWireA380MenuItem";
            this.flyByWireA380MenuItem.Size = new System.Drawing.Size(240, 26);
            this.flyByWireA380MenuItem.Text = "FlyByWire Airbus A&380X";
            this.flyByWireA380MenuItem.Checked = false;
            this.flyByWireA380MenuItem.Click += new System.EventHandler(this.FlyByWireA380MenuItem_Click);
            //
            // pmdg737MenuItem
            //
            this.pmdg737MenuItem.AccessibleName = "PMDG Boeing 737";
            this.pmdg737MenuItem.AccessibleDescription = "Switch to PMDG Boeing 737";
            this.pmdg737MenuItem.Name = "pmdg737MenuItem";
            this.pmdg737MenuItem.Size = new System.Drawing.Size(240, 26);
            this.pmdg737MenuItem.Text = "PMDG Boeing &737";
            this.pmdg737MenuItem.Checked = false;
            this.pmdg737MenuItem.Click += new System.EventHandler(this.PMDG737MenuItem_Click);
            //
            // horizonSim787MenuItem
            //
            this.horizonSim787MenuItem.AccessibleName = "HorizonSim Boeing 787-9";
            this.horizonSim787MenuItem.AccessibleDescription = "Switch to HorizonSim Boeing 787-9";
            this.horizonSim787MenuItem.Name = "horizonSim787MenuItem";
            this.horizonSim787MenuItem.Size = new System.Drawing.Size(240, 26);
            this.horizonSim787MenuItem.Text = "HorizonSim Boeing &787-9";
            this.horizonSim787MenuItem.Checked = false;
            this.horizonSim787MenuItem.Click += new System.EventHandler(this.HorizonSim787MenuItem_Click);
            //
            // headwindA330MenuItem
            //
            this.headwindA330MenuItem.AccessibleName = "Headwind Airbus A330-900neo";
            this.headwindA330MenuItem.AccessibleDescription = "Switch to Headwind Airbus A330-900neo";
            this.headwindA330MenuItem.Name = "headwindA330MenuItem";
            this.headwindA330MenuItem.Size = new System.Drawing.Size(240, 26);
            this.headwindA330MenuItem.Text = "&Headwind Airbus A330-900neo";
            this.headwindA330MenuItem.Checked = false;
            this.headwindA330MenuItem.Click += new System.EventHandler(this.HeadwindA330MenuItem_Click);
            // 
            // cowsDA40NGMenuItem
            // 
            this.cowsDA40NGMenuItem.AccessibleName = "COWS Diamond DA40-NG";
            this.cowsDA40NGMenuItem.AccessibleDescription = "Switch to COWS Diamond DA40-NG";
            this.cowsDA40NGMenuItem.Name = "cowsDA40NGMenuItem";
            this.cowsDA40NGMenuItem.Size = new System.Drawing.Size(240, 26);
            this.cowsDA40NGMenuItem.Text = "COWS Diamond DA40-&NG";
            this.cowsDA40NGMenuItem.Checked = false;
            this.cowsDA40NGMenuItem.Click += new System.EventHandler(this.CowsDA40NGMenuItem_Click);
            // 
            // cowsDA40XLSMenuItem
            // 
            this.cowsDA40XLSMenuItem.AccessibleName = "COWS Diamond DA40-XLS";
            this.cowsDA40XLSMenuItem.AccessibleDescription = "Switch to COWS Diamond DA40-XLS";
            this.cowsDA40XLSMenuItem.Name = "cowsDA40XLSMenuItem";
            this.cowsDA40XLSMenuItem.Size = new System.Drawing.Size(240, 26);
            this.cowsDA40XLSMenuItem.Text = "COWS Diamond DA40-&XLS";
            this.cowsDA40XLSMenuItem.Checked = false;
            this.cowsDA40XLSMenuItem.Click += new System.EventHandler(this.CowsDA40XLSMenuItem_Click);
            //
            // ifly737MaxMenuItem
            //
            this.ifly737MaxMenuItem.AccessibleName = "iFly Boeing 737 MAX8";
            this.ifly737MaxMenuItem.AccessibleDescription = "Switch to the iFly Boeing 737 MAX8";
            this.ifly737MaxMenuItem.Name = "ifly737MaxMenuItem";
            this.ifly737MaxMenuItem.Size = new System.Drawing.Size(240, 26);
            this.ifly737MaxMenuItem.Text = "&iFly Boeing 737 MAX8";
            this.ifly737MaxMenuItem.Checked = false;
            this.ifly737MaxMenuItem.Click += new System.EventHandler(this.IFly737MAXMenuItem_Click);
            // 
            // tfdiMd11MenuItem
            // 
            this.tfdiMd11MenuItem.AccessibleName = "TFDi Design MD-11";
            this.tfdiMd11MenuItem.AccessibleDescription = "Switch to the TFDi Design MD-11";
            this.tfdiMd11MenuItem.Name = "tfdiMd11MenuItem";
            this.tfdiMd11MenuItem.Size = new System.Drawing.Size(240, 26);
            this.tfdiMd11MenuItem.Text = "TFDi Design &MD-11";
            this.tfdiMd11MenuItem.Checked = false;
            this.tfdiMd11MenuItem.Click += new System.EventHandler(this.TFDiMD11MenuItem_Click);
            //
            // iniBuildsA350MenuItem
            //
            this.iniBuildsA350MenuItem.AccessibleName = "iniBuilds Airbus A350";
            this.iniBuildsA350MenuItem.AccessibleDescription = "Switch to the iniBuilds Airbus A350";
            this.iniBuildsA350MenuItem.Name = "iniBuildsA350MenuItem";
            this.iniBuildsA350MenuItem.Size = new System.Drawing.Size(240, 26);
            this.iniBuildsA350MenuItem.Text = "iniBuilds Airbus A3&50";
            this.iniBuildsA350MenuItem.Checked = false;
            this.iniBuildsA350MenuItem.Click += new System.EventHandler(this.IniBuildsA350MenuItem_Click);
            //
            // bbs757MenuItem
            //
            this.bbs757MenuItem.AccessibleName = "BlueBird 757-200";
            this.bbs757MenuItem.AccessibleDescription = "Switch to the BlueBird 757-200";
            this.bbs757MenuItem.Name = "bbs757MenuItem";
            this.bbs757MenuItem.Size = new System.Drawing.Size(240, 26);
            this.bbs757MenuItem.Text = "&BlueBird 757-200";
            this.bbs757MenuItem.Checked = false;
            this.bbs757MenuItem.Click += new System.EventHandler(this.BBS757MenuItem_Click);
            //
            // extrasMenuItem
            //
            this.extrasMenuItem.AccessibleName = "Extras menu";
            this.extrasMenuItem.AccessibleDescription = "Tools that work alongside the simulator";
            this.extrasMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.volantaMenuItem,
            this.simTabletMenuItem,
            this.simToolbarMenuItem});
            this.extrasMenuItem.Name = "extrasMenuItem";
            this.extrasMenuItem.Size = new System.Drawing.Size(65, 24);
            this.extrasMenuItem.Text = "E&xtras";
            //
            // volantaMenuItem
            //
            this.volantaMenuItem.AccessibleName = "Volanta";
            this.volantaMenuItem.AccessibleDescription = "Volanta's live map as text: Volanta users and network pilots around you, your friends, and online ATC";
            this.volantaMenuItem.Name = "volantaMenuItem";
            this.volantaMenuItem.Size = new System.Drawing.Size(220, 26);
            this.volantaMenuItem.Text = "&Volanta…";
            this.volantaMenuItem.Click += new System.EventHandler(this.VolantaMenuItem_Click);
            //
            // simTabletMenuItem
            //
            this.simTabletMenuItem.AccessibleName = "In-Sim Tablet (FS2024 Native)";
            this.simTabletMenuItem.AccessibleDescription = "MSFS 2024's own tablet";
            this.simTabletMenuItem.Name = "simTabletMenuItem";
            this.simTabletMenuItem.Size = new System.Drawing.Size(220, 26);
            this.simTabletMenuItem.Text = "&In-Sim Tablet (FS2024 Native)…";
            this.simTabletMenuItem.Click += new System.EventHandler(this.SimTabletMenuItem_Click);
            //
            // simToolbarMenuItem
            //
            this.simToolbarMenuItem.AccessibleName = "In-Sim Toolbar (FS2024 Native)";
            this.simToolbarMenuItem.AccessibleDescription = "MSFS 2024's own toolbar panels: weather and time, camera, communication";
            this.simToolbarMenuItem.Name = "simToolbarMenuItem";
            this.simToolbarMenuItem.Size = new System.Drawing.Size(220, 26);
            this.simToolbarMenuItem.Text = "In-Sim &Toolbar (FS2024 Native)…";
            this.simToolbarMenuItem.Click += new System.EventHandler(this.SimToolbarMenuItem_Click);
            //
            // helpMenuItem
            //
            this.helpMenuItem.AccessibleName = "Help menu";
            this.helpMenuItem.AccessibleDescription = "The user guide, the project website and the application version";
            this.helpMenuItem.DropDownItems.AddRange(new System.Windows.Forms.ToolStripItem[] {
            this.userGuideMenuItem,
            this.projectWebsiteMenuItem,
            this.aboutMenuItem});
            this.helpMenuItem.Name = "helpMenuItem";
            this.helpMenuItem.Size = new System.Drawing.Size(55, 24);
            this.helpMenuItem.Text = "&Help";
            //
            // userGuideMenuItem
            //
            this.userGuideMenuItem.AccessibleName = "User Guide";
            this.userGuideMenuItem.AccessibleDescription = "Open the user guide in your web browser";
            this.userGuideMenuItem.Name = "userGuideMenuItem";
            this.userGuideMenuItem.Size = new System.Drawing.Size(220, 26);
            this.userGuideMenuItem.Text = "User &Guide";
            this.userGuideMenuItem.Click += new System.EventHandler(this.UserGuideMenuItem_Click);
            //
            // projectWebsiteMenuItem
            //
            this.projectWebsiteMenuItem.AccessibleName = "Project Website";
            this.projectWebsiteMenuItem.AccessibleDescription = "Open msfsblindassist.com in your web browser";
            this.projectWebsiteMenuItem.Name = "projectWebsiteMenuItem";
            this.projectWebsiteMenuItem.Size = new System.Drawing.Size(220, 26);
            this.projectWebsiteMenuItem.Text = "Project &Website";
            this.projectWebsiteMenuItem.Click += new System.EventHandler(this.ProjectWebsiteMenuItem_Click);
            //
            // sectionsListBox
            // 
            this.sectionsListBox.AccessibleName = "Aircraft sections";
            this.sectionsListBox.AccessibleDescription = "Select aircraft section with arrow keys";
            this.sectionsListBox.FormattingEnabled = true;
            this.sectionsListBox.ItemHeight = 16;
            this.sectionsListBox.Location = new System.Drawing.Point(12, 65);
            this.sectionsListBox.Name = "sectionsListBox";
            this.sectionsListBox.Size = new System.Drawing.Size(180, 400);
            this.sectionsListBox.TabIndex = 0;
            this.sectionsListBox.SelectedIndexChanged += new System.EventHandler(this.SectionsListBox_SelectedIndexChanged);
            // 
            // panelsListBox
            // 
            this.panelsListBox.AccessibleName = "Panel list";
            this.panelsListBox.AccessibleDescription = "Select panel with arrow keys";
            this.panelsListBox.FormattingEnabled = true;
            this.panelsListBox.ItemHeight = 16;
            this.panelsListBox.Location = new System.Drawing.Point(210, 65);
            this.panelsListBox.Name = "panelsListBox";
            this.panelsListBox.Size = new System.Drawing.Size(180, 400);
            this.panelsListBox.TabIndex = 1;
            this.panelsListBox.SelectedIndexChanged += new System.EventHandler(this.PanelsListBox_SelectedIndexChanged);
            // 
            // controlsContainer
            // 
            this.controlsContainer.AutoScroll = true;
            this.controlsContainer.BorderStyle = System.Windows.Forms.BorderStyle.FixedSingle;
            this.controlsContainer.Location = new System.Drawing.Point(410, 65);
            this.controlsContainer.Name = "controlsContainer";
            this.controlsContainer.Size = new System.Drawing.Size(440, 400);
            this.controlsContainer.TabIndex = 2;
            this.controlsContainer.TabStop = false; // Don't allow tab stop on the container
            // 
            // statusLabel
            // 
            this.statusLabel.AccessibleName = "Connection status";
            this.statusLabel.AutoSize = true;
            this.statusLabel.Location = new System.Drawing.Point(12, 35);
            this.statusLabel.Name = "statusLabel";
            this.statusLabel.Size = new System.Drawing.Size(140, 17);
            this.statusLabel.TabIndex = 3;
            this.statusLabel.Text = "Waiting for simulator";
            // 
            // MainForm
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(8F, 16F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.ClientSize = new System.Drawing.Size(870, 460);
            this.Controls.Add(this.statusLabel);
            this.Controls.Add(this.controlsContainer);
            this.Controls.Add(this.panelsListBox);
            this.Controls.Add(this.sectionsListBox);
            this.Controls.Add(this.menuStrip);
            this.MainMenuStrip = this.menuStrip;
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.Name = "MainForm";
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.Text = "FBW A320";
            this.menuStrip.ResumeLayout(false);
            this.menuStrip.PerformLayout();
            this.ResumeLayout(false);
            this.PerformLayout();
        }
    }
}
