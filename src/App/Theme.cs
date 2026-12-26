using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Poe2Multitool;

/// <summary>The app's dark look. WinForms has none of its own, so the controls below draw themselves.</summary>
static class Theme
{
    public static readonly Color Back = Color.FromArgb(18, 19, 21), Side = Color.FromArgb(12, 13, 14), Surface = Color.FromArgb(28, 30, 33),
        Hover = Color.FromArgb(38, 41, 45), Line = Color.FromArgb(44, 47, 52), Text = Color.FromArgb(230, 230, 227),
        Dim = Color.FromArgb(146, 150, 156), Off = Color.FromArgb(88, 92, 98), Accent = Color.FromArgb(205, 168, 96);

    public static readonly Font Body = new("Segoe UI", 9.5f), Small = new("Segoe UI", 8.5f), Title = new("Segoe UI Semibold", 16f), Heading = new("Segoe UI Semibold", 11f);

    static readonly float scale = Dpi();
    static float Dpi() { using var g = Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96; }

    /// <summary>A size in pixels at this screen's scaling.</summary>
    public static int Px(int n) => (int)Math.Round(n * scale);

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int what, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr window, string app, string? id);

    /// <summary>Makes the title bar dark too. Older Windows versions ignore what they do not know.</summary>
    public static void Apply(Form f)
    {
        f.BackColor = Back;
        f.ForeColor = Text;
        f.Font = Body;
        f.HandleCreated += (_, _) =>
        {
            int on = 1, caption = ColorTranslator.ToWin32(Side);
            DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
            DwmSetWindowAttribute(f.Handle, 35, ref caption, 4);
        };
    }

    public static void DarkScroll(Control c, string theme = "DarkMode_Explorer")
    {
        c.HandleCreated += (_, _) => SetWindowTheme(c.Handle, theme, null);
        if (c.IsHandleCreated) SetWindowTheme(c.Handle, theme, null);
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>A rounded box filling the control, on its parent's colour.</summary>
    public static void Box(Graphics g, Control c, Color fill, Color? edge = null)
    {
        g.Clear(c.Parent?.BackColor ?? Back);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Round(new RectangleF(0.5f, 0.5f, c.Width - 1.5f, c.Height - 1.5f), Px(6));
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
        if (edge is not { } e) return;
        using var pen = new Pen(e);
        g.DrawPath(pen, path);
    }

    public static void Chevron(Graphics g, float x, float y, bool up, Color colour)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float w = Px(4), h = up ? -Px(2) : Px(2);
        using var pen = new Pen(colour, Math.Max(1.4f, Px(3) / 2f));
        g.DrawLines(pen, new[] { new PointF(x - w, y - h), new PointF(x, y + h), new PointF(x + w, y - h) });
    }

    public static Size SwitchSize => new(Px(38), Px(20));

    public static void Switch(Graphics g, Rectangle r, bool on, bool enabled = true, bool focused = false)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float pad = Px(3), knob = r.Height - pad * 2;
        using (var path = Round(new RectangleF(r.X + 1, r.Y, r.Width - 2, r.Height - 1), r.Height / 2f))
        {
            using var fill = new SolidBrush(!on ? Back : enabled ? Accent : Off);
            g.FillPath(fill, path);
            using var edge = new Pen(focused ? Text : on ? fill.Color : Off);
            g.DrawPath(edge, path);
        }
        using var dot = new SolidBrush(on ? Side : enabled ? Dim : Off);
        g.FillEllipse(dot, on ? r.Right - 1 - pad - knob : r.X + 1 + pad, r.Y + pad - 0.5f, knob, knob);
    }

    public static readonly ToolStripRenderer Menu = new ToolStripProfessionalRenderer(new MenuColours()) { RoundedEdges = false };

    sealed class MenuColours : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
    }
}

/// <summary>A flat rounded button; the main one is filled with the accent colour.</summary>
sealed class DarkButton : Button
{
    bool hot;
    public bool Main { get; init; }

    public DarkButton() { AutoSize = true; Cursor = Cursors.Hand; }

    public override Size GetPreferredSize(Size _)
    {
        var s = TextRenderer.MeasureText(Text, Font);
        return new(s.Width + Theme.Px(24), Theme.Px(32));
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var fill = !Enabled ? Theme.Surface : Main ? hot ? ControlPaint.Light(Theme.Accent, 0.3f) : Theme.Accent : hot ? Theme.Hover : Theme.Surface;
        Theme.Box(e.Graphics, this, fill, Focused && ShowFocusCues ? Theme.Text : Main ? null : Theme.Line);
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, !Enabled ? Theme.Off : Main ? Theme.Side : Theme.Text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>A check box drawn as a switch.</summary>
sealed class Toggle : CheckBox
{
    static int Track => Theme.SwitchSize.Width;

    public Toggle() { AutoSize = true; Cursor = Cursors.Hand; }

    public override Size GetPreferredSize(Size _) =>
        new(Track + (Text == "" ? 0 : Theme.Px(8) + TextRenderer.MeasureText(Text, Font).Width), Theme.Px(26));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Back);
        Theme.Switch(g, new(new Point(0, (Height - Theme.SwitchSize.Height) / 2), Theme.SwitchSize), Checked, Enabled, Focused && ShowFocusCues);
        if (Text != "")
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Track + Theme.Px(6), 0, Width, Height), Enabled ? Theme.Text : Theme.Off,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

/// <summary>One choice of a group: a page in the sidebar when it has a glyph, otherwise a category.</summary>
sealed class Choice : RadioButton
{
    static readonly string Glyphs = FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    static readonly Font Icon = new(Glyphs, 11.5f);
    bool hot;

