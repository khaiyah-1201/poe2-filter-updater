using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace Poe2FilterUpdater;

/// <summary>What the overlay needs to turn an item into a price.</summary>
sealed record RitualPrices(double Divine, string Unit, double Rate, double Defer, int MinListings)
{
    public double Worth(PricedItem i) => Divine > 0 ? i.Price / Divine : 0;
    public bool ShouldDefer(PricedItem i) => Worth(i) >= Defer;

    public string Text(PricedItem i)
    {
        // Few listings make a price a guess.
        var about = i.Listings < MinListings ? "~" : "";
        if (Worth(i) >= 1) return $"{about}{Number(Worth(i))} div";
        return $"{about}{Number(i.Price / Rate)} {(Unit == "Chaos" ? "c" : "ex")}";
    }

    static string Number(double v) => v >= 10 ? v.ToString("N0") : v >= 0.1 ? v.ToString("0.#") : "<0.1";
}

/// <summary>
/// Prices the items in the game's Ritual window and marks the ones to defer.
/// GGG allows reading the screen once per manual key press, so a picture is only ever taken in answer
/// to one, and nothing is sent to the game.
/// </summary>
sealed class RitualOverlay : Form
{
    const string GameTitle = "Path of Exile 2", Reading = "Reading prices...";
    static readonly Color Clear = Color.FromArgb(1, 2, 3), Mark = Color.FromArgb(60, 255, 130), Dark = Color.FromArgb(18, 17, 15);

    readonly System.Windows.Forms.Timer watch = new() { Interval = 250 };
    readonly HashSet<int> held = new();
    HashSet<int> openKeys = new();
    int rescanKey, delay, rerollDelay;
    bool rescanOnReroll;
    // Where the window was last seen. Kept while the prices are hidden, so a reroll is still noticed.
    RitualGrid? known;
    // Set while a picture is being read: rerolled again, or the prices are no longer wanted.
    bool again, cancelled;
    // Finished early when the rescan key is pressed during the wait.
    TaskCompletionSource? waiting;
    RitualScanner? scanner;
    RitualPrices? prices;
    IntPtr game;
    (RitualGrid Grid, List<RitualSpot> Spots)? result;
    string? message;
    DateTime hideAt, shownAt;
    bool scanning, listening, mouse;

