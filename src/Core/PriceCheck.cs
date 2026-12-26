using System.Globalization;
using System.Text.RegularExpressions;

namespace Poe2Multitool;

/// <summary>An item as the game copies it with Ctrl+C.</summary>
public sealed record CopiedItem(string Class, string Rarity, string Name, string Base, int? Level, int? GemLevel, bool Unidentified, List<(string Text, double Value)> Mods)
{
    /// <summary>The lines with a name, such as "Evasion Rating" or "Sockets".</summary>
    public Dictionary<string, string> Details { get; init; } = new();
    public List<(string Text, double Value)> Implicits { get; init; } = new();
    /// <summary>The prefixes and suffixes with their tiers. Empty when the game copied the item without them.</summary>
    public List<(string Text, int? Tier)> Tiers { get; init; } = new();
    static readonly Regex Roll = new(@"(?<=\d)\(-?[\d.]+(?:-[\d.]+)?\)"), Number = new(@"[+-]?\d+(?:\.\d+)?"), Kind = new(@" \(([a-z ]+)\)$"),
        Thousands = new(@"(?<=\d),(?=\d{3})"), Tier = new(@"\(Tier: (\d+)\)");
    // These come from the base, sockets or anointing, so another item can have them just as well.
    static readonly HashSet<string> NotItsOwn = new() { "implicit", "rune", "enchant", "augmented", "augment" };

    /// <summary>A mod with its numbers taken out.</summary>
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
            if (line.IndexOf(": ") is > 0 and var colon) details.TryAdd(line[..colon], Thousands.Replace(line[(colon + 2)..], ""));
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
        // Each affix has a line in braces above its mods, and some have two mods.
        var tiers = new List<(string, int?)>();
        foreach (var part in parts.Skip(1))
            for (var i = 0; i < part.Count; i++)
            {
                if (!part[i].StartsWith('{') || !part[i].Contains("Prefix Modifier") && !part[i].Contains("Suffix Modifier")) continue;
                var lines = part.Skip(i + 1).TakeWhile(l => !l.StartsWith('{')).Select(l => Roll.Replace(Kind.Replace(l, ""), ""));
                tiers.Add((string.Join(", ", lines), Tier.Match(part[i]) is { Success: true } t ? int.Parse(t.Groups[1].Value) : null));
            }
        return new(Field(head, "Item Class"), rarity, names[0], type, Whole("Item Level"), Whole("Level"), rest.Contains("Unidentified"), mods) { Details = details, Implicits = implicits, Tiers = tiers };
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
