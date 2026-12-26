using System.Text.RegularExpressions;

namespace Poe2Multitool;

/// <summary>What an item is worth, best first. D is everything cheaper than C.</summary>
public enum Tier { S, A, B, C, D }

/// <summary>
/// Sorts items into the filter's own tiers by their current price, as edits to its rules.
/// Items without a price, and those the user placed by hand, stay where they are.
/// </summary>
public static class AutoTiers
{
    // How good the tiers of a NeverSink filter are. Uniques have no tier between their third and the low value ones.
    static readonly Dictionary<string, Tier> Letters = new()
    {
        ["s"] = Tier.S, ["a"] = Tier.A, ["b"] = Tier.B, ["c"] = Tier.C, ["d"] = Tier.D, ["e"] = Tier.D,
        ["supplymagic"] = Tier.D, ["supplieslow"] = Tier.D, ["supplylow"] = Tier.D
    };
    // "Special" ones are bases that cheap and valuable uniques share. The game does not show which one it is.
    static readonly Dictionary<string, Tier> Uniques = new()
    {
        ["t1"] = Tier.S, ["multispecialhigh"] = Tier.S, ["t2"] = Tier.A, ["multispecial"] = Tier.A, ["earlyleague"] = Tier.A,
        ["t3"] = Tier.B, ["t3boss"] = Tier.B, ["hideable"] = Tier.C
    };
    static readonly string[] SharedTiers = { "multispecialhigh", "multispecial" };

    public const string Hide = "Hide", ByFilter = "Filter";
    static readonly Regex Uncut = new(@"^(Uncut \w+ Gem) \(Level (\d+)\)$"), Quoted = new("\"([^\"]+)\"");

    /// <summary>Names an item in the settings. A unique is known by its base, which is all the game shows on the ground.</summary>
    public static string Id(string baseType, bool unique) => (unique ? "unique " : "") + baseType;
    public static string Id(PricedItem i) => Id(i.BaseType, i.IsUnique);

    /// <summary>What the tiers are called, by Tier.</summary>
    public static string[] Names(bool unique) => unique ? new[] { "T1", "T2", "T3", "Low" } : new[] { "S", "A", "B", "C", "D" };

    static string Kind(FilterRule r) => r.Key[..r.Key.LastIndexOf(' ')];
    static string Name(FilterRule r) => r.Key[(r.Key.LastIndexOf(' ') + 1)..];

    /// <summary>The value a rule stands for, or null when it is not one of a set of price tiers.</summary>
    public static Tier? Of(FilterRule r) => r.Items is not null && !r.IsDecorator && (Kind(r) == "uniques" ? Uniques : Letters).TryGetValue(Name(r), out var t) ? t : null;

    public static Tier Of(double price, Coins coins, Settings s) =>
        coins.AtLeast(price, s.TierSDivine, Coins.InDivine) ? Tier.S : coins.AtLeast(price, s.TierASecond, coins.Second) ? Tier.A
        // Without a third orb to measure with, nothing is called cheap yet.
        : coins.Third is not { } third || coins.AtLeast(price, s.TierBThird, third) ? Tier.B : coins.AtLeast(price, s.TierCThird, third) ? Tier.C : Tier.D;

    /// <summary>Where the tiers start right now, in words.</summary>
    public static string Limits(Coins c, Settings s, bool unique)
    {
        if (c.Divine <= 0) return "By price, once prices have been read";
        var n = unique ? new[] { "tier 1", "tier 2", "tier 3", "low value" } : new[] { "S", "A", "B", "D" };
        return $"By price: {n[0]} from {s.TierSDivine} Divine, {n[1]} from {s.TierASecond} {c.Second}, " + (c.Third is not { } third ? $"the rest {n[2]}"
            : $"{n[2]} from {s.TierBThird} {third}, " + (unique ? "" : $"C from {s.TierCThird} {third}, ") + $"the rest {n[3]}");
    }

    static IEnumerable<IGrouping<string, FilterRule>> Sets(IEnumerable<FilterRule> rules) =>
        rules.Where(r => Of(r) is not null).GroupBy(Kind).Where(g => g.Count() > 1);

    /// <summary>The categories with price tiers to sort into.</summary>
    public static HashSet<string> CategoriesOf(IEnumerable<FilterRule> rules) => Sets(rules).Select(g => FilterLayout.Of(g.First()).Name).ToHashSet();

