using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;

namespace Poe2Multitool;

/// <summary>Reads prices from the economy endpoints poe.ninja offers to other programs (https://poe.ninja/docs/api).</summary>
public sealed class PriceClient
{
    const string Api = "https://poe.ninja/poe2/api/economy/";
    const string RePoE = "https://repoe-fork.github.io/poe2/";
    const string NeverSink = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%202-SEMI-STRICT.filter";
    readonly TimeSpan pause;

    readonly HttpClient http;

    public PriceClient(HttpMessageHandler? handler = null)
    {
        // Spread the requests out, except against a stand-in for the web.
        pause = handler is null ? TimeSpan.FromMilliseconds(250) : TimeSpan.Zero;
        http = new HttpClient(handler ?? DefaultHandler())
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("poe2-price-client/1.0");
    }

    // On PCs with half-working IPv6 each dead address costs 21 seconds, so try IPv4 first
    // and give up on an address quickly.
    static SocketsHttpHandler DefaultHandler() => new()
    {
        AutomaticDecompression = DecompressionMethods.All,
        ConnectCallback = async (context, ct) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
            Exception? last = null;
            foreach (var a in addresses.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1))
            {
                var socket = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(5));
                try
                {
                    await socket.ConnectAsync(a, context.DnsEndPoint.Port, limit.Token);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (Exception e) when (!ct.IsCancellationRequested) { socket.Dispose(); last = e; }
                catch { socket.Dispose(); throw; }
            }
            throw new HttpRequestException($"Could not connect to {context.DnsEndPoint.Host}.", last);
        }
    };

    async Task<string> GetText(string url, CancellationToken ct)
    {
        using var r = await Send(url, null, ct);
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadAsStringAsync(ct);
    }

    async Task<HttpResponseMessage> Send(string url, EntityTagHeaderValue? unlessStill, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, url);
                if (unlessStill is not null) ask.Headers.IfNoneMatch.Add(unlessStill);
                var r = await http.SendAsync(ask, ct);
                // Being told to slow down is never retried here; the next scheduled run is soon enough.
                if (r.StatusCode == HttpStatusCode.TooManyRequests)
                    throw new InvalidOperationException("The server asked us to slow down. Will try again at the next update.");
                if (r.StatusCode is not (HttpStatusCode.NotModified or HttpStatusCode.NotFound)) r.EnsureSuccessStatusCode();
                return r;
            }
            catch (Exception e) when (attempt < 3 && !ct.IsCancellationRequested &&
                (e is TaskCanceledException || e is HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError }))
            {
                await Task.Delay(TimeSpan.FromSeconds(3 * attempt), ct);
            }
        }
    }

    /// <summary>The first league is the current challenge league.</summary>
    public async Task<List<League>> Leagues(CancellationToken ct = default)
    {
        using var d = JsonDocument.Parse(await Economy("leagues", ct) ?? "[]");
        return d.RootElement.EnumerateArray().Select((l, n) => new League(l.GetProperty("id").GetString()!, n == 0)).ToList();
    }

    const string Exchange = "exchange/current/overview", Stash = "stash/current/item/overview";

    // What to ask poe.ninja for, and the category it becomes here.
    static readonly (string Path, string Type, string Category)[] Sections =
    {
        (Exchange, "Currency", "currency"), (Exchange, "Fragments", "fragments"), (Exchange, "UncutGems", "uncutgems"),
        (Exchange, "LineageSupportGems", "lineagesupportgems"), (Exchange, "Essences", "essences"), (Exchange, "Runes", "runes"),
        (Exchange, "SoulCores", "ultimatum"), (Exchange, "Idols", "idol"), (Exchange, "Ritual", "ritual"), (Exchange, "Abyss", "abyss"),
        (Exchange, "Breach", "breach"), (Exchange, "Delirium", "delirium"), (Exchange, "Expedition", "expedition"),
        (Exchange, "Verisium", "verisium"), (Exchange, "Forgemarks", "forgemarks"),
        (Stash, "UniqueWeapons", "weapon"), (Stash, "UniqueArmours", "armour"), (Stash, "UniqueAccessories", "accessory"),
        (Stash, "UniqueJewels", "jewel"), (Stash, "UniqueFlasks", "flask"), (Stash, "UniqueCharms", "flask"),
        (Stash, "UniqueSanctumRelics", "sanctum"), (Stash, "UniqueTablets", "map"), (Stash, "PrecursorTablets", "map")
    };

    /// <summary>All prices in Exalted Orbs. Pictures are for the items the Ritual window can show.</summary>
    public async Task<List<PricedItem>> Prices(string league, IReadOnlyDictionary<string, string> pictures, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var items = new List<PricedItem>();
        // Each section has its own slightly different rates, so all of them go through Divine Orbs and
        // back to Exalted Orbs at the currency section's rate, which comes first.
        double exaltedPerDivine = 0;
        foreach (var (path, type, category) in Sections)
        {
            progress?.Report($"Scanning {type}...");
            // Older leagues lack the newer sections.
            if (await Economy($"{path}?league={Uri.EscapeDataString(league)}&type={type}", ct) is not { } text) continue;
            using var d = JsonDocument.Parse(text);
            var root = d.RootElement;
            if (root.GetProperty("lines").GetArrayLength() == 0) continue;
            var core = root.GetProperty("core");
            double Rate(string orb) => core.GetProperty("primary").GetString() == orb ? 1 : Number(core.GetProperty("rates"), orb);
            if (Rate("divine") <= 0) continue;
            if (type == "Currency") exaltedPerDivine = Rate("exalted") / Rate("divine");
            if (exaltedPerDivine <= 0) throw new InvalidOperationException($"No Divine Orb price yet for {league}.");
            var toExalted = Rate("divine") * exaltedPerDivine;

            if (path == Exchange) items.AddRange(Traded(root, category, toExalted, pictures));
            else if (type == "PrecursorTablets") items.AddRange(Tablets(root, category, toExalted));
            else
                items.AddRange(root.GetProperty("lines").EnumerateArray().Select(l => new PricedItem(
                    Text(l, "name"), Text(l, "baseType"), category, true, Number(l, "primaryValue") * toExalted, (int)Number(l, "listingCount"), Text(l, "icon"))));
        }
        return items;
    }

    static IEnumerable<PricedItem> Traded(JsonElement root, string category, double toExalted, IReadOnlyDictionary<string, string> pictures)
    {
        var about = root.GetProperty("items").EnumerateArray().ToDictionary(i => Text(i, "id"), i => (Name: Text(i, "name"), Kind: Text(i, "category")));
        foreach (var l in root.GetProperty("lines").EnumerateArray())
        {
            if (!about.TryGetValue(Text(l, "id"), out var item)) continue;
            double value = Number(l, "primaryValue"), volume = Number(l, "volumePrimaryValue");
            // These are traded in bulk rather than listed, so count how many changed hands.
            var traded = value > 0 ? (int)Math.Min(int.MaxValue, Math.Round(volume / value)) : 0;
            var picture = category is "ritual" or "idol" || item.Kind == "Ritual" || item.Name == "Head of the King" ? pictures.GetValueOrDefault(item.Name) : null;
            // Rounded prices would leave an Exalted Orb a little above or below one Exalted Orb.
            yield return new(item.Name, item.Name, category, false, item.Name == "Exalted Orb" ? 1 : value * toExalted, traded, picture);
        }
    }

    // Priced per rarity, but a rule covers them all: use the cheapest that more than a few people sell.
    static IEnumerable<PricedItem> Tablets(JsonElement root, string category, double toExalted) =>
        root.GetProperty("lines").EnumerateArray().Where(l => Number(l, "primaryValue") > 0).GroupBy(l => Text(l, "baseType"))
            .Select(g => g.OrderBy(l => Number(l, "listingCount") < 5).ThenBy(l => Number(l, "primaryValue")).First())
            .Select(l => new PricedItem(Text(l, "baseType"), Text(l, "baseType"), category, false, Number(l, "primaryValue") * toExalted, (int)Number(l, "listingCount")));

    static string Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    // poe.ninja asks for conditional requests and no polling faster than its cache. Its prices change about once an hour.
    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(5);
    readonly Dictionary<string, (EntityTagHeaderValue? Tag, string Text, DateTime At)> seen = new();

    /// <summary>One answer from poe.ninja's economy API, or null when the league does not have it.</summary>
    async Task<string?> Economy(string path, CancellationToken ct)
    {
        var url = Api + path;
        var had = seen.TryGetValue(url, out var last);
        if (had && DateTime.UtcNow - last.At < Fresh) return last.Text;
        await Task.Delay(pause, ct);
        using var r = await Send(url, had ? last.Tag : null, ct);
        if (r.StatusCode == HttpStatusCode.NotFound) return null;
        var text = r.StatusCode == HttpStatusCode.NotModified ? last.Text : await r.Content.ReadAsStringAsync(ct);
        seen[url] = (r.Headers.ETag ?? last.Tag, text, DateTime.UtcNow);
        return text;
    }

    /// <summary>
    /// Every item base name in the game, with the address of its picture where there is one, as "name, tab, address" lines.
    /// One unknown name makes the game reject a whole filter.
    /// </summary>
    public async Task<string> BaseItems(CancellationToken ct = default)
    {
        using var d = JsonDocument.Parse(await GetText(RePoE + "base_items.min.json", ct));
        var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in d.RootElement.EnumerateObject())
        {
            var name = Text(p.Value, "name");
            if (string.IsNullOrWhiteSpace(name)) continue;
            var art = p.Value.TryGetProperty("visual_identity", out var v) && v.ValueKind == JsonValueKind.Object ? Text(v, "dds_file") : "";
            if (!found.TryGetValue(name, out var before) || before == "")
                found[name] = art.EndsWith(".dds") ? RePoE + string.Join('/', art[..^4].Split('/').Select(Uri.EscapeDataString)) + ".png" : "";
        }
        return string.Join('\n', found.Select(f => $"{f.Key}\t{f.Value}"));
    }

    /// <summary>The trade site's ids for item mods, which RePoE keeps with the game's stat texts.</summary>
    public async Task<string> TradeMods(CancellationToken ct = default) => TradeStats.Shorten(await GetText(RePoE + "stat_translations/stat_descriptions.min.json", ct));

    /// <summary>NeverSink's official semi-strict filter, for people without a filter of their own.</summary>
    public Task<string> OfficialFilter(CancellationToken ct = default) => GetText(NeverSink, ct);

    public Task<byte[]> Icon(string url, CancellationToken ct = default) => http.GetByteArrayAsync(url, ct);

    static double Number(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return 0;
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(),
            JsonValueKind.String => double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0,
            _ => 0
        };
    }
}
