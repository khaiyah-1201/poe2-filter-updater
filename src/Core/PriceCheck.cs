using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2Multitool;

/// <summary>An item as the game copies it with Ctrl+C.</summary>
public sealed record CopiedItem(string Class, string Rarity, string Name, string Base, int? Level, int? GemLevel, bool Unidentified, List<(string Text, double Value)> Mods)
{
    /// <summary>The lines with a name, such as "Evasion Rating" or "Sockets".</summary>
    public Dictionary<string, string> Details { get; init; } = new();
    public List<(string Text, double Value)> Implicits { get; init; } = new();
    static readonly Regex Roll = new(@"(?<=\d)\(-?[\d.]+(?:-[\d.]+)?\)"), Number = new(@"[+-]?\d+(?:\.\d+)?"), Kind = new(@" \(([a-z ]+)\)$");
    // These come from the base, sockets or anointing, so another item can have them just as well.
    static readonly HashSet<string> NotItsOwn = new() { "implicit", "rune", "enchant", "augmented", "augment" };

    /// <summary>A mod with its numbers taken out, the way the trade site lists it.</summary>
    public static string Pattern(string mod) => Number.Replace(mod, "#");

    /// <summary>Null when the text is not an item.</summary>
    public static CopiedItem? Read(string text, ISet<string> bases)
    {
        var parts = text.Replace("\r\n", "\n").Split("\n--------\n").Select(p => p.Split('\n').Select(l => l.Trim()).Where(l => l != "").ToList()).ToList();
        string Field(IEnumerable<string> lines, string name) => lines.FirstOrDefault(l => l.StartsWith(name + ": "))?[(name.Length + 2)..] ?? "";
        var head = parts[0];
        var rarity = Field(head, "Rarity");
        var names = head.Where(l => !l.StartsWith("Item Class: ") && !l.StartsWith("Rarity: ")).ToList();
        if (rarity == "" || names.Count == 0) return null;

        var rest = parts.Skip(1).SelectMany(p => p).ToList();
        int? Whole(string field) => Regex.Match(Field(rest, field), @"^\d+") is { Success: true } m && int.TryParse(m.Value, out var n) ? n : null;
        var type = names[^1];
        // A magic item has its base somewhere in its name, and quality puts a word before it.
        if (!bases.Contains(type)) type = bases.Where(b => (" " + type + " ").Contains(" " + b + " ")).MaxBy(b => b.Length) ?? type;

        var details = new Dictionary<string, string>();
        foreach (var line in rest.Where(l => !l.StartsWith('{')))
            if (line.IndexOf(": ") is > 0 and var colon) details.TryAdd(line[..colon], line[(colon + 2)..]);
        List<(string, double)> mods = new(), implicits = new();
        foreach (var line in rest.Where(l => !l.StartsWith('{') && !l.Contains(": ")))
        {
            var kind = Kind.Match(line);
            var built = kind.Success && kind.Groups[1].Value == "implicit";
            if (!built && kind.Success && NotItsOwn.Contains(kind.Groups[1].Value)) continue;
            var mod = Roll.Replace(kind.Success ? line[..kind.Index] : line, "");
            var numbers = Number.Matches(mod).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
            (built ? implicits : mods).Add((mod, numbers.Count == 0 ? 0 : numbers.Average()));
        }
        return new(Field(head, "Item Class"), rarity, names[0], type, Whole("Item Level"), Whole("Level"), rest.Contains("Unidentified"), mods) { Details = details, Implicits = implicits };
    }

    public bool IsUnique => Rarity == "Unique";

    /// <summary>The prices this item can have. More than one when it is unidentified and its base has several uniques.</summary>
    public List<PricedItem> Find(IEnumerable<PricedItem> prices)
    {
        var all = prices.Where(p => p.Price > 0 && p.IsUnique == IsUnique);
        if (IsUnique) return all.Where(p => p.BaseType == Base && (Unidentified || p.Name == Name)).OrderByDescending(p => p.Price).ToList();
        if (Rarity is "Magic" or "Rare") return new();
        var levelled = $"{Name} (Level {GemLevel})";
        return all.Where(p => p.Name == Name || GemLevel is not null && p.Name == levelled).Take(1).ToList();
    }
}

/// <summary>The trade site's ids for the mods an item can have, by CopiedItem.Pattern.</summary>
public static class TradeStats
{
    static readonly HashSet<string> Kinds = new() { "explicit", "fractured", "desecrated", "crafted" };

    /// <summary>Shortens RePoE's stat file, which is large, to "mod, tab, ids" lines.</summary>
    public static string Shorten(string json)
    {
        using var d = JsonDocument.Parse(json);
        var found = new SortedDictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        foreach (var e in d.RootElement.EnumerateArray())
            if (e.TryGetProperty("trade_stats", out var stats))
                foreach (var s in stats.EnumerateArray())
                {
                    string id = s.GetProperty("id").GetString()!, text = s.GetProperty("text").GetString()!;
                    // Ids with a choice behind them need more than the id.
                    if (!Kinds.Contains(s.GetProperty("type").GetString()!) || text.Contains('\n') || id.Contains('|')) continue;
                    var key = CopiedItem.Pattern(text.Replace(" (Local)", ""));
                    if (!found.TryGetValue(key, out var ids)) found[key] = ids = new(StringComparer.Ordinal);
                    ids.Add(id);
                }
        // RePoE only has the id for attack speed in general, not the one for a weapon's own.
        if (found.TryGetValue("#% increased Attack Speed", out var speed)) speed.UnionWith(Kinds.Select(k => k + ".stat_210067635"));
        return string.Join('\n', found.Select(f => $"{f.Key}\t{string.Join(' ', f.Value)}"));
    }

    public static Dictionary<string, string[]> Read(string text) =>
        text.Split('\n').Select(l => l.Split('\t')).Where(l => l.Length == 2).ToDictionary(l => l[0], l => l[1].Split(' '));
}

/// <summary>
/// Counts trade searches, because the site locks out whoever searches too fast. These are the limits it
/// gives with its answers, plus two seconds for safety. It can change them. Searches made on the page itself are not seen here.
/// </summary>
public sealed class SearchPace
{
    public static readonly (int Searches, int Seconds)[] Limits = { (5, 12), (15, 62), (30, 302), (600, 21602) };
    readonly List<DateTime> times = new();

    public void Add(DateTime now)
    {
        times.RemoveAll(t => now - t > TimeSpan.FromSeconds(Limits[^1].Seconds));
        times.Add(now);
    }

    /// <summary>How many more searches fit right now, and the seconds to wait when none do.</summary>
    public (int Left, int Wait) At(DateTime now)
    {
        int left = int.MaxValue, wait = 0;
        foreach (var (searches, seconds) in Limits)
        {
            var recent = times.Where(t => (now - t).TotalSeconds < seconds).OrderBy(t => t).ToList();
            left = Math.Min(left, Math.Max(0, searches - recent.Count));
            // There is room again once enough of them are old.
            if (recent.Count >= searches) wait = Math.Max(wait, (int)Math.Ceiling(seconds - (now - recent[^searches]).TotalSeconds));
        }
        return (left, wait);
    }

    /// <summary>What to tell the user, or null while there is nothing to worry about.</summary>
    public string? Warning(DateTime now) => At(now) switch
    {
        (0, var wait) => $"Too fast! Wait {(wait < 120 ? $"{wait} s" : $"{(wait + 59) / 60} min")}, or the trade site may lock you out.",
        (<= 2 and var left, _) => $"Slow down: {left} more {(left == 1 ? "search" : "searches")} before you should wait.",
        _ => null
    };
}
