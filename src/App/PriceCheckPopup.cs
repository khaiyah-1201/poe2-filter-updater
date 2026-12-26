using System.Runtime.InteropServices;

namespace Poe2Multitool;

/// <summary>What the popup needs to price an item.</summary>
sealed record PriceBook(string League, List<PricedItem> Items, Coins Coins, int MinListings, HashSet<string> Bases);

/// <summary>
/// Shows the price of an item the player copies with Ctrl+C in the game. The prices are the ones the app already has, so
/// checking sends nothing anywhere. Rares have no such price, so it shows their
/// totals and mod tiers. Nothing is sent to the game.
/// </summary>
sealed class PriceCheckPopup : Form
{
    readonly System.Windows.Forms.Timer watch = new() { Interval = 200 };
    readonly TableLayoutPanel body = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Padding = new Padding(Theme.Px(14), Theme.Px(10), Theme.Px(14), Theme.Px(12)) };
    PriceBook? book;
    bool listening;

    public PriceCheckPopup()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        (BackColor, ForeColor, Font) = (Theme.Back, Theme.Text, Theme.Body);
        body.Location = new Point(1, 1);
        Controls.Add(body);
        watch.Tick += (_, _) =>
        {
            // Moving away puts it back out of sight, and so does leaving the game.
            var at = Cursor.Position;
            int dx = Math.Max(Left - at.X, at.X - Right), dy = Math.Max(Top - at.Y, at.Y - Bottom);
            if (!RitualOverlay.GameInFront() || Math.Max(dx, dy) > Theme.Px(140)) Dismiss();
        };
        _ = Handle;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80 | 0x08000000; // not in Alt+Tab, never focused, so the game keeps the keyboard
            return p;
        }
    }

    public bool Ready => book is not null;
    public void SetPrices(PriceBook b) => book = b;

    public void Listen(bool on)
    {
        if (on == listening) return;
        listening = on ? AddClipboardFormatListener(Handle) : !RemoveClipboardFormatListener(Handle);
        if (!on) Dismiss();
    }

    protected override void WndProc(ref Message m)
    {
        // Windows says the clipboard changed: the player pressed Ctrl+C. It is only read when that was in the game.
        if (m.Msg == 0x31D && RitualOverlay.GameInFront()) Copied();
        // A click on it must not take the game's place in front.
        if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
        base.WndProc(ref m);
    }

    void Copied()
    {
        try
        {
            if (!Clipboard.ContainsText()) return;
            var copied = CopiedItem.Read(Clipboard.GetText(), book?.Bases ?? new());
            if (copied is not null) Display(copied);
        }
        catch (Exception e) { Log.Add("Price check: " + e.Message); }
    }

    public void Display(CopiedItem copied)
    {
        body.SuspendLayout();
        foreach (var c in body.Controls.Cast<Control>().ToList()) c.Dispose();
        body.Controls.Clear();
        void Line(string left, string right = "", Color? ink = null, Font? font = null, Color? end = null)
        {
            var name = new Label { Text = left, AutoSize = true, UseMnemonic = false, MaximumSize = new Size(Theme.Px(340), 0), Font = font ?? Theme.Body, ForeColor = ink ?? Theme.Text, Margin = new Padding(0, Theme.Px(2), Theme.Px(18), 0) };
            body.Controls.Add(name);
            if (right == "") { body.SetColumnSpan(name, 2); return; }
            body.Controls.Add(new Label { Text = right, AutoSize = true, Anchor = AnchorStyles.Right, ForeColor = end ?? Theme.Accent, Margin = new Padding(0, Theme.Px(2), 0, 0) });
        }

        Line(copied.Name, font: Theme.Heading);
        if (copied.Base != copied.Name) Line(copied.Base, ink: Theme.Dim, font: Theme.Small);
        if (copied is { Rarity: "Rare" or "Magic" }) Rare(copied, Line);
        else if (book is null) Line("Prices are still loading. Try again in a moment.", ink: Theme.Dim);
        else
        {
            var found = copied.Find(book.Items);
            foreach (var p in found.Take(8))
                Line(found.Count > 1 ? p.Name : "Price", (p.Listings < book.MinListings ? "about " : "") + book.Coins.Text(p.Price));
            if (found.Count > 1) Line("Unidentified, so it can be any of these.", ink: Theme.Dim, font: Theme.Small);
            else if (found.Count == 0) Line("poe.ninja has no price for this.", ink: Theme.Dim, font: Theme.Small);
            else if (found[0].Listings < book.MinListings) Line("Only a few are for sale, so this is a rough price.", ink: Theme.Dim, font: Theme.Small);
        }
        body.ResumeLayout(true);
        Fit();

        var at = Cursor.Position;
        var area = Screen.FromPoint(at).WorkingArea;
        var size = Size;
        var gap = Theme.Px(18);
        var left = at.X + gap + size.Width > area.Right ? at.X - gap - size.Width : at.X + gap;
        Location = new Point(Math.Max(area.Left, left), Math.Clamp(at.Y - Theme.Px(20), area.Top, Math.Max(area.Top, area.Bottom - size.Height)));
        if (!Visible) Show();
        Refresh(); // at once, not when Windows gets round to it
        watch.Start();
    }

    delegate void Liner(string left, string right = "", Color? ink = null, Font? font = null, Color? end = null);

    static void Rare(CopiedItem item, Liner line)
    {
        if (item.Unidentified) { line("Identify it to see its mods.", ink: Theme.Dim, font: Theme.Small); return; }
        var check = new RareCheck(item);
        foreach (var (name, value) in check.Totals) line(name, value);
        if (check.Mods.Count == 0) { line("The game left out the mod tiers. Try Ctrl+Alt+C.", ink: Theme.Dim, font: Theme.Small); return; }
        if (check.Totals.Count > 0) line("", font: Theme.Small);
        foreach (var (text, tier) in check.Mods)
        {
            var ink = tier <= 2 ? Theme.Text : Theme.Dim;
            line(text, tier is null ? "" : $"Tier {tier}", ink, end: tier <= 2 ? Theme.Accent : Theme.Dim);
        }
        line($"{check.High} of {check.Mods.Count} mods are tier 1 or 2." + (check.Promising ? " Worth a proper price check." : ""), ink: check.Promising ? Theme.Accent : Theme.Dim, font: Theme.Small);
    }

    void Fit()
    {
        var size = body.PreferredSize + new Size(2, 2);
        if (ClientSize == size) return;
        ClientSize = size;
        Invalidate();
    }

    void Dismiss()
    {
        watch.Stop();
        if (Visible) Hide();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Accent);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Listen(false); watch.Dispose(); }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr window);
    [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr window);
}
