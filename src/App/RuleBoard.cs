using System.Drawing.Drawing2D;

namespace Poe2Multitool;

/// <summary>
/// The filter as bars of categories that open into rows of rules, laid out like FilterBlade.
/// It draws everything itself except the controls of the one rule whose look is being edited.
/// </summary>
sealed class RuleBoard : ScrollableControl
{
    enum Kind { Group, Category, Hint, Heading, Rule, Note, Items, Look, Add }
    sealed record Row(Kind Kind, FilterCategory Category, string Text, FilterRule? Rule, int Y, int Height);
    sealed record Dragged(FilterRule From, string Item);

    public static readonly Color Open = Color.FromArgb(17, 17, 18);
    static readonly Color Bar = Color.FromArgb(9, 21, 74), BarHot = Color.FromArgb(14, 30, 98), BarOff = Color.FromArgb(5, 14, 36),
        Black = Color.FromArgb(4, 4, 5), Tick = Color.FromArgb(22, 130, 165), Key = Color.FromArgb(14, 45, 100), KeyHot = Color.FromArgb(24, 66, 140), Blue = Color.FromArgb(70, 150, 255);
    static readonly Font Big = new("Segoe UI Semibold", 13f), Middle = new("Segoe UI Semibold", 12f), RowFont = new("Segoe UI Semibold", 10f), Tiny = new("Segoe UI Semibold", 8.5f);
    static readonly Font Glyphs = new(FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets", 11f);
    const string Brush = "\uE790", Speaker = "\uE767";

    readonly Settings settings;
    readonly ItemArt art;
    readonly Func<UpdateResult?> last;
    readonly RuleDetail detail = new() { Visible = false };
    readonly ToolTip tip = new();

    readonly HashSet<string> open = new(), openHeadings = new(), openItems = new();
    List<Row> rows = new();
    List<FilterRule> all = new();
    string find = "", styling = "", tipText = "";
    bool editedOnly;
    Point mouse = new(-1, -1), pressed;
    (FilterRule Rule, string Item)? grabbed;
    FilterRule? target;

    public event Action? Changed;

    public RuleBoard(Settings settings, ItemArt art, Func<UpdateResult?> last)
    {
        (this.settings, this.art, this.last) = (settings, art, last);
        DoubleBuffered = true;
        ResizeRedraw = true;
        AutoScroll = true;
        AllowDrop = true;
        TabStop = true;
        AccessibleName = "Filter rules";
        BackColor = Theme.Back;
        SetStyle(ControlStyles.Selectable, true);
        Theme.DarkScroll(this);
        Controls.Add(detail);
        art.Arrived += Invalidate;
        detail.Edited += (r, change) => { FilterEditor.Change(settings.Rules, r, change); Edited(); };
        detail.Renamed += (r, name) => { if (OwnOf(r) is { } own) own.Name = name; Edited(); };
        detail.Reset += r => { Forget(r); Edited(); };
        detail.SizeChanged += (_, _) => { if (detail.Visible) Arrange(); };
    }

    FilterRule[] rules = Array.Empty<FilterRule>();

    /// <summary>The rules of the filter, without the user's changes.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<FilterRule> Rules
    {
        get => rules;
        set { rules = value.ToArray(); Gather(); Arrange(); }
    }

    /// <summary>Whether the search left nothing to show.</summary>
    public bool IsEmpty => rows.Count == 0;

    // The user's edits with the moves by price, and what each item is worth in Divine Orbs.
    Dictionary<string, RuleEdit> edits = new();
    Dictionary<string, double> worth = new();
    HashSet<string> adjustable = new();

    void Gather()
    {
        all = settings.OwnRules.Select(FilterEditor.Blank).Concat(rules).ToList();
        adjustable = AutoTiers.CategoriesOf(rules);
        var prices = last();
        edits = prices is null ? new(settings.Rules) : AutoTiers.Edits(rules, settings, prices.Items, prices.DivinePrice, art.Addresses.Keys.ToHashSet());
        worth = prices is null ? new() : prices.Items.GroupBy(AutoTiers.Id).ToDictionary(g => g.Key, g => g.Max(i => i.Price) / prices.DivinePrice);
    }

    public void Refill() { Gather(); Arrange(); }

    bool IsAuto(FilterCategory c) => adjustable.Contains(c.Name) && !settings.AutoOff.Contains(c.Name);

    void ToggleAuto(FilterCategory c)
    {
        if (!settings.AutoOff.Remove(c.Name)) settings.AutoOff.Add(c.Name);
        Edited();
    }

    CustomRule? OwnOf(FilterRule r) => settings.OwnRules.FirstOrDefault(o => o.Key == r.Key);
    static bool IsOwn(FilterRule r) => r.Key.StartsWith(FilterEditor.Own + " ");
    static FilterCategory CategoryOf(FilterRule r) => IsOwn(r) ? FilterLayout.Categories.FirstOrDefault(c => c.Name == r.Section) ?? FilterLayout.Categories[^1] : FilterLayout.Of(r);
    string NameOf(FilterRule r) => OwnOf(r) is { } own ? own.Name == "" ? "New rule" : own.Name : FilterLayout.Name(r);
    FilterRule Now(FilterRule r) => FilterEditor.With(r, edits.GetValueOrDefault(r.Key));
    bool IsEdited(FilterRule r) => settings.Rules.ContainsKey(r.Key);
    static string Id(FilterRule r, string item) => AutoTiers.Id(item, r.IsUnique);
    /// <summary>Items the user chose a tier for on the Prices page.</summary>
    List<string> ChosenIn(FilterCategory c) => settings.ItemTiers.Count == 0 ? new()
        : all.Where(r => AutoTiers.Of(r) is not null && CategoryOf(r) == c).SelectMany(r => Now(r).Items!.Select(i => Id(r, i))).Where(settings.ItemTiers.ContainsKey).Distinct().ToList();
    // The valuable items first, as those are the ones people look for.
    List<string> ItemsOf(FilterRule now) => now.Items!.OrderByDescending(i => find != "" && Has(i)).ThenByDescending(i => worth.GetValueOrDefault(Id(now, i))).ThenBy(i => i, StringComparer.Ordinal).ToList();
    bool Has(string text) => text.Contains(find, StringComparison.OrdinalIgnoreCase);

    public void Find(string text, bool onlyEdited)
    {
        (find, editedOnly) = (text, onlyEdited);
        AutoScrollPosition = Point.Empty;
        Arrange();
    }

    public void ResetAll()
    {
        settings.Rules.Clear();
        settings.OwnRules.Clear();
        settings.ItemTiers.Clear();
        styling = "";
        Edited();
    }

    void Forget(FilterRule r)
    {
        settings.Rules.Remove(r.Key);
        settings.OwnRules.RemoveAll(o => o.Key == r.Key);
        if (styling == r.Key && IsOwn(r)) styling = "";
    }

    void Edited()
    {
        Gather();
        Arrange();
        Changed?.Invoke();
    }

    // ----- layout -----

    int Pad => Theme.Px(14);
    Rectangle Place(Row r) => new(0, r.Y + AutoScrollPosition.Y, ClientSize.Width, r.Height);
    Rectangle ChipPlace(Row r, int index)
    {
        var (columns, width) = Chips();
        return new(Pad * 2 + index % columns * (width + Theme.Px(6)), r.Y + AutoScrollPosition.Y + Theme.Px(4) + index / columns * Theme.Px(40), width, Theme.Px(34));
    }
    (int Columns, int Width) Chips()
    {
        var room = ClientSize.Width - Pad * 4;
        var columns = Math.Max(1, room / Theme.Px(200));
        return (columns, room / columns - Theme.Px(6));
    }

    void Arrange()
    {
        var y = 0;
        var made = new List<Row>();
        void Add(Kind kind, FilterCategory c, int height, string text = "", FilterRule? rule = null)
        {
            made.Add(new(kind, c, text, rule, y, height));
            y += height;
        }

        var filtering = find != "" || editedOnly;
        var group = "";
        foreach (var c in rules.Length == 0 ? Array.Empty<FilterCategory>() : FilterLayout.Categories)
        {
            var mine = all.Where(r => CategoryOf(r) == c && (FilterLayout.Shown(r) || IsEdited(r))).ToList();
            if (editedOnly) mine = mine.Where(r => IsEdited(r) || IsOwn(r)).ToList();
            if (find != "") mine = mine.Where(r => Has(NameOf(r)) || Has(FilterLayout.Kind(r)) || Has(c.Name) || Now(r).Items?.Any(Has) == true).ToList();
            if (filtering && mine.Count == 0) continue;
            if (group != c.Group) Add(Kind.Group, c, Theme.Px(46), group = c.Group);
            Add(Kind.Category, c, Theme.Px(58), c.Name);
            if (!filtering && !open.Contains(c.Name)) continue;

            if (!filtering) Add(Kind.Hint, c, Theme.Px(38), IsAuto(c) ? AutoHint(c)
                : c.Types.Length == 0 ? "Add a rule here to pick out bases you are looking for. Your rules go before all others."
                : "Click the checkmark to show or hide. Click a row to see its items, then drag them to another tier. The palette changes its look.");
            var kinds = mine.GroupBy(r => IsOwn(r) ? "Your rules" : FilterLayout.Kind(r)).ToList();
            foreach (var k in kinds)
            {
                var heading = $"{c.Name}|{k.Key}";
                // Long categories start with only their headings, or they would run on for pages.
                var folds = mine.Count > 25 && kinds.Count > 1;
                if (kinds.Count > 1 || filtering && k.Key != c.Name) Add(Kind.Heading, c, Theme.Px(36), k.Key);
                if (folds && !filtering && !openHeadings.Contains(heading)) continue;
                foreach (var r in k)
                {
                    Add(Kind.Rule, c, Theme.Px(48), rule: r);
                    var now = Now(r);
                    if (openItems.Contains(r.Key) && now.Items is not null)
                    {
                        if (IsOwn(r)) Add(Kind.Note, c, Theme.Px(24), OwnNote, r);
                        Add(Kind.Items, c, ((now.Items.Count + Chips().Columns) / Chips().Columns) * Theme.Px(40) + Theme.Px(10), rule: r);
                    }
                    if (styling != r.Key) continue;
                    detail.Fill(r, now, OwnOf(r)?.Name, IsEdited(r), IsOwn(r) && !openItems.Contains(r.Key) ? OwnNote : "");
                    Add(Kind.Look, c, detail.PreferredSize.Height + Theme.Px(8), rule: r);
                }
            }
            if (!filtering && c.OwnRules != OwnRule.None) Add(Kind.Add, c, Theme.Px(52));
        }
        rows = made;
        AutoScrollMinSize = new Size(0, y + Theme.Px(10));
        var look = rows.FirstOrDefault(r => r.Kind == Kind.Look);
        if (look is not null) detail.Bounds = new(new Point(Pad * 2, look.Y + AutoScrollPosition.Y), detail.PreferredSize);
        detail.Visible = look is not null;
        Invalidate();
    }

    const string OwnNote = "Goes before every other rule.";

    string AutoHint(FilterCategory c) => c.OwnRules == OwnRule.Uniques
        ? $"Sorted by price: T1 from {settings.AutoS} Divine, T2 from {settings.AutoA}, T3 from {settings.AutoB}, the rest low value. Drag one and it stays where you put it."
        : $"Sorted by price: S from {settings.AutoS} Divine, A from {settings.AutoA}, B from {settings.AutoB}, C from {settings.AutoC}, the rest D. Drag one and it stays where you put it.";

    protected override void OnResize(EventArgs e) { base.OnResize(e); if (rules.Length > 0) Arrange(); }
    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
    // Clicking into the open rule must not make the page jump.
    protected override Point ScrollToControl(Control c) => DisplayRectangle.Location;

    // ----- parts of a row -----

    static Rectangle Bar1(Rectangle p) => new(p.X, p.Y + Theme.Px(4), p.Width - Theme.Px(6), p.Height - Theme.Px(8));
    static Rectangle ResetPlace(Rectangle p) { var b = Bar1(p); return new(b.Right - Theme.Px(86), b.Y + (b.Height - Theme.Px(30)) / 2, Theme.Px(76), Theme.Px(30)); }
    static Rectangle AutoPlace(Rectangle p) { var reset = ResetPlace(p); return new(reset.X - Theme.Px(220), reset.Y, Theme.Px(120), reset.Height); }
    Rectangle RuleBar(Rectangle p) => new(Pad, p.Y + Theme.Px(3), p.Width - Pad * 2 - Theme.Px(6), p.Height - Theme.Px(6));
    Rectangle CheckPlace(Rectangle p) { var b = RuleBar(p); var d = Theme.Px(28); return new(b.X + Theme.Px(8), b.Y + (b.Height - d) / 2, d, d); }
    Rectangle LabelPlace(Rectangle p) { var b = RuleBar(p); var w = Math.Clamp(b.Width / 4, Theme.Px(150), Theme.Px(250)); return new(b.Right - Theme.Px(62) - w, b.Y + Theme.Px(6), w, b.Height - Theme.Px(12)); }
    Rectangle BrushPlace(Rectangle p) { var l = LabelPlace(p); return new(l.X - Theme.Px(36), l.Y, Theme.Px(30), l.Height); }
    static Rectangle AddPlace(Rectangle p) => new(p.X + (p.Width - Theme.Px(116)) / 2, p.Y + Theme.Px(8), Theme.Px(116), Theme.Px(32));

    // ----- drawing -----

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        foreach (var r in rows)
        {
            var p = Place(r);
            if (p.Bottom < 0 || p.Y > ClientSize.Height) continue;
            // What is inside an open category stands on a lighter ground.
            if (r.Kind is not (Kind.Group or Kind.Category)) Fill(g, Open, new(0, p.Y, p.Width - Theme.Px(6), p.Height));
            switch (r.Kind)
            {
                case Kind.Group: Write(g, r.Text, Big, p, Theme.Text, TextFormatFlags.HorizontalCenter); break;
                case Kind.Category: DrawCategory(g, r, p); break;
                case Kind.Hint:
                    var hint = new Rectangle(Pad, p.Y + Theme.Px(5), p.Width - Pad * 2 - Theme.Px(6), p.Height - Theme.Px(10));
                    Fill(g, Black, hint);
                    Write(g, r.Text, Theme.Small, Rectangle.Inflate(hint, -Theme.Px(8), 0), Theme.Dim);
                    break;
                case Kind.Heading: DrawHeading(g, r, p); break;
                case Kind.Rule: DrawRule(g, r, p); break;
                case Kind.Note: Write(g, r.Text, Theme.Small, new(Pad * 2, p.Y, p.Width - Pad * 4, p.Height), Theme.Accent); break;
                case Kind.Items: DrawItems(g, r); break;
                case Kind.Add: Button(g, "Add rule", AddPlace(p)); break;
            }
        }
    }

