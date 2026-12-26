namespace Poe2Multitool;

/// <summary>The part that opens under a rule: its look, its limits and what it does.</summary>
sealed class RuleDetail : TableLayoutPanel
{
    sealed record StateChoice(RuleState State, string Text) { public override string ToString() => Text; }

    readonly LookPanel look = new();
    readonly Label about = new() { AutoSize = true, MaximumSize = new Size(Theme.Px(240), 0), ForeColor = Theme.Dim, Font = Theme.Small, Margin = new Padding(0, 0, 0, Theme.Px(6)) };
    readonly DarkCombo state = new() { Width = Theme.Px(230), AccessibleName = "What this rule does", Margin = new Padding(0, 0, 0, Theme.Px(6)) };
    readonly TableLayoutPanel numbers = new() { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
    readonly TextBox name = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Rule name", AccessibleName = "Rule name", MaxLength = 40 };
    readonly Field nameField;
    readonly TableLayoutPanel side;
    readonly DarkButton reset = new() { Margin = new Padding(0, Theme.Px(8), 0, 0) };
    FilterRule? was;
    bool filling;

    public event Action<FilterRule, Action<RuleEdit>>? Edited;
    public event Action<FilterRule, string>? Renamed;
    public event Action<FilterRule>? Reset;

    public RuleDetail()
    {
        AutoSize = true;
        ColumnCount = 2;
        RowCount = 1;
        BackColor = RuleBoard.Open;
        Padding = new Padding(0, Theme.Px(8), 0, Theme.Px(10));
        nameField = new Field(name, 230) { Margin = new Padding(0, 0, 0, Theme.Px(6)) };
        look.Margin = new Padding(0, 0, Theme.Px(10), 0);
        Controls.Add(look);
        side = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
        foreach (var c in new Control[] { nameField, state, about, numbers, reset }) side.Controls.Add(c);
        Controls.Add(side);

        look.Changed += () => Edited?.Invoke(was!, e => e.Look = look.Value);
        state.SelectedIndexChanged += (_, _) => { if (!filling) Edited?.Invoke(was!, e => e.State = ((StateChoice)state.SelectedItem!).State); };
        name.TextChanged += (_, _) => { if (!filling) Renamed?.Invoke(was!, name.Text); };
        reset.Click += (_, _) => Reset?.Invoke(was!);
    }

    /// <summary>Puts the two parts below each other when there is no room for them side by side.</summary>
    public void Fit(int width)
    {
        var at = look.PreferredSize.Width + side.PreferredSize.Width + Theme.Px(12) <= width ? new TableLayoutPanelCellPosition(1, 0) : new(0, 1);
        if (GetCellPosition(side) == at) return;
        RowCount = at.Row + 1;
        SetCellPosition(side, at);
    }

    /// <param name="was">The rule as the filter has it.</param>
    /// <param name="now">The rule with the user's changes.</param>
    /// <param name="own">The name of a rule the user added, or null.</param>
    public void Fill(FilterRule was, FilterRule now, string? own, bool edited, string note)
    {
        var other = this.was?.Key != was.Key;
        this.was = was;
        filling = true;
        SuspendLayout();
        nameField.Visible = own is not null;
        if (own is not null && name.Text != own) name.Text = own;
        state.Items.Clear();
        if (was.IsDecorator) state.Items.AddRange(new object[] { new StateChoice(was.State == RuleState.Off ? RuleState.Show : was.State, "On"), new StateChoice(RuleState.Off, "Off") });
        else state.Items.AddRange(new object[] { new StateChoice(RuleState.Show, "Show"), new StateChoice(RuleState.Hide, "Hide"), new StateChoice(RuleState.Off, "Off, later rules decide") });
        state.SelectedItem = state.Items.Cast<StateChoice>().First(c => c.State == now.State);
        state.Enabled = was.CanSwitchOn && now.Items is not { Count: 0 };
        var lines = now.Conditions.Select(c => c.Replace(" ==", "").Replace("\"", "")).ToList();
        if (was.IsDecorator) lines.Add("Only adds its look. Later rules still apply.");
        if (!was.CanSwitchOn) lines.Add("Switched off by the filter, with nothing left to match.");
        if (note != "") lines.Add(note);
        about.Text = string.Join("\n", lines);
        about.Visible = lines.Count > 0;

        // Rebuilding the boxes while the user types in one would take the cursor away.
        if (other || !numbers.ContainsFocus)
        {
            foreach (var c in numbers.Controls.Cast<Control>().ToList()) c.Dispose();
            foreach (var (condition, value) in now.Numbers)
            {
                numbers.Controls.Add(new Label { Text = Readable(condition), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0) });
                var box = new DarkNumber { Maximum = FilterEditor.MaxNumber, Value = Math.Clamp(value, 0, FilterEditor.MaxNumber), AccessibleName = Readable(condition) };
                box.ValueChanged += (_, _) => Edited?.Invoke(was, e => e.Numbers[condition] = (int)box.Value);
                numbers.Controls.Add(new Field(box, 90) { Margin = new Padding(Theme.Px(8), Theme.Px(2), 0, Theme.Px(2)) });
            }
        }
        if (other || look.Value != now.Look) look.Value = now.Look;
        reset.Text = own is null ? "Reset this rule" : "Delete this rule";
        reset.Enabled = own is not null || edited;
        ResumeLayout(true);
        filling = false;
    }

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
}
