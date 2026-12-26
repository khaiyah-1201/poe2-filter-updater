namespace Poe2Multitool;

/// <summary>Edits the rules of the filter the user builds on: what shows, how it looks, and which items are in which tier.</summary>
sealed class RuleEditor : Panel
{
    readonly Settings settings;
    readonly Func<Task<(string Filter, HashSet<string> Known)>> load;
    readonly Action<string> say;
    readonly Func<string, bool> highlighted;

    readonly DarkCombo sections = new() { AccessibleName = "Section", Dock = DockStyle.Fill };
    readonly TextBox search = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Search items and rules", AccessibleName = "Search items and rules" };
    readonly Toggle editedOnly = new() { Text = "Edited only", Anchor = AnchorStyles.Left };
    readonly RuleList list = new() { Dock = DockStyle.Fill, AccessibleName = "Rules" };
    readonly Panel detail = new() { Dock = DockStyle.Fill, AutoScroll = true, Visible = false };
    readonly Label message = new() { Dock = DockStyle.Top, AutoSize = false, Height = Theme.Px(48), ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleLeft, Visible = false };

    readonly Label title = new() { AutoSize = true, Font = new Font("Segoe UI Semibold", 11f), Margin = new Padding(0) };
    readonly Label conditions = new() { AutoSize = true, ForeColor = Theme.Dim, Font = Theme.Small, Margin = new Padding(0, Theme.Px(4), 0, Theme.Px(8)) };
    readonly Label market = new() { AutoSize = true, MaximumSize = new Size(Theme.Px(430), 0), ForeColor = Theme.Accent, Font = Theme.Small, Margin = new Padding(0, Theme.Px(4), 0, Theme.Px(4)) };
    readonly DarkCombo state = new() { Width = Theme.Px(250), AccessibleName = "What this rule does" };
    readonly LookPanel look = new(optional: true);
    readonly TableLayoutPanel numbers = new() { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
    readonly TableLayoutPanel itemPanel = new() { AutoSize = true, ColumnCount = 1, Margin = new Padding(0, Theme.Px(10), 0, 0) };
    readonly Label itemCount = new() { AutoSize = true, Margin = new Padding(0, 0, 0, Theme.Px(4)) };
    readonly ListBox items = new()
    {
        Width = Theme.Px(330), Height = Theme.Px(170), BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.None,
        SelectionMode = SelectionMode.MultiExtended, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Theme.Px(20), AccessibleName = "Items in this rule", Margin = Padding.Empty
    };
    readonly DarkButton move = new() { Text = "Move to..." }, remove = new() { Text = "Remove" }, add = new() { Text = "Add" };
    readonly TextBox newItem = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Item name", AccessibleName = "Item to add" };
    readonly DarkButton reset = new() { Text = "Reset this rule", Margin = new Padding(0, Theme.Px(14), 0, Theme.Px(12)) };
    readonly DarkButton resetAll = new() { Text = "Reset all", Anchor = AnchorStyles.Right };

    const string All = "All sections";
    List<FilterRule> rules = new();
    HashSet<string> known = new();
    string loadedFor = "";
    bool filling;

    public RuleEditor(Settings settings, Func<Task<(string, HashSet<string>)>> load, Action<string> say, Func<string, bool> highlighted)
    {
        (this.settings, this.load, this.say, this.highlighted) = (settings, load, say, highlighted);
        Padding = new Padding(0, Theme.Px(4), 0, Theme.Px(8));

        var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = Theme.Px(44), ColumnCount = 4, RowCount = 1 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 3; i++) top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        sections.Margin = new Padding(0, Theme.Px(3), Theme.Px(8), 0);
        top.Controls.Add(sections);
        top.Controls.Add(new Field(search, 190) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, Theme.Px(12), 0) });
        top.Controls.Add(editedOnly);
        resetAll.Margin = new Padding(Theme.Px(12), 0, 0, 0);
        top.Controls.Add(resetAll);

        var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(Theme.Px(16), Theme.Px(4), 0, 0) };
        form.Controls.Add(title);
        form.Controls.Add(conditions);
        form.Controls.Add(state);
        form.Controls.Add(market);
        form.Controls.Add(numbers);
        form.Controls.Add(look);
        itemPanel.Controls.Add(itemCount);
        itemPanel.Controls.Add(items);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(4), 0, 0) };
        foreach (var b in new[] { move, remove }) { b.Margin = new Padding(0, 0, Theme.Px(6), 0); actions.Controls.Add(b); }
        itemPanel.Controls.Add(actions);
        var adding = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(6), 0, 0) };
        adding.Controls.Add(new Field(newItem, 260) { Margin = new Padding(0, 0, Theme.Px(6), 0) });
        add.Margin = Padding.Empty;
        adding.Controls.Add(add);
        itemPanel.Controls.Add(adding);
        form.Controls.Add(itemPanel);
        form.Controls.Add(reset);
        detail.Controls.Add(form);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Theme.Px(480)));
        list.Margin = detail.Margin = Padding.Empty;
        body.Controls.Add(list, 0, 0);
        body.Controls.Add(detail, 1, 0);
        Controls.Add(body);
        Controls.Add(message);
        Controls.Add(top);
        foreach (var c in new Control[] { list, detail, items }) Theme.DarkScroll(c);

        list.Now = Now;
        list.IsEdited = r => settings.Rules.ContainsKey(r.Key);
        list.SelectedIndexChanged += (_, _) => { if (!filling) Fill(); };
        sections.SelectedIndexChanged += (_, _) => { if (!filling) ShowRules(); };
        search.TextChanged += (_, _) => ShowRules();
        editedOnly.CheckedChanged += (_, _) => ShowRules();
        state.SelectedIndexChanged += (_, _) =>
        {
            if (!filling && Current is { } r) Change(r, e => e.State = ((StateChoice)state.SelectedItem!).State);
        };
        look.Changed += () => { if (Current is { } r) Change(r, e => e.Look = look.Value, refill: false); };
        items.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var on = (e.State & DrawItemState.Selected) != 0;
            using var ground = new SolidBrush(on ? Theme.Line : Theme.Surface);
            e.Graphics.FillRectangle(ground, e.Bounds);
            var place = Rectangle.Inflate(e.Bounds, -Theme.Px(6), 0);
            TextRenderer.DrawText(e.Graphics, (string)items.Items[e.Index], items.Font, place, on ? Theme.Accent : Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };
        items.SelectedIndexChanged += (_, _) => ShowActions();
        remove.Click += (_, _) => { if (Current is { } r) Items(i => FilterEditor.RemoveItem(settings.Rules, r, i)); };
        move.Click += (_, _) => ShowMoves();
        add.Click += (_, _) => AddTyped();
        newItem.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddTyped(); } };
        newItem.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
        newItem.AutoCompleteSource = AutoCompleteSource.CustomSource;
        reset.Click += (_, _) =>
        {
            if (Current is not { } r) return;
            settings.Rules.Remove(r.Key);
            Saved();
            Fill();
        };
        resetAll.Click += (_, _) =>
        {
            if (MessageBox.Show(FindForm(), $"Undo your changes to {settings.Rules.Count} rules? This cannot be undone.", "Reset all rules", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
            settings.Rules.Clear();
            Saved();
            ShowRules();
        };
    }

    sealed record StateChoice(RuleState State, string Text) { public override string ToString() => Text; }

    FilterRule? Current => list.SelectedItem as FilterRule;
    FilterRule Now(FilterRule r) => FilterEditor.With(r, settings.Rules.TryGetValue(r.Key, out var e) ? e : null);

    /// <summary>Reads the filter again when another one, or another strictness, was chosen since.</summary>
    public async Task Open()
    {
        var wanted = $"{settings.BaseFilter}|{settings.RareStrictness}|{(File.Exists(settings.BaseFilter) ? File.GetLastWriteTimeUtc(settings.BaseFilter).Ticks : 0)}";
        if (wanted == loadedFor) return;
        try
        {
            var (filter, names) = await load();
            rules = await Task.Run(() => FilterEditor.Read(filter));
            known = names;
            loadedFor = wanted;
        }
        catch (Exception e)
        {
            Log.Add("Could not open the filter editor: " + e.Message);
            rules = new();
            Tell("Could not read the filter. " + e.Message);
            return;
        }
        var source = new AutoCompleteStringCollection();
        source.AddRange(known.ToArray());
        newItem.AutoCompleteCustomSource = source;
        filling = true;
        var before = sections.SelectedItem as string;
        sections.Items.Clear();
        sections.Items.Add(All);
        foreach (var s in rules.Select(r => r.Section).Distinct()) sections.Items.Add(s);
        sections.SelectedItem = before is not null && sections.Items.Contains(before) ? before
            : rules.FirstOrDefault(r => r.Key.StartsWith("currency "))?.Section ?? All;
        filling = false;
        ShowRules();
    }

    void Tell(string? text)
    {
        message.Text = text ?? "";
        message.Visible = text is not null;
    }

    void ShowRules()
    {
        var q = search.Text.Trim();
        var section = sections.SelectedItem as string;
        // A search looks everywhere, or an item in another section would seem to be missing.
        var shown = rules.Where(r => !editedOnly.Checked || settings.Rules.ContainsKey(r.Key))
            .Where(r => q != "" || editedOnly.Checked || section == All || r.Section == section)
            .Where(r => q == "" || r.Title.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Section.Contains(q, StringComparison.OrdinalIgnoreCase)
                || Now(r).Items?.Any(i => i.Contains(q, StringComparison.OrdinalIgnoreCase)) == true).ToArray();
        var before = Current;
        filling = true;
        list.Find = q;
        list.BeginUpdate();
        list.Items.Clear();
        list.Items.AddRange(shown);
        list.EndUpdate();
        list.SelectedIndex = shown.Length == 0 ? -1 : Math.Max(0, Array.IndexOf(shown, before));
        filling = false;
        sections.Enabled = q == "" && !editedOnly.Checked;
        var lost = settings.Rules.Keys.Except(rules.Select(r => r.Key)).Count();
        Tell(rules.Count == 0 ? "This filter has no rules that can be edited here. Choose one made by NeverSink or FilterBlade."
            : shown.Length == 0 ? editedOnly.Checked && q == "" ? "You have not edited any rules yet." : $"Nothing matches \"{q}\"."
            : lost > 0 && editedOnly.Checked ? $"{lost} of your edited rules are not in this filter, so those changes do nothing for now." : null);
        Fill();
    }

    void Fill()
    {
        resetAll.Enabled = settings.Rules.Count > 0;
        detail.Visible = Current is not null;
        if (Current is not { } was) return;
        var r = Now(was);
        filling = true;
        detail.SuspendLayout();
        title.Text = r.Title;
        conditions.MaximumSize = new Size(Theme.Px(430), 0);
        conditions.Text = string.Join("\n", r.Conditions.Select(Short).Prepend(r.Section).Concat(r.IsDecorator ? new[] { "Only adds its look. Later rules still apply." } : Array.Empty<string>()));

        state.Items.Clear();
        if (r.IsDecorator) state.Items.AddRange(new object[] { new StateChoice(was.State == RuleState.Off ? RuleState.Show : was.State, "On"), new StateChoice(RuleState.Off, "Off") });
        else state.Items.AddRange(new object[] { new StateChoice(RuleState.Show, "Show"), new StateChoice(RuleState.Hide, "Hide"), new StateChoice(RuleState.Off, "Off, later rules decide") });
        state.SelectedItem = state.Items.Cast<StateChoice>().First(c => c.State == r.State);
        state.Enabled = was.CanSwitchOn && r.Items is not { Count: 0 };
        if (!was.CanSwitchOn) conditions.Text += "\nSwitched off by the filter, with nothing left to match.";

        foreach (var c in numbers.Controls.Cast<Control>().ToList()) c.Dispose();
        foreach (var (name, value) in r.Numbers)
        {
            numbers.Controls.Add(new Label { Text = Readable(name), AutoSize = true, Anchor = AnchorStyles.Left });
            var box = new DarkNumber { Maximum = FilterEditor.MaxNumber, Value = Math.Clamp(value, 0, FilterEditor.MaxNumber), AccessibleName = Readable(name) };
            box.ValueChanged += (_, _) => Change(was, e => e.Numbers[name] = (int)box.Value, refill: false);
            numbers.Controls.Add(new Field(box, 90) { Margin = new Padding(Theme.Px(8), Theme.Px(2), 0, Theme.Px(2)) });
        }
        look.Value = r.Look;

        itemPanel.Visible = r.Items is not null;
        if (r.Items is not null)
        {
            var top = items.TopIndex;
            items.BeginUpdate();
            items.Items.Clear();
            items.Items.AddRange(r.Items.OrderBy(i => i, StringComparer.Ordinal).ToArray<object>());
            items.EndUpdate();
            if (items.Items.Count > 0) items.TopIndex = Math.Min(top, items.Items.Count - 1);
            itemCount.Text = r.Items.Count == 0 ? "No items, so the rule is off" : $"{r.Items.Count} item{(r.Items.Count == 1 ? "" : "s")}";
        }
        reset.Enabled = settings.Rules.ContainsKey(was.Key);
        detail.ResumeLayout(true);
        filling = false;
        ShowMarket();
        ShowActions();
    }

    /// <summary>Says who decides for this rule's items, since price highlights come before the filter.</summary>
    void ShowMarket()
    {
        if (Current is not { } was) return;
        var r = Now(was);
        var e = settings.Rules.GetValueOrDefault(was.Key);
        var count = r.State == RuleState.Off || r.IsDecorator ? 0
            : r.Items?.Count(i => !(e?.Add.Contains(i) ?? false) && highlighted(Rule.MakeId(i, r.IsUnique, null))) ?? 0;
        market.Text = FilterEditor.Wins(r, e) && r.Items is not null ? "You edited this rule, so its items follow it and not their price."
            : count > 0 ? $"{count} of these items are highlighted by price instead. Edit this rule to make them follow it." : "";
        market.Visible = market.Text != "";
    }

    static string Short(string condition) => condition.Replace(" ==", "").Replace("\"", "");

    static string Readable(string condition)
    {
        var parts = condition.Split(' ');
        var name = parts[0] switch
        {
            "StackSize" => "Stack size", "ItemLevel" => "Item level", "AreaLevel" => "Area level", "UnidentifiedItemTier" => "Unidentified tier",
            "WaystoneTier" => "Waystone tier", "GemLevel" => "Gem level", _ => parts[0]
        };
        return name + (parts.Length == 1 ? "" : parts[1] switch { ">=" => " from", "<=" => " up to", "<" => " below", ">" => " above", _ => "" });
    }

    void ShowActions()
    {
        remove.Enabled = items.SelectedItems.Count > 0;
        move.Enabled = remove.Enabled && Current is { } r && FilterEditor.Siblings(rules, r).Count > 0;
    }

    void Change(FilterRule r, Action<RuleEdit> change, bool refill = true)
    {
        if (filling) return;
        FilterEditor.Change(settings.Rules, r, change);
        Saved();
        if (refill) Fill();
        else
        {
            reset.Enabled = settings.Rules.ContainsKey(r.Key);
            ShowMarket();
        }
    }

    void Saved()
    {
        settings.Save();
        resetAll.Enabled = settings.Rules.Count > 0;
        list.Invalidate();
        say("Your changes are saved. Press Update now to write them to the filter.");
    }

    void Items(Action<string> change)
    {
        foreach (var i in items.SelectedItems.Cast<string>().ToList()) change(i);
        Saved();
        Fill();
    }

    void ShowMoves()
    {
        if (Current is not { } from) return;
        var menu = new ContextMenuStrip { Renderer = Theme.Menu, ForeColor = Theme.Text, ShowImageMargin = false };
        foreach (var to in FilterEditor.Siblings(rules, from))
        {
            var state = Now(to).State;
            menu.Items.Add(to.Title + (state == RuleState.Show ? "" : state == RuleState.Hide ? " (hidden)" : " (off)"), null, (_, _) => Items(i =>
            {
                FilterEditor.RemoveItem(settings.Rules, from, i);
                FilterEditor.AddItem(settings.Rules, rules, to, i);
            }));
        }
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(move, new Point(0, move.Height));
    }

    void AddTyped()
    {
        if (Current is not { } r || newItem.Text.Trim() is not { Length: > 0 } typed) return;
        // One name the game does not know makes it reject the whole filter.
        var name = known.FirstOrDefault(k => string.Equals(k, typed, StringComparison.OrdinalIgnoreCase));
        if (name is null) { say($"The game has no item called \"{typed}\"."); return; }
        FilterEditor.AddItem(settings.Rules, rules, r, name);
        newItem.Clear();
        Saved();
        Fill();
        items.SelectedItem = name;
    }
}

