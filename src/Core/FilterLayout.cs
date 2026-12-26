using System.Text.RegularExpressions;

namespace Poe2Multitool;

/// <summary>A page of the filter editor. Types are the rule types it holds; a type also takes in the ones below it.</summary>
/// <param name="Picture">The item whose picture stands for it.</param>
/// <param name="OwnRules">What rules the user adds here match besides their items.</param>
public sealed record FilterCategory(string Name, string Picture, string[] Types, OwnRule OwnRules = OwnRule.None);

public enum OwnRule { None, Items, Gear, Uniques }

/// <summary>Sorts the rules of a NeverSink-based filter into categories people know from FilterBlade, under readable names.</summary>
public static class FilterLayout
{
    // The first category whose type fits wins, so the narrower ones come first where two could.
    public static readonly IReadOnlyList<FilterCategory> Categories = new FilterCategory[]
    {
        new("Currency", "Exalted Orb", new[] { "=currency" }, OwnRule.Items),
        new("Omens & essences", "Omen of Light", new[] { "currency->leveling", "currency->emotions", "currency->catalysts", "currency->essence", "currency->omen", "specialcurrency" }, OwnRule.Items),
        new("Runes", "Iron Rune", new[] { "sockets" }, OwnRule.Items),
        new("Gems", "Uncut Skill Gem", new[] { "gems" }, OwnRule.Items),
        new("Uniques", "Heavy Belt", new[] { "uniques" }, OwnRule.Uniques),
        new("League items", "Liquid Verisium", new[] { "xenotiering", "verisium", "legacytemp" }, OwnRule.Items),
        new("Gold", "Gold", new[] { "gold" }),
        new("Maps & tablets", "Breach Tablet", new[] { "waystone", "waystones", "fragments", "currency->splinter", "maplike", "miscmapitemsextra", "relics" }, OwnRule.Items),
        new("Rares", "Sapphire Ring", new[] { "rr", "ut->rare", "exoticmods", "decorators->rareeg", "endgame->conditionalhiders->rare", "conditionalhide", "rare->salvagable" }, OwnRule.Gear),
        new("Crafting bases", "Lavish Crown", new[] { "exotic", "exoticbases", "chancing", "endgame->normalcraft", "endgame->jewellery", "ut->magic", "endgame->conditionalhiders", "endgame->salvagable" }, OwnRule.Gear),
        new("Flasks & jewels", "Golden Charm", new[] { "endgame->flasks", "endgame->charms", "jewels" }, OwnRule.Gear),
        new("Campaign gear", "Hooded Mask", new[] { "leveling", "decorators->leveling" }, OwnRule.Gear),
        new("Other", "Gold Gloves", new[] { "" })
    };

