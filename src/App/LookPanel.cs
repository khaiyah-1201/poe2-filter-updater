namespace Poe2Multitool;

/// <summary>The controls for how a label looks and sounds.</summary>
sealed class LookPanel : TableLayoutPanel
{
    const string None = "None";
    const int GameFont = 32;
    static readonly string[] Colours = { "Red", "Orange", "Yellow", "Green", "Cyan", "Blue", "Purple", "Pink", "Brown", "White", "Grey" };
    static readonly string[] Shapes = { "Star", "Circle", "Diamond", "Triangle", "Hexagon", "Pentagon", "Square", "Cross", "Kite", "UpsideDownHouse" };

    readonly Button text = Swatch("Text colour"), border = Swatch("Border colour"), back = Swatch("Background colour");
    readonly Toggle ownText = Own("text"), ownBorder = Own("border"), ownBack = Own("background");
    readonly DarkNumber font = new() { Minimum = LabelStyle.MinFont, Maximum = LabelStyle.MaxFont, AccessibleName = "Text size" };
    readonly DarkCombo sound = Pick("Sound", 110), beam = Pick("Beam", 110), shape = Pick("Map icon", 130), iconColour = Pick("Map icon colour", 90), iconSize = Pick("Map icon size", 90);
    readonly DarkNumber volume = new() { Maximum = LabelStyle.MaxVolume, Increment = 25, AccessibleName = "Volume" };
    readonly Toggle dropOnly = new() { Text = "Only while it drops", Anchor = AnchorStyles.Left };
    bool optional = true;
    bool filling;
    // A size the rule does not set stays unset until the user picks one.
    bool ownFont;

    /// <summary>Raised when the user changes something, not when Value is set.</summary>
    public event Action? Changed;

    /// <summary>Whether text, border and size can be left to other rules.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Optional
    {
        get => optional;
        set => ownText.Visible = ownBorder.Visible = optional = value;
    }

