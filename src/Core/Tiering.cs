using System.Text.RegularExpressions;

namespace Poe2Multitool;

/// <summary>What a filter can match on, and how good it is.</summary>
public sealed record Rule(Tier Tier, string BaseType, bool Unique, int? GemLevel, double Price, bool Stacks, string Note)
{
    /// <summary>Names the rule in the settings. A unique is known by its base, which is all the game shows on the ground.</summary>
    public string Id => MakeId(BaseType, Unique, GemLevel);
    public static string MakeId(string baseType, bool unique, int? gemLevel) => (unique ? "unique " : "") + baseType + (gemLevel is { } n ? $" (Level {n})" : "");
}

public static class Tiering
{
    static readonly Regex Uncut = new(@"^(Uncut \w+ Gem) \(Level (\d+)\)$");
    static readonly HashSet<string> NoStacks = new() { "uncutgems", "lineagesupportgems", "fragments", "map" };

    public static Tier Of(double price, double divine, Settings s)
    {
        var d = price / divine;
        return d >= s.TierS ? Tier.S : d >= s.TierA ? Tier.A : d >= s.TierB ? Tier.B : d >= s.TierC ? Tier.C : Tier.None;
    }

    // A handful of listings can be one person asking a silly price.
    static Tier Of(PricedItem i, double divine, Settings s)
    {
        var t = Of(i.Price, divine, s);
        return i.Listings < s.MinListings && t < Tier.B ? Tier.B : t;
    }

    /// <summary>Some price lists write "Abyss Precursor Tablet" where the game says "Abyss Tablet".</summary>
    public static string GameName(string name, ISet<string> known)
    {
        var shorter = name.Replace("Precursor Tablet", "Tablet");
        return !known.Contains(name) && known.Contains(shorter) ? shorter : name;
    }

    /// <summary>The Rule.Id a priced item falls under.</summary>
    public static string IdOf(PricedItem i) => Rule.MakeId(i.BaseType, i.IsUnique, null);

    public const string Hide = "Hide", ByFilter = "Filter";

    /// <summary>
    /// Puts the user's own choices in place of the market's. Works for items without a price too, so a choice
    /// does not lapse when nobody sells the item for an hour. Returns the rules to show and those to hide.
    /// </summary>
    public static (List<Rule> Shown, List<Rule> Hidden) Choose(IEnumerable<Rule> rules, IReadOnlyDictionary<string, string> choices,
        ISet<(bool Unique, string BaseType)> claimed, ISet<string> known)
    {
        var shown = rules.Where(r => !choices.ContainsKey(r.Id) && !claimed.Contains((r.Unique, r.BaseType))).ToList();
        var hidden = new List<Rule>();
        var before = rules.GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var (id, choice) in choices)
        {
            if (!before.TryGetValue(id, out var rule))
            {
                var unique = id.StartsWith("unique ");
                var name = unique ? id[7..] : id;
                var gem = Uncut.Match(name);
                if (gem.Success) name = gem.Groups[1].Value;
                if (!known.Contains(name)) continue;
                rule = new(Tier.None, name, unique, gem.Success ? int.Parse(gem.Groups[2].Value) : null, 0, false, "");
            }
            if (choice == Hide) hidden.Add(rule);
            else if (Enum.TryParse<Tier>(choice, out var tier) && tier < Tier.None) shown.Add(rule with { Tier = tier });
        }
        return (shown, hidden);
    }

    public static List<Rule> Build(IEnumerable<PricedItem> items, double divine, Settings s, ISet<string> known)
    {
        var rules = new List<Rule>();
        var priced = items.Where(i => i.Price > 0).Select(i => i with { BaseType = GameName(i.BaseType, known) }).ToList();

        foreach (var i in priced.Where(i => !i.IsUnique))
        {
            var gem = Uncut.Match(i.BaseType);
            var name = gem.Success ? gem.Groups[1].Value : i.BaseType;
            if (!known.Contains(name)) continue;
            rules.Add(new(Of(i, divine, s), name, false, gem.Success ? int.Parse(gem.Groups[2].Value) : null,
                i.Price, !NoStacks.Contains(i.Category), ""));
        }

        // On the ground an unidentified unique only shows its base, and several uniques
        // can share one. Rank by the best it could be, one step lower when the
        // others on that base are worth clearly less.
        foreach (var g in priced.Where(i => i.IsUnique).GroupBy(i => i.BaseType))
        {
            if (!known.Contains(g.Key)) continue;
            var byValue = g.OrderBy(i => Of(i, divine, s)).ThenByDescending(i => i.Price).ToList();
            var best = Of(byValue[0], divine, s);
            var worst = Of(byValue[^1], divine, s);
            var tier = best < Tier.C && worst > best ? best + 1 : best;
            var note = string.Join(", ", byValue.Take(4).Select(i => i.Name)) + (byValue.Count > 4 ? ", ..." : "");
            rules.Add(new(tier, g.Key, true, null, byValue[0].Price, false, note));
        }
        return rules;
    }
}
