using System.Text.Json;

namespace Poe2Multitool;

public sealed record UpdateResult(string League, double DivinePrice, List<PricedItem> Items, Dictionary<string, (Tier Tier, bool Shown)> Placed,
    string OutputPath, bool Changed, int TierChanges, List<string> Skipped)
{
    public Coins Coins { get; } = Rates(DivinePrice, Items);

    public static Coins Rates(double divine, IEnumerable<PricedItem> items) => new(divine, items.FirstOrDefault(i => !i.IsUnique && i.Name == "Chaos Orb")?.Price ?? 0);

    /// <summary>Prices arrive in Exalted Orbs; this is what to divide them by to show them in the chosen orb.</summary>
    public (string Name, double Rate) Unit(bool chaos) => chaos && Coins.Chaos > 0 ? ("Chaos", Coins.Chaos) : ("Exalted", 1);
}

public sealed class Updater
{
    readonly PriceClient client;
    readonly string outputFolder, stateFolder;

    public Updater(PriceClient client, string? outputFolder = null, string? stateFolder = null)
    {
        this.client = client;
        this.outputFolder = outputFolder ?? GameFolder.Root;
        this.stateFolder = stateFolder ?? Settings.Folder;
    }

    /// <summary>Scans prices and rewrites the filter. Any failure throws before the existing filter is touched.</summary>
    public async Task<UpdateResult> Run(Settings s, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (!Directory.Exists(outputFolder))
            throw new InvalidOperationException($"Path of Exile 2 folder not found: {outputFolder}");
        if (string.IsNullOrWhiteSpace(s.OutputName) || s.OutputName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new InvalidOperationException("The filter name contains characters that are not allowed.");
        var output = Path.Combine(outputFolder, s.OutputName + ".filter");
        if (File.Exists(output) && !GameFolder.IsOurs(output))
            throw new InvalidOperationException($"{output} was not made by this program, so it will not be overwritten.");

        var baseText = await LeveledFilter(s, progress, ct);

        progress?.Report("Reading leagues...");
        var leagues = await client.Leagues(ct);
        var league = s.League == ""
            ? leagues.FirstOrDefault(l => l.IsCurrent && !l.Name.StartsWith("HC ")) ?? throw new InvalidOperationException("No current league found.")
            : leagues.FirstOrDefault(l => l.Name == s.League) ?? throw new InvalidOperationException($"League not found: {s.League}");

        progress?.Report("Reading item names...");
        var pictures = await KnownItems(ct);
        var known = pictures.Keys.ToHashSet();
        var items = await client.Prices(league.Name, pictures, progress, ct);
        if (!items.Any(i => i.Price > 0)) throw new InvalidOperationException($"No prices yet for {league.Name}.");

        var divine = items.FirstOrDefault(i => i.BaseType == "Divine Orb" && i.Price > 0)?.Price ?? throw new InvalidOperationException($"No Divine Orb price yet for {league.Name}.");
        var skipped = items.Where(i => i.Price > 0 && !known.Contains(i.BaseType) && !i.BaseType.StartsWith("Uncut ")).Select(i => i.BaseType).Distinct().ToList();

        var rules = FilterEditor.Read(baseText);
        var coins = UpdateResult.Rates(divine, items);
        var edits = AutoTiers.Edits(rules, s, items, coins, known);
        var placed = AutoTiers.Placed(rules, edits);
        var body = FilterWriter.Write(FilterEditor.Apply(baseText, edits, known), FilterEditor.OwnRules(s.OwnRules, s.Rules, known) + AutoTiers.HiddenRules(s.ItemTiers, known) + AutoTiers.GemRules(rules, s, items, coins));
        var changed = !File.Exists(output) || Body(await File.ReadAllTextAsync(output, ct)) != body;
        if (changed)
            AtomicFile.Write(output, $"{FilterWriter.Marker}\n# League: {league.Name}. Updated {DateTime.Now:yyyy-MM-dd HH:mm}. Prices: poe.ninja\n" + body);

        return new(league.Name, divine, items, placed, output, changed, TierChanges(league.Name, placed), skipped);
    }

    /// <summary>The filter to build on at the chosen rare strictness, which is what the user edits.</summary>
    public async Task<string> LeveledFilter(Settings s, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var text = await BaseFilter(s, progress, ct);
        return s.RareStrictness is { } level ? RareStrictness.Apply(text, level) : text;
    }

    /// <summary>Every item base the game knows, with the address of its picture.</summary>
    public async Task<Dictionary<string, string>> KnownItems(CancellationToken ct = default) =>
        (await Daily("game-items.txt", client.BaseItems, ct)).Split('\n').Select(l => l.Split('\t')).Where(l => l.Length == 2).ToDictionary(l => l[0], l => l[1]);

    /// <summary>The trade site's ids for item mods.</summary>
    public async Task<Dictionary<string, string[]>> TradeMods(CancellationToken ct = default) => TradeStats.Read(await Daily("trade-stats.txt", client.TradeMods, ct));

    /// <summary>The text of the filter to build on.</summary>
    public async Task<string> BaseFilter(Settings s, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (s.BaseFilter == "")
        {
            progress?.Report("Reading NeverSink's filter...");
            return await Daily("neversink.txt", client.OfficialFilter, ct);
        }
        if (!File.Exists(s.BaseFilter)) throw new InvalidOperationException($"Base filter not found: {s.BaseFilter}");
        if (GameFolder.IsOurs(s.BaseFilter)) throw new InvalidOperationException("The base filter cannot be this program's own output.");
        return await File.ReadAllTextAsync(s.BaseFilter, ct);
    }

    // These only change with game patches or filter releases, so one download a day is plenty.
    async Task<string> Daily(string file, Func<CancellationToken, Task<string>> download, CancellationToken ct)
    {
        var path = Path.Combine(stateFolder, file);
        if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < TimeSpan.FromDays(1))
            return await File.ReadAllTextAsync(path, ct);
        var text = await download(ct);
        Directory.CreateDirectory(stateFolder);
        AtomicFile.Write(path, text);
        return text;
    }

    static string Body(string text) => string.Join('\n', text.Split('\n').Skip(2));

    int TierChanges(string league, Dictionary<string, (Tier Tier, bool Shown)> placed)
    {
        var path = Path.Combine(stateFolder, "last-tiers.json");
        var now = placed.ToDictionary(p => $"{league}|{p.Key}", p => p.Value.Tier);
        Dictionary<string, Tier>? before = null;
        try { if (File.Exists(path)) before = JsonSerializer.Deserialize<Dictionary<string, Tier>>(File.ReadAllText(path)); }
        catch (JsonException) { } // only used for a count, so a damaged file just resets it
        Directory.CreateDirectory(stateFolder);
        AtomicFile.Write(path, JsonSerializer.Serialize(now));
        return before is null ? 0 : now.Count(p => before.TryGetValue(p.Key, out var t) && t != p.Value);
    }
}
