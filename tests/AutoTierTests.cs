using Poe2Multitool;
using Xunit;

public class AutoTierTests
{
    const string Filter = """
        #Show # $type->currency $tier->s !a
        #	Class == "Stackable Currency"
        #	SetFontSize 45

        Show # $type->currency $tier->a !b
        	Class == "Stackable Currency"
        	BaseType == "Chaos Orb" "Divine Orb" "Odd Orb"

        Show # $type->currency $tier->c !c
        	Class == "Stackable Currency"
        	BaseType == "Greater Chaos Orb"

        Hide # $type->currency $tier->supplieslow !d
        	Class == "Stackable Currency"
        	BaseType == "Scroll"

        Hide # $type->currency $tier->exhide !e
        	BaseType == "Greater Chaos Orb"

        Show # $type->gems->uncut $tier->skill20 !f
        	BaseType "Uncut Skill Gem"

        Show # $type->uniques $tier->t1 !g
        	Rarity Unique
        	BaseType == "Ring"

        Show # $type->uniques $tier->t2 !h
        	Rarity Unique
        	BaseType == "Boots"

        Show # $type->uniques $tier->multispecialhigh !i
        	Rarity Unique
        	BaseType == "Helm"

        Hide # $type->uniques $tier->hideable !j
        	Rarity Unique
        	BaseType == "Heavy Belt" "Gloves"

        """;
    static readonly HashSet<string> Known = new() { "Chaos Orb", "Divine Orb", "Odd Orb", "Greater Chaos Orb", "Scroll", "New Orb", "Uncut Skill Gem", "Ring", "Boots", "Helm", "Heavy Belt", "Gloves" };
    static readonly Coins Money = new(100, 5);
    static readonly List<FilterRule> Rules = FilterEditor.Read(Filter);
    static PricedItem Orb(string name, double price, int listings = 100) => new(name, name, "currency", false, price, listings);
    static PricedItem Unique(string name, string type, double price, int listings = 100) => new(name, type, "armour", true, price, listings);

    static Dictionary<string, (Tier Tier, bool Shown)> Place(Settings s, params PricedItem[] items) =>
        AutoTiers.Placed(FilterEditor.Read(FilterEditor.Apply(Filter, AutoTiers.Edits(Rules, s, items, Money, Known), Known)), new Dictionary<string, RuleEdit>());

    [Fact]
    public void ItemsGoWhereTheirPriceSays()
    {
        var p = Place(new(), Orb("Divine Orb", 100), Orb("Greater Chaos Orb", 11), Orb("Chaos Orb", 1.5), Orb("Scroll", 0.01), Orb("Odd Orb", 0));
        Assert.Equal((Tier.S, true), p["Divine Orb"]);
        Assert.Equal((Tier.A, true), p["Greater Chaos Orb"]);
        Assert.Equal((Tier.C, true), p["Chaos Orb"]);
        Assert.Equal((Tier.D, false), p["Scroll"]);
        Assert.Equal((Tier.A, true), p["Odd Orb"]);
    }

    [Theory]
    [InlineData(100, Tier.S)]
    [InlineData(98.5, Tier.S)]
    [InlineData(97, Tier.A)]
    [InlineData(5, Tier.A)]
    [InlineData(4.8, Tier.B)]
    [InlineData(3, Tier.B)]
    [InlineData(1, Tier.C)]
    [InlineData(0.9, Tier.D)]
    public void TiersStartAtOneOfEachOrb(double price, Tier tier) => Assert.Equal(tier, AutoTiers.Of(price, Money, new()));

    [Theory]
    [InlineData(25000, "250 Divine")]
    [InlineData(100, "1 Divine")]
    [InlineData(50, "10 Chaos")]
    [InlineData(5, "1 Chaos")]
    [InlineData(4.5, "4.5 Exalted")]
    [InlineData(0.01, "<0.1 Exalted")]
    public void PricesStepDownToSmallerOrbs(double price, string text) => Assert.Equal(text, Money.Text(price));

    [Fact]
    public void WithoutAChaosPriceExaltedIsNext()
    {
        Coins none = new(100, 0);
        Assert.Equal("50 Exalted", none.Text(50));
        Assert.Equal((Tier.A, Tier.B), (AutoTiers.Of(1, none, new()), AutoTiers.Of(0.1, none, new())));
        Assert.Equal((0.5, "Divine"), none.Whole(0.5, "Divine"));
    }

