using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Poe2FilterUpdater;

/// <summary>Reads prices from the public poe2scout API (https://api.poe2scout.com/swagger).</summary>
public sealed class PriceClient
{
    const string Api = "https://api.poe2scout.com/poe2/Leagues";
    const string BaseItems = "https://repoe-fork.github.io/poe2/base_items.min.json";
    const string NeverSink = "https://raw.githubusercontent.com/NeverSinkDev/NeverSink-Filter-for-PoE2/main/NeverSink%27s%20filter%202%20-%202-SEMI-STRICT.filter";
    static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    readonly HttpClient http;

    public PriceClient(HttpMessageHandler? handler = null)
    {
        http = new HttpClient(handler ?? DefaultHandler())
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("poe2-filter-updater/0.1");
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

    async Task<JsonDocument> Get(string url, CancellationToken ct) => JsonDocument.Parse(await GetText(url, ct));

    async Task<string> GetText(string url, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var r = await http.GetAsync(url, ct);
                // Being told to slow down is never retried here; the next scheduled run is soon enough.
                if (r.StatusCode == HttpStatusCode.TooManyRequests)
                    throw new InvalidOperationException("The server asked us to slow down. Will try again at the next update.");
                r.EnsureSuccessStatusCode();
                return await r.Content.ReadAsStringAsync(ct);
            }
            catch (Exception e) when (attempt < 3 && !ct.IsCancellationRequested &&
                (e is TaskCanceledException || e is HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError }))
            {
                await Task.Delay(TimeSpan.FromSeconds(3 * attempt), ct);
            }
        }
    }

    public async Task<List<League>> Leagues(CancellationToken ct = default)
    {
        using var d = await Get(Api, ct);
        return d.RootElement.EnumerateArray().Select(l => new League(
            l.GetProperty("Value").GetString()!, l.GetProperty("IsCurrent").GetBoolean(), Number(l, "DivinePrice"))).ToList();
    }

    public async Task<List<PricedItem>> Prices(string league, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var root = $"{Api}/{Uri.EscapeDataString(league)}";
        var items = new List<PricedItem>();
        using var cats = await Get($"{root}/Items/Categories", ct);
        foreach (var (kind, list, unique) in new[] { ("Uniques", "UniqueCategories", true), ("Currencies", "CurrencyCategories", false) })
            foreach (var c in cats.RootElement.GetProperty(list).EnumerateArray())
            {
                var category = c.GetProperty("ApiId").GetString()!;
                progress?.Report($"Scanning {category}...");
                int page = 1, pages;
                do
                {
                    await Task.Delay(Pause, ct);
                    using var d = await Get($"{root}/{kind}/ByCategory?category={Uri.EscapeDataString(category)}&perPage=250&page={page}", ct);
                    pages = (int)Number(d.RootElement, "Pages");
                    foreach (var i in d.RootElement.GetProperty("Items").EnumerateArray())
                    {
                        var text = i.GetProperty("Text").GetString()!;
                        items.Add(new(
                            unique ? i.GetProperty("Name").GetString()! : text,
                            unique ? i.GetProperty("Type").GetString()! : text,
                            category, unique, Number(i, "CurrentPrice"), (int)Number(i, "CurrentQuantity"),
                            i.TryGetProperty("IconUrl", out var icon) ? icon.GetString() : null));
                    }
                } while (++page <= pages);
            }
        return items;
    }

    /// <summary>Every item base name in the game. One unknown name makes the game reject a whole filter.</summary>
    public async Task<HashSet<string>> BaseNames(CancellationToken ct = default)
    {
        using var d = await Get(BaseItems, ct);
        return d.RootElement.EnumerateObject()
            .Select(p => p.Value.TryGetProperty("name", out var n) ? n.GetString() : null)
            .Where(n => !string.IsNullOrWhiteSpace(n)).ToHashSet()!;
    }

    /// <summary>NeverSink's official semi-strict filter, for people without a filter of their own.</summary>
    public Task<string> OfficialFilter(CancellationToken ct = default) => GetText(NeverSink, ct);

    public Task<byte[]> Icon(string url, CancellationToken ct = default) => http.GetByteArrayAsync(url, ct);

    // The API documents its numbers as "number or string".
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
