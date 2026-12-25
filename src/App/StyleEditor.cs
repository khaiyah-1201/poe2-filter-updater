using System.Drawing.Drawing2D;

namespace Poe2FilterUpdater;

/// <summary>Edits how each value tier looks and sounds, drawing the labels as they change.</summary>
sealed class StyleEditor : Form
{
    sealed record Slot(Tier Tier, bool Unique)
    {
        public string Key => Highlights.Key(Tier, Unique);
    }

    const string None = "None";
    static readonly string[] Colours = { "Red", "Orange", "Yellow", "Green", "Cyan", "Blue", "Purple", "Pink", "Brown", "White", "Grey" };
    static readonly string[] Shapes = { "Star", "Circle", "Diamond", "Triangle", "Hexagon", "Pentagon", "Square", "Cross", "Kite", "UpsideDownHouse" };
    static readonly Color Ground = Color.FromArgb(38, 35, 31);
    // The game draws labels without a background colour on see-through black.
    static readonly Color GameBack = Color.FromArgb(240, 0, 0, 0);

    readonly Settings settings;
    readonly Highlights original;
    readonly Dictionary<string, LabelStyle> edited;

    readonly ListBox list = new() { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, BackColor = Ground, BorderStyle = BorderStyle.None, IntegralHeight = false, AccessibleName = "Labels" };
    readonly Label title = new() { AutoSize = true, Margin = new Padding(3, 3, 3, 10) };
    readonly Button text = Swatch("Text colour"), border = Swatch("Border colour"), back = Swatch("Background colour");
    readonly CheckBox ownBack = new() { Text = "Use a colour", AutoSize = true, Anchor = AnchorStyles.Left, AccessibleName = "Use a background colour" };
    readonly NumericUpDown font = new() { Minimum = LabelStyle.MinFont, Maximum = LabelStyle.MaxFont, Width = 70, AccessibleName = "Text size" };
    readonly ComboBox sound = Pick("Sound", 110), beam = Pick("Beam", 110), shape = Pick("Map icon", 150), iconColour = Pick("Map icon colour", 90), iconSize = Pick("Map icon size", 90);
    readonly NumericUpDown volume = new() { Maximum = LabelStyle.MaxVolume, Increment = 25, Width = 70, AccessibleName = "Volume" };
    readonly CheckBox dropOnly = new() { Text = "Only while it drops", AutoSize = true, Anchor = AnchorStyles.Left };
    readonly Button reset = new() { Text = "Reset this label", AutoSize = true }, resetAll = new() { Text = "Reset all", AutoSize = true };
    bool filling;

    public StyleEditor(Settings settings, Highlights original)
    {
        this.settings = settings;
        this.original = original;
        edited = settings.Styles.Where(p => p.Value is { IsValid: true }).ToDictionary(p => p.Key, p => p.Value);

        Text = "Edit highlight styles";
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(860, 560);
        MinimumSize = new Size(800, 540);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;

        foreach (var t in Highlights.Tiers)
            foreach (var u in new[] { true, false }) list.Items.Add(new Slot(t, u));
        list.ItemHeight = Math.Min(255, Font.Height * 7 / 2);

        for (var i = 1; i <= LabelStyle.Sounds; i++) sound.Items.Add($"Sound {i}");
        beam.Items.AddRange(Colours);
        shape.Items.AddRange(Shapes);
        iconColour.Items.RemoveAt(0);
        iconColour.Items.AddRange(Colours);
        iconSize.Items.Clear();
        iconSize.Items.AddRange(new object[] { "Large", "Medium", "Small" });

        var form = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(14, 10, 10, 10), AutoScroll = true };
        form.Controls.Add(title);
        form.SetColumnSpan(title, 2);
        void Row(string label, params Control[] controls)
        {
            form.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
            line.Controls.AddRange(controls);
            form.Controls.Add(line);
        }
        static Label Small(string s) => new() { Text = s, AutoSize = true, Anchor = AnchorStyles.Left };
        Row("Text", text);
        Row("Border", border);
        Row("Background", back, ownBack);
        Row("Text size", font);
        Row("Sound", sound, Small("Volume"), volume);
        Row("Beam", beam, dropOnly);
        Row("Map icon", shape, iconColour, iconSize);
        Row("", reset, resetAll);
        var note = new Label
        {
            AutoSize = true, MaximumSize = new Size(400, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(3, 12, 3, 3),
            Text = "The preview is close to the game, not exact. Sounds are the game's own numbered sounds and can only be heard there."
        };
        form.Controls.Add(note);
        form.SetColumnSpan(note, 2);

        var save = new Button { Text = "Save and update filter", AutoSize = true, DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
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

        list.DrawItem += DrawLabel;
        list.SelectedIndexChanged += (_, _) => Fill();
        list.Resize += (_, _) => list.Invalidate();
        foreach (var b in new[] { text, border, back }) b.Click += (_, _) => PickColour(b);
        ownBack.CheckedChanged += (_, _) => Changed();
        dropOnly.CheckedChanged += (_, _) => Changed();
        font.ValueChanged += (_, _) => Changed();
        volume.ValueChanged += (_, _) => Changed();
        foreach (var c in new[] { sound, beam, shape, iconColour, iconSize }) c.SelectedIndexChanged += (_, _) => Changed();
        reset.Click += (_, _) => { edited.Remove(Current.Key); Fill(); list.Invalidate(); };
        resetAll.Click += (_, _) => { edited.Clear(); Fill(); list.Invalidate(); };
        list.SelectedIndex = 0;
    }

    /// <summary>The labels that differ from the chosen highlight style.</summary>
    public Dictionary<string, LabelStyle> Result => new(edited);

    Slot Current => (Slot)list.SelectedItem!;
    LabelStyle StyleOf(Slot s) => edited.TryGetValue(s.Key, out var e) ? e : original.For(s.Tier, s.Unique);

    static Button Swatch(string name) => new() { Width = 110, Height = 28, FlatStyle = FlatStyle.Flat, AccessibleName = name };

    static ComboBox Pick(string name, int width)
    {
        var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width, AccessibleName = name };
        c.Items.Add(None);
        return c;
    }

