namespace Poe2Multitool;

/// <summary>Edits the rules of the filter the user builds on: what shows, how it looks, and which items are in which tier.</summary>
sealed class RuleEditor : Panel
{
    readonly Settings settings;
    readonly Func<Task<(string Filter, Dictionary<string, string> Items)>> load;
    readonly TextBox search = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Search items and rules", AccessibleName = "Search items and rules" };
    readonly Toggle advanced = new() { Text = "Advanced", Anchor = AnchorStyles.Left };
    readonly DarkButton resetAll = new() { Text = "Reset all", Anchor = AnchorStyles.Right };
    readonly Label message = new() { Dock = DockStyle.Top, Height = Theme.Px(40), ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleLeft, Visible = false };
    readonly RuleBoard board;
    readonly CategoryList pages;
    readonly ItemArt art;
    string loadedFor = "";

    /// <param name="last">The latest prices, to sort items by.</param>
    public RuleEditor(Settings settings, IconStore icons, Func<Task<(string, Dictionary<string, string>)>> load, Action<string> say, Func<UpdateResult?> last)
    {
        (this.settings, this.load) = (settings, load);
        art = new ItemArt(icons);
        board = new RuleBoard(settings, art, last) { Dock = DockStyle.Fill };
        pages = new CategoryList(art) { Dock = DockStyle.Left, Width = Theme.Px(206) };
        Padding = new Padding(0, Theme.Px(4), 0, Theme.Px(8));

        var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = Theme.Px(44), ColumnCount = 4, RowCount = 1 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.Controls.Add(new Field(search, 300) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, Theme.Px(14), 0) });
        top.Controls.Add(advanced);
        resetAll.Margin = Padding.Empty;
        top.Controls.Add(resetAll, 3, 0);
        Controls.Add(board);
        Controls.Add(pages);
        Controls.Add(message);
        Controls.Add(top);

        search.TextChanged += (_, _) => Find();
        advanced.CheckedChanged += (_, _) => { board.Advanced = advanced.Checked; ShowState(); };
        pages.Chosen += name =>
        {
            board.Selected = name;
            search.Text = "";
            ShowState();
        };
        board.Changed += () =>
        {
            settings.Save();
            ShowState();
            say("Your changes are saved. Press Update now to write them to the filter.");
        };
        resetAll.Click += (_, _) =>
        {
            var own = settings.OwnRules.Count == 0 ? "" : $", and delete the {settings.OwnRules.Count} you added";
            if (MessageBox.Show(FindForm(), $"Undo all your changes to the filter's rules and the tiers you chose for items{own}? This cannot be undone.", "Reset all rules", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK) board.ResetAll();
        };
        ShowState();
    }

    /// <summary>Reads the filter again when another one, or another strictness, was chosen since.</summary>
    public async Task Open()
    {
        var wanted = $"{settings.BaseFilter}|{settings.RareStrictness}|{(File.Exists(settings.BaseFilter) ? File.GetLastWriteTimeUtc(settings.BaseFilter).Ticks : 0)}";
        if (wanted == loadedFor) return;
        try
        {
            var (filter, items) = await load();
            art.Addresses = items;
            board.Rules = await Task.Run(() => FilterEditor.Read(filter));
            loadedFor = wanted;
            Find();
        }
        catch (Exception e)
        {
            Log.Add("Could not open the filter editor: " + e.Message);
            Tell("Could not read the filter. " + e.Message);
        }
    }

    /// <summary>Shows new prices, or tiers chosen elsewhere.</summary>
    public void PricesChanged()
    {
        board.Refill();
        ShowState();
    }

    void Find()
    {
        board.Find(search.Text.Trim());
        ShowState();
    }

    void ShowState()
    {
        var shown = board.Pages();
        // Leaving Advanced can take away the category that was open.
        if (shown.Count > 0 && shown.All(p => p.Category.Name != board.Selected)) board.Selected = shown[0].Category.Name;
        pages.Show(shown, search.Text.Trim() == "" ? board.Selected : "");
        resetAll.Enabled = settings.Rules.Count > 0 || settings.OwnRules.Count > 0 || settings.ItemTiers.Count > 0;
        var lost = board.Rules.Count == 0 ? 0 : settings.Rules.Keys.Count(k => !k.StartsWith(FilterEditor.Own + " ") && board.Rules.All(r => r.Key != k));
        Tell(loadedFor == "" ? null
            : board.Rules.Count == 0 ? "This filter has no rules that can be edited here. Choose one made by NeverSink or FilterBlade."
            : board.IsEmpty ? $"Nothing matches \"{search.Text.Trim()}\"."
            : lost > 0 ? $"{lost} of your edited rules are not in this filter, so those changes do nothing for now." : null);
    }

    void Tell(string? text)
    {
        message.Text = text ?? "";
        message.Visible = text is not null;
    }
}

