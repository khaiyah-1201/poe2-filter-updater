using System.Net;
using Poe2FilterUpdater;
using Xunit;

public class FilterTests
{
    static readonly Settings S = new() { BaseFilter = "" };
    static readonly HashSet<string> Known = new() { "Heavy Belt", "Ring", "Divine Orb", "Chaos Orb", "Uncut Skill Gem" };
    static PricedItem Unique(string name, string type, double price, int listings = 100) => new(name, type, "accessory", true, price, listings);
    static PricedItem Currency(string name, double price, int listings = 100, string category = "currency") => new(name, name, category, false, price, listings);
    static Rule One(params PricedItem[] items) => Assert.Single(Tiering.Build(items, 100, S, Known));

    [Theory]
    [InlineData(500, Tier.S)] [InlineData(100, Tier.A)] [InlineData(99, Tier.B)] [InlineData(3, Tier.C)] [InlineData(1, Tier.None)]
    public void TiersFollowDivineValue(double price, Tier expected) => Assert.Equal(expected, One(Currency("Divine Orb", price)).Tier);

    [Fact] public void FewListingsCannotReachTopTiers() => Assert.Equal(Tier.B, One(Unique("X", "Ring", 99999, 1)).Tier);
    [Fact] public void SharedBaseDropsOneStep() => Assert.Equal(Tier.A, One(Unique("Good", "Ring", 9000), Unique("Bad", "Ring", 1)).Tier);
    [Fact] public void OnlyValuableUniquesKeepTheirTier() => Assert.Equal(Tier.S, One(Unique("Good", "Ring", 9000), Unique("Also", "Ring", 800)).Tier);
    [Fact] public void UnknownNamesAndZeroPricesAreLeftOut() =>
        Assert.Empty(Tiering.Build(new[] { Currency("Made Up Orb", 500), Currency("Divine Orb", 0) }, 100, S, Known));

    [Fact]
    public void UncutGemsMatchOnLevel()
    {
        var rule = One(Currency("Uncut Skill Gem (Level 20)", 500, category: "uncutgems"));
        Assert.Equal(("Uncut Skill Gem", 20), (rule.BaseType, rule.GemLevel));
        Assert.Contains("\tGemLevel 20\n\tBaseType == \"Uncut Skill Gem\"\n", FilterWriter.Write(new[] { rule }, 100, S, ""));
    }

    [Fact]
    public void StacksAreRankedByTotalValue()
    {
        var text = FilterWriter.Write(new[] { One(Currency("Chaos Orb", 1)) }, 100, S, "");
        Assert.Contains("Show # Tier C stacks\n\tStackSize >= 3\n\tBaseType == \"Chaos Orb\"", text);
        Assert.Contains("Show # Tier B stacks\n\tStackSize >= 20\n", text);
        Assert.DoesNotContain("Show # Tier A", text);
    }

    [Fact]
    public void MarketRulesComeBeforeTheBaseFilter()
    {
        var text = FilterWriter.Write(new[] { One(Currency("Divine Orb", 100)) }, 100, S, "Hide\r\n\tRarity Normal\r\n");
        Assert.True(text.IndexOf("Divine Orb") < text.IndexOf("Hide\n\tRarity Normal"));
    }

    [Fact]
    public void TabletNamesAreTranslatedToTheGamesOwn() =>
        Assert.Equal("Abyss Tablet", Assert.Single(Tiering.Build(new[] { Unique("X", "Abyss Precursor Tablet", 500) }, 100, S, new HashSet<string> { "Abyss Tablet" })).BaseType);

    [Fact]
    public void PricesCanBeShownInChaos()
    {
        UpdateResult With(params PricedItem[] items) => new("L", 300, items.ToList(), new(), "", false, 0, new());
        Assert.Equal(("Chaos", 25), With(Currency("Chaos Orb", 25)).Unit(chaos: true));
        Assert.Equal(("Exalted", 1), With(Currency("Chaos Orb", 25)).Unit(chaos: false));
        Assert.Equal(("Exalted", 1), With(Currency("Chaos Orb", 0)).Unit(chaos: true));
    }

    // ---- whole update against a fake price service

    sealed class Fake : HttpMessageHandler
    {
        public bool Fail;
        public string Price = "\"900\"";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var u = r.RequestUri!.ToString();
            if (Fail && u.Contains("Currencies/")) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
            var json = u.EndsWith("/Leagues") ? """[{"Value":"HC Now","IsCurrent":true,"DivinePrice":5},{"Value":"Now","IsCurrent":true,"DivinePrice":101}]"""
                : u.Contains("NeverSink") ? "Show\n\tRarity Rare\n"
                : u.Contains("base_items") ? """{"a":{"name":"Heavy Belt"},"b":{"name":"Divine Orb"},"c":{"name":""}}"""
                : u.EndsWith("/Categories") ? """{"UniqueCategories":[{"ApiId":"accessory"}],"CurrencyCategories":[{"ApiId":"currency"}]}"""
                : u.Contains("Uniques/") ? $$"""{"Pages":1,"Items":[{"Text":"Headhunter Heavy Belt","Name":"Headhunter","Type":"Heavy Belt","CurrentPrice":{{Price}},"CurrentQuantity":50}]}"""
                : """{"Pages":1,"Items":[{"Text":"Divine Orb","CurrentPrice":100,"CurrentQuantity":50},{"Text":"Odd Thing","CurrentPrice":null,"CurrentQuantity":null}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    static (Updater, Fake, string) Setup()
    {
        var dir = Directory.CreateTempSubdirectory("poe2filter").FullName;
        var fake = new Fake();
        return (new Updater(new PriceClient(fake), dir, dir), fake, dir);
    }

    [Fact]
    public async Task WritesOnceThenOnlyWhenPricesMoveTiers()
    {
        var (updater, fake, _) = Setup();
        var first = await updater.Run(S);
        Assert.Equal("Now", first.League);
        Assert.True(first.Changed);
        Assert.Equal(Tier.A, first.Rules.Single(r => r.BaseType == "Divine Orb").Tier);
        Assert.False((await updater.Run(S)).Changed);
        fake.Price = "150";
        var moved = await updater.Run(S);
        Assert.True(moved.Changed);
        Assert.Equal(1, moved.TierChanges);
    }

    [Fact]
    public async Task FailureLeavesTheLastFilterAlone()
    {
        var (updater, fake, dir) = Setup();
        await updater.Run(S);
        var path = Path.Combine(dir, "MarketFilter.filter");
        var before = File.ReadAllText(path);
        (fake.Fail, fake.Price) = (true, "1");
        await Assert.ThrowsAsync<InvalidOperationException>(() => updater.Run(S));
        Assert.Equal(before, File.ReadAllText(path));
    }

    [Fact]
    public async Task NeverOverwritesSomeoneElsesFilter()
    {
        var (updater, _, dir) = Setup();
        var path = Path.Combine(dir, "MarketFilter.filter");
        File.WriteAllText(path, "my own filter");
        await Assert.ThrowsAsync<InvalidOperationException>(() => updater.Run(S));
        Assert.Equal("my own filter", File.ReadAllText(path));
    }
}
