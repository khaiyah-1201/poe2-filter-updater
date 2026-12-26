using Poe2Multitool;
using Xunit;

public class FilterEditorTests
{
    const string Filter = """
        # [[0100]] Gold
        # [[2600]] Currency
        #====
        # [[2600]] Currency
        #====

        Show # %H8 $type->currency $tier->a !currency_a
        	StackSize >= 5
        	Class == "Stackable Currency"
        	BaseType == "Chaos Orb" "Divine Orb"
        	SetFontSize 45
        	SetTextColor 0 0 0 255
        	PlayEffect Red

        Show # $type->currency $tier->b !currency_b
        	BaseType == "Exalted Orb"
        	SetTextColor 1 1 1

        #------------------------------------
        #   [2703] Essences
        #------------------------------------

        #Hide  # $type->currency->essence $tier->t1 !x
        #	Class == "Stackable Currency"
        #	SetFontSize 18

        #Show  # $type->currency->essence $tier->any !x
        #	AreaLevel >= 65

        Show # $type->uniques $tier->t1 !u
        	Rarity Unique
        	BaseType == "Heavy Belt"

        Show # $type->decorators $tier->rare !d
        	Rarity Rare
        	SetBorderColor 1 2 3
        	Continue

        """;
    static readonly HashSet<string> Known = new() { "Chaos Orb", "Divine Orb", "Exalted Orb", "Mirror", "Heavy Belt", "Ring" };
    static string Edit(string key, RuleEdit e, string filter = Filter) => FilterEditor.Apply(filter, new Dictionary<string, RuleEdit> { [key] = e }, Known);
    static FilterRule Rule(string key, string filter) => FilterEditor.Read(filter).Single(r => r.Key == key);

    [Fact]
    public void ReadsRules()
    {
        var r = Rule("currency a", Filter);
        Assert.Equal(("Currency", RuleState.Show, "Currency, A tier"), (r.Section, r.State, r.Title));
        Assert.Equal(new[] { "Chaos Orb", "Divine Orb" }, r.Items);
        Assert.Equal(5, r.Numbers["StackSize >="]);
        Assert.Equal(new RuleLook(45, "0 0 0 255", null, null, null, "Red", null), r.Look);
        var off = Rule("currency->essence t1", Filter);
        Assert.Equal(("Currency: Essences", RuleState.Off, "Essence, tier 1", true), (off.Section, off.State, off.Title, off.CanSwitchOn));
        Assert.True(Rule("decorators rare", Filter).IsDecorator);
        Assert.True(Rule("uniques t1", Filter).IsUnique);
    }

    [Fact]
    public void OnlyTheEditedRuleChanges()
    {
        var text = Edit("currency a", new() { State = RuleState.Hide });
        Assert.Equal(Filter.Replace("\r\n", "\n").Replace("Show # %H8 $type->currency $tier->a", "Hide # %H8 $type->currency $tier->a"), text);
    }

    [Fact]
    public void ItemsMoveBetweenRules()
    {
        var text = FilterEditor.Apply(Filter, new Dictionary<string, RuleEdit>
        {
            ["currency a"] = new() { Remove = { "Chaos Orb" } },
            ["currency b"] = new() { Add = { "Chaos Orb", "Not In The Game" } }
        }, Known);
        Assert.Contains("\tBaseType == \"Divine Orb\"\n", text);
        Assert.Contains("\tBaseType == \"Exalted Orb\" \"Chaos Orb\"\n", text);
        Assert.DoesNotContain("Not In The Game", text);
    }

    [Fact]
    public void LooksAndNumbersAreReplaced()
    {
        var look = new RuleLook(30, "9 9 9 255", "8 8 8 255", null, "3 200", null, "1 Red Star");
        var r = Rule("currency a", Edit("currency a", new() { Look = look, Numbers = { ["StackSize >="] = 20, ["ItemLevel >="] = 3 } }));
        Assert.Equal(look, r.Look);
        Assert.Equal(20, Assert.Single(r.Numbers).Value);
    }

    [Theory]
    [InlineData("300 0 0 255", "1 300", "Red", "0 Red Star", 40)]
    [InlineData("1 2 3\n4", "1 300", "Red", "0 Red Star", 40)]
    [InlineData("1 2 3", "17 300", "Red", "0 Red Star", 40)]
    [InlineData("1 2 3", "1 301", "Red", "0 Red Star", 40)]
    [InlineData("1 2 3", "1 300", "Red Forever", "0 Red Star", 40)]
    [InlineData("1 2 3", "1 300", "Red", "3 Red Star", 40)]
    [InlineData("1 2 3", "1 300", "Red", "0 Red Star", 46)]
    public void LooksTheGameWouldRejectAreInvalid(string text, string sound, string effect, string icon, int font)
    {
        Assert.False(new RuleLook(font, text, "1 2 3", null, sound, effect, icon).IsValid);
        Assert.True(new RuleLook(40, "1 2 3", "1 2 3", null, "1 300", "Red Temp", "0 Red Star").IsValid);
    }

    [Fact]
    public void ABadLookIsIgnored() =>
        Assert.Equal(45, Rule("currency a", Edit("currency a", new() { Look = new(99, "x", null, null, null, null, null) })).Look.Font);

