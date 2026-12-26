namespace Poe2Multitool;

/// <summary>Finds an item by name to add to a rule.</summary>
sealed class ItemPicker : Form
{
    readonly string[] names;
    readonly TextBox search = new() { BorderStyle = BorderStyle.None, PlaceholderText = "Type part of a name", AccessibleName = "Item name" };
    readonly ListBox found = new() { Dock = DockStyle.Fill, DrawMode = DrawMode.OwnerDrawFixed, BorderStyle = BorderStyle.None, IntegralHeight = false, BackColor = Theme.Surface, ItemHeight = Theme.Px(34), AccessibleName = "Items found" };
    readonly DarkButton add = new() { Text = "Add", Main = true, DialogResult = DialogResult.OK };

    public string? Picked => found.SelectedItem as string;

    public ItemPicker(IEnumerable<string> names, ItemArt art, string rule)
    {
        this.names = names.OrderBy(n => n.Length).ThenBy(n => n, StringComparer.Ordinal).ToArray();
        Text = $"Add an item to {rule}";
        Theme.Apply(this);
        ClientSize = new Size(Theme.Px(420), Theme.Px(440));
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = ShowInTaskbar = false;
        Padding = new Padding(Theme.Px(14));

        var top = new Panel { Dock = DockStyle.Top, Height = Theme.Px(40) };
        top.Controls.Add(new Field(search, 392));
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, Theme.Px(10), 0, 0) };
        var cancel = new DarkButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
        bottom.Controls.Add(cancel);
        bottom.Controls.Add(add);
        Controls.Add(found);
        Controls.Add(top);
        Controls.Add(bottom);
        AcceptButton = add;
        CancelButton = cancel;
        Theme.DarkScroll(found);

        art.Arrived += found.Invalidate;
        FormClosed += (_, _) => art.Arrived -= found.Invalidate;
        found.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var name = (string)found.Items[e.Index];
            using var ground = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.Line : Theme.Surface);
            e.Graphics.FillRectangle(ground, e.Bounds);
            art.Draw(e.Graphics, name, new Rectangle(e.Bounds.X + Theme.Px(6), e.Bounds.Y + Theme.Px(3), Theme.Px(28), Theme.Px(28)));
            TextRenderer.DrawText(e.Graphics, name, Font, new Rectangle(e.Bounds.X + Theme.Px(42), e.Bounds.Y, e.Bounds.Width - Theme.Px(42), e.Bounds.Height), Theme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        };
        found.DoubleClick += (_, _) => { if (Picked is not null) DialogResult = DialogResult.OK; };
        search.TextChanged += (_, _) => Find();
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Down or Keys.Up) || found.Items.Count == 0) return;
            found.SelectedIndex = Math.Clamp(found.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1), 0, found.Items.Count - 1);
            e.SuppressKeyPress = true;
        };
        Shown += (_, _) => search.Focus();
        Find();
    }

    void Find()
    {
        var q = search.Text.Trim();
        found.BeginUpdate();
        found.Items.Clear();
        found.Items.AddRange(names.Where(n => n.Contains(q, StringComparison.OrdinalIgnoreCase)).OrderBy(n => n.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1).Take(200).ToArray<object>());
        if (found.Items.Count > 0) found.SelectedIndex = 0;
        found.EndUpdate();
        add.Enabled = found.Items.Count > 0;
    }
}
