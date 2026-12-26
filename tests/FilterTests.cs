using System.Net;
using Poe2Multitool;
using Xunit;

public class FilterTests
{
    static readonly Settings S = new() { BaseFilter = "" };
    static PricedItem Currency(string name, double price, int listings = 100, string category = "currency") => new(name, name, category, false, price, listings);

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
        public string Price = "9";
        static string Core(double exalted) => "{\"primary\":\"divine\",\"rates\":{\"exalted\":" + exalted + ",\"chaos\":25}}";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var u = r.RequestUri!.ToString();
            if (Fail && u.Contains("type=Currency")) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
            var json = u.EndsWith("/leagues") ? """[{"id":"Now","name":"Now"},{"id":"HC Now","name":"HC Now"}]"""
                : u.Contains("NeverSink") ? "Show # $type->uniques $tier->t1 !a\n\tRarity Unique\n\tBaseType == \"Heavy Belt\"\n\nHide # $type->uniques $tier->t3 !b\n\tRarity Unique\n\tBaseType == \"Ring\"\n"
                : u.Contains("base_items") ? """{"a":{"name":"Heavy Belt"},"b":{"name":"Divine Orb"},"c":{"name":""},"d":{"name":"Omen of Light","visual_identity":{"dds_file":"Art/Omens/A B.dds"}},"e":{"name":"Abyss Tablet"}}"""
                : u.Contains("type=Currency") ? $$"""{"core":{{Core(100)}},"items":[{"id":"divine","name":"Divine Orb"},{"id":"ex","name":"Exalted Orb"},{"id":"odd","name":"Odd Thing"}],"lines":[{"id":"divine","primaryValue":1,"volumePrimaryValue":50},{"id":"ex","primaryValue":0.0098,"volumePrimaryValue":9},{"id":"odd","primaryValue":null}]}"""
                : u.Contains("type=Ritual") ? $$"""{"core":{{Core(100)}},"items":[{"id":"light","name":"Omen of Light","category":"Ritual"}],"lines":[{"id":"light","primaryValue":0.5,"volumePrimaryValue":20}]}"""
                // This section's own rate differs, which must not change what a Divine Orb is worth.
                : u.Contains("type=UniqueAccessories") ? $$"""{"core":{{Core(90)}},"lines":[{"name":"Headhunter","baseType":"Heavy Belt","primaryValue":{{Price}},"listingCount":50,"icon":"https://web.poecdn.com/x.png"}]}"""
                : u.Contains("type=PrecursorTablets") ? $$"""{"core":{{Core(90)}},"lines":[{"baseType":"Abyss Tablet","variant":"Rare","primaryValue":0.3,"listingCount":900},{"baseType":"Abyss Tablet","variant":"Magic","primaryValue":0.2,"listingCount":900},{"baseType":"Abyss Tablet","variant":"Normal","primaryValue":0.1,"listingCount":2}]}"""
                : u.Contains("type=Essences") ? """{"core":{"primary":"chaos","rates":{}},"items":[],"lines":[]}"""
                : null;
            return Task.FromResult(json is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }

    static (Updater, Fake, string) Setup()
    {
        var dir = Directory.CreateTempSubdirectory("poe2filter").FullName;
        var fake = new Fake();
        return (new Updater(new PriceClient(fake), dir, dir), fake, dir);
    }

    // Answers are kept for a few minutes, so a later update needs a new client.
    static Updater Later(Fake fake, string dir) => new(new PriceClient(fake), dir, dir);

    [Fact]
    public async Task ReadsPricesInExaltedOrbs()
    {
        var (updater, _, _) = Setup();
        var items = (await updater.Run(S)).Items.ToDictionary(i => i.Name);
        Assert.Equal((100.0, 50), (items["Divine Orb"].Price, items["Divine Orb"].Listings));
        Assert.Equal(1, items["Exalted Orb"].Price);
        Assert.Equal((900.0, 50, true), (items["Headhunter"].Price, items["Headhunter"].Listings, items["Headhunter"].IsUnique));
        Assert.Equal((50.0, 40, "https://repoe-fork.github.io/poe2/Art/Omens/A%20B.png"), (items["Omen of Light"].Price, items["Omen of Light"].Listings, items["Omen of Light"].IconUrl));
        Assert.Equal(20, items["Abyss Tablet"].Price, 6);
        Assert.Equal(0, items["Odd Thing"].Price);
    }

    sealed class Cached : HttpMessageHandler
    {
        public int Asked;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Asked++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""[{"id":"Now"}]""") });
        }
    }

    [Fact]
    public async Task DoesNotAskAgainWhileAnAnswerIsFresh()
    {
        var web = new Cached();
        var client = new PriceClient(web);
        await client.Leagues();
        Assert.Equal(new League("Now", true), Assert.Single(await client.Leagues()));
        Assert.Equal(1, web.Asked);
    }

    [Fact]
    public async Task WritesOnceThenOnlyWhenPricesMoveTiers()
    {
        var (updater, fake, dir) = Setup();
        var first = await updater.Run(S);
        Assert.Equal("Now", first.League);
        Assert.True(first.Changed);
        Assert.Equal((Tier.S, true), first.Placed["unique Heavy Belt"]);
        Assert.False((await updater.Run(S)).Changed);
        fake.Price = "0.02";
        var moved = await Later(fake, dir).Run(S);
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
        (fake.Fail, fake.Price) = (true, "0.01");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Later(fake, dir).Run(S));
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

    [Fact]
    public async Task FiltersFromBeforeTheRenameAreStillOurs()
    {
        var (updater, _, dir) = Setup();
        var path = Path.Combine(dir, "MarketFilter.filter");
        File.WriteAllText(path, FilterWriter.OldMarker + "\n");
        Assert.True((await updater.Run(S)).Changed);
        Assert.StartsWith(FilterWriter.Marker, File.ReadAllText(path));
    }

    [Fact]
    public void SettingsMoveToTheNewNameOnce()
    {
        var dir = Directory.CreateTempSubdirectory("poe2filter").FullName;
        string now = Path.Combine(dir, "new"), old = Path.Combine(dir, "old");
        Settings.Move(old, now);
        Assert.False(Directory.Exists(now));
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "settings.json"), "mine");
        using (File.OpenRead(Path.Combine(old, "settings.json"))) Settings.Move(old, now);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(old, "settings.json")));
        Settings.Move(old, now);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(now, "settings.json")));
        Directory.CreateDirectory(old);
        Settings.Move(old, now);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(now, "settings.json")));
    }
}
