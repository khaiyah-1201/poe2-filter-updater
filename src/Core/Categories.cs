namespace Poe2FilterUpdater;

/// <summary>Names the price service's categories and groups them into tabs.</summary>
public static class Categories
{
    public const string All = "All", Other = "Other";

    static readonly (string Tab, string Id, string Label)[] Known =
    {
        ("Currency", "currency", "Currency"),
        ("Weapons", "weapon", "Weapon"),
        ("Armour", "armour", "Armour"),
        ("Accessories", "accessory", "Accessory"),
        ("Jewels", "jewel", "Jewel"),
        ("Flasks", "flask", "Flask or charm"),
        ("Gems", "uncutgems", "Uncut gem"),
        ("Gems", "lineagesupportgems", "Lineage gem"),
        ("Runes", "runes", "Rune"),
        ("Runes", "ultimatum", "Soul core"),
        ("Runes", "idol", "Idol"),
        ("Essences", "essences", "Essence"),
        ("Omens", "ritual", "Ritual"),
        ("League", "abyss", "Abyss"),
        ("League", "breach", "Breach"),
        ("League", "delirium", "Delirium"),
        ("League", "expedition", "Expedition"),
        ("League", "incursion", "Incursion"),
        ("League", "vaal", "Vaal"),
        ("League", "verisium", "Verisium"),
        ("Maps", "fragments", "Fragment"),
        ("Maps", "vaultkeys", "Vault key"),
        ("Maps", "map", "Tablet"),
        ("Maps", "sanctum", "Relic"),
    };

    static readonly Dictionary<string, (string Tab, string Label)> ById = Known.ToDictionary(k => k.Id, k => (k.Tab, k.Label));

    public static string Tab(string id) => ById.TryGetValue(id, out var k) ? k.Tab : Other;
    public static string Label(string id) => ById.TryGetValue(id, out var k) ? k.Label : id;

    /// <summary>"Other" only appears when a new league brings a category this list does not know.</summary>
    public static List<string> Tabs(IEnumerable<PricedItem> items)
    {
        var tabs = Known.Select(k => k.Tab).Distinct().Prepend(All).ToList();
        if (items.Any(i => i.Price > 0 && Tab(i.Category) == Other)) tabs.Add(Other);
        return tabs;
    }
}
