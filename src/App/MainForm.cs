using System.Diagnostics;
using Microsoft.Win32;

namespace Poe2FilterUpdater;

sealed class MainForm : Form
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string AppName = "Poe2FilterUpdater";
    const string AutoLeague = "Current league (automatic)";
    const string RaresFromFilter = "Same as my filter";

    readonly Settings settings = Settings.Load();
    readonly PriceClient client = new();
    readonly ComboBox league = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly ComboBox baseFilter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly NumericUpDown interval = new() { Minimum = 30, Maximum = 1440, Increment = 30, Width = 70 };
    readonly ComboBox rares = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly Label rareHelp = new() { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText };
    readonly CheckBox startup = new() { Text = "Start with Windows", AutoSize = true };
    readonly Button update = new() { Text = "Update now", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
    readonly TextBox search = new() { PlaceholderText = "Search items", Width = 220 };
    readonly Label status = new() { AutoSize = true, Text = "Starting..." };
    readonly DataGridView grid = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToResizeRows = false,
        RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window
    };
    readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Text = "POE2 Filter Updater", Visible = true };
    readonly System.Windows.Forms.Timer timer = new();

    readonly bool startHidden;
    bool loading = true, busy, quitting;
    UpdateResult? last;

    public MainForm(bool startHidden)
    {
        this.startHidden = startHidden;
        Text = "POE2 Filter Updater";
        ClientSize = new Size(900, 620);
        MinimumSize = new Size(700, 420);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        var options = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Padding = new Padding(10) };
        void Row(string label, Control control, Control extra)
        {
            options.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            options.Controls.Add(control);
            options.Controls.Add(extra);
            options.SetColumnSpan(extra, 2);
        }
        Row("League", league, startup);
        Row("Build on filter", baseFilter, new Label());
        Row("Rare strictness", rares, rareHelp);
        Row("Update every (minutes)", interval, update);
        options.Controls.Add(new Label { Text = "Prices", AutoSize = true, Anchor = AnchorStyles.Left });
        options.Controls.Add(search);
        options.Controls.Add(status);
        options.SetColumnSpan(status, 2);

        grid.Columns.Add("Name", "Item");
        grid.Columns.Add("Base", "Base type");
        grid.Columns.Add("Category", "Category");
        grid.Columns.Add("Divine", "Divine");
        grid.Columns.Add("Exalted", "Exalted");
        grid.Columns.Add("Listings", "Listings");
        foreach (var c in new[] { "Divine", "Exalted", "Listings" })
        {
            grid.Columns[c].FillWeight = 45;
            grid.Columns[c].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        }
        grid.Columns["Divine"].DefaultCellStyle.Format = "N2";
        grid.Columns["Exalted"].DefaultCellStyle.Format = "N1";
        grid.Columns["Listings"].DefaultCellStyle.Format = "N0";
        grid.Columns["Category"].FillWeight = 60;

        Controls.Add(grid);
        Controls.Add(options);
        Controls.Add(new Label
        {
            Dock = DockStyle.Bottom, AutoSize = false, Height = 40, Padding = new Padding(10, 4, 10, 4), ForeColor = SystemColors.GrayText,
            Text = "Prices from poe2scout.com. This product isn't affiliated with or endorsed by Grinding Gear Games in any way."
        });

        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => Open());
        menu.Items.Add("Update now", null, async (_, _) => await RunUpdate());
        menu.Items.Add("Settings and log folder", null, (_, _) =>
            Process.Start(new ProcessStartInfo(Settings.Folder) { UseShellExecute = true }));
        menu.Items.Add("Quit", null, (_, _) => { quitting = true; Close(); });
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (_, _) => Open();

        interval.Value = settings.IntervalMinutes;
        rares.Items.Add(RaresFromFilter);
        rares.Items.AddRange(RareStrictness.Levels);
        rares.SelectedIndex = settings.RareStrictness + 1 ?? 0;
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) startup.Checked = key?.GetValue(AppName) is not null;
        baseFilter.Items.Add(new FilterFile("", "NeverSink official, semi-strict (downloaded)"));
        foreach (var f in GameFolder.Filters()) baseFilter.Items.Add(f);
        baseFilter.SelectedItem = baseFilter.Items.Cast<FilterFile>().FirstOrDefault(f => f.Path == settings.BaseFilter);
        league.Items.Add(AutoLeague);
        if (settings.League != "") league.Items.Add(settings.League);
        league.SelectedItem = settings.League == "" ? AutoLeague : settings.League;

        league.SelectedIndexChanged += (_, _) => SaveSettings();
        baseFilter.SelectedIndexChanged += (_, _) => SaveSettings();
        interval.ValueChanged += (_, _) => SaveSettings();
        rares.SelectedIndexChanged += (_, _) => SaveSettings();
        startup.CheckedChanged += (_, _) => SetStartup();
        search.TextChanged += (_, _) => FillGrid();
        update.Click += async (_, _) => await RunUpdate();
        timer.Tick += async (_, _) => await RunUpdate();
        timer.Interval = settings.IntervalMinutes * 60_000;
        timer.Start();
        ShowRareHelp();
        loading = false;

        // Runs even when the window never opens (started in the tray).
        _ = Handle;
        BeginInvoke(async () => { await LoadLeagues(); await RunUpdate(); });
    }

    protected override void SetVisibleCore(bool value) => base.SetVisibleCore(value && (!startHidden || opened));
    bool opened;

    void Open()
    {
        opened = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!quitting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            tray.ShowBalloonTip(4000, Text, "Still running and updating your filter. Right-click this icon to quit.", ToolTipIcon.Info);
            return;
        }
        tray.Visible = false;
        base.OnFormClosing(e);
        // Closing the main form does not end the app if it was never shown.
        Application.Exit();
    }

    void SaveSettings()
    {
        if (loading) return;
        settings.League = league.SelectedItem as string is { } l && l != AutoLeague ? l : "";
        if (baseFilter.SelectedItem is FilterFile f) settings.BaseFilter = f.Path;
        settings.RareStrictness = rares.SelectedIndex > 0 ? rares.SelectedIndex - 1 : null;
        ShowRareHelp();
        settings.IntervalMinutes = (int)interval.Value;
        timer.Interval = settings.IntervalMinutes * 60_000;
        settings.Save();
        status.Text = "Settings saved. Press Update now to apply them.";
    }

    void ShowRareHelp()
    {
        var file = (baseFilter.SelectedItem as FilterFile)?.Path;
        var supported = string.IsNullOrEmpty(file) || (File.Exists(file) && RareStrictness.Supports(File.ReadLines(file)));
        // Still selectable while a level is set, so it can be put back.
        rares.Enabled = supported || rares.SelectedIndex > 0;
        rareHelp.Text = !supported ? "Needs a NeverSink or FilterBlade filter."
            : rares.SelectedIndex == 0 ? "Shows the rares your filter shows."
            : "Lower levels show more rares, higher levels fewer.";
    }

    void SetStartup()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (startup.Checked) key.SetValue(AppName, $"\"{Application.ExecutablePath}\" --tray");
        else key.DeleteValue(AppName, throwOnMissingValue: false);
    }

    async Task LoadLeagues()
    {
        try
        {
            foreach (var l in await client.Leagues())
                if (!league.Items.Contains(l.Name)) league.Items.Add(l.Name);
        }
        catch (Exception e) { Log.Add("Could not list leagues: " + e.Message); }
    }

    async Task RunUpdate()
    {
        if (busy) return;
        busy = true;
        update.Enabled = false;
        try
        {
            last = await new Updater(client).Run(settings, new Progress<string>(t => { if (busy) status.Text = t; }));
            Log.Add(Log.Describe(last));
            status.Text = $"{last.League}, 1 Divine = {last.DivinePrice:N0} Exalted. Checked {DateTime.Now:HH:mm}.";
            FillGrid();
            if (last.Changed)
                tray.ShowBalloonTip(6000, "Filter updated",
                    $"{last.TierChanges} items changed value tier. In game: Options > Game > Item Filter, then press reload.", ToolTipIcon.Info);
        }
        catch (Exception e)
        {
            Log.Add("FAILED: " + e.Message);
            status.Text = "Update failed, your last filter is unchanged. " + e.Message;
        }
        finally { busy = false; update.Enabled = true; }
    }

    void FillGrid()
    {
        if (last is null) return;
        var q = search.Text.Trim();
        var rows = last.Items.Where(i => i.Price > 0 && (q == "" ||
                i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || i.BaseType.Contains(q, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(i => i.Price).Select(i =>
            {
                var row = new DataGridViewRow();
                row.CreateCells(grid, i.Name, i.IsUnique ? i.BaseType : "", i.Category, i.Price / last.DivinePrice, i.Price, i.Listings);
                return row;
            }).ToArray();
        grid.Rows.Clear();
        grid.Rows.AddRange(rows);
        if (rows.Length > 0) grid.FirstDisplayedScrollingRowIndex = 0;
        grid.ClearSelection();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { tray.Dispose(); timer.Dispose(); }
        base.Dispose(disposing);
    }
}