/// <summary>The categories beside the rules.</summary>
sealed class CategoryList : ScrollableControl
{
    readonly ItemArt art;
    List<(FilterCategory Category, int Changes)> pages = new();
    string selected = "";
    int hot = -1;

    public event Action<string>? Chosen;

    public CategoryList(ItemArt art)
    {
        this.art = art;
        DoubleBuffered = true;
        AutoScroll = true;
        TabStop = true;
        AccessibleName = "Categories";
        BackColor = Theme.Back;
        SetStyle(ControlStyles.Selectable, true);
        Theme.DarkScroll(this);
        art.Arrived += Invalidate;
    }

    static int Tall => Theme.Px(36);

    public void Show(List<(FilterCategory, int)> pages, string selected)
    {
        (this.pages, this.selected) = (pages, selected);
        AutoScrollMinSize = new Size(0, pages.Count * Tall);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        for (var i = 0; i < pages.Count; i++)
        {
            var (c, changes) = pages[i];
            var r = new Rectangle(0, i * Tall + AutoScrollPosition.Y, ClientSize.Width - Theme.Px(14), Tall - Theme.Px(2));
            var on = c.Name == selected;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (on || i == hot)
            {
                using var path = Theme.Round(r, Theme.Px(6));
                using var fill = new SolidBrush(on ? Theme.Surface : Theme.Hover);
                g.FillPath(fill, path);
            }
            art.Draw(g, c.Picture, new(r.X + Theme.Px(7), r.Y + (r.Height - Theme.Px(24)) / 2, Theme.Px(24), Theme.Px(24)), on || i == hot ? 1 : 0.7f);
            TextRenderer.DrawText(g, c.Name, Theme.Body, new Rectangle(r.X + Theme.Px(38), r.Y, r.Width - Theme.Px(52), r.Height), on ? Theme.Accent : i == hot ? Theme.Text : Theme.Dim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if (changes == 0) continue;
            using var dot = new SolidBrush(Theme.Accent);
            g.FillEllipse(dot, r.Right - Theme.Px(13), r.Y + r.Height / 2f - Theme.Px(3), Theme.Px(6), Theme.Px(6));
        }
    }

    int At(Point p) => (p.Y - AutoScrollPosition.Y) / Tall is var i && i >= 0 && i < pages.Count && p.Y >= 0 ? i : -1;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (hot == At(e.Location)) return;
        hot = At(e.Location);
        Cursor = hot < 0 ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        if (At(e.Location) is var i && i >= 0) Chosen?.Invoke(pages[i].Category.Name);
    }

    protected override bool IsInputKey(Keys key) => key is Keys.Up or Keys.Down || base.IsInputKey(key);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var next = pages.FindIndex(p => p.Category.Name == selected) + (e.KeyCode == Keys.Down ? 1 : e.KeyCode == Keys.Up ? -1 : 0);
        if (e.KeyCode is Keys.Down or Keys.Up && next >= 0 && next < pages.Count) Chosen?.Invoke(pages[next].Category.Name);
    }
}
