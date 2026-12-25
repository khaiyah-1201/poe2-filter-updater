using Poe2FilterUpdater;
using Xunit;

public class RareStrictnessTests
{
    // Every managed rule, switched on, written the way NeverSink writes them.
    static readonly string[] Rules = new StreamReader(typeof(RareStrictness).Assembly.GetManifestResourceStream("rare-rules.txt")!)
        .ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(l => l[0] != '#').ToArray();
    static string Rule(string tag, string extra = "") =>
        $"Show # %D5 $type->{tag.Split(' ')[0]} $tier->{tag.Split(' ')[1]} !style\n\tRarity Rare\n\tBaseType == \"My Base\"\n{extra}\tSetFontSize 40\n";
    static readonly string All = string.Join("\n", Rules.Select(r => Rule(r))) + "\nHide # $type->hidelayer $tier->raresendgame\n\tRarity Rare\n";
    static int Shown(string filter) => filter.Split('\n').Count(l => l.StartsWith("Show"));

    [Fact]
    public void EachLevelShowsTheRulesNeverSinkShows()
    {
        for (var level = 0; level < RareStrictness.Levels.Length; level++)
            Assert.Equal(Rules.Count(r => level < int.Parse(r.Split(' ')[2])), Shown(RareStrictness.Apply(All, level)));
    }

    [Fact]
    public void GoingStrictAndBackRestoresTheFilter() =>
        Assert.Equal(All, RareStrictness.Apply(RareStrictness.Apply(All, 6), 0));

    [Fact]
    public void RulesOutsideRareGearAreNotTouched()
    {
        var other = "#Show # $type->currency $tier->s\n#\tBaseType == \"Mirror of Kalandra\"\n";
        var strict = RareStrictness.Apply(All + "\n" + other, 6);
        Assert.EndsWith(other, strict);
        Assert.Contains("\nHide # $type->hidelayer $tier->raresendgame\n\tRarity Rare\n", strict);
    }

    [Fact]
    public void RemarksInsideARuleStayRemarks()
    {
        var filter = All + "\n" + Rule("ut->rare gear2z", "").Replace("gear2z", "gear2a").Replace("\tSetFont", "# just a note\n\tSetFont");
        Assert.Contains("\n# just a note\n\tSetFont", RareStrictness.Apply(RareStrictness.Apply(filter, 6), 0));
    }

    [Fact]
    public void ARuleWithoutBasesIsNeverSwitchedOn()
    {
        var bare = All.Replace(Rule("rr t1_top"), "#Show # %D5 $type->rr $tier->t1_top !style\n#\tRarity Rare\n");
        Assert.Contains("#Show # %D5 $type->rr $tier->t1_top", RareStrictness.Apply(bare, 0));
    }

    [Fact]
    public void OtherFiltersAreRefusedWithAReason() =>
        Assert.Contains("NeverSink", Assert.Throws<InvalidOperationException>(() => RareStrictness.Apply("Show\n\tRarity Rare\n", 2)).Message);
}
