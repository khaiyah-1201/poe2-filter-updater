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
        var page = Read(text).SearchPage("My League", Stats);
        const string start = "https://www.pathofexile.com/trade2/search/poe2/My%20League?q=";
        Assert.StartsWith(start, page);
        return JsonDocument.Parse(Uri.UnescapeDataString(page[start.Length..])).RootElement.GetProperty("query");
    }

    [Fact]
    public void ARareIsSearchedByMostOfItsMods()
    {
        var q = Query(Rare);
        Assert.Equal("Sapphire Ring", q.GetProperty("type").GetString());
        var group = q.GetProperty("stats")[0];
        Assert.Equal("count", group.GetProperty("type").GetString());
        Assert.Equal(2, group.GetProperty("value").GetProperty("min").GetInt32());
        Assert.Equal(new[] { "explicit.life 90", "explicit.fire 27", "fractured.fire 27", "explicit.adds 13.5" },
            group.GetProperty("filters").EnumerateArray().Select(f => $"{f.GetProperty("id").GetString()} {f.GetProperty("value").GetProperty("min").GetDouble()}"));
    }

    [Fact]
    public void OtherItemsAreSearchedByNameOrLevel()
    {
        Assert.Equal("Seeing Stars", Query("Item Class: One Hand Maces\nRarity: Unique\nSeeing Stars\nMarching Mace").GetProperty("name").GetString());
        Assert.Equal(20, Query("Item Class: Skill Gems\nRarity: Gem\nFireball\n--------\nSpell\nLevel: 20 (Max)").GetProperty("filters").GetProperty("misc_filters").GetProperty("filters").GetProperty("gem_level").GetProperty("min").GetInt32());
        Assert.Equal("Sapphire Ring", Query("Item Class: Rings\nRarity: Magic\nHale Sapphire Ring of Flame\n--------\nItem Level: 5").GetProperty("type").GetString());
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
        Assert.Equal((0, 5), pace.At(now.AddSeconds(5)));
        Assert.StartsWith("Too fast! Wait 5 s", pace.Warning(now.AddSeconds(5)));
        Assert.Null(pace.Warning(now.AddSeconds(15)));
        // Slower, but too many in a minute.
        for (var i = 0; i < 10; i++) pace.Add(now.AddSeconds(15 + i * 3));
        Assert.Equal((0, 15), pace.At(now.AddSeconds(45)));
    }
}
