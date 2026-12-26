using System.Text.Json;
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

    const string Rare = "Item Class: Rings\nRarity: Rare\nDoom Loop\nSapphire Ring\n--------\nRequires: Level 60\n--------\nItem Level: 80\n--------\n+25% to Cold Resistance (implicit)\n--------\n{ Prefix Modifier \"Hale\" (Tier: 1) — Life }\n+100(90-109) to maximum Life\n+30% to Fire Resistance (fractured)\nAdds 10 to 20 Fire damage to Attacks\nSomething no one has heard of";
    static readonly Dictionary<string, string[]> Stats = TradeStats.Read(TradeStats.Shorten("""
        [{"ids":["a"],"trade_stats":[{"id":"explicit.life","text":"# to maximum Life","type":"explicit"},{"id":"implicit.life","text":"# to maximum Life","type":"implicit"}]},
         {"ids":["b"],"trade_stats":[{"id":"explicit.fire","text":"#% to Fire Resistance","type":"explicit"},{"id":"fractured.fire","text":"#% to Fire Resistance","type":"fractured"}]},
         {"ids":["c"],"trade_stats":[{"id":"explicit.adds","text":"Adds # to # Fire damage to Attacks","type":"explicit"},{"id":"explicit.key|4","text":"Blood Magic","type":"explicit"}]},
         {"ids":["d"],"trade_stats":[{"id":"explicit.cold","text":"#% to Cold Resistance","type":"explicit"}]},{"ids":["e"]}]
        """));

    [Fact]
    public void AttackSpeedCanBeTheWeaponsOwn() => Assert.Contains("explicit.stat_210067635",
        TradeStats.Read(TradeStats.Shorten("""[{"trade_stats":[{"id":"explicit.stat_681332047","text":"#% increased Attack Speed","type":"explicit"}]}]"""))["#% increased Attack Speed"]);

    static JsonElement Query(string text)
    {
        return Query(new TradeSearch(Read(text), Stats));
    }

    static JsonElement Query(TradeSearch search)
    {
        var page = search.Page("My League");
        const string start = "https://www.pathofexile.com/trade2/search/poe2/My%20League?q=";
        Assert.StartsWith(start, page);
        return JsonDocument.Parse(Uri.UnescapeDataString(page[start.Length..])).RootElement.GetProperty("query");
    }

    [Fact]
    public void ARareIsSearchedByMostOfItsMods()
    {
        var q = Query(Rare);
        Assert.False(q.TryGetProperty("type", out _));
        Assert.Equal("accessory.ring", q.GetProperty("filters").GetProperty("type_filters").GetProperty("filters").GetProperty("category").GetProperty("option").GetString());
        var group = q.GetProperty("stats")[0];
        Assert.Equal("count", group.GetProperty("type").GetString());
        Assert.Equal(2, group.GetProperty("value").GetProperty("min").GetInt32());
        Assert.Equal(new[] { "pseudo.pseudo_total_elemental_resistance 49", "explicit.life 90", "explicit.adds 13.5" },
            group.GetProperty("filters").EnumerateArray().Select(f => $"{f.GetProperty("id").GetString()} {f.GetProperty("value").GetProperty("min").GetDouble()}"));
    }

    [Fact]
    public void ArmourAndWeaponsAreSearchedByTheirTotals()
    {
        var stats = new[] { "#% increased Evasion and Energy Shield", "# to Evasion Rating", "#% to Fire Resistance", "#% to Cold Resistance", "# to maximum Life", "Adds # to # Fire Damage", "#% increased Physical Damage", "# to Dexterity" }.ToDictionary(s => s, s => new[] { "x." + s });
        var armour = new TradeSearch(Read("Item Class: Body Armours\nRarity: Rare\nDoom Shell\nSilk Robe\n--------\nQuality: +28% (augmented)\nEvasion Rating: 1759 (augmented)\nEnergy Shield: 549 (augmented)\n--------\nSockets: S S S \n--------\nItem Level: 80\n--------\n100% increased Evasion and Energy Shield\n+50 to Evasion Rating\n+40% to Fire Resistance\n+31% to Cold Resistance\n+90 to maximum Life\n--------\nCorrupted"), stats);
        Assert.Equal(new[] { "Evasion Rating: 1759 True 1583", "Energy Shield: 549 True 494", "71% total Elemental Resistance True 63", "100% increased Evasion and Energy Shield False 90",
            "+50 to Evasion Rating False 45", "+40% to Fire Resistance False 36", "+31% to Cold Resistance False 27", "+90 to maximum Life True 81" }, armour.Lines.Select(l => $"{l.Text} {l.On} {l.Min}"));
        Assert.Equal((3, 2, 2), (armour.Sockets, armour.Ticked, armour.Needed));
        armour.SameSockets = armour.SameLevel = true;
        armour.Lines[0].Max = 2000;
        var filters = Query(armour).GetProperty("filters");
        Assert.Equal("""{"rune_sockets":{"min":3},"ev":{"min":1583,"max":2000},"es":{"min":494}}""", filters.GetProperty("equipment_filters").GetProperty("filters").GetRawText());
        Assert.Equal(80, filters.GetProperty("type_filters").GetProperty("filters").GetProperty("ilvl").GetProperty("min").GetInt32());

        var bow = new TradeSearch(Read("Item Class: Bows\nRarity: Rare\nDoom Bow\nWarmonger Bow\n--------\nPhysical Damage: 100-200 (augmented)\nElemental Damage: 10-20 (augmented), 30-40 (augmented)\nCritical Hit Chance: 5.00%\nAttacks per Second: 1.20\n--------\n150% increased Physical Damage\nAdds 10 to 20 Fire Damage\n+45 to Dexterity"), stats);
        Assert.Equal(new[] { "Damage per second: 240 True", "Physical damage per second: 180 False", "Elemental damage per second: 60 False", "150% increased Physical Damage False", "Adds 10 to 20 Fire Damage False", "+45 to Dexterity True" }, bow.Lines.Select(l => $"{l.Text} {l.On}"));
    }

    [Fact]
    public void OtherItemsAreSearchedByNameOrLevel()
    {
        Assert.Equal("Seeing Stars", Query("Item Class: One Hand Maces\nRarity: Unique\nSeeing Stars\nMarching Mace").GetProperty("name").GetString());
        Assert.Equal(20, Query("Item Class: Skill Gems\nRarity: Gem\nFireball\n--------\nSpell\nLevel: 20 (Max)").GetProperty("filters").GetProperty("misc_filters").GetProperty("filters").GetProperty("gem_level").GetProperty("min").GetInt32());
        Assert.Equal("Sapphire Ring", Query("Item Class: Rings\nRarity: Normal\nSapphire Ring\n--------\nItem Level: 5").GetProperty("type").GetString());
    }

    [Fact]
    public void WarnsBeforeSearchingTooFast()
    {
        var now = new DateTime(2026, 1, 1);
        var pace = new SearchPace();
        Assert.Null(pace.Warning(now));
        for (var i = 0; i < 3; i++) pace.Add(now.AddSeconds(i));
        Assert.Equal((2, 0), pace.At(now.AddSeconds(3)));
        Assert.StartsWith("Slow down", pace.Warning(now.AddSeconds(3)));
        for (var i = 3; i < 5; i++) pace.Add(now.AddSeconds(i));
        Assert.Equal((0, 7), pace.At(now.AddSeconds(5)));
        Assert.StartsWith("Too fast! Wait 7 s", pace.Warning(now.AddSeconds(5)));
        Assert.Null(pace.Warning(now.AddSeconds(17)));
        // Slower, but too many in a minute.
        for (var i = 0; i < 10; i++) pace.Add(now.AddSeconds(17 + i * 3));
        Assert.Equal((0, 15), pace.At(now.AddSeconds(47)));
    }
}