    [Fact]
    public void SwitchedOffRulesAreCommentsAndCanComeBack()
    {
        var off = Edit("currency a", new() { State = RuleState.Off });
        Assert.Equal(RuleState.Off, Rule("currency a", off).State);
        Assert.Contains("#\tBaseType == \"Chaos Orb\"", off);
        Assert.Equal(Filter.Replace("\r\n", "\n"), Edit("currency a", new() { State = RuleState.Show }, off));
        var shown = Edit("currency->essence t1", new() { State = RuleState.Show });
        Assert.Contains("\nShow  # $type->currency->essence $tier->t1 !x\n\tClass == \"Stackable Currency\"\n", shown);
    }

    [Fact]
    public void RulesThatWouldMatchEverythingStayOff()
    {
        Assert.Equal(RuleState.Off, Rule("currency->essence any", Edit("currency->essence any", new() { State = RuleState.Show })).State);
        var emptied = Edit("currency b", new() { Remove = { "Exalted Orb" } });
        Assert.Equal(RuleState.Off, Rule("currency b", emptied).State);
    }

    [Fact]
    public void DecoratorsKeepContinueLast()
    {
        var text = Edit("decorators rare", new() { Look = new(null, null, "5 5 5 255", null, null, null, null) });
        Assert.Contains("\tRarity Rare\n\tSetBorderColor 5 5 5 255\n\tContinue\n", text);
    }

    [Fact]
    public void AddedRulesGoFirstAndNeedItems()
    {
        var own = new[] { new CustomRule { Id = 1, Category = "Highlight specific bases" }, new CustomRule { Id = 2, Category = "Uniques" }, new CustomRule { Id = 3, Category = "Currency" } };
        var edits = new Dictionary<string, RuleEdit>
        {
            ["own 1"] = new() { Add = { "Ring", "Not In The Game" }, Numbers = { ["ItemLevel >="] = 82 } }, ["own 3"] = new() { Add = { "Mirror" }, State = RuleState.Hide }
        };
        var text = FilterEditor.OwnRules(own, edits, Known);
        Assert.StartsWith("Show # Your rule 1\n\tRarity Normal Magic Rare\n\tItemLevel >= 82\n\tBaseType == \"Ring\"\n\tSetFontSize 45\n", text);
        Assert.Contains("\n\nHide # Your rule 3\n\tBaseType == \"Mirror\"\n", text);
        Assert.DoesNotContain("rule 2", text);
        var all = FilterWriter.Write(Filter, text);
        Assert.True(all.IndexOf("Your rule 1") < all.IndexOf("$tier->a"));
    }

    [Fact]
    public void ItemsMoveWithinTheirKindOrToAnAddedRule()
    {
        var own = FilterEditor.Blank(new CustomRule { Id = 1, Category = "Currency" });
        var rules = FilterEditor.Read(Filter).Append(own).ToList();
        FilterRule a = rules[0], b = rules[1], unique = rules.Single(r => r.IsUnique);
        Assert.True(FilterEditor.CanMove(a, b));
        Assert.False(FilterEditor.CanMove(a, unique));
        Assert.False(FilterEditor.CanMove(own, a));
        Assert.False(FilterEditor.CanMove(unique, own));
        var edits = new Dictionary<string, RuleEdit>();
        FilterEditor.MoveItem(edits, rules, a, own, "Chaos Orb");
        Assert.Equal(new[] { "own 1" }, edits.Keys);
        FilterEditor.MoveItem(edits, rules, a, b, "Chaos Orb");
        Assert.Equal(new[] { "Divine Orb" }, FilterEditor.With(a, edits[a.Key]).Items);
        Assert.Contains("Chaos Orb", FilterEditor.With(b, edits[b.Key]).Items!);
    }

    [Theory]
    [InlineData("currency a", "Currency", "A tier")]
    [InlineData("currency->essence t1", "Campaign & Exotic Currencies", "Tier 1")]
    [InlineData("uniques t1", "Uniques", "Tier 1")]
    [InlineData("decorators rare", "Misc.", "Rare")]
    public void RulesHaveACategory(string key, string category, string name)
    {
        var r = Rule(key, Filter);
        Assert.Equal((category, name), (FilterLayout.Of(r).Name, FilterLayout.Name(r)));
    }

    [Fact]
    public void AddingAnItemTakesItOutOfItsOldTier()
    {
        var filter = Filter.Replace("\tBaseType == \"Exalted Orb\"", "\tStackSize >= 5\n\tClass == \"Stackable Currency\"\n\tBaseType == \"Exalted Orb\"");
        var rules = FilterEditor.Read(filter);
        FilterRule a = rules.Single(r => r.Key == "currency a"), b = rules.Single(r => r.Key == "currency b");
        var edits = new Dictionary<string, RuleEdit>();
        FilterEditor.AddItem(edits, rules, b, "Chaos Orb");
        Assert.Equal(new[] { "Divine Orb" }, FilterEditor.With(a, edits["currency a"]).Items);
        Assert.Equal(new[] { "Exalted Orb", "Chaos Orb" }, FilterEditor.With(b, edits["currency b"]).Items);
        FilterEditor.AddItem(edits, rules, a, "Chaos Orb");
        Assert.Empty(edits);
        FilterEditor.Change(edits, a, e => e.Look = a.Look with { Font = 20 });
        FilterEditor.Change(edits, a, e => e.Look = a.Look);
        Assert.Empty(edits);
    }
}