    static readonly Dictionary<string, string> Kinds = new()
    {
        ["currency->leveling"] = "Campaign currency", ["currency->emotions"] = "Distilled emotions", ["currency->catalysts"] = "Catalysts", ["currency->essence"] = "Essences",
        ["currency->omen"] = "Omens", ["currency->splinter"] = "Splinters", ["specialcurrency->wombgifts"] = "Wombgifts", ["sockets->general"] = "Runes and soul cores",
        ["gems->lineage"] = "Lineage gems", ["gems->special"] = "Special gems", ["gems->uncut"] = "Uncut gems", ["gems"] = "Other gems",
        ["xenotiering"] = "New league items", ["legacytemp"] = "Other league items", ["verisium"] = "Verisium",
        ["waystone->hiders"] = "Hide corrupted or mirrored waystones", ["waystones"] = "Waystones", ["fragments->generic"] = "Tablets and fragments",
        ["maplike->special"] = "Vault keys and logbooks", ["miscmapitemsextra"] = "Trial keys", ["relics->generic"] = "Relics",
        ["chancing"] = "Chancing bases", ["endgame->salvagable"] = "Salvage: normal and magic", ["rare->salvagable"] = "Salvage: rare",
        ["exotic->exceptional"] = "Exceptional sockets and quality", ["exotic->state"] = "Twice corrupted", ["exoticbases"] = "Exotic bases", ["exoticmods"] = "Identified with good mods",
        ["ut->rare"] = "High-tier rares", ["ut->magic"] = "High-tier magic items",
        ["rr"] = "Rare weapons and armour", ["rr->jewelleryeg"] = "Rare rings, amulets and belts, high level", ["rr->jewellery"] = "Rare rings, amulets and belts",
        ["endgame->normalcraft->economy"] = "Valuable crafting bases", ["endgame->normalcraft->any"] = "Crafting bases", ["endgame->normalcraft->extra"] = "Extra crafting bases",
        ["endgame->normalcraft->decorator"] = "Extra looks for crafting bases", ["endgame->jewellery"] = "Crafting rings, amulets and belts",
        ["decorators->rareeg"] = "Extra looks for rares", ["endgame->conditionalhiders->crafting"] = "Hide normal and magic gear by type",
        ["endgame->conditionalhiders->rare"] = "Hide rare gear by type", ["conditionalhide"] = "Hide corrupted or identified rares",
        ["endgame->flasks"] = "Flasks", ["endgame->charms"] = "Charms", ["jewels->generic"] = "Jewels",
        ["leveling->salvagable"] = "Salvage", ["leveling->flasks->life"] = "Life flasks", ["leveling->flasks->mana"] = "Mana flasks", ["leveling->charms"] = "Charms",
        ["leveling->decorators->rare"] = "Extra looks for rares", ["leveling->rare->universal"] = "Rare jewellery and high tiers", ["leveling->rare->armours"] = "Rare armour",
        ["leveling->rare->weapons"] = "Rare weapons", ["leveling->rare->remaining"] = "Other rares", ["decorators->leveling->magic"] = "Extra looks for magic gear",
        ["leveling->normalmagicremarkable"] = "Useful early gear", ["leveling->firstlevelsmagic"] = "First levels, magic", ["leveling->firstlevelsnormal"] = "First levels, normal",
        ["leveling->progressivehide"] = "Hide outdated gear", ["leveling->normalmagic->armours"] = "Normal and magic armour", ["leveling->normalmagic->weapons"] = "Normal and magic weapons",
        ["leveling->magic->remaining"] = "Other magic gear", ["questlikeexception"] = "Quest items", ["artifact"] = "Fishing rods", ["special->alwaysshow"] = "Always shown",
        ["hidelayer"] = "Hide everything left", ["lowstrictnessshowlayer"] = "Show everything left", ["anyremaining"] = "Unknown items", ["uniques"] = "Uniques", ["currency"] = "Currency", [FilterEditor.Own] = "Your rules"
    };

    // Rules few people change: looks added to other rules, blanket hiding, salvage and what is left over.
    static readonly string[] Advanced =
    {
        "currency->leveling", "gems", "gems->special", "legacytemp", "waystone->hiders", "exotic->state", "exoticmods", "decorators", "leveling->decorators",
        "endgame->normalcraft->decorator", "endgame->normalcraft->extra", "endgame->conditionalhiders", "conditionalhide", "endgame->salvagable", "rare->salvagable",
        "leveling->salvagable", "leveling->progressivehide", "leveling->firstlevelsmagic", "leveling->firstlevelsnormal", "leveling->magic->remaining", "leveling->rare->remaining",
        "artifact", "questlikeexception", "special", "hidelayer", "lowstrictnessshowlayer", "anyremaining"
    };

    public static bool IsAdvanced(FilterRule r)
    {
        string type = Type(r), tier = r.Key[(r.Key.LastIndexOf(' ') + 1)..];
        return r.IsDecorator || OldFlasks(r) || tier.StartsWith("suppl") || tier.StartsWith("overs") || tier.StartsWith("overq")
            || tier is "restex" or "loreweaverecipe" or "vaaltypeuniques" or FilterRule.LeftOver
            || Advanced.Any(a => type == a || a is not "gems" && type.StartsWith(a + "->"));
    }

