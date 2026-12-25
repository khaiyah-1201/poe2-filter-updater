using System.Text.RegularExpressions;

namespace Poe2FilterUpdater;

/// <summary>What a filter can match on, and how good it is.</summary>
public sealed record Rule(Tier Tier, string BaseType, bool Unique, int? GemLevel, double Price, bool Stacks, string Note);

public static class Tiering
{
    static readonly Regex Uncut = new(@"^(Uncut \w+ Gem) \(Level (\d+)\)$");
    static readonly HashSet<string> NoStacks = new() { "uncutgems", "lineagesupportgems", "vaultkeys", "fragments" };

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

    /// <summary>The price service writes "Abyss Precursor Tablet" where the game says "Abyss Tablet".</summary>
    public static string GameName(string name, ISet<string> known)
    {
        var shorter = name.Replace("Precursor Tablet", "Tablet");
        return !known.Contains(name) && known.Contains(shorter) ? shorter : name;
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
