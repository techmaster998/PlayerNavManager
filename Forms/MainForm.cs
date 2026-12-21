using PlayerNavManager.Services;
namespace PlayerNavManager.Forms;
internal sealed class MainForm : Form
{
    private readonly ComboBox paths = new() { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly TextBox details = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical };
    public MainForm()
    {
        Text = $"PlayerNav Manager v{typeof(MainForm).Assembly.GetName().Version?.ToString(3) ?? "unknown"}";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1180, 790);
        MinimumSize = new Size(880, 560);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 6 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new Label { Text = "PlayerNav Manager | Development utility", Dock = DockStyle.Fill, Font = new Font(Font, FontStyle.Bold) }, 0, 0);
        layout.Controls.Add(new Label { Text = "PlayerNav installation directory", Dock = DockStyle.Fill }, 0, 1);
        var live = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windower", "addons", "PlayerNav");
        var legacy = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windower4", "addons", "PlayerNav");
        var test = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "PlayerNav-Test", "PlayerNav");
        paths.Items.AddRange(new object[] { live, legacy, test });
        paths.Text = Directory.Exists(live) ? live : Directory.Exists(legacy) ? legacy : test;
        layout.Controls.Add(paths, 0, 2);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill };
        var refresh = new Button { Text = "Refresh status", AutoSize = true };
        var browse = new Button { Text = "Browse...", AutoSize = true };
        refresh.Click += (_, _) => RefreshStatus();
        browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog { Description = "Select the PlayerNav addon directory" };
            if (dialog.ShowDialog(this) == DialogResult.OK) { paths.Text = dialog.SelectedPath; RefreshStatus(); }
        };
        buttons.Controls.AddRange(new Control[] { refresh, browse });
        layout.Controls.Add(buttons, 0, 3);
        var panel = new NavigationPanel();
        var batch = new BatchPanel(panel);
        layout.Controls.Add(new FolderPanel(panel.Folders, () => paths.Text, value => { panel.Folders = value; batch.ResetFolders(); }), 0, 4);
        layout.Controls.Add(details, 0, 5);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var navigation = new TabPage("Navigation");
        navigation.Controls.Add(panel);
        var inspector = new TabPage("Installation");
        inspector.Controls.Add(layout);
        tabs.TabPages.Add(navigation);
        tabs.TabPages.Add(inspector);
        var queue = new TabPage("Batch bake");
        queue.Controls.Add(batch);
        tabs.TabPages.Add(queue);
        var world = new TabPage("World Connectivity");
        var worldPanel=new WorldAuditPanel(() => paths.Text, () => panel.Folders.Output);
        world.Controls.Add(worldPanel);
        tabs.TabPages.Add(world);
        var compression=new CompressionPanel(() => Directory.Exists(panel.Folders.Output)?panel.Folders.Output:Path.Combine(paths.Text,"data"));
        var optimize=new TabPage("Mesh compression");
        optimize.Controls.Add(compression);
        tabs.TabPages.Add(optimize);
        var maps=new GameMapPanel(() => paths.Text);
        var mapsTab=new TabPage("Game maps");
        mapsTab.Controls.Add(maps);
        tabs.TabPages.Add(mapsTab);
        var transport=new TransportationPanel(() => paths.Text, () => panel.Folders.Output);
        var transportTab=new TabPage("Transportation");transportTab.Controls.Add(transport);tabs.TabPages.Add(transportTab);
        FormClosing += (_, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing) return;
            if (transport.Running)
            {
                e.Cancel=true;MessageBox.Show(this,"Cancel the transportation build before closing.");return;
            }
            if (worldPanel.Running)
            {
                e.Cancel=true;
                MessageBox.Show(this,"Stop the world route build before closing.");
                return;
            }
            if (maps.Running)
            {
                e.Cancel=true;
                MessageBox.Show(this,"Stop the map import before closing.");
                return;
            }
            if (compression.Running)
            {
                e.Cancel=true;
                MessageBox.Show(this,"Stop the mesh compression batch before closing.");
                return;
            }
            if (!batch.Running) return;
            e.Cancel = true;
            MessageBox.Show(this, "Choose Stop after current and wait for this zone to finish before closing.");
        };
        Controls.Add(tabs);
        paths.SelectionChangeCommitted += (_, _) => RefreshStatus();
        RefreshStatus();
    }
    private void RefreshStatus()
    {
        try
        {
            var i = InstallationService.Inspect(paths.Text);
            details.Text = $"Directory: {i.Path}\r\nInstalled: {i.Installed}\r\nVersion: {i.Version}\r\nCommit: {i.Commit}\r\nRollback present: {i.Rollback}\r\n\r\n{i.Note}\r\nNo files modified.";
        }
        catch (Exception ex) { details.Text = "Inspection failed: " + ex.Message; }
    }
}