/// <summary>Rules drawn as the labels they make.</summary>
sealed class RuleList : ListBox
{
    public Func<FilterRule, FilterRule> Now = r => r;
    public Func<FilterRule, bool> IsEdited = _ => false;
    /// <summary>What was searched for, so the matching items are the ones listed.</summary>
    public string Find = "";

    public RuleList()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BackColor = LabelArt.Ground;
        BorderStyle = BorderStyle.None;
        IntegralHeight = false;
        ItemHeight = Math.Min(255, Theme.Px(64));
        Resize += (_, _) => Invalidate();
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count) return;
        var was = (FilterRule)Items[e.Index];
        var r = Now(was);
        var b = e.Bounds;
        using (var ground = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.Hover : LabelArt.Ground)) e.Graphics.FillRectangle(ground, b);
        int info = Theme.Px(70), pad = Theme.Px(8), line = Theme.Small.Height + Theme.Px(6);
        LabelArt.Draw(e.Graphics, new Rectangle(b.X, b.Y, b.Width - info, b.Height - line), r.Look, r.Title, 0.28f, centred: false);
        if (r.State != RuleState.Show)
        {
            // Faded, since nothing with this look will drop.
            using var veil = new SolidBrush(Color.FromArgb(150, LabelArt.Ground));
            e.Graphics.FillRectangle(veil, b.X, b.Y, b.Width - info, b.Height - line);
        }
        var about = r.Items is { } items
            ? string.Join(", ", Find == "" ? items.Take(12) : items.OrderByDescending(i => i.Contains(Find, StringComparison.OrdinalIgnoreCase)).Take(12))
            : string.Join(", ", r.Conditions.Select(c => c.Replace(" ==", "").Replace("\"", "")));
        TextRenderer.DrawText(e.Graphics, about, Theme.Small, new Rectangle(b.X + pad, b.Bottom - line, b.Width - pad * 2, line - Theme.Px(2)), Theme.Dim,
            TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        var status = r.State switch { RuleState.Show => "", RuleState.Hide => "Hidden", _ => "Off" };
        var place = new Rectangle(b.Right - info, b.Y, info - pad, b.Height - line);
        if (IsEdited(was)) TextRenderer.DrawText(e.Graphics, status == "" ? "Edited" : status + "\nEdited", Theme.Small, place, Theme.Accent, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        else TextRenderer.DrawText(e.Graphics, status, Theme.Small, place, Theme.Dim, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        using var edge = new Pen(Theme.Surface);
        e.Graphics.DrawLine(edge, b.X, b.Bottom - 1, b.Right, b.Bottom - 1);
    }
}