    static readonly Dictionary<string, string> Tiers = new()
    {
        ["anyfinal"] = "All that is left",
        ["chancingoverqual"] = "Chancing bases, extra quality",
        ["chancingoversocket2"] = "Chancing bases, 2 sockets",
        ["chancingoversocket3"] = "Chancing bases, 3 sockets",
        ["cmcasterweapons"] = "Good caster weapons",
        ["commonexoticbaseshigh"] = "Common exotic bases, high level",
        ["corrupted8"] = "Corrupted, 7+ mods",
        ["corrupted8high"] = "Corrupted, 7+ mods, high tier",
        ["corruptedraresimplicit"] = "Corrupted rares with an enchantment",
        ["deco_corruptedmod"] = "Corrupted, look",
        ["decomap1"] = "Look 1",
        ["decomap1overleveled"] = "Look 1, below your level",
        ["decomap2"] = "Look 2",
        ["decomap2overleveled"] = "Look 2, below your level",
        ["decomap3"] = "Look 3",
        ["decomap3overleveled"] = "Look 3, below your level",
        ["decomap4"] = "Look 4",
        ["decomap4overleveled"] = "Look 4, below your level",
        ["earlymappingcharms"] = "Early maps",
        ["earlymappinglifemana"] = "Early maps",
        ["group2t1"] = "Level 81, best",
        ["group2t2"] = "Level 81, good",
        ["group3t2"] = "Level 79, good",
        ["highothercharms"] = "Other charms, high level",
        ["ilvl81caster"] = "Item level 81, caster",
        ["jt1"] = "Tier 1",
        ["jt1ideallevel"] = "Tier 1, ideal level",
        ["jt2"] = "Tier 2",
        ["jt2ideallevel"] = "Tier 2, ideal level",
        ["jt3"] = "Tier 3",
        ["jt3ideallevel"] = "Tier 3, ideal level",
        ["jt4"] = "Tier 4",
        ["jt4ideallevel"] = "Tier 4, ideal level",
        ["logbookshigh"] = "Logbooks",
        ["lvlmagic"] = "Magic (campaign)",
        ["normal80"] = "Normal, level 80",
        ["normal82"] = "Normal, level 82",
        ["normaldecoratorjwlry"] = "Normal jewellery look",
        ["noticeearly"] = "Early gear",
        ["otherskilleg"] = "Other skill (endgame)",
        ["otherspiriteg"] = "Other spirit (endgame)",
        ["othersupporteg"] = "Other support (endgame)",
        ["overqual1q1"] = "Best bases, high quality",
        ["overqual1q2"] = "Any base, extra quality",
        ["oversockt1s2"] = "Best bases, 2 sockets",
        ["oversockt1s3"] = "Best bases, 3 sockets",
        ["oversockt2s2"] = "Other bases, 2 sockets",
        ["oversockt2s3"] = "Other bases, 3 sockets",
        ["pseudocrafts1"] = "Special crafts 1",
        ["pseudocrafts2"] = "Special crafts 2",
        ["questlike"] = "Quest-like items",
        ["relickeyssafe"] = "Relic keys",
        ["relicminimal"] = "Basic",
        ["socketleveling1"] = "Campaign 1",
        ["socketleveling2"] = "Campaign 2",
        ["t1ideallevel"] = "Tier 1, ideal level",
        ["t1onlevel"] = "Tier 1, right level",
        ["t2ideallevel"] = "Tier 2, ideal level",
        ["t2onlevel"] = "Tier 2, right level",
        ["t3ideallevel"] = "Tier 3, ideal level",
        ["t3onlevel"] = "Tier 3, right level",
        ["t4ideallevel"] = "Tier 4, ideal level",
        ["trialkeysanctum1"] = "Sekhemas 1",
        ["trialkeysanctum2"] = "Sekhemas 2",
        ["trialkeysanctum3"] = "Sekhemas 3",
        ["trialkeysanctumtop"] = "Sekhemas, best",
        ["trialkeyultimatumhigh"] = "Chaos, high",
        ["trialkeyultimatumlow"] = "Chaos, low",
        ["trialkeyultimatumreward"] = "Chaos, reward",
        ["trialkeyultimatumtop"] = "Chaos, best",
        ["trialspecial"] = "Special",
        ["upgradedgemslevel"] = "Upgraded level",
        ["upgradedgemstwice"] = "Upgraded twice",
        ["vaultkeysrare"] = "Vault keys, rare",
        ["supplymagic"] = "Supplies: magic & shards", ["supplieslow"] = "Supplies: scrolls", ["supplylow"] = "Supplies", ["restex"] = "Everything else", ["any"] = "Any",
        ["exhide"] = "Left over", ["supportearlymaps"] = "Support, early maps", ["normalmagicendgameany"] = "Normal and magic endgame gear", ["raresendgameany"] = "Rare endgame gear",
        ["normalmagicendgame"] = "Normal and magic endgame gear", ["raresendgame"] = "Rare endgame gear", ["outdatedlevelflaska"] = "Outdated flasks A", ["outdatedlevelflaskb"] = "Outdated flasks B",
        ["outdatedlevelflaskc"] = "Outdated flasks C", ["outdatedlevelflaskd"] = "Outdated flasks D", ["outdatedlevelflaske"] = "Outdated flasks E", ["cm2handed"] = "Good two-handed weapons",
        ["hideweaponsbytype"] = "Hide weapons by type", ["chances"] = "Best", ["chancea"] = "Good", ["chanceany"] = "Any", ["group1t1"] = "Level 82, best", ["group1t2"] = "Level 82, good",
        ["shieldsar"] = "Shields, armour", ["shieldsarev"] = "Shields, armour and evasion", ["shieldsares"] = "Shields, armour and energy shield", ["enchanted34"] = "Enchanted 3 or 4", ["twicecorrupteduniques"] = "Twice corrupted", ["vaalmodunique"] = "With a Vaal mod", ["multispecialhigh"] = "Shared bases, valuable",
        ["multispecial"] = "Shared bases", ["overqualityuniques"] = "High quality", ["oversocketuniques1"] = "Extra sockets", ["oversocketuniques2"] = "Extra sockets 2",
        ["earlyleague"] = "Early league", ["loreweaverecipe"] = "Loreweave recipe", ["corrupteduniques"] = "Corrupted", ["vaaltypeuniques"] = "Vaal uniques",
        ["t3boss"] = "Tier 3, boss drops", ["hideable"] = "Low value", ["sekhemaring"] = "Sekhema rings", ["ar"] = "Armour", ["ev"] = "Evasion", ["es"] = "Energy shield",
        ["arev"] = "Armour and evasion", ["ares"] = "Armour and energy shield", ["eves"] = "Evasion and energy shield"
    };

