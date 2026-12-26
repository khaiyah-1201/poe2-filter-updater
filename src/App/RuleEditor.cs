namespace Poe2Multitool;

/// <summary>Edits the rules of the filter the user builds on: what shows, how it looks, and which items are in which tier.</summary>
sealed class RuleEditor : Panel
{
    readonly Settings settings;
    readonly Func<Task<(string Filter, Dictionary<string, string> Items)>> load;
    readonly TextBox search = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Search items and rules", AccessibleName = "Search items and rules" };
    readonly Toggle editedOnly = new() { Text = "Edited only", Anchor = AnchorStyles.Left };
    readonly DarkButton resetAll = new() { Text = "Reset all", Anchor = AnchorStyles.Right };
    readonly Label message = new() { Dock = DockStyle.Top, Height = Theme.Px(40), ForeColor = Theme.Dim, TextAlign = ContentAlignment.MiddleLeft, Visible = false };
    readonly RuleBoard board;
    readonly ItemArt art;
    string loadedFor = "";

    /// <param name="tiers">The price tier of each item, by Rule.Id, with the user's choices.</param>
    /// <param name="price">What an item is worth, by Rule.Id, to list the valuable ones first.</param>
    public RuleEditor(Settings settings, IconStore icons, Func<Task<(string, Dictionary<string, string>)>> load, Action<string> say, Func<IReadOnlyDictionary<string, Tier>> tiers, Func<string, double> price)
    {
        (this.settings, this.load) = (settings, load);
        art = new ItemArt(icons);
        board = new RuleBoard(settings, art, tiers, price) { Dock = DockStyle.Fill };
        Padding = new Padding(0, Theme.Px(4), 0, Theme.Px(8));

        var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = Theme.Px(44), ColumnCount = 4, RowCount = 1 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.Controls.Add(new Field(search, 300) { Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, Theme.Px(14), 0) });
        top.Controls.Add(editedOnly);
        resetAll.Margin = Padding.Empty;
        top.Controls.Add(resetAll, 3, 0);
        Controls.Add(board);
        Controls.Add(message);
        Controls.Add(top);

        search.TextChanged += (_, _) => Find();
        editedOnly.CheckedChanged += (_, _) => Find();
        board.Changed += () =>
        {
            settings.Save();
            ShowState();
            say("Your changes are saved. Press Update now to write them to the filter.");
        };
        resetAll.Click += (_, _) =>
        {
            var own = settings.OwnRules.Count == 0 ? "" : $", and delete the {settings.OwnRules.Count} you added";
            if (MessageBox.Show(FindForm(), $"Undo all your changes to the filter's rules, the price highlights and the tiers you chose for items{own}? This cannot be undone.", "Reset all rules", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) == DialogResult.OK) board.ResetAll();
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
        board.Find(search.Text.Trim(), editedOnly.Checked);
        ShowState();
    }

    void ShowState()
    {
        resetAll.Enabled = settings.Rules.Count > 0 || settings.OwnRules.Count > 0 || settings.Styles.Count > 0 || settings.ItemTiers.Count > 0;
        var lost = board.Rules.Count == 0 ? 0 : settings.Rules.Keys.Count(k => !k.StartsWith(FilterEditor.Own + " ") && board.Rules.All(r => r.Key != k));
        Tell(loadedFor == "" ? null
            : board.Rules.Count == 0 ? "This filter has no rules that can be edited here. Choose one made by NeverSink or FilterBlade."
            : board.IsEmpty ? editedOnly.Checked && search.Text.Trim() == "" ? "You have not edited any rules yet." : $"Nothing matches \"{search.Text.Trim()}\"."
            : lost > 0 && editedOnly.Checked ? $"{lost} of your edited rules are not in this filter, so those changes do nothing for now." : null);
    }

    void Tell(string? text)
    {
        message.Text = text ?? "";
        message.Visible = text is not null;
    }
}
