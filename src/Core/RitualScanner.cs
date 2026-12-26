namespace Poe2Multitool;

/// <summary>A picture as 0xAARRGGBB values, so reading one needs no graphics library here.</summary>
public sealed record Pixels(int Width, int Height, int[] Argb);

/// <summary>Where the 12 x 10 grid of the Ritual window is, in pixels of the picture.</summary>
public sealed record RitualGrid(double X, double Y, double Cell)
{
    /// <summary>What a click at this point of the picture means for prices already shown.</summary>
    public RitualClick ClickAt(double px, double py)
    {
        double x = (px - X) / Cell, y = (py - Y) / Cell;
        if (x is > 0.8 and < 2.2 && y is > -1.7 and < -0.2) return RitualClick.Reroll;
        var outside = x < -1 || x > 13 || y < -3 || y > 12.5;
        var closeButton = x > 11.8 && y < -1.5;
        return outside ? RitualClick.Outside : closeButton ? RitualClick.Close : RitualClick.Stay;
    }
}

public enum RitualClick { Stay, Reroll, Close, Outside }

/// <summary>An item picture to look for, and how many grid cells it covers.</summary>
public sealed record ItemIcon(PricedItem Item, int W, int H, Pixels Image);

/// <summary>One item in the window. Item is null when nothing matched well enough to trust.</summary>
public sealed record RitualSpot(int Column, int Row, int W, int H, PricedItem? Item, double Score);

/// <summary>Finds the Ritual window in a picture of the game and recognises the items in it.</summary>
public sealed class RitualScanner
{
    public const int Columns = 12, Rows = 10;

    // The game scales its windows with the height of its picture; one cell is this share of it.
    const double CellPerHeight = 0.0488;
    const double MinGridScore = 0.68;
    // Pixels per cell when comparing pictures.
    const int Size = 28;
    const double MinScore = 0.80, MinLead = 0.025;

    // Items carried over from an earlier Ritual get a badge and usually a frame. Those out of reach turn
    // grey and dim, but some items are dark by themselves, so without a frame a dim one could be either.
    enum Look { Plain, Dim, Framed, FramedGrey }

    sealed record Template(PricedItem Item, int W, int H, float[] Values, Lazy<float[]> OnRed);
    readonly List<IGrouping<(int W, int H), Template>> sizes;

    public RitualScanner(IEnumerable<ItemIcon> icons) =>
        sizes = icons.Where(i => i.W is >= 1 and <= Columns && i.H is >= 1 and <= Rows)
            .Select(i => new Template(i.Item, i.W, i.H, Compose(i, Blue), new(() => Compose(i, Red)))).GroupBy(t => (t.W, t.H)).ToList();

    // ----- finding the window -----