    /// <summary>The user's edits together with the moves that prices ask for. The user's own are left as they are.</summary>
    public static Dictionary<string, RuleEdit> Edits(IReadOnlyList<FilterRule> rules, Settings s, IEnumerable<PricedItem> items, Coins coins, ISet<string> known)
    {
        var edits = new Dictionary<string, RuleEdit>(s.Rules);
        if (coins.Divine <= 0) return edits;
        var sets = Sets(rules).ToDictionary(g => g.Key, g => g.ToList());
        var auto = sets.Where(p => !s.AutoOff.Contains(FilterLayout.Of(p.Value[0]).Name)).Select(p => p.Key).ToHashSet();
        var places = new Dictionary<string, FilterRule>();
        var byHand = new HashSet<string>();
        // An item can also be listed in a tier that is switched off, which says nothing about where it is.
        foreach (var r in sets.Values.SelectMany(x => x).OrderBy(r => FilterEditor.With(r, s.Rules.GetValueOrDefault(r.Key)).State == RuleState.Off))
        {
            var e = s.Rules.GetValueOrDefault(r.Key);
            foreach (var item in FilterEditor.With(r, e).Items!) places.TryAdd(Id(item, r.IsUnique), r);
            if (e is not null) byHand.UnionWith(e.Add.Concat(e.Remove).Select(i => Id(i, r.IsUnique)));
        }

        var priced = items.Where(i => i.Price > 0).GroupBy(Id).ToDictionary(g => g.Key, g => g.ToList());
        // Where the filter keeps most items of a price list is where the ones it does not know yet belong.
        var homes = priced.Where(p => places.ContainsKey(p.Key)).GroupBy(p => (p.Value[0].Category, p.Value[0].IsUnique))
            .ToDictionary(g => g.Key, g => g.GroupBy(p => Kind(places[p.Key])).MaxBy(k => k.Count())!.Key);
        var taken = rules.Where(r => Of(r) is null && !r.IsDecorator && Name(r) is not (FilterRule.LeftOver or "restex")).ToList();
        bool Taken(PricedItem i) => taken.Any(r => r.IsUnique == i.IsUnique &&
            (r.Items?.Contains(i.BaseType) == true || r.Conditions.Any(c => c.StartsWith("BaseType") && Quoted.Matches(c).Any(q => i.BaseType.Contains(q.Groups[1].Value)) || c.StartsWith("Class") && c.Contains($"\"{i.BaseType}\""))));

        foreach (var id in priced.Keys.Union(s.ItemTiers.Keys))
        {
            var chosen = s.ItemTiers.TryGetValue(id, out var choice);
            if (chosen && !Enum.IsDefined(typeof(Tier), choice!) || !chosen && byHand.Contains(id)) continue;
            var worth = priced.GetValueOrDefault(id);
            var from = places.GetValueOrDefault(id);
            string? kind = from is not null ? Kind(from) : worth is not null && known.Contains(worth[0].BaseType) && !Taken(worth[0]) ? homes.GetValueOrDefault((worth[0].Category, worth[0].IsUnique)) : null;
            if (kind is null || !chosen && !auto.Contains(kind)) continue;

            var unique = kind == "uniques";
            Tier? now = from is null ? null : Of(from);
            var (tier, shared) = chosen ? (Enum.Parse<Tier>(choice!), false) : Worth(worth!, coins, s, now);
            if (unique && tier > Tier.C) tier = Tier.C;
            if (now == tier) continue;
            var to = Best(sets[kind], tier, shared);
            if (to.Key == from?.Key) continue;
            var item = unique ? id["unique ".Length..] : id;
            foreach (var r in sets[kind])
            {
                var has = FilterEditor.With(r, edits.GetValueOrDefault(r.Key)).Items!.Contains(item);
                if (r.Key != to.Key && !has) continue;
                var e = edits[r.Key] = Copy(edits.GetValueOrDefault(r.Key));
                e.Add.Remove(item);
                e.Remove.Remove(item);
                (r.Key == to.Key ? e.Add : e.Remove).Add(item);
            }
        }
        return edits;
    }

    /// <summary>The tier an item's price asks for, and whether cheaper uniques share its base.</summary>
    static (Tier Tier, bool Shared) Worth(List<PricedItem> items, Coins coins, Settings s, Tier? now)
    {
        var best = items.MaxBy(i => i.Price)!;
        Tier tier = Of(best.Price, coins, s), worst = Of(items.Min(i => i.Price), coins, s);
        // A handful of listings can be one person asking a silly price, so they cannot make it S, and cannot move an item down.
        // Other items have the prices they were really traded at.
        if (best.IsUnique && best.Listings < s.MinListings)
        {
            if (tier < Tier.A) tier = Tier.A;
            if (now < tier) tier = now.Value;
        }
        return (tier, worst > tier);
    }

