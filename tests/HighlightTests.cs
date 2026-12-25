using Poe2FilterUpdater;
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