    // ----- controls <-> style -----

    void Fill()
    {
        if (list.SelectedItem is null) return;
        filling = true;
        var s = StyleOf(Current);
        title.Text = $"{Current.Tier} tier {(Current.Unique ? "uniques" : "items, gems and stacks")}, {settings.Floor(Current.Tier):0.##}+ Divine";
        SetSwatch(text, s.Text);
        SetSwatch(border, s.Border);
        SetSwatch(back, s.Back ?? "0 0 0 255");
        ownBack.Checked = s.Back is not null;
        font.Value = Math.Clamp(s.Font, LabelStyle.MinFont, LabelStyle.MaxFont);

        var snd = s.Sound?.Split(' ');
        Select(sound, snd is null ? None : $"Sound {snd[0]}");
        volume.Value = snd?.Length > 1 && int.TryParse(snd[1], out var v) ? Math.Clamp(v, 0, LabelStyle.MaxVolume) : LabelStyle.MaxVolume;
        var fx = s.Effect?.Split(' ');
        Select(beam, fx?[0] ?? None);
        dropOnly.Checked = fx?.Length > 1;
        var icon = s.Icon?.Split(' ');
        var hasIcon = icon?.Length == 3;
        Select(shape, hasIcon ? icon![2] : None);
        Select(iconColour, hasIcon ? icon![1] : "White");
        iconSize.SelectedIndex = hasIcon && int.TryParse(icon![0], out var size) ? Math.Clamp(size, 0, 2) : 1;
        filling = false;
        ShowState();
    }

    // A value from the user's own filter that is not in our list is still kept.
    static void Select(ComboBox box, string value)
    {
        if (!box.Items.Contains(value)) box.Items.Add(value);
        box.SelectedItem = value;
    }

    void Changed()
    {
        if (filling) return;
        var s = new LabelStyle((int)font.Value, (string)text.Tag!, (string)border.Tag!, ownBack.Checked ? (string)back.Tag! : null,
            sound.SelectedIndex > 0 ? $"{sound.Text.Split(' ')[1]} {volume.Value:0}" : null,
            beam.SelectedIndex > 0 ? beam.Text + (dropOnly.Checked ? " Temp" : "") : null,
            shape.SelectedIndex > 0 ? $"{iconSize.SelectedIndex} {iconColour.Text} {shape.Text}" : null);
        if (s == original.For(Current.Tier, Current.Unique)) edited.Remove(Current.Key);
        else edited[Current.Key] = s;
        ShowState();
        list.Invalidate();
    }

    void ShowState()
    {
        back.Enabled = ownBack.Checked;
        volume.Enabled = sound.SelectedIndex > 0;
        dropOnly.Enabled = beam.SelectedIndex > 0;
        iconColour.Enabled = iconSize.Enabled = shape.SelectedIndex > 0;
        reset.Enabled = edited.ContainsKey(Current.Key);
        resetAll.Enabled = edited.Count > 0;
    }

    static void SetSwatch(Button b, string colour)
    {
        b.Tag = colour;
        var c = Parse(colour);
        b.BackColor = Color.FromArgb(c.R, c.G, c.B);
        b.ForeColor = c.GetBrightness() > 0.5 ? Color.Black : Color.White;
        b.Text = $"{c.R} {c.G} {c.B}";
    }

    static readonly int[] customColours = Enumerable.Repeat(0xFFFFFF, 16).ToArray();

    void PickColour(Button b)
    {
        using var dialog = new ColorDialog { Color = b.BackColor, FullOpen = true, CustomColors = customColours };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        dialog.CustomColors.CopyTo(customColours, 0);
        SetSwatch(b, $"{dialog.Color.R} {dialog.Color.G} {dialog.Color.B} {Parse((string)b.Tag!).A}");
        Changed();
    }

    // ----- preview -----

