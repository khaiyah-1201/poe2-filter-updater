using System.Drawing.Drawing2D;

namespace Poe2Multitool;

/// <summary>Item pictures by name. Each is fetched the first time it is drawn, so only what the user looks at is downloaded.</summary>
sealed class ItemArt
{
    readonly IconStore store;
    readonly Dictionary<string, Image?> images = new();
    // Newest first: what was asked for last is what is on screen now.
    readonly Stack<(string Item, string Url)> waiting = new();
    int loading;

    public IReadOnlyDictionary<string, string> Addresses = new Dictionary<string, string>();
    /// <summary>Raised on the window's thread when a picture arrived.</summary>
    public event Action? Arrived;

    public ItemArt(IconStore store) => this.store = store;

    /// <summary>Draws the picture, or nothing while there is none.</summary>
    public void Draw(Graphics g, string item, Rectangle r, float opacity = 1)
    {
        if (!images.TryGetValue(item, out var image))
        {
            images[item] = null;
            if (Addresses.TryGetValue(item, out var url)) { waiting.Push((item, url)); if (loading < 8) _ = Load(); }
        }
        if (image is null) return;
        var scale = Math.Min((float)r.Width / image.Width, (float)r.Height / image.Height);
        int w = Math.Max(1, (int)(image.Width * scale)), h = Math.Max(1, (int)(image.Height * scale));
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        using var look = new System.Drawing.Imaging.ImageAttributes();
        look.SetColorMatrix(new() { Matrix33 = opacity });
        g.DrawImage(image, new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, look);
    }

    async Task Load()
    {
        loading++;
        while (waiting.TryPop(out var next))
        {
            try
            {
                if (await store.Single(next.Url) is not { } file) continue;
                images[next.Item] = await Task.Run(() =>
                {
                    using var full = Image.FromFile(file);
                    // Kept small: a filter lists over a thousand items.
                    var scale = Math.Min(1f, 96f / Math.Max(full.Width, full.Height));
                    return new Bitmap(full, Math.Max(1, (int)(full.Width * scale)), Math.Max(1, (int)(full.Height * scale)));
                });
                Arrived?.Invoke();
            }
            // Image.FromFile reports a damaged picture as being out of memory.
            catch (Exception e) when (e is IOException or OutOfMemoryException or UnauthorizedAccessException or ArgumentException) { }
        }
        loading--;
    }
}
