using System.Drawing.Drawing2D;

namespace Poe2Multitool;

/// <summary>Draws labels about the way the game does.</summary>
static class LabelArt
{
    public static readonly Color Ground = Theme.Side;
    // The game draws labels without a background colour on see-through black.
    static readonly Color GameBack = Color.FromArgb(240, 0, 0, 0);

    /// <summary>Draws a label in the middle, with its map icon to the left and its beam above.</summary>
    public static void Draw(Graphics g, Rectangle r, RuleLook s, string name, float scale)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var unit = Theme.Body.Height;
        var iconAt = unit * 1.3f;
        if (s.Icon?.Split(' ') is { Length: 3 } icon)
        {
            var d = unit * (icon[0] switch { "0" => 1.5f, "1" => 1.15f, _ => 0.8f });
            using var fill = new SolidBrush(Named(icon[1]));
            using var path = Shape(icon[2], new RectangleF(r.X + iconAt - d / 2, r.Y + (r.Height - d) / 2, d, d));
            g.FillPath(fill, path);
        }

        using var f = new Font("Georgia", (s.Font ?? 32) * scale);
        var size = TextRenderer.MeasureText(g, name, f);
        var box = new Rectangle(0, 0, Math.Min(size.Width + unit, r.Width - 2), Math.Min(size.Height + unit / 3, r.Height - 4));
        box.X = r.X + (r.Width - box.Width) / 2;
        box.Y = r.Y + (r.Height - box.Height) / 2;
        if (s.Effect is { } effect)
        {
            var parts = effect.Split(' ');
            using var pen = new Pen(Color.FromArgb(150, Named(parts[0])), Math.Max(3, unit / 4)) { DashStyle = parts.Length > 1 ? DashStyle.Dot : DashStyle.Solid };
            g.DrawLine(pen, box.X + box.Width / 2, r.Y, box.X + box.Width / 2, box.Y);
        }
        g.SmoothingMode = SmoothingMode.None;
        using (var fill = new SolidBrush(s.Back is null ? GameBack : Parse(s.Back))) g.FillRectangle(fill, box);
        if (s.Border is not null)
        {
            using var pen = new Pen(Parse(s.Border), 2);
            g.DrawRectangle(pen, box);
        }
        using var brush = new SolidBrush(s.Text is null ? Color.FromArgb(200, 200, 200) : Parse(s.Text));
        using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        g.DrawString(name, f, brush, box, centre);
    }

    /// <summary>A label filling a set place, to compare rules side by side.</summary>
    public static void Tile(Graphics g, Rectangle r, RuleLook s, string name, bool faded)
    {
        Color Shade(Color c) => faded ? Color.FromArgb(c.A * 2 / 5, c) : c;
        using (var fill = new SolidBrush(s.Back is null ? GameBack : Shade(Parse(s.Back)))) g.FillRectangle(fill, r);
        if (s.Border is not null)
        {
            using var pen = new Pen(Shade(Parse(s.Border)));
            g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
        }
        var points = 7f + (Math.Clamp(s.Font ?? 32, LabelStyle.MinFont, LabelStyle.MaxFont) - LabelStyle.MinFont) * 4f / (LabelStyle.MaxFont - LabelStyle.MinFont);
        using var f = new Font("Georgia", points, faded ? FontStyle.Strikeout : FontStyle.Regular);
        using var brush = new SolidBrush(Shade(s.Text is null ? Color.FromArgb(200, 200, 200) : Parse(s.Text)));
        using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter };
        g.DrawString(name, f, brush, r, centre);
    }

    /// <summary>The icon on the map, filling up to the given place.</summary>
    public static void MapIcon(Graphics g, string? icon, Rectangle r)
    {
        if (icon?.Split(' ') is not { Length: 3 } parts) return;
        var d = r.Width * (parts[0] switch { "0" => 1f, "1" => 0.8f, _ => 0.6f });
        var before = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var fill = new SolidBrush(Named(parts[1]));
        using var path = Shape(parts[2], new RectangleF(r.X + (r.Width - d) / 2, r.Y + (r.Height - d) / 2, d, d));
        g.FillPath(fill, path);
        g.SmoothingMode = before;
    }

    public static Color Parse(string s)
    {
        var n = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => int.TryParse(p, out var v) ? Math.Clamp(v, 0, 255) : 0).ToArray();
        return n.Length < 3 ? Color.White : Color.FromArgb(n.Length > 3 ? n[3] : 255, n[0], n[1], n[2]);
    }

    static Color Named(string name) => name switch
    {
        "Red" => Color.FromArgb(235, 45, 40), "Orange" => Color.FromArgb(240, 130, 35), "Yellow" => Color.FromArgb(245, 215, 60),
        "Green" => Color.FromArgb(60, 200, 80), "Cyan" => Color.FromArgb(60, 220, 230), "Blue" => Color.FromArgb(70, 120, 245),
        "Purple" => Color.FromArgb(160, 80, 225), "Pink" => Color.FromArgb(245, 130, 200), "Brown" => Color.FromArgb(150, 95, 50),
        "Grey" => Color.FromArgb(150, 150, 150), _ => Color.White
    };

    static GraphicsPath Shape(string name, RectangleF b)
    {
        var path = new GraphicsPath();
        PointF P(double x, double y) => new((float)(b.X + b.Width * x), (float)(b.Y + b.Height * y));
        PointF[] Round(int corners, double inner = 1) => Enumerable.Range(0, corners).Select(i =>
        {
            var a = 2 * Math.PI * i / corners - Math.PI / 2;
            var d = i % 2 == 1 ? 0.5 * inner : 0.5;
            return P(0.5 + d * Math.Cos(a), 0.5 + d * Math.Sin(a));
        }).ToArray();
        switch (name)
        {
            case "Star": path.AddPolygon(Round(10, 0.45)); break;
            case "Diamond": path.AddPolygon(Round(4)); break;
            case "Triangle": path.AddPolygon(Round(3)); break;
            case "Hexagon": path.AddPolygon(Round(6)); break;
            case "Pentagon": path.AddPolygon(Round(5)); break;
            case "Square": path.AddRectangle(RectangleF.Inflate(b, -b.Width / 10, -b.Height / 10)); break;
            case "Kite": path.AddPolygon(new[] { P(.5, 0), P(.85, .35), P(.5, 1), P(.15, .35) }); break;
            case "UpsideDownHouse": path.AddPolygon(new[] { P(.1, 0), P(.9, 0), P(.9, .55), P(.5, 1), P(.1, .55) }); break;
            case "Cross":
                path.AddPolygon(new[] { P(.35, 0), P(.65, 0), P(.65, .35), P(1, .35), P(1, .65), P(.65, .65), P(.65, 1), P(.35, 1), P(.35, .65), P(0, .65), P(0, .35), P(.35, .35) });
                break;
            default: path.AddEllipse(b); break;
        }
        return path;
    }
}
