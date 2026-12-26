namespace Poe2Multitool;

/// <summary>Edits how each value tier looks and sounds, drawing the labels as they change.</summary>
sealed class StyleEditor : Form
{
    sealed record Slot(Tier Tier, bool Unique)
    {
        public string Key => Highlights.Key(Tier, Unique);
    }

    readonly Settings settings;
    readonly Highlights original;
    readonly Dictionary<string, LabelStyle> edited;

    readonly ListBox list = new() { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, BackColor = LabelArt.Ground, BorderStyle = BorderStyle.None, IntegralHeight = false, AccessibleName = "Labels" };
    readonly Label title = new() { AutoSize = true, Margin = new Padding(3, 3, 3, 10) };
    readonly LookPanel look = new(optional: false);
    readonly DarkButton reset = new() { Text = "Reset this label" }, resetAll = new() { Text = "Reset all" };

    public StyleEditor(Settings settings, Highlights original)
    {
        this.settings = settings;
        this.original = original;
        edited = settings.Styles.Where(p => p.Value is { IsValid: true }).ToDictionary(p => p.Key, p => p.Value);

        Text = "Edit highlight styles";
        Theme.Apply(this);
        ClientSize = new Size(Theme.Px(900), Theme.Px(580));
        MinimumSize = new Size(Theme.Px(860), Theme.Px(560));
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;

        foreach (var t in Highlights.Tiers)
            foreach (var u in new[] { true, false }) list.Items.Add(new Slot(t, u));
        list.ItemHeight = Math.Min(255, Font.Height * 7 / 2);

        var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(14, 10, 10, 10), AutoScroll = true };
        form.Controls.Add(title);
        form.Controls.Add(look);
        var resets = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, Theme.Px(8), 0, 0) };
        resets.Controls.Add(reset);
        resets.Controls.Add(resetAll);
        form.Controls.Add(resets);
        form.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(Theme.Px(400), 0), ForeColor = Theme.Dim, Font = Theme.Small, Margin = new Padding(3, 12, 3, 3),
            Text = "The preview is close to the game, not exact. Sounds are the game's own numbered sounds and can only be heard there."
        });

        var save = new DarkButton { Text = "Save and update filter", Main = true, DialogResult = DialogResult.OK };
        var cancel = new DarkButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
        bottom.Controls.Add(cancel);
        bottom.Controls.Add(save);
        CancelButton = cancel;

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
        split.Controls.Add(list, 0, 0);
        split.Controls.Add(form, 1, 0);
        Controls.Add(split);
        Controls.Add(bottom);

        Theme.DarkScroll(list);
        list.DrawItem += DrawLabel;
        list.SelectedIndexChanged += (_, _) => Fill();
        list.Resize += (_, _) => list.Invalidate();
        look.Changed += Changed;
        reset.Click += (_, _) => { edited.Remove(Current.Key); Fill(); list.Invalidate(); };
        resetAll.Click += (_, _) => { edited.Clear(); Fill(); list.Invalidate(); };
        list.SelectedIndex = 0;
    }

    /// <summary>The labels that differ from the chosen highlight style.</summary>
    public Dictionary<string, LabelStyle> Result => new(edited);

    Slot Current => (Slot)list.SelectedItem!;
    LabelStyle StyleOf(Slot s) => edited.TryGetValue(s.Key, out var e) ? e : original.For(s.Tier, s.Unique);
    static RuleLook LookOf(LabelStyle s) => new(s.Font, s.Text, s.Border, s.Back, s.Sound, s.Effect, s.Icon);

    void Fill()
    {
        if (list.SelectedItem is null) return;
        title.Text = $"{Current.Tier} tier {(Current.Unique ? "uniques" : "items, gems and stacks")}, {settings.Floor(Current.Tier):0.##}+ Divine";
        look.Value = LookOf(StyleOf(Current));
        ShowState();
    }

    void Changed()
    {
        var v = look.Value;
        var s = new LabelStyle(v.Font!.Value, v.Text!, v.Border!, v.Back, v.Sound, v.Effect, v.Icon);
        if (s == original.For(Current.Tier, Current.Unique)) edited.Remove(Current.Key);
        else edited[Current.Key] = s;
        ShowState();
        list.Invalidate();
    }

    void ShowState()
    {
        reset.Enabled = edited.ContainsKey(Current.Key);
        resetAll.Enabled = edited.Count > 0;
    }

    void DrawLabel(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var slot = (Slot)list.Items[e.Index];
        var s = StyleOf(slot);
        using (var ground = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.Hover : LabelArt.Ground)) e.Graphics.FillRectangle(ground, e.Bounds);
        LabelArt.Draw(e.Graphics, e.Bounds, LookOf(s), $"{slot.Tier} tier {(slot.Unique ? "unique" : "item")}", 0.36f, centred: true);
        var info = (s.Sound is null ? "No sound" : $"Sound {s.Sound.Split(' ')[0]}") + (edited.ContainsKey(slot.Key) ? "\nEdited" : "");
        TextRenderer.DrawText(e.Graphics, info, Font, new Rectangle(e.Bounds.X, e.Bounds.Y, e.Bounds.Width - Font.Height / 2, e.Bounds.Height), Theme.Dim,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }
}