    [Fact]
    public void PartsOfAnOrbBecomeWholeSmallerOnes()
    {
        Assert.Equal((10, "Chaos"), Money.Whole(0.5, "Divine"));
        Assert.Equal((2, "Exalted"), Money.Whole(0.02, "Divine"));
        Assert.Equal((1.5, "Divine"), Money.Whole(1.5, "Divine"));
        Assert.Equal((0.5, "Exalted"), Money.Whole(0.5, "Exalted"));
    }

    [Fact]
    public void EarlyInALeagueExaltedCanComeBeforeChaos()
    {
        Coins early = new(20, 0.2);
        Assert.Equal(new[] { "2 Divine", "10 Exalted", "1 Exalted", "2 Chaos", "0.5 Chaos" }, new[] { 40, 10, 1, 0.4, 0.1 }.Select(early.Text));
        Assert.Equal(new[] { Tier.S, Tier.A, Tier.B, Tier.C, Tier.D }, new[] { 20, 1, 0.6, 0.2, 0.1 }.Select(p => AutoTiers.Of(p, early, new())));
        Assert.Equal((10, "Exalted"), early.Whole(0.5, "Divine"));
        Assert.Equal("By price: S from 1 Divine, A from 1 Exalted, B from 3 Chaos, C from 1 Chaos, the rest D", AutoTiers.Limits(early, new(), false));
        Assert.Equal("By price: tier 1 from 1 Divine, tier 2 from 1 Chaos, tier 3 from 3 Exalted, the rest low value", AutoTiers.Limits(Money, new(), true));
    }

    [Fact]
    public void AnEmptyTierIsWrittenOnceItHasItems()
    {
        var text = FilterEditor.Apply(Filter, AutoTiers.Edits(Rules, new(), new[] { Orb("Divine Orb", 100) }, Money, Known), Known);
        Assert.Contains("Show # $type->currency $tier->s !a\n\tClass == \"Stackable Currency\"\n\tSetFontSize 45\n\tBaseType == \"Divine Orb\"\n", text);
        Assert.Contains("\n\tBaseType == \"Chaos Orb\" \"Odd Orb\"\n", text);
        Assert.Equal(RuleState.Off, FilterEditor.With(Rules[0], null).State);
    }

    [Fact]
    public void NewItemsJoinTheOthersOfTheirPriceList()
    {
        var p = Place(new(), Orb("Divine Orb", 100), Orb("New Orb", 300), Orb("Not In The Game", 300), Orb("Uncut Skill Gem", 300));
        Assert.Equal(Tier.S, p["New Orb"].Tier);
        Assert.False(p.ContainsKey("Not In The Game") || p.ContainsKey("Uncut Skill Gem"));
    }

    [Fact]
    public void FewListingsCannotMakeAUniqueTopOrMoveItDown()
    {
        var p = Place(new(), Orb("Greater Chaos Orb", 9000, 2), Unique("X", "Ring", 1, 1), Unique("Y", "Gloves", 9000, 1));
        Assert.Equal((Tier.S, Tier.S, Tier.A), (p["Greater Chaos Orb"].Tier, p["unique Ring"].Tier, p["unique Gloves"].Tier));
    }

    [Fact]
    public void ValuableUniquesOnASharedBaseGoToSharedBases()
    {
        var e = AutoTiers.Edits(Rules, new(), new[] { Unique("Headhunter", "Heavy Belt", 9000), Unique("Bad", "Heavy Belt", 1), Unique("Good", "Gloves", 900) }, Money, Known);
        Assert.Equal(new[] { "Heavy Belt" }, e["uniques multispecialhigh"].Add);
        Assert.Equal(new[] { "Gloves" }, e["uniques t1"].Add);
        // Already in a tier of the right value, so it is not moved about.
        Assert.False(AutoTiers.Edits(Rules, new(), new[] { Unique("Good", "Helm", 900) }, Money, Known).Any());
        Assert.Equal(Tier.C, Place(new(), Unique("Worthless", "Ring", 0.01))["unique Ring"].Tier);
    }

