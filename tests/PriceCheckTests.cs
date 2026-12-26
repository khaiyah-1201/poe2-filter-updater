using Poe2Multitool;
using Xunit;

public class PriceCheckTests
{
    static readonly HashSet<string> Bases = new() { "Marching Mace", "Mace", "Sapphire Ring", "Ring", "Chaos Orb", "Uncut Spirit Gem", "Heavy Belt" };
    static PricedItem Price(string name, string type, bool unique, double price) => new(name, type, "", unique, price, 50);
    static readonly PricedItem[] Prices =
    {
        Price("Seeing Stars", "Marching Mace", true, 1), Price("Seeing Stars", "Runeforged Marching Mace", true, 15), Price("Chaos Orb", "Chaos Orb", false, 26),
        Price("Uncut Spirit Gem (Level 8)", "Uncut Spirit Gem (Level 8)", false, 500), Price("Uncut Spirit Gem (Level 18)", "Uncut Spirit Gem (Level 18)", false, 8),
        Price("Headhunter", "Heavy Belt", true, 9000), Price("Cheap Belt", "Heavy Belt", true, 2)
    };
    static CopiedItem Read(string text) => CopiedItem.Read(text.Replace("\n", "\r\n"), Bases)!;
    static string[] Found(string text) => Read(text).Find(Prices).Select(p => p.Name + " " + p.Price).ToArray();

    [Theory]
    [InlineData("Item Class: One Hand Maces\nRarity: Unique\nSeeing Stars\nMarching Mace\n--------\nItem Level: 80", "Seeing Stars 1")]
    [InlineData("Item Class: Stackable Currency\nRarity: Currency\nChaos Orb\n--------\nStack Size: 3/20", "Chaos Orb 26")]
    [InlineData("Item Class: Uncut Spirit Gems\nRarity: Currency\nUncut Spirit Gem\n--------\nLevel: 8", "Uncut Spirit Gem (Level 8) 500")]
    [InlineData("Item Class: Uncut Spirit Gems\nRarity: Currency\nUncut Spirit Gem (Level 18)\n--------\nLevel: 18", "Uncut Spirit Gem (Level 18) 8")]
    [InlineData("Item Class: Belts\nRarity: Unique\nHeavy Belt\n--------\nItem Level: 80\n--------\nUnidentified", "Headhunter 9000", "Cheap Belt 2")]
    [InlineData("Item Class: Rings\nRarity: Rare\nDoom Loop\nSapphire Ring\n--------\nItem Level: 80")]
    public void FindsThePriceOfACopiedItem(string text, params string[] expected) => Assert.Equal(expected, Found(text));

    [Theory]
    [InlineData("hello")]
    [InlineData("")]
    [InlineData("Rarity: Rare")]
    public void OtherTextIsNotAnItem(string text) => Assert.Null(CopiedItem.Read(text, Bases));

    static RareCheck Check(string text) => new(Read(text));

    // The detailed copy: a line in braces above each mod, and a comma in large numbers.
    [Fact]
    public void ARareShowsItsTotalsAndTiers()
    {
        var c = Check("Item Class: Crossbows\nRarity: Rare\nDragon Core\nSiege Crossbow\n--------\nQuality: +29% (augmented)\nPhysical Damage: 414-1,043 (augmented)\nElemental Damage: 27-36 (fire), 9-13 (cold)\nAttacks per Second: 2.00 (augmented)\n--------\nItem Level: 82\n--------\n36% increased Physical Damage (rune)\n--------\n{ Implicit Modifier }\nGrenade Skills Fire an additional Projectile\n--------\n{ Prefix Modifier \"Merciless\" (Tier: 1) \u2014 Damage }\n173(170-179)% increased Physical Damage\n{ Prefix Modifier \"Dictator's\" (Tier: 2) \u2014 Damage }\n78(75-79)% increased Physical Damage\n+175(175-200) to Accuracy Rating\n{ Suffix Modifier \"of Infamy\" \u2014 Speed }\n25(23-25)% increased Attack Speed (fractured)\n{ Suffix Modifier \"of the Sniper\" (Tier: 1) }\n+7 to Level of all Projectile Skills\n--------\nFractured Item");
        Assert.Equal(new[] { "Damage per second 1542", "Physical 1457", "Elemental 85" }, c.Totals.Select(t => $"{t.Name} {t.Value}"));
        Assert.Equal(new (string, int?)[] { ("173% increased Physical Damage", 1), ("78% increased Physical Damage, +175 to Accuracy Rating", 2), ("25% increased Attack Speed", null), ("+7 to Level of all Projectile Skills", 1) }, c.Mods);
        Assert.Equal((3, true), (c.High, c.Promising));
    }

    [Fact]
    public void ThePlainCopyStillHasTotals()
    {
        var c = Check("Item Class: Body Armours\nRarity: Rare\nDoom Shell\nSilk Robe\n--------\nEvasion Rating: 1,759 (augmented)\nEnergy Shield: 549 (augmented)\n--------\nItem Level: 80\n--------\n+5% to all Elemental Resistances (implicit)\n--------\n+40% to Fire Resistance\n+10% to Cold and Lightning Resistances\n+12% to Fire and Chaos Resistances\n+30% to Chaos Resistance\n--------\nCorrupted");
        Assert.Equal(new[] { "Evasion Rating 1759", "Energy Shield 549", "Elemental resistance 87%" }, c.Totals.Select(t => $"{t.Name} {t.Value}"));
        Assert.Empty(c.Mods);
        Assert.False(c.Promising);
    }

    [Theory]
    [InlineData("Magic", 2, 2, true)]
    [InlineData("Magic", 1, 5, false)]
    [InlineData("Rare", 1, 1, false)]
    public void OnlyHighTiersArePromising(string rarity, int first, int second, bool expected) => Assert.Equal(expected,
        Check($"Item Class: Rings\nRarity: {rarity}\nSapphire Ring\n--------\n{{ Prefix Modifier \"A\" (Tier: {first}) }}\n+90(80-90) to maximum Life\n{{ Suffix Modifier \"B\" (Tier: {second}) }}\n+9(8-9) to Strength").Promising);
}
