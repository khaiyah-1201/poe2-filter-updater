using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2Multitool;

/// <summary>One thing to search for. Total is the trade site's name for a weapon or armour total; everything else goes by stat ids.</summary>
public sealed class SearchLine
{
    public string Text { get; init; } = "";
    public string? Total { get; init; }
    public string[] Ids { get; init; } = Array.Empty<string>();
    /// <summary>Already counted in a total above it, so it starts off and out of sight.</summary>
    public bool Covered { get; init; }
    public bool On { get; set; }
    public double? Min { get; set; }
    public double? Max { get; set; }
}

/// <summary>A search for items like a copied one, which the user can change before opening it on the trade site.</summary>
public sealed class TradeSearch
{
    // The item classes the game prints, and what the trade site calls them.
    static readonly Dictionary<string, string> Categories = new()
    {
        ["Body Armours"] = "armour.chest", ["Boots"] = "armour.boots", ["Gloves"] = "armour.gloves", ["Helmets"] = "armour.helmet",
        ["Bucklers"] = "armour.buckler", ["Foci"] = "armour.focus", ["Quivers"] = "armour.quiver",
        ["Rings"] = "accessory.ring", ["Amulets"] = "accessory.amulet", ["Belts"] = "accessory.belt", ["Jewels"] = "jewel",
        ["Bows"] = "weapon.bow", ["Crossbows"] = "weapon.crossbow", ["Quarterstaves"] = "weapon.warstaff", ["Staves"] = "weapon.staff",
        ["Wands"] = "weapon.wand", ["Sceptres"] = "weapon.sceptre", ["Spears"] = "weapon.spear", ["Talismans"] = "weapon.talisman",
        ["One Hand Maces"] = "weapon.onemace", ["Two Hand Maces"] = "weapon.twomace", ["One Hand Swords"] = "weapon.onesword",
        ["Two Hand Swords"] = "weapon.twosword", ["One Hand Axes"] = "weapon.oneaxe", ["Two Hand Axes"] = "weapon.twoaxe",
        ["Daggers"] = "weapon.dagger", ["Claws"] = "weapon.claw", ["Flails"] = "weapon.flail"
    };
    static readonly Regex Range = new(@"(\d+(?:\.\d+)?)-(\d+(?:\.\d+)?)"),
        Defence = new(@"^(#% increased|# to(?: maximum)?) (Armour|Evasion Rating|Evasion|Energy Shield)(,? (and )?(Armour|Evasion Rating|Evasion|Energy Shield))*$"),
        Damage = new(@"^(#% increased Physical Damage|Adds # to # (Physical|Fire|Cold|Lightning) Damage|#% increased Attack Speed)$"),
        Resistance = new(@"^#% to (?:(all Elemental) Resistances|(Fire|Cold|Lightning)(?: and (Fire|Cold|Lightning|Chaos))? Resistances?)$");

    readonly CopiedItem item;
    public List<SearchLine> Lines { get; } = new();
    /// <summary>The kind of item, such as armour.chest, or null when only its own base makes sense.</summary>
    public string? Category { get; }
    public bool ExactBase { get; set; }
    public bool SameLevel { get; set; }
    public bool SameSockets { get; set; }
    public int Sockets { get; }
    /// <summary>How many of the ticked mods an item needs. Totals are always needed.</summary>
    public int Needed { get; set; }