    // The rest of the tier names are words run together, such as "quality2martialany".
    static readonly Dictionary<string, string> Words = (
        "quality,martial=weapons,caster=caster weapons,armor=armour,any,flasks,flask,sockets,small,others=other,other,stackxl=extra large stack,stack,lvl=(campaign),leveling=(campaign),socket=socketables," +
        "spirit,skill,support,gems,gem,progression,campaign=(campaign),early,maps,map,eg=(endgame),upgraded,twice,level,corrupted,mirrored,hider=hidden,hiders,mod,enchanted,high,low,top,over=extra," +
        "overqual=extra quality,oversockt=extra sockets,oversocket=extra sockets,chancing,chance=chancing,qual=quality,boots,amulets,weapons,byt=by t,type,hide=hide,sceptres,ranged,spears,handed,cm=good,rare,magic,normal," +
        "basic,large,medium,tiny,rares,ilvl=item level,implicit,regular,gear,decorator=look,deco=look,jwlry=jewellery,jewellery,remover=removed,ideal=ideal,on=right,minion,optional=(optional),group,super,exotic,bases,kalandra,assassin,coins," +
        "pseudo,crafts,common,wands,foci,shields,staves,bows,quivers,crossbows,bucklers,one,two,hand,maces,talismans,quarterstaves,swords,daggers,traps,arev=armour and evasion,ares=armour and energy shield,ar=armour,ev=evasion,es=energy shield," +
        "arevhider=hide armour and evasion,areshider=hide armour and energy shield,eveshider=hide evasion and energy shield,arhider=hide armour,evhider=hide evasion,eshider=hide energy shield,idhider=hide identified," +
        "corruptedmaphider=corrupted,mirroredmaphider=mirrored,anything,act,rest=everything else,selected,outdated,life,mana,mapping=maps,hight=tier,charms,charm,timelost,modded=mods,massive,huge,trial,key,ultimatum,sanctum,reward,special," +
        "vault,keys,logbooks,relic,minimal=basic,safe,quest,like,items,fishing,rod,final=all that is left,endgame,noticeable,notice,higher,tier,jewellers,wisdom,start,overleveled=below your level,t=tier")
        .Split(',').Select(w => w.Split('=')).DistinctBy(w => w[0]).ToDictionary(w => w[0], w => w[^1]);
    static readonly Regex Word = new(string.Join("|", Words.Keys.OrderByDescending(w => w.Length)) + "|[0-9]+|[a-z]");
    static readonly Regex Unidentified = new(@"^(gear|j)(\d)([abc])$"), UnidentifiedRest = new(@"^anyremaining(\d)(gear|j)$"), Part = new(@"^t(\d)_(top|other|a)(\d?)$"), Waystone = new(@"^(waystone|deco_wsup)_t(\d+)$");