    static Color Parse(string s)
    {
        var n = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => int.TryParse(p, out var v) ? Math.Clamp(v, 0, 255) : 0).ToArray();
        return n.Length < 3 ? Color.White : Color.FromArgb(n.Length > 3 ? n[3] : 255, n[0], n[1], n[2]);
    }

    static Color Named(string name) => name switch
    {
        "Red" => Color.FromArgb(235, 45, 40), "Orange" => Color.FromArgb(240, 130, 35), "Yellow" => Color.FromArgb(245, 215, 60),
        "Green" => Color.FromArgb(60, 200, 80), "Cyan" => Color.FromArgb(60, 220, 230), "Blue" => Color.FromArgb(70, 120, 245),
        "Purple" => Color.FromArgb(160, 80, 225), "Pink" => Color.FromArgb(245, 130, 200), "Brown" => Color.FromArgb(150, 95, 50),
        "Grey" => Color.FromArgb(150, 150, 150), _ => Color.White
    };

    void DrawLabel(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var slot = (Slot)list.Items[e.Index];
        var s = StyleOf(slot);
        var g = e.Graphics;
        var r = e.Bounds;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var chosen = (e.State & DrawItemState.Selected) != 0;
        using (var ground = new SolidBrush(chosen ? Color.FromArgb(66, 62, 56) : Ground)) g.FillRectangle(ground, r);

        var unit = Font.Height;
        if (s.Icon?.Split(' ') is { Length: 3 } icon)
        {
            var d = unit * (icon[0] switch { "0" => 1.5f, "1" => 1.15f, _ => 0.8f });
            using var fill = new SolidBrush(Named(icon[1]));
            using var path = Shape(icon[2], new RectangleF(r.X + unit * 1.3f - d / 2, r.Y + (r.Height - d) / 2, d, d));
            g.FillPath(fill, path);
        }

        using var f = new Font("Georgia", s.Font * 0.36f);
        var name = $"{slot.Tier} tier {(slot.Unique ? "unique" : "item")}";
        var size = TextRenderer.MeasureText(g, name, f);
        var box = new Rectangle(0, 0, size.Width + unit, size.Height + unit / 3);
        box.X = r.X + (r.Width - box.Width) / 2;
        box.Y = r.Y + (r.Height - box.Height) / 2;
        if (s.Effect is { } effect)
        {
            var parts = effect.Split(' ');
            using var pen = new Pen(Color.FromArgb(150, Named(parts[0])), Math.Max(3, unit / 4)) { DashStyle = parts.Length > 1 ? DashStyle.Dot : DashStyle.Solid };
            g.DrawLine(pen, r.X + r.Width / 2, r.Y, r.X + r.Width / 2, box.Y);
        }
        g.SmoothingMode = SmoothingMode.None;
        using (var fill = new SolidBrush(s.Back is null ? GameBack : Parse(s.Back))) g.FillRectangle(fill, box);
        using (var pen = new Pen(Parse(s.Border), 2)) g.DrawRectangle(pen, box);
        using (var brush = new SolidBrush(Parse(s.Text)))
        using (var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap })
            g.DrawString(name, f, brush, box, centre);

        var info = (s.Sound is null ? "No sound" : $"Sound {s.Sound.Split(' ')[0]}") + (edited.ContainsKey(slot.Key) ? "\nEdited" : "");
        TextRenderer.DrawText(g, info, Font, new Rectangle(r.X, r.Y, r.Width - unit / 2, r.Height), Color.FromArgb(190, 185, 175),
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        if (chosen) ControlPaint.DrawFocusRectangle(g, r);
    }

    static GraphicsPath Shape(string name, RectangleF b)
    {
        var path = new GraphicsPath();
        PointF P(double x, double y) => new((float)(b.X + b.Width * x), (float)(b.Y + b.Height * y));
        PointF[] Round(int corners, double inner = 1) => Enumerable.Range(0, corners).Select(i =>
        {
            var a = 2 * Math.PI * i / corners - Math.PI / 2;
            var d = i % 2 == 1 ? 0.5 * inner : 0.5;
            return P(0.5 + d * Math.Cos(a), 0.5 + d * Math.Sin(a));
        }).ToArray();
        switch (name)
        {
            case "Star": path.AddPolygon(Round(10, 0.45)); break;
            case "Diamond": path.AddPolygon(Round(4)); break;
            case "Triangle": path.AddPolygon(Round(3)); break;
            case "Hexagon": path.AddPolygon(Round(6)); break;
            case "Pentagon": path.AddPolygon(Round(5)); break;
            case "Square": path.AddRectangle(RectangleF.Inflate(b, -b.Width / 10, -b.Height / 10)); break;
            case "Kite": path.AddPolygon(new[] { P(.5, 0), P(.85, .35), P(.5, 1), P(.15, .35) }); break;
            case "UpsideDownHouse": path.AddPolygon(new[] { P(.1, 0), P(.9, 0), P(.9, .55), P(.5, 1), P(.1, .55) }); break;
            case "Cross":
                path.AddPolygon(new[] { P(.35, 0), P(.65, 0), P(.65, .35), P(1, .35), P(1, .65), P(.65, .65), P(.65, 1), P(.35, 1), P(.35, .65), P(0, .65), P(0, .35), P(.35, .35) });
                break;
            default: path.AddEllipse(b); break;
        }
        return path;
    }
}
