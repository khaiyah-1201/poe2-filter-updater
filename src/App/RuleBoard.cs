using System.Drawing.Drawing2D;

namespace Poe2Multitool;

/// <summary>
/// One category of the filter as rows of rules, or the search results of all of them. One row is open at a time.
/// It draws everything itself except the controls of the rule whose look is being edited.
/// </summary>
sealed class RuleBoard : ScrollableControl
{
    enum Kind { Category, Hint, Heading, Rule, Note, Items, Look, Add }
    sealed record Row(Kind Kind, FilterCategory Category, string Text, FilterRule? Rule, int Y, int Height);
    enum Chip { Item, Add, Look, All }
    sealed record Dragged(FilterRule From, string Item);

    public static readonly Color Open = Theme.Back;
    static readonly Font Big = new("Segoe UI Semibold", 13f), RowFont = new("Segoe UI Semibold", 10f);
    const int FewItems = 12;

    readonly Settings settings;
    readonly ItemArt art;
    readonly Func<UpdateResult?> last;
    readonly RuleDetail detail = new() { Visible = false };
    readonly ToolTip tip = new();

    // What is open: a kind of rules, and one rule in it, by key.
    string selected = FilterLayout.Categories[0].Name, openKind = "", openRule = "";
    bool allItems, advanced;
    List<Row> rows = new();
    List<FilterRule> all = new();
    string find = "", styling = "", tipText = "";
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

    /// <summary>The category on show when nothing is searched for.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Selected
    {
        get => selected;
        set
        {
            if (selected == value) return;
            (selected, openKind) = (value, "");
            Open1("");
            AutoScrollPosition = Point.Empty;
            Arrange();
        }
    }

    /// <summary>Whether to show the rules few people change.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Advanced
    {
        get => advanced;
        set { advanced = value; Arrange(); }
    }

    /// <summary>The categories with something in them, and how much the user changed in each.</summary>
    public List<(FilterCategory Category, int Changes)> Pages() =>
        rules.Length == 0 ? new() : FilterLayout.Categories.Where(c => all.Any(r => CategoryOf(r) == c && Listed(r))).Select(c => (c, ChangesIn(c))).ToList();

    // A tier without items has nothing to show until something is moved there, which the menu of an item can do.
    bool Listed(FilterRule r) => IsOwn(r) || IsEdited(r) || FilterLayout.Shown(r) && (advanced || !FilterLayout.IsAdvanced(r) && Now(r) is not { Items.Count: 0 });

    void Open1(string key) => (openRule, styling, allItems) = (key, "", false);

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