    public RitualOverlay()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = TransparencyKey = Clear;
        DoubleBuffered = true;
        watch.Tick += (_, _) => { if (GetForegroundWindow() != game || DateTime.Now > hideAt) Dismiss(); };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x20 | 0x80 | 0x80000 | 0x08000000; // click-through, not in Alt+Tab, layered, never focused
            return p;
        }
    }

    /// <summary>Starts listening for the keys, or changes them.</summary>
    public void Start(HashSet<int> openKeys, int rescanKey, int delay, bool rescanOnReroll, int rerollDelay)
    {
        (this.openKeys, this.rescanKey, this.delay, this.rescanOnReroll, this.rerollDelay) = (openKeys, rescanKey, delay, rescanOnReroll, rerollDelay);
        ListenToMouse();
        if (!listening) listening = Listen(Keyboard, true);
    }

    public void Stop()
    {
        if (listening) Listen(Keyboard, false);
        listening = false;
        WindowClosed();
    }

    public void SetPrices(RitualScanner scanner, RitualPrices prices) => (this.scanner, this.prices) = (scanner, prices);
    public void SetPrices(RitualPrices prices) => this.prices = prices;

    // ----- keys -----

    const ushort Keyboard = 6, Mouse = 2;

    // Raw input only listens: unlike a hook or a hotkey it neither delays nor takes keys from the game.
    bool Listen(ushort device, bool on)
    {
        var d = new RawDevice { Page = 1, Usage = device, Flags = on ? 0x100 : 0x1, Target = on ? Handle : IntPtr.Zero };
        return RegisterRawInputDevices(new[] { d }, 1, Marshal.SizeOf<RawDevice>());
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xFF) ReadInput(m.LParam);
        base.WndProc(ref m);
    }

    void ReadInput(IntPtr input)
    {
        var header = 8 + 2 * IntPtr.Size;
        var size = 0;
        GetRawInputData(input, 0x10000003, null, ref size, header);
        if (size < header + 8 || size > 1024) return;
        var data = new byte[size];
        if (GetRawInputData(input, 0x10000003, data, ref size, header) != data.Length) return;
        switch (BitConverter.ToInt32(data, 0))
        {
            case 1 when size >= header + 8:
                var key = BitConverter.ToUInt16(data, header + 6);
                if ((BitConverter.ToUInt16(data, header + 2) & 1) != 0) held.Remove(key);
                else if (held.Add(key)) KeyPressed(key); // a held key repeats, but is one press
                break;
            case 0 when (BitConverter.ToUInt16(data, header + 4) & 1) != 0:
                MouseClicked();
                break;
        }
    }

    void KeyPressed(int key)
    {
        if (key == rescanKey)
        {
            if (waiting is { } w) w.TrySetResult();
            // Pressed while waiting for prices that have just appeared: keep them.
            else if (result is null || DateTime.Now - shownAt > TimeSpan.FromSeconds(1.5)) _ = Run(0, tellIfMissing: true);
        }
        else if (key is 16 or 17 or 18 or 119) return; // Shift, Ctrl, Alt and the usual screenshot key
        else if (key is 27 or 32) WindowClosed(); // Escape and Space close the game's windows
        // The game's key also closes the window, so with prices showing or on their way it only clears them.
        else if (openKeys.Contains(key))
        {
            if (result is not null || scanning) WindowClosed();
            else _ = Run(delay, tellIfMissing: false);
        }
    }

    // Clicks on items or the defer button keep the prices; rerolling or closing the window makes them wrong.
    void MouseClicked()
    {
        if (known is not { } grid || GetForegroundWindow() != game) return;
        Point at;
        Rectangle area;
        using (new RealPixels())
        {
            GetCursorPos(out at);
            area = ClientArea(game);
        }
        switch (grid.ClickAt(at.X - area.X, at.Y - area.Y))
        {
            case RitualClick.Reroll when rescanOnReroll:
                // Rerolled while still reading the last one: that picture is out of date.
                if (scanning) again = true;
                else _ = Run(rerollDelay, tellIfMissing: false, afterReroll: true);
                break;
            case RitualClick.Reroll:
                Dismiss();
                break;
            case RitualClick.Close:
                WindowClosed();
                break;
            case RitualClick.Outside:
                Dismiss();
                break;
        }
    }

    // One picture for the press, and one for each reroll clicked while it was being read.
    async Task Run(int wait, bool tellIfMissing, bool afterReroll = false)
    {
        if (scanning) return;
        await Scan(wait, tellIfMissing, afterReroll);
        while (again) await Scan(rerollDelay, tellIfMissing: false, afterReroll: true);
    }

    // The Ritual window is gone, so there is nothing left to notice.
    void WindowClosed()
    {
        known = null;
        again = false;
        cancelled = true;
        Dismiss();
    }

    // Clicks only matter while the window may be open.
    void ListenToMouse()
    {
        var want = listening && (result is not null || rescanOnReroll && known is not null);
        if (want == mouse) return;
        Listen(Mouse, want);
        mouse = want;
    }

    void Dismiss()
    {
        watch.Stop();
        result = null;
        message = null;
        ListenToMouse();
        if (Visible) Hide();
    }

    // ----- one press, one picture -----

    async Task Scan(int wait, bool tellIfMissing, bool afterReroll)
    {
        again = cancelled = false;
        var window = GetForegroundWindow();
        if (!IsGame(window)) return;
        scanning = true;
        var kind = afterReroll ? "reroll" : "key";
        try
        {
            var showing = Visible;
            Dismiss();
            game = window;
            // Sits above the Ritual window, so it may be in the picture. Our prices may not.
            if (afterReroll) ShowMessage(Reading, 10);
            // Gives the window time to open, and our own prices time to leave the screen.
            waiting = new();
            await Task.WhenAny(Task.Delay(wait), waiting.Task);
            waiting = null;
            if (showing) await Task.Delay(150);
            if (GetForegroundWindow() != window || cancelled || again) return;
            if (scanner is not { } s || prices is null)
            {
                if (tellIfMissing) ShowMessage("Prices are still loading. Try again in a moment.");
                return;
            }
            if (TakePicture(window) is not { } p) return;
            if (tellIfMissing) ShowMessage(Reading, 10);
            var last = afterReroll ? known : null;
            var found = await Task.Run(() =>
            {
                if (RitualScanner.FindGrid(p) is { } g) return (g.Grid, s.Read(p, g.Grid));
                // A tooltip can hide the lines. The window does not move, so look where it was.
                if (last is null) return ((RitualGrid, List<RitualSpot>)?)null;
                var spots = s.Read(p, last).Where(x => x.Item is not null).ToList();
                return spots.Count > 0 ? (last, spots) : null;
            });
            Log.Add($"Ritual scan ({kind}, {p.Width}x{p.Height}): " + (found is { } f ? $"{f.Item2.Count(x => x.Item is not null)} of {f.Item2.Count} named" : "no window found"));
            if (found is { } unread && unread.Item2.Any(x => x.Item is null))
                try { KeepPicture(p, unread.Item1); } catch (Exception e) { Log.Add("Ritual overlay: " + e.Message); }
            if (GetForegroundWindow() != window) return;
            if (found is null)
            {
                known = null;
                ListenToMouse();
                if (tellIfMissing) ShowMessage("No Ritual window found.");
                else Dismiss();
                return;
            }
            if (!listening || cancelled || again) return;
            message = null;
            shownAt = DateTime.Now;
            result = found;
            known = found.Value.Item1;
            ListenToMouse();
            Display(TimeSpan.FromMinutes(3));
        }
        catch (Exception e) { Log.Add("Ritual overlay: " + e.Message); }
        finally
        {
            waiting = null;
            scanning = false;
        }
    }

    // The part of the last picture with items it could not name, to find out why. Stays on this PC.
    static void KeepPicture(Pixels p, RitualGrid g)
    {
        var area = Rectangle.Intersect(new(0, 0, p.Width, p.Height), Rectangle.Round(new RectangleF((float)(g.X - g.Cell), (float)(g.Y - 2 * g.Cell), (float)(14 * g.Cell), (float)(14 * g.Cell))));
        if (area.Width < 1 || area.Height < 1) return;
        using var b = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        var d = b.LockBits(new(0, 0, area.Width, area.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        for (var y = 0; y < area.Height; y++) Marshal.Copy(p.Argb, (area.Y + y) * p.Width + area.X, d.Scan0 + y * d.Stride, area.Width);
        b.UnlockBits(d);
        b.Save(Path.Combine(Settings.Folder, "ritual-unread.png"), ImageFormat.Png);
    }

    void ShowMessage(string text, int seconds = 3)
    {
        message = text;
        Display(TimeSpan.FromSeconds(seconds));
    }

    void Display(TimeSpan time)
    {
        hideAt = DateTime.Now + time;
        using (new RealPixels())
        {
            var area = ClientArea(game);
            Show();
            SetWindowPos(Handle, new IntPtr(-1), area.X, area.Y, area.Width, area.Height, 0x10); // on top, not focused
        }
        Invalidate();
        Update(); // at once, or the last picture stays up for a moment
        watch.Start();
    }

    static bool IsGame(IntPtr window)
    {
        var title = new StringBuilder(64);
        GetWindowText(window, title, title.Capacity);
        return title.ToString() == GameTitle;
    }

    static Rectangle ClientArea(IntPtr window)
    {
        GetClientRect(window, out var r);
        var corner = new Point();
        ClientToScreen(window, ref corner);
        return new(corner.X, corner.Y, r.Right, r.Bottom);
    }

    static Pixels? TakePicture(IntPtr window)
    {
        using var _ = new RealPixels();
        var area = ClientArea(window);
        if (area.Width < 400 || area.Height < 300) return null;
        using var b = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(b)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
        return ToPixels(b);
    }

    public static Pixels ToPixels(Bitmap b)
    {
        var d = b.LockBits(new(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var a = new int[b.Width * b.Height];
        Marshal.Copy(d.Scan0, a, 0, a.Length);
        b.UnlockBits(d);
        return new(b.Width, b.Height, a);
    }

    // ----- drawing -----

    protected override void OnPaint(PaintEventArgs e)
    {
        if (message is not null) DrawMessage(e.Graphics, message, ClientSize);
        else if (result is { } r && prices is not null) Draw(e.Graphics, r.Grid, r.Spots, prices, ClientSize);
    }

    static Font PixelFont(double size, FontStyle style = FontStyle.Bold) => new("Segoe UI", (float)Math.Max(10, size), style, GraphicsUnit.Pixel);

    // Smoothed text would mix with the see-through colour, so all text sits on a solid box.
    static void DrawTag(Graphics g, string text, Font f, Color ink, Color back, Rectangle cell)
    {
        var size = TextRenderer.MeasureText(g, text, f, Size.Empty, TextFormatFlags.NoPadding);
        var box = new Rectangle(cell.X + (cell.Width - size.Width - 4) / 2, cell.Bottom - size.Height - 1, size.Width + 4, size.Height);
        using var b = new SolidBrush(back);
        g.FillRectangle(b, box);
        TextRenderer.DrawText(g, text, f, box, ink, back, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    static void DrawMessage(Graphics g, string text, Size area)
    {
        using var f = PixelFont(area.Height / 50.0);
        DrawTag(g, $"  {text}  ", f, Color.White, Dark, new Rectangle(0, 0, area.Width, area.Height / 6));
    }

    public static void Draw(Graphics g, RitualGrid grid, List<RitualSpot> spots, RitualPrices prices, Size area)
    {
        var cell = grid.Cell;
        using var small = PixelFont(cell * 0.25);
        using var normal = PixelFont(cell * 0.34);
        var defer = spots.Where(s => s.Item is not null && prices.ShouldDefer(s.Item)).OrderByDescending(s => s.Item!.Price).ToList();

        foreach (var s in spots.Except(defer).Concat(defer))
        {
            var box = Rectangle.Round(new RectangleF((float)(grid.X + s.Column * cell), (float)(grid.Y + s.Row * cell), (float)(s.W * cell), (float)(s.H * cell)));
            if (s.Item is null) DrawTag(g, "?", small, Color.Silver, Dark, box);
            else if (!defer.Contains(s)) DrawTag(g, prices.Text(s.Item), small, Color.Silver, Dark, box);
            else
            {
                using var pen = new Pen(Mark, Math.Max(3, (int)(cell / 12))) { Alignment = System.Drawing.Drawing2D.PenAlignment.Inset };
                g.DrawRectangle(pen, box);
                DrawTag(g, prices.Text(s.Item), small, Color.Black, Mark, box);
            }
        }

        // The list goes beside the window: to its right, or to its left when there is no room.
        var lines = defer.GroupBy(s => s.Item!).Select(x => (Name: x.Key.Name + (x.Count() > 1 ? $" x{x.Count()}" : ""), Price: prices.Text(x.Key))).Take(8).ToList();
        var line = (int)(cell * 0.55);
        var width = (int)(cell * 7);
        var left = (int)(grid.X + cell * 13.4);
        if (left + width > area.Width) left = Math.Max(0, (int)(grid.X - cell * 1.4) - width);
        var panel = new Rectangle(left, (int)grid.Y, width, line * (Math.Max(1, lines.Count) + 1) + line / 2);
        using (var back = new SolidBrush(Dark)) g.FillRectangle(back, panel);
        using (var pen = new Pen(lines.Count > 0 ? Mark : Color.Gray)) g.DrawRectangle(pen, panel);
        var row = new Rectangle(panel.X + line / 2, panel.Y + line / 4, panel.Width - line, line);
        TextRenderer.DrawText(g, lines.Count > 0 ? "DEFER THESE" : "NOTHING TO DEFER", normal, row, lines.Count > 0 ? Mark : Color.Silver, Dark, TextFormatFlags.VerticalCenter);
        using var text = PixelFont(cell * 0.31, FontStyle.Regular);
        if (lines.Count == 0)
        {
            row.Y += line;
            TextRenderer.DrawText(g, $"Nothing here is worth {prices.Defer:0.##}+ Divine", text, row, Color.Silver, Dark, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        foreach (var (name, price) in lines)
        {
            row.Y += line;
            var w = TextRenderer.MeasureText(g, price, text).Width;
            TextRenderer.DrawText(g, price, text, row, Mark, Dark, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, name, text, new Rectangle(row.X, row.Y, row.Width - w, row.Height), Color.White, Dark, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) watch.Dispose();
        base.Dispose(disposing);
    }

    // ----- Windows -----

    /// <summary>Uses the screen's real pixels in this block, whatever each monitor's scaling is.</summary>
    readonly struct RealPixels : IDisposable
    {
        readonly IntPtr before;
        public RealPixels() => before = SetThreadDpiAwarenessContext(new IntPtr(-4));
        public void Dispose() { if (before != IntPtr.Zero) SetThreadDpiAwarenessContext(before); }
    }

    [StructLayout(LayoutKind.Sequential)] struct RawDevice { public ushort Page, Usage; public int Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterRawInputDevices(RawDevice[] devices, int count, int size);
    [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr input, int command, byte[]? data, ref int size, int headerSize);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Rect r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Point p);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, int flags);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
}