    static string Readable(string tier)
    {
        if (Unidentified.Match(tier) is { Success: true } u) return $"{(u.Groups[1].Value == "j" ? "Jewellery" : "Gear")} tier {u.Groups[2].Value}, {u.Groups[3].Value.ToUpperInvariant()} bases";
        if (UnidentifiedRest.Match(tier) is { Success: true } x) return $"{(x.Groups[2].Value == "j" ? "Jewellery" : "Gear")} tier {x.Groups[1].Value}, other bases";
        if (Part.Match(tier) is { Success: true } p) return $"Tier {p.Groups[1].Value}, {(p.Groups[2].Value == "a" ? "group " + p.Groups[3].Value : p.Groups[2].Value == "top" ? "best" : "other")}";
        if (Waystone.Match(tier) is { Success: true } w) return $"Tier {w.Groups[2].Value}{(w.Groups[1].Value == "waystone" ? "" : ", look")}";
        var words = new List<string>();
        var letters = false;
        foreach (Match m in Word.Matches(tier))
        {
            // Letters that belong to no known word stay together.
            var loose = m.Length == 1 && char.IsLetter(m.Value[0]) && !Words.ContainsKey(m.Value);
            if (loose && letters) words[^1] += m.Value;
            else words.Add(Words.GetValueOrDefault(m.Value, m.Value));
            letters = loose;
        }
        var text = string.Join(" ", words);
        return text == "" ? tier : char.ToUpperInvariant(text[0]) + text[1..];
    }

    static string Type(FilterRule r) => r.Key[..r.Key.LastIndexOf(' ')];

    // These flask rules carry the type of a general hiding rule.
    static bool OldFlasks(FilterRule r) => r.Key.StartsWith("hidelayer outdated");

    public static FilterCategory Of(FilterRule r)
    {
        var type = Type(r);
        if (OldFlasks(r)) type = "leveling";
        return Categories.First(c => c.Types.Any(t => t == "" || t == "=" + type || type == t || type.StartsWith(t + "->")));
    }

    /// <summary>The heading a rule stands under within its category.</summary>
    public static string Kind(FilterRule r) => OldFlasks(r) ? "Hide outdated flasks" : Kinds.GetValueOrDefault(Type(r)) ?? r.Section;

    /// <summary>What a rule is called in its row.</summary>
    public static string Name(FilterRule r)
    {
        var tier = r.Key[(r.Key.LastIndexOf(' ') + 1)..];
        return Tiers.GetValueOrDefault(tier) ?? (tier.Length == 1 ? tier.ToUpperInvariant() + " tier" : Readable(tier));
    }

    /// <summary>The safety net lists the cheap items of a kind once more, which would only confuse here.</summary>
    public static bool Shown(FilterRule r) => r.Items is null || !r.Key.EndsWith(" " + FilterRule.LeftOver);
}
