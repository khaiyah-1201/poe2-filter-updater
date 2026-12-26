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
    readonly ComboBox look = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly Button editStyles = new() { Text = "Edit styles...", AutoSize = true };
    readonly Label editedCount = new() { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText };
    readonly CheckBox ritual = new() { Text = "Show what to defer", AutoSize = true, Anchor = AnchorStyles.Left };
    readonly NumericUpDown ritualDefer = new() { Minimum = 0.01m, Maximum = 1000, DecimalPlaces = 2, Increment = 0.25m, Width = 75, AccessibleName = "Defer from this many Divine" };
    readonly ComboBox ritualKey = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 60, AccessibleName = "Rescan key" };
    readonly CheckBox ritualReroll = new() { Text = "Rescan when I click reroll", AutoSize = true, Anchor = AnchorStyles.Left };
    readonly NumericUpDown ritualWait = new() { Minimum = 0.3m, Maximum = 5, DecimalPlaces = 1, Increment = 0.1m, Width = 60, AccessibleName = "Seconds to wait after a reroll" };
    readonly RitualOverlay overlay = new();
    readonly ComboBox orb = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    readonly Label rareHelp = new() { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText };
    readonly CheckBox startup = new() { Text = "Start with Windows", AutoSize = true };
    readonly Button update = new() { Text = "Update now", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
    readonly TextBox search = new() { PlaceholderText = "Search items", Width = 220 };
    readonly Label status = new() { AutoSize = true, Text = "Starting..." };
    readonly TabControl tabs = new() { Dock = DockStyle.Fill, Multiline = true, Padding = new Point(9, 4) };
    readonly Label empty = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(10), Visible = false };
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
    DateTime checkedAt;

    public MainForm(bool startHidden)
    {
        this.startHidden = startHidden;
        Text = "POE2 Filter Updater";
        ClientSize = new Size(900, 690);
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
        var prices = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        prices.Controls.Add(new Label { Text = "Show prices in", AutoSize = true, Anchor = AnchorStyles.Left });
        prices.Controls.Add(orb);
        Row("Build on filter", baseFilter, prices);
        Row("Rare strictness", rares, rareHelp);
        var styles = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        styles.Controls.Add(editStyles);
        styles.Controls.Add(editedCount);
        Row("Highlight style", look, styles);
        var ritualOptions = new FlowLayoutPanel { AutoSize = true, Margin = Padding.Empty, WrapContents = false };
        ritualOptions.Controls.Add(new Label { Text = "Worth from (Divine)", AutoSize = true, Anchor = AnchorStyles.Left });
        ritualOptions.Controls.Add(ritualDefer);
        ritualOptions.Controls.Add(new Label { Text = "Rescan key", AutoSize = true, Anchor = AnchorStyles.Left });
        ritualOptions.Controls.Add(ritualKey);
        Row("Ritual overlay", ritual, ritualOptions);
        var rerollOptions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Left };
        rerollOptions.Controls.Add(new Label { Text = "Wait after reroll (seconds)", AutoSize = true, Anchor = AnchorStyles.Left });
        rerollOptions.Controls.Add(ritualWait);
        Row("", ritualReroll, rerollOptions);
        Row("Update every (minutes)", interval, update);
        options.Controls.Add(new Label { Text = "Prices", AutoSize = true, Anchor = AnchorStyles.Left });
        options.Controls.Add(search);
        options.Controls.Add(status);
        options.SetColumnSpan(status, 2);

        grid.Columns.Add("Name", "Item");
        grid.Columns.Add("Base", "Base type");
        grid.Columns.Add("Category", "Category");
        grid.Columns.Add("Divine", "Divine");
        grid.Columns.Add("Orb", "Exalted");
        grid.Columns.Add("Listings", "Listed or traded");
        foreach (var c in new[] { "Divine", "Orb", "Listings" })
        {
            grid.Columns[c].FillWeight = 45;
            grid.Columns[c].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        }
        grid.Columns["Divine"].DefaultCellStyle.Format = "N2";
        grid.Columns["Listings"].DefaultCellStyle.Format = "N0";
        grid.Columns["Category"].FillWeight = 60;

        SetTabs(Categories.Tabs(Array.Empty<PricedItem>()));
        Controls.Add(tabs);
        Controls.Add(options);
        Controls.Add(new Label
        {
            Dock = DockStyle.Bottom, AutoSize = false, Height = 40, Padding = new Padding(10, 4, 10, 4), ForeColor = SystemColors.GrayText,
            Text = "Prices from poe.ninja. This product isn't affiliated with or endorsed by Grinding Gear Games in any way."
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
        look.Items.AddRange(new object[] { "Match my filter", "Dark", "Bright" });
        look.SelectedIndex = (int)settings.Highlight;
        ritual.Checked = settings.RitualOverlay;
        ritualReroll.Checked = settings.RitualRescanOnReroll;
        ritualWait.Value = (decimal)settings.RitualRerollWait;
        ritualDefer.Value = (decimal)Math.Clamp(settings.RitualDefer, 0.01, 1000);
        foreach (var k in new[] { Keys.F5, Keys.F6, Keys.F7, Keys.F9, Keys.F10, Keys.F11, Keys.F12 }) ritualKey.Items.Add(k);
        if (!ritualKey.Items.Contains((Keys)settings.RitualKey)) ritualKey.Items.Add((Keys)settings.RitualKey);
        ritualKey.SelectedItem = (Keys)settings.RitualKey;
        orb.Items.AddRange(new object[] { "Exalted Orbs", "Chaos Orbs" });
        orb.SelectedIndex = settings.ShowChaos ? 1 : 0;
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
        look.SelectedIndexChanged += (_, _) => SaveSettings();
        interval.ValueChanged += (_, _) => SaveSettings();
        orb.SelectedIndexChanged += (_, _) =>
        {
            // Only changes what is shown, so it applies at once and needs no update.
            settings.ShowChaos = orb.SelectedIndex == 1;
            settings.Save();
            if (!busy) ShowRate();
            if (RitualPrices() is { } p) overlay.SetPrices(p);
            FillGrid();
        };
        ritual.CheckedChanged += (_, _) => RitualChanged();
        ritualWait.ValueChanged += (_, _) => RitualChanged();
        ritualReroll.CheckedChanged += (_, _) => RitualChanged();
        ritualDefer.ValueChanged += (_, _) => RitualChanged();
        ritualKey.SelectedIndexChanged += (_, _) => RitualChanged();
        rares.SelectedIndexChanged += (_, _) => SaveSettings();
        startup.CheckedChanged += (_, _) => SetStartup();
        search.TextChanged += (_, _) => FillGrid();
        tabs.SelectedIndexChanged += (_, _) => { MoveGrid(); FillGrid(); };
        update.Click += async (_, _) => await RunUpdate();
        editStyles.Click += async (_, _) => await EditStyles();
        timer.Tick += async (_, _) => await RunUpdate();
        timer.Interval = settings.IntervalMinutes * 60_000;
        timer.Start();
        ShowRareHelp();
        ShowEditedCount();
        loading = false;

        // Runs even when the window never opens (started in the tray).
        _ = Handle;
        ApplyRitual();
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
        settings.Highlight = (HighlightStyle)look.SelectedIndex;
        settings.IntervalMinutes = (int)interval.Value;
        timer.Interval = settings.IntervalMinutes * 60_000;
        settings.Save();
        status.Text = "Settings saved. Press Update now to apply them.";
    }

    void RitualChanged()
    {
        // Only affects the overlay, so it applies at once and needs no update.
        settings.RitualOverlay = ritual.Checked;
        settings.RitualRescanOnReroll = ritualReroll.Checked;
        settings.RitualRerollWait = (double)ritualWait.Value;
        settings.RitualDefer = (double)ritualDefer.Value;
        settings.RitualKey = (int)(Keys)ritualKey.SelectedItem!;
        settings.Save();
        if (RitualPrices() is { } p) overlay.SetPrices(p);
        ApplyRitual();
        if (ritual.Checked && !busy) _ = PrepareRitual();
    }

    void ApplyRitual()
    {
        ritualDefer.Enabled = ritualKey.Enabled = ritualReroll.Enabled = ritualWait.Enabled = ritual.Checked;
        if (!ritual.Checked) { overlay.Stop(); return; }
        overlay.Start(GameFolder.RitualKeys(), settings.RitualKey, settings.RitualDelay, settings.RitualRescanOnReroll, (int)(settings.RitualRerollWait * 1000));
    }

    RitualPrices? RitualPrices()
    {
        if (last is null) return null;
        var (unit, rate) = last.Unit(settings.ShowChaos);
        return new(last.DivinePrice, unit, rate, settings.RitualDefer, settings.MinListings);
    }

    bool preparing;

    /// <summary>Gets the pictures the overlay compares with. The first time downloads them all, about 10 MB.</summary>
    async Task PrepareRitual()
    {
        if (preparing || last is not { } prices) return;
        preparing = true;
        try
        {
            var icons = await new IconStore(client).Get(prices.Items, new Progress<string>(t => { if (preparing && !busy) status.Text = t; }));
            var scanner = await Task.Run(() => new RitualScanner(icons.Select(ReadIcon).OfType<ItemIcon>().ToList()));
            overlay.SetPrices(scanner, RitualPrices()!);
            preparing = false;
            if (busy) return;
            ShowRate();
            var keys = GameFolder.RitualKeys().Append(settings.RitualKey).Select(k => ((Keys)k).ToString());
            status.Text += $"\nRitual overlay ready. Reads the screen once per {string.Join(" or ", settings.RitualRescanOnReroll ? keys.Append("reroll click") : keys)}.";
        }
        catch (Exception e)
        {
            Log.Add("Ritual overlay: " + e.Message);
            status.Text = "The Ritual overlay is not ready. " + e.Message;
        }
        finally { preparing = false; }
    }

    static ItemIcon? ReadIcon((PricedItem Item, string File) x)
    {
        try
        {
            using var b = new Bitmap(x.File);
            var (w, h) = IconStore.Cells(x.Item.IconUrl!);
            return new(x.Item, w, h, RitualOverlay.ToPixels(b));
        }
        catch (ArgumentException)
        {
            // Not a picture. Removing it makes the next update fetch it again.
            File.Delete(x.File);
            return null;
        }
    }

    void ShowEditedCount()
    {
        var n = settings.Styles.Count(p => p.Value is { IsValid: true });
        editedCount.Text = n == 0 ? "" : n == 1 ? "1 label edited" : $"{n} labels edited";
    }

    async Task EditStyles()
    {
        editStyles.Enabled = false;
        try
        {
            var style = Highlights.Create(settings.Highlight, await new Updater(client).BaseFilter(settings));
            using var editor = new StyleEditor(settings, style);
            if (editor.ShowDialog(this) != DialogResult.OK) return;
            settings.Styles = editor.Result;
            settings.Save();
            ShowEditedCount();
        }
        catch (Exception e)
        {
            Log.Add("Could not edit styles: " + e.Message);
            status.Text = "Could not edit styles. " + e.Message;
            return;
        }
        finally { editStyles.Enabled = true; }
        // An update already running may have read the old styles.
        while (busy) await Task.Delay(200);
        await RunUpdate();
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
            checkedAt = DateTime.Now;
            ShowRate();
            SetTabs(Categories.Tabs(last.Items));
            FillGrid();
            if (settings.RitualOverlay) _ = PrepareRitual();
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

    void SetTabs(List<string> names)
    {
        if (names.SequenceEqual(tabs.TabPages.Cast<TabPage>().Select(p => p.Text))) return;
        var current = tabs.SelectedTab?.Text;
        // The one grid moves between pages, so take it out before the old pages go.
        grid.Parent = null;
        empty.Parent = null;
        tabs.TabPages.Clear();
        foreach (var n in names) tabs.TabPages.Add(new TabPage(n) { UseVisualStyleBackColor = true });
        tabs.SelectedIndex = Math.Max(0, names.IndexOf(current ?? ""));
        MoveGrid();
    }

    void MoveGrid()
    {
        if (tabs.SelectedTab is not { } page) return;
        page.Controls.Add(grid);
        page.Controls.Add(empty);
        search.PlaceholderText = page.Text == Categories.All ? "Search all items" : $"Search {page.Text}";
    }

    void ShowRate()
    {
        if (last is null) return;
        var (name, rate) = last.Unit(settings.ShowChaos);
        status.Text = $"{last.League}, 1 Divine = {last.DivinePrice / rate:N0} {name}. Checked {checkedAt:HH:mm}." +
            (settings.ShowChaos && name != "Chaos" ? " No Chaos Orb price yet." : "");
    }

    void FillGrid()
    {
        if (last is null || tabs.SelectedTab is null) return;
        var tab = tabs.SelectedTab.Text;
        var q = search.Text.Trim();
        var found = last.Items.Where(i => i.Price > 0 && (q == "" ||
            i.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || i.BaseType.Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        var shown = tab == Categories.All ? found : found.Where(i => Categories.Tab(i.Category) == tab).ToList();

        var (orbName, rate) = last.Unit(settings.ShowChaos);
        grid.Columns["Orb"].HeaderText = orbName;
        // A Chaos Orb is worth many Exalted, so cheap items need the extra digit.
        grid.Columns["Orb"].DefaultCellStyle.Format = orbName == "Chaos" ? "N2" : "N1";

        var rows = shown.OrderByDescending(i => i.Price).Select(i =>
        {
            var row = new DataGridViewRow();
            row.CreateCells(grid, i.Name, i.IsUnique ? i.BaseType : "", Categories.Label(i.Category), i.Price / last.DivinePrice, i.Price / rate, i.Listings);
            return row;
        }).ToArray();
        grid.Rows.Clear();
        grid.Columns["Base"].Visible = shown.Count == 0 || shown.Any(i => i.IsUnique);
        grid.Rows.AddRange(rows);
        if (rows.Length > 0) grid.FirstDisplayedScrollingRowIndex = 0;
        grid.ClearSelection();

        empty.Visible = rows.Length == 0;
        empty.Text = q == "" ? "No prices here yet."
            : found.Count == 0 ? $"Nothing matches \"{q}\"."
            : $"Nothing here matches \"{q}\", but other tabs do: {string.Join(", ", found.Select(i => Categories.Tab(i.Category)).Distinct())}.";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { overlay.Dispose(); tray.Dispose(); timer.Dispose(); }
        base.Dispose(disposing);
    }
}
