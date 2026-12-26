using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Poe2Multitool;

/// <summary>
/// A panel beside the inventory: what to search for on top, the trade site's own page below. Each press of Search loads that
/// page once, like opening a link. The app does not call the site itself, read its answers or see the player's sign-in.
/// </summary>
sealed class TradePanel : Form
{
    readonly SearchPace pace;
    readonly System.Windows.Forms.Timer watch = new() { Interval = 150 };
    readonly TableLayoutPanel all = new() { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(1) };
    readonly TableLayoutPanel lines = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 3, Dock = DockStyle.Top };
    readonly Panel scroll = new() { AutoScroll = true, Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(14), 0, Theme.Px(4), 0) };
    readonly FlowLayoutPanel head = Flow(), wants = Flow(), go = Flow();
    readonly Panel page = new() { Dock = DockStyle.Fill, Margin = new Padding(0, Theme.Px(8), 0, 0), BackColor = Theme.Side };
    readonly Label note = new() { AutoSize = true, Font = Theme.Small, ForeColor = Theme.Dim, Location = new Point(Theme.Px(14), Theme.Px(12)) };
    readonly Label warning = new() { AutoSize = true, Font = Theme.Small, Margin = new Padding(Theme.Px(14), Theme.Px(4), 0, 0) };
    readonly DarkButton find = new() { Text = "Search", Main = true }, browser = new() { Text = "Open in browser" }, close = new() { Text = "Close" };
    readonly TextBox needed = Box();
    readonly Label of = new() { AutoSize = true, ForeColor = Theme.Dim, Margin = new Padding(Theme.Px(4), Theme.Px(8), Theme.Px(14), 0) };
    WebView2? web;
    TradeSearch? search;
    string league = "";
    bool used, chosen, filling;

    static FlowLayoutPanel Flow() => new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Fill, Margin = new Padding(Theme.Px(14), Theme.Px(6), Theme.Px(14), 0) };
    static TextBox Box() => new() { BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center };

    public TradePanel(SearchPace pace)
    {
        this.pace = pace;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        (BackColor, ForeColor, Font) = (Theme.Back, Theme.Text, Theme.Body);
        Theme.DarkScroll(scroll);

        lines.ColumnStyles.Add(new(SizeType.Percent, 100));
        lines.ColumnStyles.Add(new(SizeType.AutoSize));
        lines.ColumnStyles.Add(new(SizeType.AutoSize));
        scroll.Controls.Add(lines);
        go.Controls.AddRange(new Control[] { new Field(needed, 40), of, find, browser, close });
        page.Controls.Add(note);
        foreach (var c in new Control[] { head, wants, scroll, go, warning, page }) all.Controls.Add(c);
        for (var i = 0; i < 6; i++) all.RowStyles.Add(i == 5 ? new(SizeType.Percent, 100) : new(i == 2 ? SizeType.Absolute : SizeType.AutoSize));
        Controls.Add(all);

        needed.TextChanged += (_, _) =>
        {
            if (filling || search is null || !int.TryParse(needed.Text, out var n)) return;
            search.Needed = n;
            chosen = true;
        };
        find.Click += (_, _) => _ = Search();
        browser.Click += (_, _) => OpenOutside();
        close.Click += (_, _) => Dismiss();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Dismiss();
            if (e.KeyCode == Keys.Enter && web?.ContainsFocus != true) { e.SuppressKeyPress = true; _ = Search(); }
        };
        watch.Tick += (_, _) => Watch();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80; // not in Alt+Tab
            return p;
        }
    }

    public void Display(CopiedItem item, TradeSearch s, string league)
    {
        search = s;
        this.league = league;
        used = chosen = false;
        SuspendLayout();
        Clear(head);
        Clear(wants);
        head.Controls.Add(new Label { Text = item.Name, AutoSize = true, UseMnemonic = false, Font = Theme.Heading, Margin = new Padding(0, Theme.Px(4), Theme.Px(8), 0) });
        if (item.Base != item.Name) head.Controls.Add(new Label { Text = item.Base, AutoSize = true, UseMnemonic = false, ForeColor = Theme.Dim, Margin = new Padding(0, Theme.Px(7), 0, 0) });

        void Want(string text, bool on, Action<bool> set)
        {
            var t = new Toggle { Text = text, Checked = on, Font = Theme.Small, Margin = new Padding(0, 0, Theme.Px(14), 0) };
            t.CheckedChanged += (_, _) => set(t.Checked);
            wants.Controls.Add(t);
        }
        if (s.Category is not null) Want("Same base", s.ExactBase, on => s.ExactBase = on);
        if (item.Level is { } level) Want($"Item level {level}+", s.SameLevel, on => s.SameLevel = on);
        if (s.Sockets > 0) Want($"{s.Sockets} sockets", s.SameSockets, on => s.SameSockets = on);
        var more = s.Lines.Count(l => l.Covered || l is { On: false, Total: not null });
        if (more > 0) Want($"{more} more stats", false, all => { Fill(all); Shape(); });

        Fill(false);
        note.Text = "Press Search to see what is for sale.\nThe first time, the site asks you to sign in here.";
        note.Visible = true;
        if (web is not null) web.Visible = false;
        ShowPace();
        Place();
        Shape();
        ResumeLayout(true);
        GetAsyncKeyState(1); // forgets clicks from before
        if (!Visible) Show();
        watch.Start();
    }

    static void Clear(Control c)
    {
        foreach (var x in c.Controls.Cast<Control>().ToList()) x.Dispose();
        c.Controls.Clear();
    }

    void Fill(bool all)
    {
        lines.SuspendLayout();
        Clear(lines);
        lines.RowStyles.Clear();
        foreach (var l in search!.Lines.Where(l => all || l.On || !l.Covered && l.Total is null))
        {
            var t = new Toggle { Text = l.Text, Checked = l.On, AutoSize = false, Height = Theme.Px(30), Dock = DockStyle.Fill, Margin = new Padding(0, 0, Theme.Px(6), Theme.Px(4)) };
            t.CheckedChanged += (_, _) => { l.On = t.Checked; ShowNeeded(); };
            Field Limit(string hint, double? now, Action<double?> set)
            {
                var box = Box();
                box.PlaceholderText = hint;
                box.Text = now?.ToString(CultureInfo.InvariantCulture) ?? "";
                box.TextChanged += (_, _) => set(double.TryParse(box.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null);
                return new Field(box, 58) { Margin = new Padding(0, 0, Theme.Px(6), Theme.Px(4)) };
            }
            lines.Controls.Add(t);
            lines.Controls.Add(Limit("min", l.Min, n => l.Min = n));
            lines.Controls.Add(Limit("max", l.Max, n => l.Max = n));
        }
        lines.ResumeLayout(true);
        ShowNeeded();
    }

    void ShowNeeded()
    {
        if (!chosen) search!.Needed = search.Usual;
        filling = true;
        needed.Text = Math.Min(search!.Needed, search.Ticked).ToString();
        filling = false;
        needed.Parent!.Visible = of.Visible = search.Ticked > 1;
        of.Text = $"of {search.Ticked} mods needed";
    }

    /// <summary>Gives the stats the room they need, but keeps more than half for the trade page.</summary>
    void Shape() => all.RowStyles[2].Height = Math.Min(lines.GetPreferredSize(new Size(scroll.Width, 0)).Height + Theme.Px(4), Height * 2 / 5);

    /// <summary>Beside the inventory, or beside the stash when the mouse is on that side. Both are as wide as the game is high, times 0.62.</summary>
    void Place()
    {
        var game = RitualOverlay.GameArea() ?? Screen.FromPoint(Cursor.Position).WorkingArea;
        int side = (int)(game.Height * 0.62), width = Math.Min(Theme.Px(560), game.Width - side);
        var right = Cursor.Position.X > game.Left + game.Width / 2;
        Bounds = new Rectangle(right ? game.Right - side - width : game.Left + side, game.Top, width, game.Height);
    }

    void ShowPace()
    {
        var text = pace.Warning(DateTime.UtcNow);
        warning.Visible = text is not null;
        warning.Text = text;
        warning.ForeColor = pace.At(DateTime.UtcNow).Left == 0 ? PriceCheckPopup.Stop : PriceCheckPopup.Slow;
        var label = pace.At(DateTime.UtcNow).Left == 0 ? "Search anyway" : "Search";
        if (find.Text != label) find.Text = label;
    }

    /// <summary>Loads the page once. Only ever called for a click or key press of the player.</summary>
    public async Task Search()
    {
        if (search is null) return;
        pace.Add(DateTime.UtcNow);
        ShowPace();
        try
        {
            if (web is null)
            {
                note.Text = "Loading the trade site...";
                var made = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Theme.Side, Visible = false };
                page.Controls.Add(made);
                // Its own folder, because it holds the player's sign-in: not in Documents, which is often copied to the cloud.
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "POE2-Multitool", "Trade page");
                try { await made.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, folder)); }
                catch { made.Dispose(); throw; }
                made.ZoomFactor = 0.75;
                made.CoreWebView2.Settings.IsPasswordAutosaveEnabled = made.CoreWebView2.Settings.IsGeneralAutofillEnabled = false;
                // Signing in may want another window. It stays in this one, so the panel does not lose its place.
                made.CoreWebView2.NewWindowRequested += (_, e) => { e.Handled = true; made.CoreWebView2.Navigate(e.Uri); };
                web = made;
            }
            web.Visible = true;
            note.Visible = false;
            web.CoreWebView2.Navigate(search.Page(league));
        }
        catch (Exception e)
        {
            Log.Add("Trade page: " + e.Message);
            note.Text = "The trade site can't be shown here, so it opened in your browser.";
            note.Visible = true;
            Outside();
        }
    }

    void OpenOutside()
    {
        pace.Add(DateTime.UtcNow);
        ShowPace();
        Outside();
    }

    void Outside()
    {
        try { Process.Start(new ProcessStartInfo(search!.Page(league)) { UseShellExecute = true }); }
        catch (Exception e) { Log.Add("Trade page: " + e.Message); }
    }

    /// <summary>Goes away when the player clicks back into the game or switches to something else.</summary>
    void Watch()
    {
        ShowPace();
        var clicked = (GetAsyncKeyState(1) & 0x8001) != 0;
        if (GetForegroundWindow() == Handle) { used = true; return; }
        if (!RitualOverlay.GameInFront() || used || clicked && !Bounds.Contains(Cursor.Position)) Dismiss();
    }

    public void Dismiss()
    {
        watch.Stop();
        if (Visible) Hide();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Theme.Line);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { watch.Dispose(); web?.Dispose(); }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
}