    public string Glyph { get; init; } = "";

    public Choice() { AutoSize = true; Cursor = Cursors.Hand; }

    public override Size GetPreferredSize(Size _) => new(TextRenderer.MeasureText(Text, Font).Width + Theme.Px(16), Theme.Px(28));

    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Theme.Box(g, this, Checked ? Theme.Surface : hot ? Theme.Hover : Parent!.BackColor, Focused && ShowFocusCues ? Theme.Dim : null);
        var colour = Checked || hot ? Theme.Text : Theme.Dim;
        if (Glyph == "")
        {
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, Checked ? Theme.Accent : colour, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        if (Checked)
        {
            using var bar = new SolidBrush(Theme.Accent);
            g.FillRectangle(bar, 0, Height / 4, Theme.Px(3), Height / 2);
        }
        TextRenderer.DrawText(g, Glyph, Icon, new Rectangle(Theme.Px(12), 0, Theme.Px(26), Height), Checked ? Theme.Accent : colour,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(Theme.Px(46), 0, Width - Theme.Px(46), Height), colour, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

/// <summary>A drop-down list.</summary>
sealed class DarkCombo : ComboBox
{
    bool hot;

    public DarkCombo()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        ItemHeight = Theme.Px(24);
        Theme.DarkScroll(this, "DarkMode_CFD");
    }

    protected override void OnMouseEnter(EventArgs e) { hot = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Box(e.Graphics, this, hot && Enabled ? Theme.Hover : Theme.Surface, Focused ? Theme.Dim : Theme.Line);
        TextRenderer.DrawText(e.Graphics, GetItemText(SelectedItem), Font, new Rectangle(Theme.Px(8), 0, Width - Theme.Px(32), Height),
            Enabled ? Theme.Text : Theme.Off, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        Theme.Chevron(e.Graphics, Width - Theme.Px(15), Height / 2f, up: false, Enabled ? Theme.Dim : Theme.Off);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        using var fill = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.Hover : Theme.Surface);
        e.Graphics.FillRectangle(fill, e.Bounds);
        TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font, new Rectangle(e.Bounds.X + Theme.Px(8), e.Bounds.Y, e.Bounds.Width - Theme.Px(8), e.Bounds.Height),
            e.Index == SelectedIndex ? Theme.Accent : Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>A number with arrows. Put it in a <see cref="Field"/>, which draws its edge.</summary>
sealed class DarkNumber : NumericUpDown
{
    public DarkNumber()
    {
        BorderStyle = BorderStyle.None;
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        var arrows = Controls[0];
        arrows.Paint += (_, e) =>
        {
            e.Graphics.Clear(Theme.Surface);
            var colour = Enabled ? Theme.Dim : Theme.Off;
            Theme.Chevron(e.Graphics, arrows.Width / 2f, arrows.Height * 0.25f, up: true, colour);
            Theme.Chevron(e.Graphics, arrows.Width / 2f, arrows.Height * 0.75f, up: false, colour);
        };
    }
}

/// <summary>The rounded edge around a text or number box.</summary>
sealed class Field : Panel
{
    readonly Control inner;

    public Field(Control inner, int width)
    {
        this.inner = inner;
        DoubleBuffered = true;
        Size = new Size(Theme.Px(width), Theme.Px(30));
        inner.BackColor = Theme.Surface;
        inner.ForeColor = Theme.Text;
        Controls.Add(inner);
        inner.Enter += (_, _) => Invalidate();
        inner.Leave += (_, _) => Invalidate();
        Click += (_, _) => inner.Focus();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        inner?.SetBounds(Theme.Px(8), (Height - inner.Height) / 2, Width - Theme.Px(14), inner.Height);
    }

    protected override void OnPaint(PaintEventArgs e) => Theme.Box(e.Graphics, this, Theme.Surface, inner.ContainsFocus ? Theme.Dim : Theme.Line);
}

/// <summary>The price table.</summary>
sealed class DarkGrid : DataGridView
{
    public DarkGrid()
    {
        DoubleBuffered = true;
        ReadOnly = true;
        AllowUserToAddRows = AllowUserToResizeRows = RowHeadersVisible = EnableHeadersVisualStyles = false;
        SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        BorderStyle = BorderStyle.None;
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        ColumnHeadersHeight = Theme.Px(34);
        RowTemplate.Height = Theme.Px(32);
        BackgroundColor = Theme.Back;
        GridColor = Theme.Surface;
        DefaultCellStyle = new() { BackColor = Theme.Back, ForeColor = Theme.Text, SelectionBackColor = Theme.Hover, SelectionForeColor = Theme.Text, Padding = new Padding(Theme.Px(6), 0, Theme.Px(6), 0) };
        ColumnHeadersDefaultCellStyle = new(DefaultCellStyle) { ForeColor = Theme.Dim, SelectionBackColor = Theme.Back, SelectionForeColor = Theme.Dim, Font = Theme.Small };
        foreach (var bar in Controls.OfType<ScrollBar>()) Theme.DarkScroll(bar);
    }
}