    public void Find(string text)
    {
        if (find == text) return;
        find = text;
        Open1("");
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

    static int Pad => Theme.Px(12);
    Rectangle Place(Row r) => new(0, r.Y + AutoScrollPosition.Y, ClientSize.Width, r.Height);
    Rectangle ChipPlace(Row r, int index)
    {
        var (columns, width) = Chips();
        return new(Pad + index % columns * (width + Theme.Px(6)), r.Y + AutoScrollPosition.Y + Theme.Px(4) + index / columns * Theme.Px(40), width, Theme.Px(34));
    }
    (int Columns, int Width) Chips()
    {
        var room = ClientSize.Width - Pad * 3;
        var columns = Math.Max(1, room / Theme.Px(190));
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

        var finding = find != "";
        foreach (var c in rules.Length == 0 ? Array.Empty<FilterCategory>() : FilterLayout.Categories.Where(c => finding || c.Name == selected))
        {
            var mine = all.Where(r => CategoryOf(r) == c && (finding ? FilterLayout.Shown(r) || IsEdited(r) : Listed(r))).ToList();
            if (finding) mine = mine.Where(r => Has(NameOf(r)) || Has(FilterLayout.Kind(r)) || Has(c.Name) || Now(r).Items?.Any(Has) == true).ToList();
            if (finding && mine.Count == 0) continue;
            Add(Kind.Category, c, Theme.Px(46), c.Name);
            if (!finding && IsAuto(c)) Add(Kind.Hint, c, Theme.Px(30), AutoHint(c));
            var kinds = mine.GroupBy(KindOf).ToList();
            foreach (var k in kinds)
            {
                if (kinds.Count > 1) Add(Kind.Heading, c, Theme.Px(46), k.Key);
                if (kinds.Count > 1 && !finding && openKind != k.Key) continue;
                foreach (var r in k)
                {
                    Add(Kind.Rule, c, Theme.Px(46), rule: r);
                    var now = Now(r);
                    if (openRule == r.Key && now.Items is not null)
                    {
                        if (IsOwn(r)) Add(Kind.Note, c, Theme.Px(24), OwnNote, r);
                        var chips = ChipsOf(r).Count;
                        Add(Kind.Items, c, (chips + Chips().Columns - 1) / Chips().Columns * Theme.Px(40) + Theme.Px(12), rule: r);
                    }
                    if (styling != r.Key) continue;
                    detail.Fill(r, now, OwnOf(r)?.Name, IsEdited(r), IsOwn(r) && openRule != r.Key ? OwnNote : "");
                    detail.Fit(ClientSize.Width - Pad * 3);
                    Add(Kind.Look, c, detail.PreferredSize.Height + Theme.Px(8), rule: r);
                }
            }
            if (!finding && c.OwnRules != OwnRule.None) Add(Kind.Add, c, Theme.Px(56));
        }
        rows = made;
        AutoScrollMinSize = new Size(0, y + Theme.Px(10));
        var look = rows.FirstOrDefault(r => r.Kind == Kind.Look);
        if (look is not null) detail.Bounds = new(new Point(Pad, look.Y + AutoScrollPosition.Y), detail.PreferredSize);
        detail.Visible = look is not null;
        Invalidate();
    }

    string KindOf(FilterRule r) => IsOwn(r) ? "Your rules" : FilterLayout.Kind(r);

    const string OwnNote = "Goes before every other rule.";

    string AutoHint(FilterCategory c) => c.OwnRules == OwnRule.Uniques
        ? $"By price: tier 1 from {settings.AutoS} Divine, tier 2 from {settings.AutoA}, tier 3 from {settings.AutoB}, the rest low value"
        : $"By price: S from {settings.AutoS} Divine, A from {settings.AutoA}, B from {settings.AutoB}, C from {settings.AutoC}, the rest D";

    protected override void OnResize(EventArgs e) { base.OnResize(e); if (rules.Length > 0) Arrange(); }
    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }
    // Clicking into the open rule must not make the page jump.
    protected override Point ScrollToControl(Control c) => DisplayRectangle.Location;

    // ----- parts of a row -----

    Rectangle RuleBar(Rectangle p) => new(0, p.Y + Theme.Px(3), p.Width - Theme.Px(8), p.Height - Theme.Px(6));
    Rectangle AutoPlace(Rectangle p) { var b = RuleBar(p); var w = Theme.Px(128); return new(b.Right - w, b.Y, w, b.Height); }
    Rectangle ResetPlace(Rectangle p, bool auto) { var b = RuleBar(p); var w = Theme.Px(70); return new(b.Right - w - (auto ? Theme.Px(144) : 0), b.Y + (b.Height - Theme.Px(28)) / 2, w, Theme.Px(28)); }
    Rectangle CheckPlace(Rectangle p) { var b = RuleBar(p); var s = Theme.SwitchSize; return new(b.X + Theme.Px(12), b.Y + (b.Height - s.Height) / 2, s.Width, s.Height); }
    Rectangle LabelPlace(Rectangle p) { var b = RuleBar(p); var w = Math.Clamp(b.Width / 3, Theme.Px(150), Theme.Px(230)); return new(b.Right - Theme.Px(8) - w, b.Y + Theme.Px(6), w, b.Height - Theme.Px(12)); }
    static Rectangle AddPlace(Rectangle p) => new(0, p.Y + Theme.Px(12), Theme.Px(100), Theme.Px(30));