    /// <summary>The rule for a tier. A filter may lack one, which leaves the next lower, or else the next higher.</summary>
    static FilterRule Best(List<FilterRule> set, Tier tier, bool shared) =>
        set.OrderBy(r => Of(r) < tier).ThenBy(r => Math.Abs((int)Of(r)! - (int)tier)).ThenBy(r => SharedTiers.Contains(Name(r)) != shared).First();

    static RuleEdit Copy(RuleEdit? e) => e is null ? new()
        : new() { State = e.State, Look = e.Look, Numbers = e.Numbers, Add = e.Add.ToList(), Remove = e.Remove.ToList() };

    /// <summary>Which tier each item is in, and whether that tier is shown.</summary>
    public static Dictionary<string, (Tier Tier, bool Shown)> Placed(IEnumerable<FilterRule> rules, IReadOnlyDictionary<string, RuleEdit> edits)
    {
        var placed = new Dictionary<string, (Tier, bool)>();
        foreach (var (r, now) in Sets(rules).SelectMany(g => g).Select(r => (r, FilterEditor.With(r, edits.GetValueOrDefault(r.Key)))).OrderBy(x => x.Item2.State == RuleState.Off))
        {
            foreach (var i in now.Items!) placed.TryAdd(Id(i, r.IsUnique), (Of(r)!.Value, now.State == RuleState.Show));
        }
        return placed;
    }

    // The filter's own looks for uncut gems, best first. It gives them by level.
    static readonly (Tier Tier, string Rule)[] GemLooks = { (Tier.S, "gems->uncut skill20"), (Tier.A, "gems->uncut skill19"), (Tier.B, "gems->uncut spiritgemprogression18") };

    /// <summary>
    /// Filters rank uncut gems by level, but a low level can be worth more than a high one. These rules show each level
    /// that is worth something, and go before the filter's own. Cheap levels are left to the filter, which knows when they are useful.
    /// </summary>
    public static string GemRules(IReadOnlyList<FilterRule> rules, Settings s, IEnumerable<PricedItem> items, Coins coins)
    {
        if (coins.Divine <= 0 || s.AutoOff.Contains("Gems")) return "";
        var text = "";
        foreach (var (tier, key) in GemLooks)
        {
            // Without a third orb to measure with, everything would count as B.
            if (tier == Tier.B && coins.Third is null) continue;
            var edit = s.Rules.GetValueOrDefault(key);
            if (rules.FirstOrDefault(r => r.Key == key) is not { } rule || edit?.State is RuleState.Hide or RuleState.Off) continue;
            foreach (var i in items.Where(i => i.Price > 0 && !s.ItemTiers.ContainsKey(Id(i)) && Of(i.Price, coins, s) == tier))
                if (Uncut.Match(i.Name) is { Success: true } gem)
                    text += $"Show # Worth showing for its price\n\tGemLevel {gem.Groups[2].Value}\n\tBaseType \"{gem.Groups[1].Value}\"\n" + FilterEditor.LookText(FilterEditor.With(rule, edit).Look) + "\n";
        }
        return text;
    }

    /// <summary>The items the user chose to hide, as filter text that goes before the filter's own rules.</summary>
    public static string HiddenRules(IReadOnlyDictionary<string, string> choices, ISet<string> known)
    {
        var hidden = choices.Where(c => c.Value == Hide).Select(c =>
        {
            var unique = c.Key.StartsWith("unique ");
            var name = unique ? c.Key["unique ".Length..] : c.Key;
            var gem = Uncut.Match(name);
            return (Name: gem.Success ? gem.Groups[1].Value : name, Unique: unique, Level: gem.Success ? gem.Groups[2].Value : "");
        }).Where(i => known.Contains(i.Name));
        return string.Concat(hidden.GroupBy(i => (i.Unique, i.Level)).OrderBy(g => g.Key.Unique).ThenBy(g => g.Key.Level).Select(g =>
            "Hide # Hidden by you\n" + (g.Key.Unique ? "\tRarity Unique\n" : "") + (g.Key.Level != "" ? $"\tGemLevel {g.Key.Level}\n" : "") +
            $"\tBaseType == {string.Join(" ", g.Select(i => i.Name).OrderBy(n => n, StringComparer.Ordinal).Select(n => $"\"{n}\""))}\n\n"));
    }
}
