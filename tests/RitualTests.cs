using System.Net;
using System.Text;
using Poe2Multitool;
using Xunit;

public class RitualTests
{
    // Blotches of random colour, as different from each other as real items are.
    static ItemIcon Icon(int seed, int w = 1, int h = 1)
    {
        var random = new Random(seed);
        int pw = w * 48, ph = h * 48;
        var colours = Enumerable.Range(0, w * 6 * h * 6).Select(_ => random.Next(4) == 0 ? 0 : (255 << 24) | random.Next(0x1000000)).ToArray();
        var a = new int[pw * ph];
        for (var y = 0; y < ph; y++) for (var x = 0; x < pw; x++) a[y * pw + x] = colours[y / 8 * (w * 6) + x / 8];
        return new(new PricedItem($"Item {seed}", "", "ritual", false, seed, 10), w, h, new(pw, ph, a));
    }

    static Pixels Window(int height, double left, double top, int rows, params (ItemIcon Icon, int C, int R)[] items)
    {
        var width = height * 2;
        var cell = height * 0.0488;
        var a = new int[width * height];
        var noise = new Random(1);
        for (var i = 0; i < a.Length; i++) a[i] = (255 << 24) | (noise.Next(8, 14) * 0x010101);
        void Set(double x, double y, int c) { if (x >= 0 && y >= 0 && x < width && y < height) a[(int)y * width + (int)x] = (255 << 24) | c; }
        foreach (var (icon, c, r) in items)
            for (var y = 0; y < icon.H * cell; y++)
                for (var x = 0; x < icon.W * cell; x++)
                {
                    var p = icon.Image.Argb[Math.Min(icon.Image.Height - 1, (int)(y / cell * 48)) * icon.Image.Width + Math.Min(icon.Image.Width - 1, (int)(x / cell * 48))];
                    Set(left + c * cell + x, top + r * cell + y, p >>> 24 == 0 ? 0x02021C : p & 0xFFFFFF);
                }
        for (var i = 0; i <= 12; i++) for (var y = 0; y < rows * cell; y++) Set(Math.Round(left + i * cell), top + y, 0x3A2A1C);
        for (var i = 0; i <= rows; i++) for (var x = 0; x < 12 * cell; x++) Set(left + x, Math.Round(top + i * cell), 0x3A2A1C);
        return new(width, height, a);
    }

    static readonly ItemIcon[] Known = Enumerable.Range(1, 30).Select(i => Icon(i)).Concat(new[] { Icon(40, 2, 2), Icon(41, 2, 2), Icon(42, 2, 4), Icon(43, 2, 1) }).ToArray();

    [Theory]
    [InlineData(720, 100, 60)]
    [InlineData(901, 381, 220)]
    [InlineData(1080, 900.4, 300.7)]
    public void FindsAndReadsTheWindowAtAnySizeAndPlace(int height, double left, double top)
    {
        var p = Window(height, left, top, 10, (Known[4], 0, 0), (Known[9], 11, 9), (Known[30], 2, 1), (Known[32], 5, 3), (Icon(999), 8, 8));
        var g = RitualScanner.FindGrid(p)!.Value.Grid;
        Assert.InRange(g.X, left - 2, left + 2);
        Assert.InRange(g.Y, top - 2, top + 2);
        var spots = new RitualScanner(Known).Read(p, g).ToDictionary(s => (s.Column, s.Row), s => s.Item?.Name);
        Assert.Equal(new Dictionary<(int, int), string?> { [(0, 0)] = "Item 5", [(11, 9)] = "Item 10", [(2, 1)] = "Item 40", [(5, 3)] = "Item 42", [(8, 8)] = null }, spots);
    }

    // The way the game marks an item carried over from an earlier Ritual: a frame, a badge, and grey when out of reach.
    static void Mark(Pixels p, double left, double top, double cell, ItemIcon icon, int c, int r, bool grey, bool frame)
    {
        int x0 = (int)Math.Round(left + c * cell), y0 = (int)Math.Round(top + r * cell), w = (int)(icon.W * cell), h = (int)(icon.H * cell);
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var at = (y0 + y) * p.Width + x0 + x;
                double edge = Math.Min(Math.Min(x, y), Math.Min(w - x, h - y)) / cell, bx = x / cell - icon.W + 0.22, by = y / cell - icon.H + 0.22;
                if (frame && edge > 0.03 && edge < 0.12 || bx * bx + by * by < 0.045) p.Argb[at] = (255 << 24) | (grey ? 0x48484C : 0xC89A48);
                else if (grey && (p.Argb[at] & 0xFFFFFF) != 0x02021C)
                {
                    var v = p.Argb[at];
                    var l = (int)((0.3 * (v >> 16 & 255) + 0.59 * (v >> 8 & 255) + 0.11 * (v & 255)) * 0.42);
                    p.Argb[at] = (255 << 24) | (l * 0x010101);
                }
            }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void ReadsItemsWithAFrameAndBadge(bool grey, bool frame)
    {
        const int height = 901;
        var p = Window(height, 381, 220, 10, (Known[4], 0, 0), (Known[9], 1, 0), (Known[30], 4, 2));
        Mark(p, 381, 220, height * 0.0488, Known[4], 0, 0, grey, frame);
        Mark(p, 381, 220, height * 0.0488, Known[30], 4, 2, grey, frame);
        var spots = new RitualScanner(Known).Read(p, RitualScanner.FindGrid(p)!.Value.Grid).OrderBy(s => s.Column).Select(s => s.Item?.Name);
        Assert.Equal(new[] { "Item 5", "Item 10", "Item 40" }, spots);
    }

