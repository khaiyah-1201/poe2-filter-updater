using Poe2FilterUpdater;
using Xunit;

public class CategoryTests
{
    static PricedItem Item(string category, double price = 1) => new("X", "X", category, false, price, 1);

    [Theory]
    [InlineData("weapon", "Weapons")] [InlineData("ultimatum", "Runes")] [InlineData("lineagesupportgems", "Gems")] [InlineData("brandnew", "Other")]
    public void CategoriesGoToTheirTab(string id, string tab) => Assert.Equal(tab, Categories.Tab(id));

    [Fact] public void UnknownCategoriesKeepTheirOwnName() => Assert.Equal("brandnew", Categories.Label("brandnew"));

    [Fact]
    public void OtherAppearsOnlyWhenNeeded()
    {
        Assert.DoesNotContain("Other", Categories.Tabs(new[] { Item("weapon"), Item("brandnew", 0) }));
        Assert.Equal("Other", Categories.Tabs(new[] { Item("brandnew") })[^1]);
        Assert.Equal("All", Categories.Tabs(Array.Empty<PricedItem>())[0]);
    }
}