    // ----- drawing -----

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        foreach (var r in rows)
        {
            var p = Place(r);
            if (p.Bottom < 0 || p.Y > ClientSize.Height) continue;
            switch (r.Kind)
            {
                case Kind.Category: DrawCategory(g, r, p); break;
                case Kind.Hint: Write(g, r.Text, Theme.Small, new(0, p.Y, p.Width, p.Height - Theme.Px(8)), Theme.Dim); break;
                case Kind.Heading: DrawHeading(g, r, p); break;
                case Kind.Rule: DrawRule(g, r, p); break;
                case Kind.Note: Write(g, r.Text, Theme.Small, new(Pad, p.Y, p.Width - Pad * 2, p.Height), Theme.Dim); break;
                case Kind.Items: DrawItems(g, r); break;
                case Kind.Add: Button(g, "Add rule", AddPlace(p)); break;
            }
        }
    }

    static void Box(Graphics g, Rectangle r, Color fill, Color? edge = null)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f), Theme.Px(6)))
        {
            using var brush = new SolidBrush(fill);
            g.FillPath(brush, path);
            if (edge is { } e) { using var pen = new Pen(e); g.DrawPath(pen, path); }
        }
        g.SmoothingMode = SmoothingMode.None;
    }
    static void Write(Graphics g, string text, Font f, Rectangle r, Color c, TextFormatFlags align = TextFormatFlags.Left) =>
        TextRenderer.DrawText(g, text, f, r, c, align | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

    void Button(Graphics g, string text, Rectangle r)
    {
        Box(g, r, r.Contains(mouse) ? Theme.Hover : Theme.Back, Theme.Line);
        Write(g, text, Theme.Small, r, Theme.Text, TextFormatFlags.HorizontalCenter);
    }

    int ChangesIn(FilterCategory c) => all.Count(r => CategoryOf(r) == c && (IsEdited(r) || IsOwn(r))) + ChosenIn(c).Count;

    void DrawCategory(Graphics g, Row r, Rectangle p)
    {
        var auto = adjustable.Contains(r.Category.Name);
        var reset = ResetPlace(p, auto);
        Write(g, r.Text, Big, new(0, p.Y, reset.X - Theme.Px(8), p.Height), Theme.Text);
        if (ChangesIn(r.Category) > 0) Button(g, "Reset", reset);
        if (!auto) return;
        var at = AutoPlace(p);
        Write(g, "Auto adjust", Theme.Small, new(at.X, at.Y, at.Width - Theme.SwitchSize.Width - Theme.Px(6), at.Height), at.Contains(mouse) ? Theme.Text : Theme.Dim, TextFormatFlags.Right);
        Theme.Switch(g, new(new Point(at.Right - Theme.SwitchSize.Width, at.Y + (at.Height - Theme.SwitchSize.Height) / 2), Theme.SwitchSize), IsAuto(r.Category));
    }

    /// <summary>A kind of rules: what it is and how much of it is on.</summary>
    void DrawHeading(Graphics g, Row r, Rectangle p)
    {
        if (find != "") { Write(g, r.Text, RowFont, new(0, p.Y + Theme.Px(12), p.Width, p.Height - Theme.Px(12)), Theme.Dim); return; }
        var b = RuleBar(p);
        var isOpen = openKind == r.Text;
        Box(g, b, b.Contains(mouse) ? Theme.Hover : isOpen ? Theme.Back : Theme.Surface, isOpen ? Theme.Line : null);
        var mine = all.Where(x => CategoryOf(x) == r.Category && KindOf(x) == r.Text && Listed(x)).ToList();
        var shown = mine.Count(x => Now(x).State == RuleState.Show);
        var side = Theme.Px(150);
        Write(g, r.Text, RowFont, new(Pad, b.Y, b.Width - side - Pad, b.Height), shown > 0 || isOpen ? Theme.Text : Theme.Dim);
        if (mine.Any(IsEdited)) Dot(g, Pad, r.Text, b, b.Width - side - Pad);
        Write(g, shown == 0 ? "Hidden" : shown == mine.Count ? "Shown" : $"{shown} of {mine.Count} shown", Theme.Small, new(b.Right - side, b.Y, side - Theme.Px(34), b.Height), Theme.Dim, TextFormatFlags.Right);
        Theme.Chevron(g, b.Right - Theme.Px(17), b.Y + b.Height / 2f, up: isOpen, Theme.Dim);
        g.SmoothingMode = SmoothingMode.None;
    }

    // Marks what the user changed, right behind its name.
    static void Dot(Graphics g, int left, string name, Rectangle b, int room)
    {
        var x = left + Math.Min(TextRenderer.MeasureText(name, RowFont).Width, room - Theme.Px(10));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var dot = new SolidBrush(Theme.Accent);
        g.FillEllipse(dot, x, b.Y + b.Height / 2f - Theme.Px(3), Theme.Px(6), Theme.Px(6));
        g.SmoothingMode = SmoothingMode.None;
    }

    void DrawRule(Graphics g, Row r, Rectangle p)
    {
        var was = r.Rule!;
        var now = Now(was);
        var shown = now.State == RuleState.Show;
        var b = RuleBar(p);
        var on = target?.Key == was.Key;
        Box(g, b, on || b.Contains(mouse) ? Theme.Hover : Theme.Surface, on ? Theme.Accent : openRule == was.Key || styling == was.Key ? Theme.Line : null);
        var check = CheckPlace(p);
        Theme.Switch(g, check, shown);

        var label = LabelPlace(p);
        int left = check.Right + Theme.Px(12), counted = now.Items is null ? 0 : Theme.Px(80), room = label.X - left - counted - Theme.Px(8);
        var name = NameOf(was);
        Write(g, name, RowFont, new(left, b.Y, room, b.Height), shown ? Theme.Text : Theme.Dim);
        if (IsEdited(was)) Dot(g, left, name, b, room);
        if (counted > 0) Write(g, now.Items!.Count == 1 ? "1 item" : $"{now.Items.Count} items", Theme.Small, new(label.X - counted - Theme.Px(8), b.Y, counted, b.Height), Theme.Dim, TextFormatFlags.Right);
        LabelArt.Tile(g, label, now.Look, now.Items is { Count: > 0 } ? ItemsOf(now)[0] : name, faded: !shown);
    }

    /// <summary>What an open rule offers: its items, the most valuable first, and what can be done with it.</summary>
    List<(Chip Chip, string Text)> ChipsOf(FilterRule r)
    {
        var items = ItemsOf(Now(r));
        var few = !allItems && items.Count > FewItems + 1;
        var chips = items.Take(few ? FewItems : items.Count).Select(i => (Chip.Item, i)).ToList();
        if (few) chips.Add((Chip.All, $"Show all {items.Count}"));
        chips.Add((Chip.Add, "+ Add item"));
        chips.Add((Chip.Look, styling == r.Key ? "Close look" : "Change look"));
        return chips;
    }

    void DrawItems(Graphics g, Row r)
    {
        var chips = ChipsOf(r.Rule!);
        for (var i = 0; i < chips.Count; i++)
        {
            var p = ChipPlace(r, i);
            if (p.Bottom < 0 || p.Y > ClientSize.Height) continue;
            var (chip, text) = chips[i];
            if (chip != Chip.Item) { Button(g, text, p); continue; }
            var mine = settings.Rules.GetValueOrDefault(r.Rule!.Key)?.Add.Contains(text) == true || settings.ItemTiers.ContainsKey(Id(r.Rule!, text));
            Box(g, p, p.Contains(mouse) ? Theme.Hover : Theme.Surface, mine || find != "" && Has(text) ? Theme.Accent : null);
            art.Draw(g, text, new(p.X + Theme.Px(5), p.Y + Theme.Px(4), Theme.Px(26), Theme.Px(26)));
            Write(g, text, Theme.Small, new(p.X + Theme.Px(35), p.Y, p.Width - Theme.Px(38), p.Height), Theme.Text);
        }
    }

    // ----- mouse and keys -----

    Row? RowAt(Point at) => rows.FirstOrDefault(r => Place(r).Contains(at));

    (Chip Chip, string Text)? ChipAt(Row r, Point at)
    {
        if (r.Kind != Kind.Items) return null;
        var chips = ChipsOf(r.Rule!);
        for (var i = 0; i < chips.Count; i++) if (ChipPlace(r, i).Contains(at)) return chips[i];
        return null;
    }

    string? ItemAt(Row r, Point at) => ChipAt(r, at) is { Chip: Chip.Item } c ? c.Text : null;

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        pressed = e.Location;
        grabbed = e.Button == MouseButtons.Left && RowAt(e.Location) is { Kind: Kind.Items } r && ItemAt(r, e.Location) is { } item ? (r.Rule!, item) : null;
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
        var clickable = row is not null && row.Kind switch
        {
            Kind.Rule => true,
            Kind.Heading => find == "",
            Kind.Category => adjustable.Contains(row.Category.Name) && AutoPlace(Place(row)).Contains(mouse) || ChangesIn(row.Category) > 0 && ResetPlace(Place(row), adjustable.Contains(row.Category.Name)).Contains(mouse),
            Kind.Add => AddPlace(Place(row)).Contains(mouse),
            _ => ChipAt(row, mouse) is not null
        };
        Cursor = clickable ? Cursors.Hand : Cursors.Default;
        var says = row?.Kind switch
        {
            Kind.Rule when CheckPlace(Place(row)).Contains(mouse) => Now(row.Rule!).State == RuleState.Show ? "Shown. Click to hide." : "Click to show",
            Kind.Rule when LabelPlace(Place(row)).Contains(mouse) => "Change the look, sound and limits",
            Kind.Category when adjustable.Contains(row.Category.Name) && AutoPlace(Place(row)).Contains(mouse) => "Keep items in the tier their current price asks for",
            Kind.Items when ItemAt(row, mouse) is { } item => $"{item}{Worth(row.Rule!, item)}\nDrag to another tier, or right-click",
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
            switch (ChipAt(r, e.Location))
            {
                case { Chip: Chip.Item } c: ItemMenu(r.Rule!, c.Text).Show(this, e.Location); break;
                case { Chip: Chip.Add }: PickItem(r.Rule!); break;
                case { Chip: Chip.Look }: Style(r.Rule!); break;
                case { Chip: Chip.All }: allItems = true; Arrange(); break;
            }
            return;
        }
        if (e.Button != MouseButtons.Left) return;
        switch (r.Kind)
        {
            case Kind.Category when ResetPlace(p, adjustable.Contains(r.Category.Name)).Contains(e.Location) && ChangesIn(r.Category) > 0: ResetCategory(r.Category); break;
            case Kind.Category when adjustable.Contains(r.Category.Name) && AutoPlace(p).Contains(e.Location): ToggleAuto(r.Category); break;
            case Kind.Heading when find == "": StayAt(r, () => { openKind = openKind == r.Text ? "" : r.Text; Open1(""); }); break;
            case Kind.Add when AddPlace(p).Contains(e.Location): AddRule(r.Category); break;
            case Kind.Rule when CheckPlace(p).Contains(e.Location): Check(r.Rule!); break;
            case Kind.Rule when Now(r.Rule!).Items is null || LabelPlace(p).Contains(e.Location): StayAt(r, () => { if (openRule != r.Rule!.Key) { var close = styling == r.Rule.Key; Open1(""); styling = close ? r.Rule.Key : ""; } Style(r.Rule!); }); break;
            case Kind.Rule: StayAt(r, () => Open1(openRule == r.Rule!.Key ? "" : r.Rule!.Key)); break;
        }
    }

    string Worth(FilterRule r, string item)
    {
        var id = Id(r, item);
        return (worth.TryGetValue(id, out var w) && w > 0 ? $"\n{w:0.####} Divine" : "") + (settings.ItemTiers.GetValueOrDefault(id) == AutoTiers.Hide ? "\nYou chose to hide this item" : "");
    }

    /// <summary>Opens or closes something without moving the clicked row, though what was open above it closes.</summary>
    void StayAt(Row r, Action change)
    {
        var y = Place(r).Y;
        change();
        Arrange();
        if (rows.FirstOrDefault(x => x.Kind == r.Kind && x.Text == r.Text && x.Rule?.Key == r.Rule?.Key && x.Category == r.Category) is not { } now) return;
        AutoScrollPosition = new(0, Math.Max(0, now.Y - y));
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
        openKind = "Your rules";
        Open1(own.Key);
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