    [Fact]
    public void ACategoryCanBeSwitchedOff()
    {
        var p = Place(new() { AutoOff = { "Currency" } }, Orb("Chaos Orb", 0.1), Unique("Good", "Gloves", 900));
        Assert.Equal((Tier.A, Tier.S), (p["Chaos Orb"].Tier, p["unique Gloves"].Tier));
        Assert.Equal(new[] { "Currency", "Uniques" }, AutoTiers.CategoriesOf(Rules).OrderBy(c => c));
    }

    [Fact]
    public void WhatTheUserPlacedStays()
    {
        var s = new Settings();
        FilterRule a = Rules.Single(r => r.Key == "currency a"), c = Rules.Single(r => r.Key == "currency c");
        // Dragged back to the tier the filter has it in, which prices would undo if nothing was kept.
        FilterEditor.MoveItem(s.Rules, Rules, c, a, "Chaos Orb", always: true);
        Assert.Equal(Tier.A, Place(s, Orb("Chaos Orb", 1.5))["Chaos Orb"].Tier);
        FilterEditor.RemoveItem(s.Rules, a, "Chaos Orb", always: true);
        Assert.False(Place(s, Orb("Chaos Orb", 1.5)).ContainsKey("Chaos Orb"));
        s = new() { Rules = { ["currency a"] = new() { State = RuleState.Hide } } };
        Assert.Equal((Tier.A, false), Place(s, Orb("Greater Chaos Orb", 11))["Greater Chaos Orb"]);
        Assert.Empty(s.Rules["currency a"].Add);
    }

    [Fact]
    public void ChosenTiersBeatPricesAndNeedNone()
    {
        var s = new Settings { AutoOff = { "Currency" }, ItemTiers = { ["Divine Orb"] = "C", ["Odd Orb"] = "S", ["Chaos Orb"] = "Filter", ["unique Ring"] = "Hide", ["Gone"] = "S", ["Uncut Skill Gem (Level 20)"] = "Hide", ["Unknown"] = "Hide" } };
        var p = Place(s, Orb("Divine Orb", 100), Orb("Chaos Orb", 0.1));
        Assert.Equal((Tier.C, Tier.S, Tier.A), (p["Divine Orb"].Tier, p["Odd Orb"].Tier, p["Chaos Orb"].Tier));
        Assert.Equal("Hide # Hidden by you\n\tGemLevel 20\n\tBaseType == \"Uncut Skill Gem\"\n\nHide # Hidden by you\n\tRarity Unique\n\tBaseType == \"Ring\"\n\n", AutoTiers.HiddenRules(s.ItemTiers, Known));
    }

    // A low level can be worth more than a high one, which a filter that goes by level cannot know.
    [Fact]
    public void ValuableGemLevelsAreShown()
    {
        var rules = FilterEditor.Read("Show # $type->gems->uncut $tier->skill20 !a\n\tGemLevel >= 20\n\tBaseType \"Uncut Skill Gem\"\n\tSetFontSize 45\n\nShow # $type->gems->uncut $tier->skill19 !b\n\tGemLevel 19\n\tBaseType \"Uncut Skill Gem\"\n\tSetFontSize 40\n");
        var gems = new[] { Orb("Uncut Spirit Gem (Level 8)", 142), Orb("Uncut Spirit Gem (Level 18)", 0.5), Orb("Uncut Skill Gem (Level 7)", 6), Orb("Uncut Skill Gem", 500) };
        const string s = "Show # Worth showing for its price\n\tGemLevel 8\n\tBaseType \"Uncut Spirit Gem\"\n\tSetFontSize 45\n\n", a = "Show # Worth showing for its price\n\tGemLevel 7\n\tBaseType \"Uncut Skill Gem\"\n\tSetFontSize 40\n\n";
        Assert.Equal(s + a, AutoTiers.GemRules(rules, new(), gems, Money));
        Assert.Equal("", AutoTiers.GemRules(rules, new() { AutoOff = { "Gems" } }, gems, Money));
        Assert.Equal(a, AutoTiers.GemRules(rules, new() { ItemTiers = { ["Uncut Spirit Gem (Level 8)"] = "Hide" } }, gems, Money));
        Assert.Equal(a, AutoTiers.GemRules(rules, new() { Rules = { ["gems->uncut skill20"] = new() { State = RuleState.Hide } } }, gems, Money));
    }
}