    // The cells of an item the character cannot equip are red instead of blue.
    [Theory]
    [InlineData(null, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void ReadsItemsTheCharacterCannotEquip(bool? grey, bool frame)
    {
        const int height = 1080;
        const double cell = height * 0.0488;
        var p = Window(height, 300, 270, 10, (Known[30], 0, 0), (Known[32], 2, 0), (Known[4], 5, 5), (Known[9], 6, 5));
        if (grey is { } g)
            foreach (var (icon, c, r) in new[] { (Known[30], 0, 0), (Known[32], 2, 0), (Known[4], 5, 5) }) Mark(p, 300, 270, cell, icon, c, r, g, frame);
        for (var y = 270; y < 270 + 6 * cell; y++)
            for (var x = 300; x < 300 + 6 * cell; x++)
                if ((p.Argb[y * p.Width + x] & 0xFFFFFF) == 0x02021C) p.Argb[y * p.Width + x] = unchecked((int)0xFF2C0303);
        var spots = new RitualScanner(Known).Read(p, new(300, 270, cell)).OrderBy(s => s.Column).Select(s => s.Item?.Name);
        Assert.Equal(new[] { "Item 40", "Item 42", "Item 5", "Item 10" }, spots);
    }

    // An empty socket is a dark disc with a light rim over the middle of the item.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReadsItemsWithASocket(bool grey)
    {
        const int height = 1080;
        const double cell = height * 0.0488;
        var p = Window(height, 300, 270, 10, (Known[30], 0, 0), (Known[32], 2, 0));
        foreach (var (icon, c) in new[] { (Known[30], 0), (Known[32], 2) })
        {
            if (grey) Mark(p, 300, 270, cell, icon, c, 0, true, false);
            double mx = 300 + (c + icon.W / 2.0) * cell, my = 270 + icon.H / 2.0 * cell;
            for (var y = (int)(my - cell / 2); y < my + cell / 2; y++)
                for (var x = (int)(mx - cell / 2); x < mx + cell / 2; x++)
                    if (Math.Sqrt((x - mx) * (x - mx) + (y - my) * (y - my)) / cell is < 0.38 and var d) p.Argb[y * p.Width + x] = unchecked((int)(d > 0.3 ? 0xFF706860 : 0xFF0A0A0A));
        }
        var spots = new RitualScanner(Known).Read(p, new(300, 270, cell)).OrderBy(s => s.Column).Select(s => s.Item?.Name);
        Assert.Equal(new[] { "Item 40", "Item 42" }, spots);
    }

    // Places measured on two real screenshots of the window, 1850x898 and 1920x1080.
    [Theory]
    [InlineData(381, 220.1, 43.81, 447, 181, RitualClick.Reroll)]
    [InlineData(381, 220.1, 43.81, 843, 181, RitualClick.Stay)]   // defer
    [InlineData(381, 220.1, 43.81, 404, 330, RitualClick.Stay)]   // an item
    [InlineData(381, 220.1, 43.81, 917, 128, RitualClick.Close)]  // close
    [InlineData(381, 220.1, 43.81, 1500, 600, RitualClick.Outside)] // the inventory
    [InlineData(307, 267, 52.6, 388, 221, RitualClick.Reroll)]
    [InlineData(307, 267, 52.6, 860, 221, RitualClick.Stay)]
    [InlineData(307, 267, 52.6, 626, 883, RitualClick.Stay)]      // the defer item button
    [InlineData(307, 267, 52.6, 948, 157, RitualClick.Close)]
    public void KnowsWhatAClickMeans(double x, double y, double cell, double atX, double atY, RitualClick expected) =>
        Assert.Equal(expected, new RitualGrid(x, y, cell).ClickAt(atX, atY));

    // With items along the first line and a border that looks like one more, only the top of the window tells the columns apart.
    [Theory]
    [InlineData(901)]
    [InlineData(1080)]
    public void TheBorderIsNotTakenForAColumn(int height)
    {
        double cell = height * 0.0488, left = 300, top = 270;
        var p = Window(height, left, top, 10, (Known[4], 0, 0), (Known[9], 11, 9));
        void Fill(double x, double y, double w, double h, int c)
        {
            for (var yy = (int)y; yy < y + h; yy++) for (var xx = (int)x; xx < x + w; xx++) p.Argb[yy * p.Width + xx] = (255 << 24) | c;
        }
        Fill(left + cell - 2, top + cell + 2, 5, 9 * cell - 4, 0x0A0A0A);
        Fill(left + 12 * cell - 1, top - 5, 3, 10 * cell + 10, 0x903030);
        for (var r = 1; r < 10; r++) Fill(left + 12 * cell, top + r * cell, cell, 1, 0x3A2A1C);
        foreach (var side in new[] { -1, 1 })
            foreach (var (at, size) in new[] { (4.6, 1.1), (2.0, 0.4), (3.3, 0.2) })
                Fill(left + (6 + side * at - size / 2) * cell, top - (1 + size / 2) * cell, size * cell, size * cell, 0x806040);
        Assert.InRange(RitualScanner.FindGrid(p)!.Value.Grid.X, left - 2, left + 2);
    }

    // A focus: a square picture in the middle of 2x3 cells.
    [Fact]
    public void ReadsPicturesThatDoNotFillTheirCells()
    {
        const int height = 1080;
        double cell = height * 0.0488, left = 300, top = 270;
        var square = Known.First(i => i.W == 2 && i.H == 2);
        var focus = new ItemIcon(square.Item with { Name = "Focus" }, 2, 3, square.Image);
        var p = Window(height, left, top, 10, (focus with { H = 2 }, 4, 1));
        // Moves the picture half a cell down, over the blue of all six cells.
        int x0 = (int)(left + 4 * cell) + 2, y0 = (int)(top + cell) + 2, w = (int)(2 * cell) - 3, h = (int)(3 * cell) - 3, half = (int)Math.Round(cell / 2);
        for (var y = h - 1; y >= 0; y--)
            for (var x = 0; x < w; x++)
                p.Argb[(y0 + y) * p.Width + x0 + x] = y >= half && y < half + (int)(2 * cell) - 3 ? p.Argb[(y0 + y - half) * p.Width + x0 + x] : unchecked((int)0xFF02021C);
        var spots = new RitualScanner(Known.Append(focus)).Read(p, new(left, top, cell));
        Assert.Equal(new[] { ("Focus", 4, 1) }, spots.Select(s => (s.Item?.Name ?? "?", s.Column, s.Row)));
    }

    [Fact]
    public void OtherGridsAreNotTheRitualWindow()
    {
        Assert.Null(RitualScanner.FindGrid(Window(900, 100, 100, 5)));  // inventory
        Assert.Null(RitualScanner.FindGrid(Window(900, 100, 100, 12))); // stash
        Assert.Null(RitualScanner.FindGrid(new(1600, 900, new int[1600 * 900])));
    }

    [Fact]
    public void ReadsTheRitualKeysFromTheGameConfig()
    {
        var keys = GameFolder.RitualKeys(new[] { "[ACTION_KEYS]", "generic_league_key=86", "ritual_rewards_window=0", "open_map=9", "[WASD_ACTION_KEYS]", "ritual_rewards_window=85 2" });
        Assert.Equal(new HashSet<int> { 86, 85 }, keys);
    }

    [Fact]
    public void ReadsTheItemSizeFromThePictureAddress()
    {
        static string Url(string json) => "https://web.poecdn.com/gen/image/" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_') + "/abc/X.png";
        Assert.Equal((2, 3), IconStore.Cells(Url("[25,14,{\"f\":\"2DItems/X\",\"w\":2,\"h\":3,\"scale\":1}]")));
        Assert.Equal((1, 1), IconStore.Cells(Url("[25,14,{\"f\":\"2DItems/X\",\"scale\":1}]")));
        Assert.Equal((1, 1), IconStore.Cells("https://web.poecdn.com/other.png"));
    }

    sealed class Counting : HttpMessageHandler
    {
        public List<string> Asked = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            lock (Asked) Asked.Add(r.RequestUri!.ToString());
            return Task.FromResult(r.RequestUri.ToString().Contains("bad") ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[] { 1 }) });
        }
    }

    [Fact]
    public async Task PicturesAreDownloadedOnceAndOnlyFromTheGamesSite()
    {
        var folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            var web = new Counting();
            var store = new IconStore(new PriceClient(web), folder);
            PricedItem Item(string name, string category, bool unique, string url) => new(name, name, category, unique, 5, 9, url);
            var items = new[]
            {
                Item("omen", "ritual", false, "https://web.poecdn.com/a.png"), Item("unique", "weapon", true, "https://web.poecdn.com/b.png"),
                Item("missing", "ritual", false, "https://web.poecdn.com/bad.png"), Item("elsewhere", "ritual", false, "https://example.com/c.png"),
                Item("unique", "weapon", true, "https://web.poecdn.com/b.png") with { Listings = 3 }, new PricedItem("rune", "rune", "runes", false, 5, 9)
            };
            Assert.Equal(new[] { "omen", "unique" }, (await store.Get(items)).Select(x => x.Item.Name));
            Assert.Equal(3, web.Asked.Count);
            await store.Get(items.Take(2));
            Assert.Equal(3, web.Asked.Count);
        }
        finally { Directory.Delete(folder, true); }
    }
}
