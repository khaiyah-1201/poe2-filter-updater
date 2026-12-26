using Poe2Multitool;
using Xunit;

public class HighlightTests
{
    const string Base = "Show # %D7 $type->currency $tier->a !currency_a\n\tBaseType == \"X\"\n\tSetFontSize 44\n\tSetTextColor 1 2 3 255\n\tSetBorderColor 4 5 6 255\n\tPlayAlertSound 1 300\n\n"
        + "#Hide # $type->uniques $tier->t2 !uniques_a\n#\tRarity Unique\n#\tSetTextColor 9 9 9 255\n#\tSetBackgroundColor 7 7 7 255\n\n"
        + "Show # $type->currency->omen $tier->b !currency_b\n\tSetTextColor 200 200 200 255\n";

    [Fact]
    public void MatchingCopiesTheFiltersOwnLook()
    {
        var h = Highlights.Create(HighlightStyle.MatchFilter, Base);
        Assert.Equal(new LabelStyle(44, "1 2 3 255", "4 5 6 255", null, "1 300", null, null), h.For(Tier.A, unique: false));
        Assert.Equal("7 7 7 255", h.For(Tier.A, unique: true).Back);
    }

    [Fact]
    public void MissingTiersStayDark()
    {
        var dark = Highlights.Create(HighlightStyle.Dark, "");
        Assert.Equal(dark.For(Tier.B, false), Highlights.Create(HighlightStyle.MatchFilter, Base).For(Tier.B, false));
        Assert.Equal(dark.For(Tier.S, true), Highlights.Create(HighlightStyle.MatchFilter, "Show\n\tRarity Rare\n").For(Tier.S, true));
    }

    [Fact]
    public void DarkNeverUsesALightBackground()
    {
        var h = Highlights.Create(HighlightStyle.Dark, "");
        foreach (var t in new[] { Tier.S, Tier.A, Tier.B, Tier.C })
            foreach (var u in new[] { true, false })
                Assert.True(h.For(t, u).Back!.Split(' ').Take(3).Max(int.Parse) <= 60);
    }

    [Fact]
    public void NoBackgroundMeansNoBackgroundLine()
    {
        var rule = new Rule(Tier.A, "Divine Orb", false, null, 100, false, "");
        var market = FilterWriter.Write(new[] { rule }, 100, new Settings(), Base).Split("Base filter starts")[0];
        Assert.Contains("\tSetTextColor 1 2 3 255\n", market);
        Assert.DoesNotContain("SetBackgroundColor", market);
    }
}

public class EditedStyleTests
{
    static readonly LabelStyle Mine = new(30, "1 1 1 255", "2 2 2 255", null, "7 150", "Cyan Temp", "2 Pink Kite");

    [Fact]
    public void AnEditedLabelReplacesOnlyThatLabel()
    {
        var dark = Highlights.Create(HighlightStyle.Dark, "");
        var h = dark.With(new Dictionary<string, LabelStyle> { ["A item"] = Mine });
        Assert.Equal(Mine, h.For(Tier.A, unique: false));
        Assert.Equal(dark.For(Tier.A, true), h.For(Tier.A, unique: true));
        Assert.Equal(dark.For(Tier.B, false), h.For(Tier.B, unique: false));
    }

    [Theory]
    [InlineData("300 0 0 255", "1 300", "Red", "0 Red Star", 40)]
    [InlineData("1 2 3\n4", "1 300", "Red", "0 Red Star", 40)]
    [InlineData("1 2 3", "17 300", "Red", "0 Red Star", 40)]
    [InlineData("1 2 3", "1 301", "Red", "0 Red Star", 40)]
    [InlineData("1 2 3", "1 300", "Red Forever", "0 Red Star", 40)]
    [InlineData("1 2 3", "1 300", "Red", "3 Red Star", 40)]
    [InlineData("1 2 3", "1 300", "Red", "0 Red Star", 46)]
    [InlineData(null, "1 300", "Red", "0 Red Star", 40)]
    public void ValuesTheGameWouldRejectAreIgnored(string? text, string sound, string effect, string icon, int font)
    {
        var bad = new LabelStyle(font, text!, "1 2 3", null, sound, effect, icon);
        Assert.False(bad.IsValid);
        var dark = Highlights.Create(HighlightStyle.Dark, "");
        Assert.Equal(dark.For(Tier.S, true), dark.With(new Dictionary<string, LabelStyle> { ["S unique"] = bad }).For(Tier.S, true));
    }

    [Fact]
    public void TheOldStyleSettingBecomesEditedLabels()
    {
        var s = System.Text.Json.JsonSerializer.Deserialize<Settings>("{\"Highlight\":\"Dark\"}")!;
        s.Styles["A item"] = Mine;
        var before = FilterWriter.Write(Everything, 100, s, "");
        s.KeepOldStyle();
        Assert.Equal(8, s.Styles.Count);
        Assert.Equal(Mine, s.Styles["A item"]);
        Assert.Equal(before, FilterWriter.Write(Everything, 100, s, ""));
        Assert.DoesNotContain("\"Highlight\"", System.Text.Json.JsonSerializer.Serialize(s));
        var match = new Settings();
        match.KeepOldStyle();
        Assert.Empty(match.Styles);
    }

    static readonly Rule[] Everything = Highlights.Tiers.SelectMany(t => new[] { true, false }.Select(u => new Rule(t, $"{t}{u}", u, null, 100, false, ""))).ToArray();

    [Fact]
    public void BuiltInStylesAreValid()
    {
        foreach (var style in new[] { HighlightStyle.Dark, HighlightStyle.Bright })
            foreach (var t in Highlights.Tiers)
                foreach (var u in new[] { true, false })
                    Assert.True(Highlights.Create(style, "").For(t, u).IsValid);
    }

    [Fact]
    public void EditedStylesReachTheFilterAndSurviveSaving()
    {
        var saved = System.Text.Json.JsonSerializer.Serialize(new Settings { Styles = { ["A item"] = Mine } });
        var s = System.Text.Json.JsonSerializer.Deserialize<Settings>(saved)!;
        Assert.Equal(Mine, s.Styles["A item"]);
        var text = FilterWriter.Write(new[] { new Rule(Tier.A, "Divine Orb", false, null, 100, false, "") }, 100, s, "");
        Assert.Contains("\tSetFontSize 30\n\tSetTextColor 1 1 1 255\n\tSetBorderColor 2 2 2 255\n\tPlayAlertSound 7 150\n\tPlayEffect Cyan Temp\n\tMinimapIcon 2 Pink Kite\n", text);
    }
}