    /// <summary>
    /// Looks for the grid's evenly spaced lines, so the window can be anywhere and any size.
    /// Null when there is no such grid, or when it is a bigger one such as the stash.
    /// </summary>
    public static (RitualGrid Grid, double Score)? FindGrid(Pixels p)
    {
        int w = p.Width, h = p.Height;
        var light = new int[w * h];
        for (var i = 0; i < light.Length; i++)
        {
            var c = p.Argb[i];
            light[i] = ((c >> 16 & 255) + (c >> 8 & 255)) / 2; // the lines are brown, the cells blue or black
        }
        // +1 where a pixel is brighter than both sides, summed along each column and row.
        int[] down = new int[w * (h + 1)];
        int[] across = new int[(w + 1) * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var v = light[y * w + x];
                var isV = x > 2 && x < w - 3 && v > light[y * w + x - 3] + 5 && v > light[y * w + x + 3] + 5;
                var isH = y > 2 && y < h - 3 && v > light[(y - 3) * w + x] + 5 && v > light[(y + 3) * w + x] + 5;
                down[(y + 1) * w + x] = down[y * w + x] + (isV ? 1 : 0);
                across[y * (w + 1) + x + 1] = across[y * (w + 1) + x] + (isH ? 1 : 0);
            }
        // Share of a line that looks like one; a pixel either way allows for rounding.
        double Vertical(double x, double y0, double y1)
        {
            int xi = (int)Math.Round(x), a = (int)y0, b = (int)y1;
            if (xi < 1 || xi >= w - 1 || a < 0 || b > h || b <= a) return 0;
            var best = 0;
            for (var d = -1; d <= 1; d++) best = Math.Max(best, down[b * w + xi + d] - down[a * w + xi + d]);
            return (double)best / (b - a);
        }
        double Horizontal(double y, double x0, double x1)
        {
            int yi = (int)Math.Round(y), a = (int)x0, b = (int)x1;
            if (yi < 1 || yi >= h - 1 || a < 0 || b > w || b <= a) return 0;
            var best = 0;
            for (var d = -1; d <= 1; d++) best = Math.Max(best, across[(yi + d) * (w + 1) + b] - across[(yi + d) * (w + 1) + a]);
            return (double)best / (b - a);
        }
        // Inner lines only: the outer ones run into the window's frame.
        double Score(double x, double y, double c)
        {
            double v = 0, r = 0;
            for (var i = 1; i < Columns; i++) v += Vertical(x + i * c, y, y + Rows * c);
            for (var i = 1; i < Rows; i++) r += Horizontal(y + i * c, x, x + Columns * c);
            return Math.Min(v / (Columns - 1), r / (Rows - 1));
        }

        var guess = h * CellPerHeight;
        var tops = new List<(double S, double X, double Y, double C)>();
        for (var c = guess * 0.97; c <= guess * 1.03; c += 0.1)
        {
            for (double y = 0; y + Rows * c < h; y += c / 4)
                for (double x = 0; x + Columns * c < w; x += 2)
                {
                    // Cheap test first: most places fail on a few lines.
                    double v = 0;
                    for (var i = 3; i <= 9; i += 2) v += Vertical(x + i * c, y, y + Rows * c);
                    if (v < 4 * MinGridScore * 0.7) continue;
                    for (var dy = -c / 8; dy <= c / 8; dy += 1.5)
                        if (Score(x, y + dy, c) is var s && s > MinGridScore * 0.7) tops.Add((s, x, y + dy, c));
                }
        }
        (double S, double X, double Y, double C) best = default;
        foreach (var t in tops.OrderByDescending(t => t.S).Take(25))
            for (double dx = -2; dx <= 2; dx += 0.5)
                for (double dy = -2; dy <= 2; dy += 0.5)
                    for (var dc = -0.1; dc <= 0.1; dc += 0.05)
                        if (Score(t.X + dx, t.Y + dy, t.C + dc) is var s && s > best.S) best = (s, t.X + dx, t.Y + dy, t.C + dc);
        if (best.S < MinGridScore) return null;

        // Items hide the first line and the window's border can pass for one more, so the grid may be a column
        // or two off. The top of the window is the same on both sides of its middle, which tells them apart.
        double Middle(int shift) => Mirrored(light, w, h, best.X + (Columns / 2.0 + shift) * best.C, best.Y, best.C);
        var here = Middle(0);
        var (seen, off) = new[] { -2, -1, 1, 2 }.Select(k => (Middle(k), k)).Max();
        if (seen > 0.55 && seen > here + 0.2) best.X += off * best.C;

        // The stash has the same cells but more rows: its lines carry on past ours.
        var above = 0.0; var below = 0.0;
        for (var i = 1; i < Columns; i++)
        {
            above += Vertical(best.X + i * best.C, best.Y - best.C * 0.9, best.Y - best.C * 0.1);
            below += Vertical(best.X + i * best.C, best.Y + best.C * (Rows + 0.1), best.Y + best.C * (Rows + 0.9));
        }
        if (Math.Max(above, below) / (Columns - 1) > best.S * 0.6) return null;
        return (new(best.X, best.Y, best.C), best.S);
    }

    /// <summary>How alike the two sides of the window's top are, seen from this middle: 1 is a perfect mirror.</summary>
    static double Mirrored(int[] light, int w, int h, double middle, double top, double cell)
    {
        double Around(double x, double y)
        {
            int xi = (int)x, yi = (int)y, sum = 0;
            if (xi < 1 || yi < 1 || xi >= w - 1 || yi >= h - 1) return 0;
            for (var dy = -1; dy <= 1; dy++) for (var dx = -1; dx <= 1; dx++) sum += light[(yi + dy) * w + xi + dx];
            return sum / 9.0;
        }
        double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0;
        var n = 0;
        for (var y = -2.6; y < -0.2; y += 0.08)
            for (var x = 0.5; x < 6.8; x += 0.08, n++)
            {
                double a = Around(middle - x * cell, top + y * cell), b = Around(middle + x * cell, top + y * cell);
                sa += a; sb += b; saa += a * a; sbb += b * b; sab += a * b;
            }
        var d = (saa - sa * sa / n) * (sbb - sb * sb / n);
        return d <= 0 ? 0 : (sab - sa * sb / n) / Math.Sqrt(d);
    }

