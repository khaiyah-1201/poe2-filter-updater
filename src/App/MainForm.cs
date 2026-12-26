using System.Diagnostics;
using Microsoft.Win32;

namespace Poe2Multitool;

sealed class MainForm : Form
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string AppName = "POE2-Multitool";
    const string AutoLeague = "Current league (automatic)";
    const string RaresFromFilter = "Same as my filter";

    readonly Settings settings = Settings.Load();
    readonly PriceClient client = new();
    readonly DarkCombo league = new(), baseFilter = new(), rares = new(), look = new();
    readonly DarkNumber interval = new() { Minimum = 30, Maximum = 1440, Increment = 30 };
    readonly DarkButton editStyles = new() { Text = "Edit styles..." };
    readonly Toggle startup = new();
    readonly Label rareHelp = new(), editedCount = new();

    readonly Toggle ritual = new(), ritualReroll = new();
    readonly DarkNumber ritualDefer = new() { Minimum = 0.01m, Maximum = 1000, DecimalPlaces = 2, Increment = 0.25m };
    readonly DarkCombo ritualKey = new();
    readonly DarkNumber ritualWait = new() { Minimum = 0.3m, Maximum = 5, DecimalPlaces = 1, Increment = 0.1m };
    readonly RitualOverlay overlay = new();

    readonly DarkCombo orb = new() { AccessibleName = "Show prices in" };
    readonly TextBox search = new() { BorderStyle = BorderStyle.None, AccessibleName = "Search items" };
    readonly FlowLayoutPanel tabs = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(0, Theme.Px(8), 0, Theme.Px(8)) };
    readonly Label empty = new() { Dock = DockStyle.Top, Height = Theme.Px(44), ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleLeft, Visible = false };
    readonly DarkGrid grid = new() { Dock = DockStyle.Fill };

    readonly DarkButton update = new() { Text = "Update now", Main = true, AutoSize = false, Dock = DockStyle.Bottom, Height = Theme.Px(36) };
    readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, Text = "Starting..." };
    readonly Panel sidebar = new() { Dock = DockStyle.Left, Width = Theme.Px(200), BackColor = Theme.Side, Padding = new Padding(Theme.Px(12), Theme.Px(20), Theme.Px(12), Theme.Px(16)) };
    readonly Panel content = new() { Dock = DockStyle.Fill, Padding = new Padding(Theme.Px(28), Theme.Px(20), Theme.Px(28), 0) };
    readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Text = "POE2-Multitool", Visible = true };
    readonly System.Windows.Forms.Timer timer = new();

    readonly RuleEditor editor;

    readonly bool startHidden;
    bool loading = true, busy, quitting;
    UpdateResult? last;
    DateTime checkedAt;

    public MainForm(bool startHidden)
    {
        this.startHidden = startHidden;
        editor = new RuleEditor(settings, new IconStore(client), async () =>
        {
            var u = new Updater(client);
            return (await u.LeveledFilter(settings), await u.KnownItems());
        }, text => { if (!busy) status.Text = text; },
            id => settings.ItemTiers.TryGetValue(id, out var c) ? c != Tiering.ByFilter : tiers.TryGetValue(id, out var t) && t < Tier.None,
            id => worth.GetValueOrDefault(id));
        Text = "POE2-Multitool";
        Theme.Apply(this);
        ClientSize = new Size(Theme.Px(1160), Theme.Px(740));
        MinimumSize = new Size(Theme.Px(1020), Theme.Px(600));
        StartPosition = FormStartPosition.CenterScreen;

        grid.Columns.Add("Name", "Item");
        grid.Columns.Add("Base", "Base type");
        grid.Columns.Add("Category", "Category");
        grid.Columns.Add("Divine", "Divine");
        grid.Columns.Add("Orb", "Exalted");
        grid.Columns.Add("Listings", "Supply");
        grid.Columns.Add("Tier", "Tier");
        grid.Columns["Tier"].FillWeight = 45;
        foreach (var c in new[] { "Divine", "Orb", "Listings" })
        {
            grid.Columns[c].FillWeight = 45;
            grid.Columns[c].DefaultCellStyle.Alignment = grid.Columns[c].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
        }
        grid.Columns["Divine"].DefaultCellStyle.Format = "N2";
        grid.Columns["Listings"].DefaultCellStyle.Format = "N0";
        grid.Columns["Category"].FillWeight = 60;

        SetTabs(Categories.Tabs(Array.Empty<PricedItem>()));

        var filterPage = FilterPage(Page("", "Highlights valuable drops on top of the filter you already use.",
            Row("League", "", league, 300),
            Row("Build on filter", "Everything without a price keeps this filter's look.", baseFilter, 300),
            Row("Rare strictness", rareHelp, rares, 300),
            Row("Highlight style", editedCount, look, 170, editStyles),
            Row("Update every", "Minutes between price checks while the app is running.", interval, 90),
            Row("Start with Windows", "Opens next to the clock when you sign in.", startup)));
        var ritualPage = Page("Ritual overlay", "Shows prices on the Ritual rewards and frames the ones worth deferring.",
            Row("Show what to defer", "Open the Ritual window with its key and the prices appear.", ritual),
            Row("Worth from", "Frame items from this many Divine Orbs.", ritualDefer, 90),
            Row("Rescan key", "Reads the window again, or for the first time if you opened it with the mouse.", ritualKey, 90),
            Row("Rescan when I click reroll", "Your click on the reroll button reads the new items.", ritualReroll),
            Row("Wait after reroll", "Seconds. Raise it if items are read before they have all appeared.", ritualWait, 90));
        var pricesPage = PricesPage();

        // Added from the inside out: what is docked last gets its edge first.
        Controls.Add(content);
        Controls.Add(Footer());
        Controls.Add(sidebar);
        sidebar.Controls.Add(update);
        AddPage("Prices", "\uE8FD", pricesPage, 2);
        AddPage("Ritual overlay", "\uE890", ritualPage, 1);
        AddPage("Filter", "\uE71C", filterPage, 0).Checked = true;

        var menu = new ContextMenuStrip { Renderer = Theme.Menu, ForeColor = Theme.Text };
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
            tiers = last.Rules.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.Min(r => r.Tier));
            worth = last.Items.GroupBy(Tiering.IdOf).ToDictionary(g => g.Key, g => g.Max(i => i.Price));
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

    string category = Categories.All;

    void SetTabs(List<string> names)
    {
        if (names.SequenceEqual(tabs.Controls.Cast<Control>().Select(c => c.Text))) return;
        if (!names.Contains(category)) category = Categories.All;
        tabs.SuspendLayout();
        foreach (var old in tabs.Controls.Cast<Control>().ToList()) old.Dispose();
        foreach (var n in names)
        {
            var tab = new Choice { Text = n, Checked = n == category, Margin = new Padding(0, 0, Theme.Px(2), Theme.Px(2)) };
            tab.CheckedChanged += (_, _) =>
            {
                if (!tab.Checked) return;
                category = n;
                ShowSearchHint();
                FillGrid();
            };
            tabs.Controls.Add(tab);
        }
        tabs.ResumeLayout();
        ShowSearchHint();
    }

    void ShowSearchHint() => search.PlaceholderText = category == Categories.All ? "Search all items" : $"Search {category}";

    // ----- layout -----

    Choice AddPage(string name, string glyph, Control page, int order)
    {
        page.Dock = DockStyle.Fill;
        page.Visible = false;
        content.Controls.Add(page);
        var button = new Choice { Text = name, Glyph = glyph, AutoSize = false, Dock = DockStyle.Top, Height = Theme.Px(40), TabIndex = order };
        button.CheckedChanged += (_, _) => page.Visible = button.Checked;
        sidebar.Controls.Add(button);
        return button;
    }

    static Label Heading(string text) => new() { Text = text, Font = Theme.Title, AutoSize = true, Margin = Padding.Empty };
    static Label Note(string text) => new() { Text = text, ForeColor = Theme.Dim, Font = Theme.Small, AutoSize = true, Margin = new Padding(Theme.Px(2), Theme.Px(2), 0, 0) };

    static Control Page(string title, string about, params Control[] rows)
    {
        var page = new Panel { AutoScroll = true };
        Theme.DarkScroll(page);
        var list = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (title != "") list.Controls.Add(Heading(title));
        var note = Note(about);
        note.Margin = new Padding(Theme.Px(2), Theme.Px(4), 0, Theme.Px(14));
        list.Controls.Add(note);
        list.Controls.AddRange(rows);
        page.Controls.Add(list);
        return page;
    }

    static Control Row(string label, string about, Control control, int width = 0, Control? extra = null) => Row(label, new Label { Text = about }, control, width, extra);

    /// <summary>A setting: its name and what it does on the left, the control on the right, a thin line below.</summary>
    static Control Row(string label, Label about, Control control, int width = 0, Control? extra = null)
    {
        about.ForeColor = Theme.Dim;
        about.Font = Theme.Small;
        about.AutoSize = true;
        about.Margin = new Padding(0, Theme.Px(2), Theme.Px(12), 0);
        // An empty line would still take up its height.
        about.Visible = about.Text != "";
        about.TextChanged += (_, _) => about.Visible = about.Text != "";
        control.AccessibleName = label;

        var words = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = Padding.Empty };
        words.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        words.Controls.Add(new Label { Text = label, AutoSize = true, Margin = Padding.Empty });
        words.Controls.Add(about);

        var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        if (extra is not null) right.Controls.Add(extra);
        if (control is DarkNumber) control = new Field(control, width);
        else if (width > 0) control.Width = Theme.Px(width);
        control.Margin = new Padding(Theme.Px(8), 0, 0, 0);
        if (extra is not null) extra.Margin = Padding.Empty;
        right.Controls.Add(control);

        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty, Padding = new Padding(Theme.Px(2), Theme.Px(12), Theme.Px(2), Theme.Px(12)), MinimumSize = new Size(0, Theme.Px(62)) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        row.Controls.Add(words, 0, 0);
        row.Controls.Add(right, 1, 0);
        row.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Surface);
            e.Graphics.DrawLine(pen, 0, row.Height - 1, row.Width, row.Height - 1);
        };
        row.Resize += (_, _) => row.Invalidate();
        return row;
    }

    Control FilterPage(Control options)
    {
        var page = new Panel();
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        var heading = Heading("Filter");
        heading.Margin = new Padding(0, 0, Theme.Px(20), 0);
        top.Controls.Add(heading);
        foreach (var (name, part) in new[] { ("Settings", options), ("Editor", editor) })
        {
            part.Dock = DockStyle.Fill;
            part.Visible = false;
            page.Controls.Add(part);
            var tab = new Choice { Text = name, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, Theme.Px(2), 0) };
            tab.CheckedChanged += (_, _) => { part.Visible = tab.Checked; OpenEditor(); };
            tab.Checked = part == options;
            top.Controls.Add(tab);
        }
        page.VisibleChanged += (_, _) => OpenEditor();
        page.Controls.Add(top);
        return page;
    }

    void OpenEditor() { if (editor.Visible) _ = editor.Open(); }

    Control PricesPage()
    {
        var page = new Panel { Padding = new Padding(0, 0, 0, Theme.Px(8)) };
        var top = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.Controls.Add(Heading("Prices"));
        var find = new Field(search, 220) { Anchor = AnchorStyles.Right, Margin = new Padding(0, 0, Theme.Px(8), 0) };
        top.Controls.Add(find);
        orb.Width = Theme.Px(130);
        orb.Anchor = AnchorStyles.Right;
        orb.Margin = Padding.Empty;
        top.Controls.Add(orb);
        page.Controls.Add(grid);
        page.Controls.Add(new Label { Dock = DockStyle.Bottom, Height = Theme.Px(24), ForeColor = Theme.Dim, Font = Theme.Small, TextAlign = ContentAlignment.BottomLeft, Text = "Right-click an item to choose its tier in your filter, or hide it." });
        grid.CellMouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0) return;
            grid.ClearSelection();
            grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0];
        };
        grid.ContextMenuStrip = TierMenu();
        page.Controls.Add(empty);
        page.Controls.Add(tabs);
        page.Controls.Add(top);
        return page;
    }

    ContextMenuStrip TierMenu()
    {
        var menu = new ContextMenuStrip { Renderer = Theme.Menu, ForeColor = Theme.Text };
        menu.Opening += (_, e) =>
        {
            menu.Items.Clear();
            if (grid.CurrentRow?.Tag is not PricedItem item) { e.Cancel = true; return; }
            // Opening is cancelled by default when the menu was empty before.
            e.Cancel = false;
            var id = Tiering.IdOf(item);
            var now = settings.ItemTiers.GetValueOrDefault(id);
            menu.Items.Add(new ToolStripMenuItem(item.IsUnique ? $"Every unique {item.BaseType}" : item.Name) { Enabled = false });
            menu.Items.Add(new ToolStripSeparator());
            void Add(string text, string? choice) => menu.Items.Add(new ToolStripMenuItem(text, null, (_, _) => ChooseTier(id, choice)) { Checked = now == choice });
            Add("Automatic, by price", null);
            foreach (var t in Highlights.Tiers) Add($"Always {t} tier", t.ToString());
            Add("Leave it to my filter", Tiering.ByFilter);
            Add("Hide", Tiering.Hide);
        };
        return menu;
    }

    void ChooseTier(string id, string? choice)
    {
        if (choice is null) settings.ItemTiers.Remove(id);
        else settings.ItemTiers[id] = choice;
        settings.Save();
        foreach (DataGridViewRow row in grid.Rows)
            if (row.Tag is PricedItem i && Tiering.IdOf(i) == id) ShowTier(row, i);
        if (!busy) status.Text = "Your changes are saved. Press Update now to write them to the filter.";
    }

    Dictionary<string, Tier> tiers = new();
    Dictionary<string, double> worth = new();

    void ShowTier(DataGridViewRow row, PricedItem item)
    {
        var id = Tiering.IdOf(item);
        var chosen = settings.ItemTiers.GetValueOrDefault(id);
        var cell = row.Cells[grid.Columns["Tier"].Index];
        cell.Value = chosen switch
        {
            null => tiers.TryGetValue(id, out var t) && t < Tier.None ? t.ToString() : "",
            Tiering.ByFilter => "My filter", Tiering.Hide => "Hidden", _ => chosen
        };
        cell.Style.ForeColor = cell.Style.SelectionForeColor = chosen is null ? Theme.Dim : Theme.Accent;
    }

    Control Footer()
    {
        var foot = new Panel { Dock = DockStyle.Bottom, Height = Theme.Px(76), Padding = new Padding(Theme.Px(28), Theme.Px(10), Theme.Px(28), Theme.Px(8)) };
        foot.Controls.Add(status);
        foot.Controls.Add(new Label
        {
            Dock = DockStyle.Bottom, Height = Theme.Px(18), AutoEllipsis = true, ForeColor = Theme.Dim, Font = Theme.Small,
            Text = "Prices from poe.ninja. This product isn't affiliated with or endorsed by Grinding Gear Games in any way."
        });
        return foot;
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
        if (last is null) return;
        var tab = category;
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
            var row = new DataGridViewRow { Height = Theme.Px(30) };
            row.CreateCells(grid, i.Name, i.IsUnique ? i.BaseType : "", Categories.Label(i.Category), i.Price / last.DivinePrice, i.Price / rate, i.Listings);
            row.Tag = i;
            ShowTier(row, i);
            return row;
        }).ToArray();
        grid.Rows.Clear();
        grid.Columns["Base"].Visible = shown.Count == 0 || shown.Any(i => i.IsUnique);
        grid.Rows.AddRange(rows);
        if (grid.DisplayedRowCount(true) > 0) grid.FirstDisplayedScrollingRowIndex = 0; // not while its page is hidden
        grid.ClearSelection();

        empty.Visible = rows.Length == 0;
        empty.Text = q == "" ? "No prices here yet."
            : found.Count == 0 ? $"Nothing matches \"{q}\"."
            : $"Nothing here matches \"{q}\", but other categories do: {string.Join(", ", found.Select(i => Categories.Tab(i.Category)).Distinct())}.";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { overlay.Dispose(); tray.Dispose(); timer.Dispose(); }
        base.Dispose(disposing);
    }
}
