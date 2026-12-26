using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Poe2Multitool;

/// <summary>Keeps the item pictures the Ritual overlay compares with, downloading each one once.</summary>
public sealed class IconStore
{
    readonly PriceClient client;
    readonly string folder;

    public IconStore(PriceClient client, string? folder = null)
    {
        this.client = client;
        this.folder = folder ?? Path.Combine(Settings.Folder, "icons");
    }

    /// <summary>Only uniques, omens and the other things Ritual gives come with a picture.</summary>
    public static bool Wanted(PricedItem i) => i.Price > 0 && IsGameImage(i.IconUrl);

    // The address comes from the price service, so make sure it is one of the game's own pictures.
    static bool IsGameImage(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.Host is "web.poecdn.com" or "repoe-fork.github.io";

    /// <summary>Returns each item with the file of its picture. Pictures that fail to download are left out.</summary>
    public async Task<List<(PricedItem Item, string File)>> Get(IEnumerable<PricedItem> items, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(folder);
        // A unique can be listed on two bases that look the same. The one people actually sell is the one Ritual offers.
        var all = items.Where(Wanted).GroupBy(i => (i.IconUrl, i.Name)).Select(g => g.MaxBy(i => i.Listings)!).Select(i => (Item: i, File: Path.Combine(folder, Name(i.IconUrl!)))).ToList();
        var missing = all.Where(x => !File.Exists(x.File)).DistinctBy(x => x.File).ToList();
        var done = 0;
        await Parallel.ForEachAsync(missing, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = ct }, async (x, t) =>
        {
            try
            {
                var bytes = await client.Icon(x.Item.IconUrl!, t);
                var tmp = x.File + ".tmp";
                await File.WriteAllBytesAsync(tmp, bytes, t);
                File.Move(tmp, x.File, overwrite: true);
            }
            catch (Exception e) when (e is HttpRequestException or IOException || e is TaskCanceledException && !ct.IsCancellationRequested) { }
            if (Interlocked.Increment(ref done) % 25 == 0) progress?.Report($"Getting item pictures, {done} of {missing.Count}...");
        });
        return all.Where(x => File.Exists(x.File)).ToList();
    }

    /// <summary>One picture as a file, downloaded the first time; null when there is none.</summary>
    public async Task<string?> Single(string url, CancellationToken ct = default)
    {
        if (!IsGameImage(url)) return null;
        var file = Path.Combine(folder, Name(url));
        if (File.Exists(file)) return file;
        try
        {
            var bytes = await client.Icon(url, ct);
            Directory.CreateDirectory(folder);
            var tmp = $"{file}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(tmp, bytes, ct);
            File.Move(tmp, file, overwrite: true);
            return file;
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is TaskCanceledException && !ct.IsCancellationRequested) { return null; }
    }

    static string Name(string url) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url))) + ".png";

    /// <summary>How many cells an item covers. The picture's address says so, in base64 JSON; one cell when it does not.</summary>
    public static (int W, int H) Cells(string url)
    {
        try
        {
            var part = url.Split('/').First(p => p.StartsWith("Wz")).Replace('-', '+').Replace('_', '/');
            using var d = JsonDocument.Parse(Convert.FromBase64String(part.PadRight((part.Length + 3) / 4 * 4, '=')));
            int Get(string n) => d.RootElement[2].TryGetProperty(n, out var v) ? v.GetInt32() : 1;
            return (Get("w"), Get("h"));
        }
        catch (Exception e) when (e is InvalidOperationException or FormatException or JsonException or IndexOutOfRangeException) { return (1, 1); }
    }
}
