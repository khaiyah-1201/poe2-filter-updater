using System.Globalization;
using System.Text.RegularExpressions;

namespace Poe2Multitool;

/// <summary>What stands out about a rare or magic item, going only by its own text. It has no price: that depends on what others ask.</summary>
public sealed class RareCheck
{
    static readonly Regex Range = new(@"(\d+(?:\.\d+)?)-(\d+(?:\.\d+)?)"),
        Resistance = new(@"^#% to (?:(all Elemental) Resistances|(Fire|Cold|Lightning)(?: and (Fire|Cold|Lightning|Chaos))? Resistances?)$");

    public List<(string Name, string Value)> Totals { get; } = new();
    /// <summary>Mods with a tier the game shows, of which 1 is the best. Null when it shows none, as for some essences.</summary>
    public List<(string Text, int? Tier)> Mods { get; } = new();
    public int High => Mods.Count(m => m.Tier <= 2);
    /// <summary>Three high mods on a rare, or nothing but high mods on a magic item.</summary>
    public bool Promising { get; }

    public RareCheck(CopiedItem item)
    {
        double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
        double Field(string field) => Regex.Match(item.Details.GetValueOrDefault(field, ""), @"\d+(?:\.\d+)?") is { Success: true } m ? Number(m.Value) : 0;
        double Hit(params string[] kinds) => kinds.SelectMany(k => Range.Matches(item.Details.GetValueOrDefault(k + " Damage", "")))
            .Sum(m => (Number(m.Groups[1].Value) + Number(m.Groups[2].Value)) / 2);
        void Total(string name, double value, string unit = "")
        {
            if (value > 0) Totals.Add((name, Math.Round(value).ToString(CultureInfo.InvariantCulture) + unit));
        }

        double speed = Field("Attacks per Second"), physical = Hit("Physical") * speed, elemental = Hit("Fire", "Cold", "Lightning", "Elemental") * speed, chaos = Hit("Chaos") * speed;
        Total("Damage per second", physical + elemental + chaos);
        if (physical > 0 && elemental > 0)
        {
            Total("Physical", physical);
            Total("Elemental", elemental);
        }
        foreach (var defence in new[] { "Armour", "Evasion Rating", "Energy Shield" }) Total(defence, Field(defence));

        double resistance = 0;
        foreach (var (text, value) in item.Mods.Concat(item.Implicits))
            if (Resistance.Match(CopiedItem.Pattern(text)) is { Success: true } m)
                resistance += value * (m.Groups[1].Success ? 3 : m.Groups[3].Success && m.Groups[3].Value != "Chaos" ? 2 : 1);
        Total("Elemental resistance", resistance, "%");

        Mods.AddRange(item.Tiers);
        Promising = High >= 3 || item.Rarity == "Magic" && High > 0 && High == Mods.Count;
    }
}