    public TradeSearch(CopiedItem item, IReadOnlyDictionary<string, string[]> stats)
    {
        this.item = item;
        Sockets = item.Details.GetValueOrDefault("Sockets", "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        SameLevel = item.Rarity == "Normal" && item.Level is not null;
        if (item.Rarity is not ("Magic" or "Rare")) { ExactBase = true; return; }
        Category = Categories.GetValueOrDefault(item.Class);
        ExactBase = Category is null;

        double Number(string field) => Regex.Match(item.Details.GetValueOrDefault(field, ""), @"\d+(?:\.\d+)?") is { Success: true } m ? double.Parse(m.Value, CultureInfo.InvariantCulture) : 0;
        double Hit(params string[] kinds) => kinds.SelectMany(k => Range.Matches(item.Details.GetValueOrDefault(k + " Damage", "")))
            .Sum(m => (double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)) / 2);
        void Total(string id, string name, double value, bool on = true)
        {
            if (value > 0) Lines.Add(new() { Text = $"{name}: {Round(value)}", Total = id, On = on, Min = Below(value) });
        }

        Total("ar", "Armour", Number("Armour"));
        Total("ev", "Evasion Rating", Number("Evasion Rating"));
        Total("es", "Energy Shield", Number("Energy Shield"));
        var defended = Lines.Count > 0;
        double speed = Number("Attacks per Second"), physical = Hit("Physical") * speed, elemental = Hit("Fire", "Cold", "Lightning", "Elemental") * speed;
        var armed = physical + elemental > 0;
        Total("dps", "Damage per second", physical + elemental);
        if (physical > 0 && elemental > 0)
        {
            Total("pdps", "Physical damage per second", physical, on: false);
            Total("edps", "Elemental damage per second", elemental, on: false);
        }

        // Two resistances are worth the same as two others, so they are searched by what they add up to.
        double resistance = 0;
        var resisted = 0;
        foreach (var (text, value) in item.Mods.Concat(item.Implicits))
        {
            if (Resistance.Match(CopiedItem.Pattern(text)) is not { Success: true } m) continue;
            resisted++;
            resistance += value * (m.Groups[1].Success ? 3 : m.Groups[3].Success && m.Groups[3].Value != "Chaos" ? 2 : 1);
        }
        var summed = resisted > 1 && resistance > 0;
        if (summed) Lines.Add(new() { Text = $"{Round(resistance)}% total Elemental Resistance", Ids = new[] { "pseudo.pseudo_total_elemental_resistance" }, On = true, Min = Below(resistance) });

        foreach (var (text, value) in item.Mods)
        {
            var pattern = CopiedItem.Pattern(text);
            if (!stats.TryGetValue(pattern, out var ids)) continue;
            // A mod with chaos resistance in it is only partly in the total.
            var covered = defended && Defence.IsMatch(pattern) || armed && Damage.IsMatch(pattern) || summed && Resistance.IsMatch(pattern) && !pattern.Contains("Chaos");
            Lines.Add(new() { Text = text, Ids = ids, Covered = covered, On = !covered, Min = value > 0 ? Below(value) : null });
        }
        Needed = Usual;
    }

    static string Round(double n) => Math.Round(n, 1).ToString(CultureInfo.InvariantCulture);
    /// <summary>A little under the item's own number, because nothing else has exactly the same rolls.</summary>
    static double Below(double n) => n >= 20 ? Math.Floor(n * 0.9) : Math.Round(n * 0.9, 1);

    public int Ticked => Lines.Count(l => l.On && l.Total is null);
    /// <summary>Most of the ticked mods: no two rares are alike, so asking for all of them finds nothing.</summary>
    public int Usual => (int)Math.Ceiling(Ticked * 0.6);

    /// <summary>The trade site's search page, already filled in.</summary>
    public string Page(string league)
    {
        static Dictionary<string, object> Between(double? min, double? max)
        {
            var v = new Dictionary<string, object>();
            if (min is { } a) v["min"] = a;
            if (max is { } b) v["max"] = b;
            return v;
        }
        var query = new Dictionary<string, object> { ["status"] = new { option = "available" } };
        Dictionary<string, object> type = new(), equipment = new(), filters = new();
        if (ExactBase || Category is null) query["type"] = item.Base;
        else type["category"] = new { option = Category };
        if (item.IsUnique && !item.Unidentified) query["name"] = item.Name;
        if (item.Rarity is "Magic" or "Rare" or "Normal") type["rarity"] = new { option = "nonunique" };
        if (SameLevel && item.Level is { } level) type["ilvl"] = new { min = level };
        if (SameSockets && Sockets > 0) equipment["rune_sockets"] = new { min = Sockets };
        foreach (var l in Lines.Where(l => l.On && l.Total is not null && (l.Min ?? l.Max) is not null)) equipment[l.Total!] = Between(l.Min, l.Max);
        if (type.Count > 0) filters["type_filters"] = new { filters = type };
        if (equipment.Count > 0) filters["equipment_filters"] = new { filters = equipment };
        if (item.Rarity == "Gem" && item.GemLevel is { } gem) filters["misc_filters"] = new { filters = new { gem_level = new { min = gem } } };

        // A mod can have several ids, for one weapon and for everything, and an item has only one of them. Asking for a number
        // of matches covers that.
        if (Ticked > 0)
            query["stats"] = new[]
            {
                new
                {
                    type = "count", value = new { min = Math.Clamp(Needed, 1, Ticked) },
                    filters = Lines.Where(l => l.On && l.Total is null).SelectMany(l => l.Ids.Select(id => (l.Min ?? l.Max) is null
                        ? (object)new { id } : new { id, value = Between(l.Min, l.Max) })).ToArray()
                }
            };
        if (filters.Count > 0) query["filters"] = filters;
        var json = JsonSerializer.Serialize(new { query, sort = new { price = "asc" } }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return $"https://www.pathofexile.com/trade2/search/poe2/{Uri.EscapeDataString(league)}?q={Uri.EscapeDataString(json)}";
    }
}