    static void Fill(Graphics g, Color c, Rectangle r) { using var b = new SolidBrush(c); g.FillRectangle(b, r); }
    static void Edge(Graphics g, Color c, Rectangle r) { using var p = new Pen(c); g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1); }
    static void Write(Graphics g, string text, Font f, Rectangle r, Color c, TextFormatFlags align = TextFormatFlags.Left) =>
        TextRenderer.DrawText(g, text, f, r, c, align | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

    void Button(Graphics g, string text, Rectangle r)
    {
        Fill(g, r.Contains(mouse) ? KeyHot : Key, r);
        Edge(g, Color.FromArgb(40, 80, 150), r);
        Write(g, text, Tiny, r, Color.White, TextFormatFlags.HorizontalCenter);
    }

    int ChangesIn(FilterCategory c) => all.Count(r => CategoryOf(r) == c && (IsEdited(r) || IsOwn(r))) + ChosenIn(c).Count;

    void DrawCategory(Graphics g, Row r, Rectangle p)
    {
        var b = Bar1(p);
        var isOpen = open.Contains(r.Category.Name) || find != "" || editedOnly;
        var changes = ChangesIn(r.Category);
        Fill(g, isOpen ? Black : b.Contains(mouse) ? BarHot : Bar, b);
        if (isOpen || changes > 0) Edge(g, isOpen ? Theme.Off : Blue, b);
        art.Draw(g, r.Category.Picture, new(b.X + Theme.Px(8), b.Y + Theme.Px(4), b.Height - Theme.Px(8), b.Height - Theme.Px(8)));
        var reset = ResetPlace(p);
        Write(g, r.Text, Middle, new(b.X + Theme.Px(62), b.Y, AutoPlace(p).X - b.X - Theme.Px(70), b.Height), Color.White);
        if (adjustable.Contains(r.Category.Name))
        {
            var auto = AutoPlace(p);
            DrawCheck(g, new(auto.X, auto.Y + Theme.Px(4), Theme.Px(22), Theme.Px(22)), IsAuto(r.Category));
            Write(g, "Auto adjust", Tiny, new(auto.X + Theme.Px(27), auto.Y, auto.Width - Theme.Px(27), auto.Height), auto.Contains(mouse) ? Color.White : Theme.Text);
        }
        if (changes == 0) return;
        Write(g, changes == 1 ? "1 change" : $"{changes} changes", Tiny, new(reset.X - Theme.Px(100), b.Y, Theme.Px(90), b.Height), Blue, TextFormatFlags.Right);
        Button(g, "RESET", reset);
    }

    void DrawHeading(Graphics g, Row r, Rectangle p)
    {
        var folds = Folds(r);
        var x = Pad;
        if (folds)
        {
            var isOpen = openHeadings.Contains($"{r.Category.Name}|{r.Text}") || find != "" || editedOnly;
            Theme.Chevron(g, Pad + Theme.Px(8), p.Y + p.Height / 2f + Theme.Px(3), up: isOpen, Theme.Dim);
            x += Theme.Px(22);
        }
        Write(g, r.Text, RowFont, new(x, p.Y + Theme.Px(6), p.Width - x - Pad, p.Height - Theme.Px(6)), folds && p.Contains(mouse) ? Theme.Text : Theme.Dim);
    }

    bool Folds(Row r)
    {
        var mine = all.Where(x => CategoryOf(x) == r.Category && (FilterLayout.Shown(x) || IsEdited(x))).ToList();
        return find == "" && !editedOnly && mine.Count > 25;
    }

    void DrawRule(Graphics g, Row r, Rectangle p)
    {
        var was = r.Rule!;
        var now = Now(was);
        var shown = now.State == RuleState.Show;
        var b = RuleBar(p);
        var on = target?.Key == was.Key;
        Fill(g, on ? KeyHot : b.Contains(mouse) ? shown ? BarHot : Bar : shown ? Bar : BarOff, b);
        if (on) Edge(g, Theme.Accent, b);

        var check = CheckPlace(p);
        DrawCheck(g, check, shown);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var label = LabelPlace(p);
        var brush = BrushPlace(p);
        int picture = Theme.Px(30), pictures = now.Items is null ? 0 : picture * 4 + Theme.Px(44), left = check.Right + Theme.Px(10);
        var room = brush.X - left - Theme.Px(8);
        // In a narrow window the pictures make way for the name.
        if (room < pictures + Theme.Px(150)) pictures = 0;
        var name = NameOf(was);
        Write(g, name.ToUpperInvariant(), RowFont, new(left, b.Y, room - pictures, b.Height), shown ? Color.White : Theme.Dim);
        if (IsEdited(was))
        {
            var x = left + Math.Min(TextRenderer.MeasureText(name.ToUpperInvariant(), RowFont).Width, room - pictures - Theme.Px(10));
            using var dot = new SolidBrush(Blue);
            g.FillEllipse(dot, x, b.Y + b.Height / 2f - Theme.Px(3), Theme.Px(6), Theme.Px(6));
        }
        g.SmoothingMode = SmoothingMode.None;

        List<string>? items = now.Items is null ? null : ItemsOf(now);
        if (pictures > 0)
        {
            var x = brush.X - Theme.Px(8) - pictures;
            foreach (var i in items!.Take(4)) { art.Draw(g, i, new(x, b.Y + (b.Height - picture) / 2, picture, picture), shown ? 1 : 0.55f); x += picture; }
            if (items!.Count > 4) Write(g, $"+{items.Count - 4}", Tiny, new(x, b.Y, Theme.Px(44), b.Height), shown ? Color.White : Theme.Dim);
        }
        Write(g, Brush, Glyphs, brush, styling == was.Key ? Theme.Accent : brush.Contains(mouse) ? Color.White : Theme.Dim, TextFormatFlags.HorizontalCenter);

        LabelArt.Tile(g, label, now.Look, items?.FirstOrDefault() ?? name, faded: !shown);
        var end = new Rectangle(label.Right + Theme.Px(6), b.Y, Theme.Px(24), b.Height);
        if (shown && now.Look.Sound is not null) Write(g, Speaker, Glyphs, end, Theme.Text, TextFormatFlags.HorizontalCenter);
        if (shown) LabelArt.MapIcon(g, now.Look.Icon, new(end.Right + Theme.Px(2), b.Y + (b.Height - Theme.Px(22)) / 2, Theme.Px(22), Theme.Px(22)));
    }

    static void DrawCheck(Graphics g, Rectangle check, bool on)
    {
        Fill(g, on ? Tick : Key, check);
        Edge(g, Color.FromArgb(70, 110, 170), check);
        var inner = Rectangle.Inflate(check, -check.Width / 4, -check.Width / 4);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Color.White, Math.Max(1.5f, Theme.Px(2) * 0.8f));
        g.DrawRectangle(pen, inner);
        if (on) g.DrawLines(pen, new[] { new PointF(inner.X + inner.Width * 0.2f, inner.Y + inner.Height * 0.5f), new PointF(inner.X + inner.Width * 0.45f, inner.Y + inner.Height * 0.75f), new PointF(inner.X + inner.Width * 0.85f, inner.Y + inner.Height * 0.2f) });
    }

    void DrawItems(Graphics g, Row r)
    {
        var now = Now(r.Rule!);
        var items = ItemsOf(now);
        for (var i = 0; i <= items.Count; i++)
        {
            var p = ChipPlace(r, i);
            if (p.Bottom < 0 || p.Y > ClientSize.Height) continue;
            if (i == items.Count) { Button(g, "+ Add item", p); continue; }
            var added = settings.Rules.GetValueOrDefault(r.Rule!.Key)?.Add.Contains(items[i]) == true || settings.ItemTiers.ContainsKey(Id(now, items[i]));
            Fill(g, p.Contains(mouse) ? Theme.Line : Theme.Surface, p);
            if (added || find != "" && Has(items[i])) Edge(g, added ? Blue : Theme.Accent, p);
            art.Draw(g, items[i], new(p.X + Theme.Px(3), p.Y + Theme.Px(3), Theme.Px(28), Theme.Px(28)));
            Write(g, items[i], Theme.Small, new(p.X + Theme.Px(35), p.Y, p.Width - Theme.Px(38), p.Height), Theme.Text);
        }
    }

    // ----- mouse and keys -----

    Row? RowAt(Point at) => rows.FirstOrDefault(r => Place(r).Contains(at));

    string? ItemAt(Row r, Point at, out bool add)
    {
        add = false;
        if (r.Kind != Kind.Items) return null;
        var items = ItemsOf(Now(r.Rule!));
        for (var i = 0; i <= items.Count; i++)
            if (ChipPlace(r, i).Contains(at)) { add = i == items.Count; return add ? null : items[i]; }
        return null;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        pressed = e.Location;
        grabbed = e.Button == MouseButtons.Left && RowAt(e.Location) is { Kind: Kind.Items } r && ItemAt(r, e.Location, out _) is { } item ? (r.Rule!, item) : null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        mouse = e.Location;
        var size = SystemInformation.DragSize;
        if (grabbed is { } it && e.Button == MouseButtons.Left && (Math.Abs(e.X - pressed.X) > size.Width || Math.Abs(e.Y - pressed.Y) > size.Height))
        {
            grabbed = null;
            DoDragDrop(new DataObject(typeof(Dragged).FullName!, new Dragged(it.Rule, it.Item)), DragDropEffects.Move);
            target = null;
            Invalidate();
            return;
        }
        var row = RowAt(e.Location);
        var clickable = row is not null && (row.Kind is Kind.Category or Kind.Rule || row.Kind == Kind.Heading && Folds(row) || row.Kind == Kind.Add && AddPlace(Place(row)).Contains(mouse) || row.Kind == Kind.Items && (ItemAt(row, mouse, out var add) is not null || add));
        Cursor = clickable ? Cursors.Hand : Cursors.Default;
        var says = row?.Kind switch
        {
            Kind.Rule when CheckPlace(Place(row)).Contains(mouse) => Now(row.Rule!).State == RuleState.Show ? "Shown. Click to hide." : "Click to show",
            Kind.Rule when BrushPlace(Place(row)).Contains(mouse) || LabelPlace(Place(row)).Contains(mouse) => "Change the look, sound and limits",
            Kind.Category when adjustable.Contains(row.Category.Name) && AutoPlace(Place(row)).Contains(mouse) => "Keep items in the tier their current price asks for",
            Kind.Items when ItemAt(row, mouse, out _) is { } item => $"{item}{Worth(row.Rule!, item)}\nDrag to another tier, or right-click",
            _ => ""
        };
        if (says != tipText) tip.SetToolTip(this, tipText = says);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); mouse = new(-1, -1); Invalidate(); }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        grabbed = null;
        if (Math.Abs(e.X - pressed.X) > Theme.Px(6) || Math.Abs(e.Y - pressed.Y) > Theme.Px(6) || RowAt(e.Location) is not { } r) return;
        var p = Place(r);
        if (r.Kind == Kind.Items)
        {
            var item = ItemAt(r, e.Location, out var add);
            if (add) PickItem(r.Rule!);
            else if (item is not null) ItemMenu(r.Rule!, item).Show(this, e.Location);
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        switch (r.Kind)
        {
            case Kind.Category when ResetPlace(p).Contains(e.Location) && ChangesIn(r.Category) > 0: ResetCategory(r.Category); break;
            case Kind.Category when adjustable.Contains(r.Category.Name) && AutoPlace(p).Contains(e.Location): ToggleAuto(r.Category); break;
            case Kind.Category when find == "" && !editedOnly: Toggle(open, r.Category.Name); break;
            case Kind.Heading when Folds(r): Toggle(openHeadings, $"{r.Category.Name}|{r.Text}"); break;
            case Kind.Add when AddPlace(p).Contains(e.Location): AddRule(r.Category); break;
            case Kind.Rule when CheckPlace(p).Contains(e.Location): Check(r.Rule!); break;
            case Kind.Rule when Now(r.Rule!).Items is null || e.X >= BrushPlace(p).X: Style(r.Rule!); break;
            case Kind.Rule: Toggle(openItems, r.Rule!.Key); break;
        }
    }

    string Worth(FilterRule r, string item)
    {
        var id = Id(r, item);
        return (worth.TryGetValue(id, out var w) && w > 0 ? $"\n{w:0.####} Divine" : "") + (settings.ItemTiers.GetValueOrDefault(id) == AutoTiers.Hide ? "\nYou chose to hide this item" : "");
    }

    void Toggle(HashSet<string> set, string key)
    {
        if (!set.Remove(key)) set.Add(key);
        Arrange();
    }

    void Style(FilterRule r)
    {
        styling = styling == r.Key ? "" : r.Key;
        Arrange();
    }

    void Check(FilterRule r)
    {
        if (!r.CanSwitchOn || Now(r).Items is { Count: 0 }) { System.Media.SystemSounds.Beep.Play(); return; }
        var now = Now(r).State;
        // A rule the filter itself had switched off goes back to that, and a look on its own can only be on or off.
        var next = now != RuleState.Show ? RuleState.Show : r.State != RuleState.Show ? r.State : r.IsDecorator ? RuleState.Off : RuleState.Hide;
        FilterEditor.Change(settings.Rules, r, e => e.State = next);
        Edited();
    }

    void ResetCategory(FilterCategory c)
    {
        var mine = all.Where(r => CategoryOf(r) == c && (IsEdited(r) || IsOwn(r))).ToList();
        var own = mine.Count(IsOwn);
        var chosen = ChosenIn(c);
        var text = $"Undo your changes in {c.Name}{(chosen.Count > 0 ? ", and the tiers you chose for items" : "")}{(own == 0 ? "" : $", and delete the {own} rule{(own == 1 ? "" : "s")} you added there")}? This cannot be undone.";
        if (MessageBox.Show(FindForm(), text, "Reset", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK) return;
        foreach (var r in mine) Forget(r);
        foreach (var id in chosen) settings.ItemTiers.Remove(id);
        Edited();
    }

    void AddRule(FilterCategory c)
    {
        var own = new CustomRule { Id = settings.OwnRules.Select(r => r.Id).DefaultIfEmpty(0).Max() + 1, Category = c.Name };
        own.Name = $"Rule {own.Id}";
        // Left from a rule deleted by hand in the settings file.
        settings.Rules.Remove(own.Key);
        settings.OwnRules.Add(own);
        openHeadings.Add($"{c.Name}|Your rules");
        openItems.Add(own.Key);
        Edited();
        if (rows.FirstOrDefault(r => r.Rule?.Key == own.Key) is { } row) AutoScrollPosition = new(0, Math.Max(0, row.Y - Theme.Px(120)));
        Arrange();
    }

    void PickItem(FilterRule r)
    {
        using var picker = new ItemPicker(art.Addresses.Keys, art, NameOf(r));
        if (picker.ShowDialog(FindForm()) == DialogResult.OK && picker.Picked is { } item) AddItem(r, item);
    }

    void AddItem(FilterRule r, string item)
    {
        if (!IsOwn(r)) settings.ItemTiers.Remove(Id(r, item));
        FilterEditor.AddItem(settings.Rules, all, r, item, IsAuto(CategoryOf(r)));
        Edited();
    }

    ContextMenuStrip ItemMenu(FilterRule from, string item)
    {
        var menu = new ContextMenuStrip { Renderer = Theme.Menu, ForeColor = Theme.Text, ShowImageMargin = false };
        menu.Items.Add(new ToolStripMenuItem(item) { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        foreach (var to in all.Where(t => FilterEditor.CanMove(from, t) && FilterLayout.Shown(t)))
        {
            // A tier without items is off, but shows them once it has some.
            var state = Now(to) is { Items.Count: 0 } ? settings.Rules.GetValueOrDefault(to.Key)?.State ?? to.State : Now(to).State;
            menu.Items.Add((IsOwn(to) && !IsOwn(from) ? "Also in " : "Move to ") + NameOf(to) + (state == RuleState.Show || IsOwn(to) ? "" : " (hidden)"), null, (_, _) => MoveItem(from, to, item));
        }
        if (!IsOwn(from) && IsAuto(CategoryOf(from)) && AutoTiers.Of(from) is not null && ByHand(from, item))
            menu.Items.Add("Let its price decide", null, (_, _) => { LetPriceDecide(from, item); Edited(); });
        menu.Items.Add("Remove", null, (_, _) => { RemoveItem(from, item); Edited(); });
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        return menu;
    }

    /// <summary>The tiers beside a rule, and itself.</summary>
    IEnumerable<FilterRule> Set(FilterRule r) => FilterEditor.Siblings(all, r).Append(r);

    bool ByHand(FilterRule r, string item) => settings.ItemTiers.ContainsKey(Id(r, item))
        || Set(r).Any(x => settings.Rules.TryGetValue(x.Key, out var e) && (e.Add.Contains(item) || e.Remove.Contains(item)));

    void LetPriceDecide(FilterRule r, string item)
    {
        settings.ItemTiers.Remove(Id(r, item));
        foreach (var x in Set(r)) FilterEditor.Change(settings.Rules, x, e => { e.Add.Remove(item); e.Remove.Remove(item); });
    }

    void RemoveItem(FilterRule from, string item)
    {
        if (IsOwn(from) || !IsAuto(CategoryOf(from))) { FilterEditor.RemoveItem(settings.Rules, from, item); return; }
        settings.ItemTiers.Remove(Id(from, item));
        // The filter may have it in another tier than its price does, where it would turn up again.
        foreach (var x in Set(from).Where(x => x.Key == from.Key || AutoTiers.Of(x) is not null && FilterEditor.With(x, settings.Rules.GetValueOrDefault(x.Key)).Items!.Contains(item)))
            FilterEditor.RemoveItem(settings.Rules, x, item, always: true);
    }

    void MoveItem(FilterRule from, FilterRule to, string item)
    {
        if (!FilterEditor.CanMove(from, to)) return;
        if (!IsOwn(to)) settings.ItemTiers.Remove(Id(from, item));
        FilterEditor.MoveItem(settings.Rules, all, from, to, item, !IsOwn(to) && IsAuto(CategoryOf(to)));
        Edited();
    }

    // ----- dragging -----

    static Dragged? In(DragEventArgs e) => e.Data?.GetData(typeof(Dragged).FullName!) as Dragged;

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);
        var at = PointToClient(new Point(e.X, e.Y));
        // Near an edge the page moves along, as the tier may be out of sight.
        var step = at.Y < Theme.Px(40) ? -Theme.Px(14) : at.Y > ClientSize.Height - Theme.Px(40) ? Theme.Px(14) : 0;
        if (step != 0) { AutoScrollPosition = new(0, Math.Max(0, -AutoScrollPosition.Y + step)); Invalidate(); }
        var to = RowAt(at)?.Rule;
        var ok = In(e) is { } d && to is not null && FilterEditor.CanMove(d.From, to);
        e.Effect = ok ? DragDropEffects.Move : DragDropEffects.None;
        if (target?.Key != (ok ? to!.Key : null)) { target = ok ? to : null; Invalidate(); }
    }

    protected override void OnDragLeave(EventArgs e) { base.OnDragLeave(e); target = null; Invalidate(); }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if (In(e) is { } d && target is { } to) MoveItem(d.From, to, d.Item);
        target = null;
    }
}