    public LookPanel()
    {
        AutoSize = true;
        ColumnCount = 2;
        Margin = Padding.Empty;
        for (var i = 1; i <= LabelStyle.Sounds; i++) sound.Items.Add($"Sound {i}");
        beam.Items.AddRange(Colours);
        shape.Items.AddRange(Shapes);
        iconColour.Items.RemoveAt(0);
        iconColour.Items.AddRange(Colours);
        iconSize.Items.Clear();
        iconSize.Items.AddRange(new object[] { "Large", "Medium", "Small" });

        void Row(string label, params Control[] controls)
        {
            Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left });
            var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
            line.Controls.AddRange(controls);
            Controls.Add(line);
        }
        Row("Text", text, ownText);
        Row("Border", border, ownBorder);
        Row("Background", back, ownBack);
        Row("Text size", new Field(font, 80));
        Row("Sound", sound, new Label { Text = "Volume", AutoSize = true, Anchor = AnchorStyles.Left }, new Field(volume, 80));
        Row("Beam", beam, dropOnly);
        Row("Map icon", shape, iconColour, iconSize);

        foreach (var b in new[] { text, border, back }) b.Click += (_, _) => PickColour(b);
        foreach (var t in new[] { ownText, ownBorder, ownBack, dropOnly }) t.CheckedChanged += (_, _) => Edited();
        font.ValueChanged += (_, _) => { if (!filling) ownFont = true; Edited(); };
        volume.ValueChanged += (_, _) => Edited();
        foreach (var c in new[] { sound, beam, shape, iconColour, iconSize }) c.SelectedIndexChanged += (_, _) => Edited();
    }

    static Button Swatch(string name) => new() { Width = Theme.Px(110), Height = Theme.Px(28), FlatStyle = FlatStyle.Flat, AccessibleName = name, FlatAppearance = { BorderColor = Theme.Line } };
    static Toggle Own(string what) => new() { Text = "Use a colour", Anchor = AnchorStyles.Left, AccessibleName = $"Use a {what} colour" };

    static DarkCombo Pick(string name, int width)
    {
        var c = new DarkCombo { Width = Theme.Px(width), AccessibleName = name };
        c.Items.Add(None);
        return c;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public RuleLook Value
    {
        get => new(ownFont || !optional ? (int)font.Value : null,
            !optional || ownText.Checked ? (string)text.Tag! : null, !optional || ownBorder.Checked ? (string)border.Tag! : null, ownBack.Checked ? (string)back.Tag! : null,
            sound.SelectedIndex > 0 ? $"{sound.Text.Split(' ')[1]} {volume.Value:0}" : null,
            beam.SelectedIndex > 0 ? beam.Text + (dropOnly.Checked ? " Temp" : "") : null,
            shape.SelectedIndex > 0 ? $"{iconSize.SelectedIndex} {iconColour.Text} {shape.Text}" : null);
        set
        {
            filling = true;
            SetSwatch(text, value.Text ?? "200 200 200 255");
            SetSwatch(border, value.Border ?? value.Text ?? "200 200 200 255");
            SetSwatch(back, value.Back ?? "0 0 0 255");
            (ownText.Checked, ownBorder.Checked, ownBack.Checked) = (value.Text is not null, value.Border is not null, value.Back is not null);
            ownFont = value.Font is not null;
            font.Value = Math.Clamp(value.Font ?? GameFont, LabelStyle.MinFont, LabelStyle.MaxFont);

            var snd = value.Sound?.Split(' ');
            Select(sound, snd is null ? None : $"Sound {snd[0]}");
            volume.Value = snd?.Length > 1 && int.TryParse(snd[1], out var v) ? Math.Clamp(v, 0, LabelStyle.MaxVolume) : LabelStyle.MaxVolume;
            var fx = value.Effect?.Split(' ');
            Select(beam, fx?[0] ?? None);
            dropOnly.Checked = fx?.Length > 1;
            var icon = value.Icon?.Split(' ');
            var hasIcon = icon?.Length == 3;
            Select(shape, hasIcon ? icon![2] : None);
            Select(iconColour, hasIcon ? icon![1] : "White");
            iconSize.SelectedIndex = hasIcon && int.TryParse(icon![0], out var size) ? Math.Clamp(size, 0, 2) : 1;
            filling = false;
            ShowState();
        }
    }

    // A value from the user's own filter that is not in our list is still kept.
    static void Select(ComboBox box, string value)
    {
        if (!box.Items.Contains(value)) box.Items.Add(value);
        box.SelectedItem = value;
    }

    void Edited()
    {
        if (filling) return;
        ShowState();
        Changed?.Invoke();
    }

    void ShowState()
    {
        text.Enabled = !optional || ownText.Checked;
        border.Enabled = !optional || ownBorder.Checked;
        back.Enabled = ownBack.Checked;
        volume.Enabled = sound.SelectedIndex > 0;
        dropOnly.Enabled = beam.SelectedIndex > 0;
        iconColour.Enabled = iconSize.Enabled = shape.SelectedIndex > 0;
    }

    static void SetSwatch(Button b, string colour)
    {
        b.Tag = colour;
        var c = LabelArt.Parse(colour);
        b.BackColor = Color.FromArgb(c.R, c.G, c.B);
        b.ForeColor = c.GetBrightness() > 0.5 ? Color.Black : Color.White;
        b.Text = $"{c.R} {c.G} {c.B}";
    }

    static readonly int[] customColours = Enumerable.Repeat(0xFFFFFF, 16).ToArray();

    void PickColour(Button b)
    {
        using var dialog = new ColorDialog { Color = b.BackColor, FullOpen = true, CustomColors = customColours };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        dialog.CustomColors.CopyTo(customColours, 0);
        SetSwatch(b, $"{dialog.Color.R} {dialog.Color.G} {dialog.Color.B} {LabelArt.Parse((string)b.Tag!).A}");
        Edited();
    }
}