    // ----- recognising items -----

    public List<RitualSpot> Read(Pixels p, RitualGrid g)
    {
        // Averages the picture down to a fixed number of pixels per cell, whatever the resolution.
        int w = Columns * Size, h = Rows * Size;
        var small = new float[w * h * 3];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                Average(p, g.X + x * g.Cell / Size, g.Y + y * g.Cell / Size, g.Cell / Size, small, (y * w + x) * 3, null);

        var filled = new bool[Columns, Rows];
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Columns; c++) filled[c, r] = Filled(small, w, c, r);

        var spots = new List<RitualSpot>();
        // What is left after the first pass may have sockets drawn over it, or another tint, so then only its shape is compared.
        Dictionary<(int, int), double> best = new();
        foreach (var (shapeOnly, sockets) in from s in new[] { false, true } from n in Enum.GetValues<Sockets>() select (s, n))
        {
            // Every picture at every place it could be, best match first.
            var cells = (from r in Enumerable.Range(0, Rows) from c in Enumerable.Range(0, Columns) where filled[c, r] select (c, r)).ToList();
            if (cells.Count == 0) break;
            var found = cells.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Clamp(Environment.ProcessorCount / 2, 1, 4))
                .SelectMany(x => Candidates(small, w, filled, x.c, x.r, shapeOnly, sockets)).ToList();
            foreach (var f in found) best[(f.C, f.R)] = Math.Max(best.GetValueOrDefault((f.C, f.R)), f.Score);
            foreach (var f in found.Where(f => f.Score >= MinScore && f.Lead >= MinLead).OrderByDescending(f => f.Score))
            {
                if (!Free(filled, f.C, f.R, f.T.W, f.T.H)) continue;
                for (var r = 0; r < f.T.H; r++) for (var c = 0; c < f.T.W; c++) filled[f.C + c, f.R + r] = false;
                spots.Add(new(f.C, f.R, f.T.W, f.T.H, f.T.Item, f.Score));
            }
        }
        for (var r = 0; r < Rows; r++)
            for (var c = 0; c < Columns; c++)
                if (filled[c, r]) spots.Add(new(c, r, 1, 1, null, best.GetValueOrDefault((c, r))));
        return spots;
    }

    List<(double Score, double Lead, int C, int R, Template T)> Candidates(float[] small, int w, bool[,] filled, int c, int r, bool shapeOnly, Sockets sockets)
    {
        var found = new List<(double, double, int, int, Template)>();
        foreach (var size in sizes)
        {
            if (sockets != Sockets.None && size.Key.W * size.Key.H < 4) continue; // too small to have any
            if (!Free(filled, c, r, size.Key.W, size.Key.H)) continue;
            var red = OnRed(small, w, c, r, size.Key.W, size.Key.H);
            var look = LookOf(small, w, c, r, size.Key.W, size.Key.H, red);
            if (shapeOnly) look = look is Look.Framed or Look.FramedGrey ? Look.FramedGrey : Look.Dim;
            var ranked = size.Select(t => red ? t with { Values = t.OnRed.Value } : t)
                // A quick look at every other pixel picks the likely ones; only those are compared in full, a little to each side.
                .Select(t => (S: Match(small, w, c * Size, r * Size, t, look, sockets, 2), T: t)).OrderByDescending(x => x.S).Take(8)
                .Select(x => (S: Compare(small, w, c, r, x.T, look, sockets), x.T)).OrderByDescending(x => x.S).ToList();
            // The same item can have two pictures; only a different item casts doubt.
            var rival = ranked.FindIndex(x => x.T.Item.Name != ranked[0].T.Item.Name);
            var lead = rival > 0 ? ranked[0].S - ranked[rival].S : 1;
            found.Add((ranked[0].S, lead, c, r, ranked[0].T));
        }
        return found;
    }

    static bool Free(bool[,] filled, int c, int r, int w, int h)
    {
        if (c + w > Columns || r + h > Rows) return false;
        for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) if (!filled[c + x, r + y]) return false;
        return true;
    }

    // Cells with an item are tinted blue or red, less so when greyed out; empty ones are nearly black with no tint.
    static bool Filled(float[] small, int w, int c, int r)
    {
        double blue = 0;
        int bright = 0, n = 0;
        for (var y = 4; y < Size - 4; y++)
            for (var x = 4; x < Size - 4; x++, n++)
            {
                var i = ((r * Size + y) * w + c * Size + x) * 3;
                blue += small[i + 2] - (small[i] + small[i + 1]) / 2;
                if (Math.Max(small[i], small[i + 1]) > 18) bright++;
            }
        return blue / n > 2.5 || bright > n / 5;
    }

    // Items lie on blue cells, or on red ones when the character cannot equip them.
    static readonly float[] Blue = { 2, 2, 28 }, Red = { 44, 3, 3 };

    static bool OnRed(float[] small, int w, int c, int r, int cw, int ch)
    {
        int red = 0, blue = 0, n = cw * Size * ch * Size;
        for (var y = 0; y < ch * Size; y++)
            for (var x = 0; x < cw * Size; x++)
            {
                var i = ((r * Size + y) * w + c * Size + x) * 3;
                if (small[i + 1] > 14) continue;
                if (small[i] is > 14 and < 60 && small[i + 2] < 14) red++;
                else if (small[i + 2] is > 14 and < 60 && small[i] < 14) blue++;
            }
        return red > blue && red > n / 10;
    }

    static float[] Compose(ItemIcon i, float[] cell)
    {
        int w = i.W * Size, h = i.H * Size;
        var v = new float[w * h * 3];
        // Pictures keep their shape and sit in the middle: a focus is square in 2x3 cells, a quarterstaff one cell wide in two.
        var scale = Math.Max((double)i.Image.Width / w, (double)i.Image.Height / h);
        double left = (w - i.Image.Width / scale) / 2, top = (h - i.Image.Height / scale) / 2;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var at = (y * w + x) * 3;
                cell.CopyTo(v, at);
                Average(i.Image, (x - left) * scale, (y - top) * scale, scale, v, at, cell);
            }
        return v;
    }

    static void Average(Pixels p, double x, double y, double size, float[] to, int at, float[]? under)
    {
        double r = 0, g = 0, b = 0, sum = 0;
        for (var yi = (int)Math.Floor(y); yi < y + size; yi++)
        {
            var hy = Math.Min(yi + 1, y + size) - Math.Max(yi, y);
            if (hy <= 0 || yi < 0 || yi >= p.Height) continue;
            for (var xi = (int)Math.Floor(x); xi < x + size; xi++)
            {
                var hx = Math.Min(xi + 1, x + size) - Math.Max(xi, x);
                if (hx <= 0 || xi < 0 || xi >= p.Width) continue;
                var c = p.Argb[yi * p.Width + xi];
                double a = under is null ? 1 : (c >> 24 & 255) / 255.0, k = hx * hy;
                r += k * ((c >> 16 & 255) * a + (under is null ? 0 : under[0] * (1 - a)));
                g += k * ((c >> 8 & 255) * a + (under is null ? 0 : under[1] * (1 - a)));
                b += k * ((c & 255) * a + (under is null ? 0 : under[2] * (1 - a)));
                sum += k;
            }
        }
        if (sum == 0) return;
        to[at] = (float)(r / sum); to[at + 1] = (float)(g / sum); to[at + 2] = (float)(b / sum);
    }

    // Correlation over all three colours: brightness may differ, shape and colour may not.
    static double Compare(float[] small, int w, int c, int r, Template t, Look look, Sockets sockets)
    {
        var best = -1.0;
        for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++) best = Math.Max(best, Match(small, w, c * Size + dx, r * Size + dy, t, look, sockets));
        return best;
    }

    static double Match(float[] small, int w, int left, int top, Template t, Look look, Sockets sockets, int step = 1) => look switch
    {
        Look.Plain => Correlate(small, w, left, top, t, 1, false, sockets, step),
        Look.Dim => new[] { 1, Frame }.Max(e => Math.Max(Correlate(small, w, left, top, t, e, false, sockets, step), Correlate(small, w, left, top, t, e, true, sockets, step))),
        Look.Framed => Correlate(small, w, left, top, t, Frame, false, sockets, step),
        _ => Correlate(small, w, left, top, t, Frame, true, sockets, step)
    };

    static double Correlate(float[] small, int w, int left, int top, Template t, int edge, bool grey, Sockets sockets, int step)
    {
        int tw = t.W * Size, th = t.H * Size, n = 0;
        double sa = 0, sb = 0, saa = 0, sbb = 0, sab = 0;
        for (var y = edge; y < th - edge; y += step)
        {
            if (top + y < 0 || top + y >= Rows * Size) continue;
            for (var x = edge; x < tw - edge; x += step)
            {
                if (left + x < 0 || left + x >= w || Covered(x, y, tw, th) || UnderSocket(x, y, tw, th, sockets)) continue;
                int i = ((top + y) * w + left + x) * 3, j = (y * tw + x) * 3;
                if (grey)
                {
                    double a = Light(small, i), b = Light(t.Values, j);
                    sa += a; sb += b; saa += a * a; sbb += b * b; sab += a * b;
                    n++;
                    continue;
                }
                for (var k = 0; k < 3; k++)
                {
                    double a = small[i + k], b = t.Values[j + k];
                    sa += a; sb += b; saa += a * a; sbb += b * b; sab += a * b;
                }
                n += 3;
            }
        }
        var d = (saa - sa * sa / n) * (sbb - sb * sb / n);
        return d <= 0 ? -1 : (sab - sa * sb / n) / Math.Sqrt(d);
    }

    // Where the game draws the sockets of an item. One was measured on real pictures; two are taken to be a cell apart.
    enum Sockets { None, One, TwoDown, TwoAcross }

    static bool UnderSocket(int x, int y, int w, int h, Sockets sockets)
    {
        if (sockets == Sockets.None) return false;
        double dx = Math.Abs(x + 0.5 - w / 2.0) / Size, dy = Math.Abs(y + 0.5 - h / 2.0) / Size;
        if (sockets == Sockets.TwoDown) dy -= 0.5;
        if (sockets == Sockets.TwoAcross) dx -= 0.5;
        return dx * dx + dy * dy < 0.42 * 0.42;
    }

    // Pixels the frame takes up on each side.
    const int Frame = Size * 3 / 20;

    static double Light(float[] v, int i) => 0.3 * v[i] + 0.59 * v[i + 1] + 0.11 * v[i + 2];

    static Look LookOf(float[] small, int w, int c, int r, int cw, int ch, bool red)
    {
        int left = c * Size, top = r * Size, tw = cw * Size, th = ch * Size;
        int At(int x, int y) => ((top + y) * w + left + x) * 3;
        // The bottom side is not checked: the badge covers part of it.
        bool Line(int length, Func<int, int, int> at)
        {
            var lit = 0;
            for (var i = 2; i < length - 2; i++)
                if (Enumerable.Range(0, Frame).Any(d => Math.Max(red ? 0 : small[at(i, d)], small[at(i, d) + 1]) > 26)) lit++;
            return lit >= (length - 4) * 0.9;
        }
        if (!Line(tw, (i, d) => At(i, d)) || !Line(th * 3 / 5, (i, d) => At(d, i)) || !Line(th * 3 / 5, (i, d) => At(tw - 1 - d, i)))
            return IsDim(small, w, left, top, tw, th) ? Look.Dim : Look.Plain;

        // The frame is gold or grey, and so is everything in it.
        double colour = 0;
        for (var i = 2; i < tw - 2; i++)
        {
            var best = Enumerable.Range(0, Frame).Select(d => At(i, d)).MaxBy(p => small[p] + small[p + 1]);
            colour += (small[best] - small[best + 2]) / Math.Max(1, small[best]);
        }
        return colour / (tw - 4) > 0.25 ? Look.Framed : Look.FramedGrey;
    }

    // Greyed-out items keep about 40% of their brightness.
    static bool IsDim(float[] small, int w, int left, int top, int tw, int th)
    {
        var light = new List<double>();
        for (var y = 1; y < th - 1; y++)
            for (var x = 1; x < tw - 1; x++)
                if (!Covered(x, y, tw, th)) light.Add(Light(small, ((top + y) * w + left + x) * 3));
        light.Sort();
        return light[light.Count * 98 / 100] < 115;
    }

    // The stack count, the orange corners of uniques and the deferred mark hide what is under them.
    static bool Covered(int x, int y, int w, int h) =>
        x < Size * 0.3 && y < Size * 0.4 || x + y < Size * 0.4 || w - x < Size * 0.42 && h - y < Size * 0.42;
}
