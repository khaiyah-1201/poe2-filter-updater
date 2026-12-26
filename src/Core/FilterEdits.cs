using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poe2Multitool;

/// <summary>What a rule does: show its items, hide them, or nothing, which leaves them to the rules below.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RuleState { Show, Hide, Off }

/// <summary>How a rule draws its label. Null leaves that part to the rules before it, or to the game.</summary>
public sealed record RuleLook(int? Font, string? Text, string? Border, string? Back, string? Sound, string? Effect, string? Icon)
{
    [JsonIgnore]
    public bool IsValid => new LabelStyle(Font ?? LabelStyle.MaxFont, Text ?? "0 0 0", Border ?? "0 0 0", Back, Sound, Effect, Icon).IsValid;
}

/// <summary>The user's changes to one rule. Only what they changed is kept, so the rest follows updates of the filter.</summary>
public sealed class RuleEdit
{
    public RuleState? State { get; set; }
    public RuleLook? Look { get; set; }
    /// <summary>Changed numbers by condition, for example "StackSize >=".</summary>
    public Dictionary<string, int> Numbers { get; set; } = new();
    public List<string> Add { get; set; } = new();
    public List<string> Remove { get; set; } = new();

    [JsonIgnore]
    public bool IsEmpty => State is null && Look is null && Numbers.Count == 0 && Add.Count == 0 && Remove.Count == 0;
}

/// <summary>A rule the user added. What it does is kept as a RuleEdit under its key, like changes to other rules.</summary>
public sealed class CustomRule
{
    public int Id { get; set; }
    /// <summary>The FilterCategory it belongs to.</summary>
    public string Category { get; set; } = "";
    public string Name { get; set; } = "";
    [JsonIgnore]
    public string Key => $"{FilterEditor.Own} {Id}";
}

/// <summary>One rule of a filter made by NeverSink or FilterBlade, found by the tag in its first line.</summary>
public sealed record FilterRule(string Key, string Section, RuleState State, RuleLook Look, IReadOnlyList<string>? Items,
    IReadOnlyDictionary<string, int> Numbers, IReadOnlyList<string> Conditions, bool IsDecorator, bool IsUnique, int Start, int End)
{
    /// <summary>Without a base or class the rule would match nearly every item, so it cannot be switched on.</summary>
    public bool CanSwitchOn => State != RuleState.Off || IsDecorator || Items is not null || Conditions.Any(c => c.StartsWith("Class") || c.StartsWith("BaseType"));

    /// <summary>The filter's safety net: it lists a kind's cheap items once more, after all its tiers.</summary>
    public const string LeftOver = "exhide";

    static readonly Regex Letters = new(@"^(?:t|tier)(\d+)$"), Split = new(@"(?<=[a-z])(?=[0-9])|(?<=[0-9])(?=[a-z])");

    /// <summary>"currency->omen t1" reads as "Omen, tier 1".</summary>
    public string Title
    {
        get
        {
            var at = Key.LastIndexOf(' ');
            string kind = Key[..at].Split("->")[^1], tier = Key[(at + 1)..];
            if (tier == LeftOver) return $"{char.ToUpperInvariant(kind[0])}{kind[1..]}, left over";
            var name = Letters.Match(tier) is { Success: true } m ? $"tier {m.Groups[1].Value}"
                : tier.Length == 1 ? $"{tier.ToUpperInvariant()} tier" : Split.Replace(tier, " ");
            return $"{char.ToUpperInvariant(kind[0])}{kind[1..]}, {name}";
        }
    }
}

/// <summary>
/// Reads the rules of a NeverSink-based filter and puts the user's changes into them.
/// The changes are kept apart from the filter, so they survive a new version of it.
/// </summary>
public static class FilterEditor
{
    static readonly Regex Header = new(@"^(#?)(Show|Hide)\b.*?\$type->(\S+) \$tier->(\S+)"), Section = new(@"^# \[\[\d+\]\] (.+)$"),
        Part = new(@"^#   \[\d{4}\] (.+)$"), Number = new(@"^(\w+(?: (?:>=|<=|==|>|<|=))?) (\d+)$"), Quoted = new("\"([^\"]+)\"");
    static readonly HashSet<string> Changeable = new() { "StackSize", "ItemLevel", "AreaLevel", "UnidentifiedItemTier", "Quality", "WaystoneTier", "GemLevel" };
    static readonly string[] LookLines = { "SetFontSize", "SetTextColor", "SetBorderColor", "SetBackgroundColor", "PlayAlertSound", "PlayEffect", "MinimapIcon" };
    const string ItemList = "BaseType ==";
    public const int MaxNumber = 50000;

    public static List<FilterRule> Read(string filter) => Read(Lines(filter));

    static string[] Lines(string filter) => filter.Replace("\r\n", "\n").Split('\n');

    static List<FilterRule> Read(string[] lines)
    {
        var rules = new List<FilterRule>();
        string section = "", part = "";
        for (var i = 0; i < lines.Length; i++)
        {
            if (Section.Match(lines[i]) is { Success: true } s) { (section, part) = (s.Groups[1].Value.Trim(), ""); continue; }
            if (Part.Match(lines[i]) is { Success: true } p) { part = p.Groups[1].Value.Trim(); continue; }
            if (Header.Match(lines[i]) is not { Success: true } h) continue;
            var end = i + 1;
            while (end < lines.Length && lines[end].Trim() != "" && !Header.IsMatch(lines[end])) end++;

            var look = new Dictionary<string, string>();
            var numbers = new Dictionary<string, int>();
            var conditions = new List<string>();
            List<string>? items = null;
            bool decorator = false, unique = false;
            foreach (var line in lines[(i + 1)..end].Select(Body))
            {
                var word = line.Split(' ', 2)[0];
                if (line == "Continue") decorator = true;
                else if (LookLines.Contains(word)) look[word] = line[word.Length..].Split('#')[0].Trim();
                else if (items is null && line.StartsWith(ItemList)) items = Names(line);
                else if (Number.Match(line) is { Success: true } n && Changeable.Contains(word)) numbers[n.Groups[1].Value] = int.Parse(n.Groups[2].Value);
                else if (line != "" && word is not ("DisableDropSound" or "EnableDropSound" or "AlwaysShow"))
                {
                    conditions.Add(line);
                    unique |= line is "Rarity Unique" or "Rarity == Unique";
                }
            }
            rules.Add(new($"{h.Groups[3].Value} {h.Groups[4].Value}", part == "" ? section : $"{section}: {part}",
                h.Groups[1].Value == "#" ? RuleState.Off : h.Groups[2].Value == "Hide" ? RuleState.Hide : RuleState.Show,
                new(look.TryGetValue("SetFontSize", out var f) && int.TryParse(f, out var size) ? size : null,
                    look.GetValueOrDefault("SetTextColor"), look.GetValueOrDefault("SetBorderColor"), look.GetValueOrDefault("SetBackgroundColor"),
                    look.GetValueOrDefault("PlayAlertSound"), look.GetValueOrDefault("PlayEffect"), look.GetValueOrDefault("MinimapIcon")),
                items, numbers, conditions, decorator, unique, i, end));
            i = end - 1;
        }
        return rules;
    }

    static string Body(string line) => line.TrimStart('#').Trim();
    static List<string> Names(string line) => Quoted.Matches(line).Select(m => m.Groups[1].Value).ToList();

    /// <summary>The rule as it is with the user's changes.</summary>
    public static FilterRule With(FilterRule r, RuleEdit? e)
    {
        if (e is null) return r.Items is { Count: 0 } ? r with { State = RuleState.Off } : r;
        var items = r.Items?.Except(e.Remove).Union(e.Add).ToList();
        var state = e.State ?? r.State;
        if (r.State == RuleState.Off && !r.CanSwitchOn) state = RuleState.Off;
        // An empty list would match everything instead of nothing.
        if (items is { Count: 0 }) state = RuleState.Off;
        return r with
        {
            State = state, Items = items, Look = e.Look is { IsValid: true } look ? look : r.Look,
            Numbers = r.Numbers.ToDictionary(n => n.Key, n => e.Numbers.TryGetValue(n.Key, out var v) && v is >= 0 and <= MaxNumber ? v : n.Value)
        };
    }

    /// <summary>
    /// Writes the changes into the filter. Names the game does not know are left out, because one makes it reject the whole filter.
    /// </summary>
    public static string Apply(string filter, IReadOnlyDictionary<string, RuleEdit> edits, ISet<string> known)
    {
        if (edits.Count == 0) return filter;
        var lines = Lines(filter);
        var result = new List<string>();
        var at = 0;
        foreach (var r in Read(lines))
        {
            if (!edits.TryGetValue(r.Key, out var e) || e is null || e.IsEmpty) continue;
            result.AddRange(lines[at..r.Start]);
            result.AddRange(Write(lines, r, With(r, Known(e, known))));
            at = r.End;
        }
        result.AddRange(lines[at..]);
        return string.Join('\n', result);
    }

    static RuleEdit Known(RuleEdit e, ISet<string> known) =>
        new() { State = e.State, Look = e.Look, Numbers = e.Numbers, Remove = e.Remove, Add = e.Add.Where(known.Contains).ToList() };

    static IEnumerable<string> Write(string[] lines, FilterRule was, FilterRule now)
    {
        var body = new List<string>();
        var header = lines[was.Start].TrimStart('#');
        // A rule that was off keeps its own Show or Hide until the user chooses one.
        if (now.State != RuleState.Off) header = now.State + header[4..];
        body.Add(header);

        var newLook = now.Look != was.Look;
        var listed = false;
        foreach (var line in lines[(was.Start + 1)..was.End].Select(Body))
        {
            if (line == "" || newLook && LookLines.Contains(line.Split(' ', 2)[0]) || line == "Continue") continue;
            if (!listed && line.StartsWith(ItemList))
            {
                listed = true;
                body.Add($"\t{ItemList} {string.Join(" ", (now.Items!.Count > 0 ? now.Items : was.Items!).Select(n => $"\"{n}\""))}");
            }
            else if (Number.Match(line) is { Success: true } n && now.Numbers.TryGetValue(n.Groups[1].Value, out var v)) body.Add($"\t{n.Groups[1].Value} {v}");
            else body.Add("\t" + line);
        }
        if (newLook) body.AddRange(Looks(now.Look));
        if (was.IsDecorator) body.Add("\tContinue");
        return now.State == RuleState.Off ? body.Select(l => "#" + l) : body;
    }

    // ----- rules the user added -----

    public const string Own = "own";
    static readonly RuleLook OwnLook = new(45, "255 255 255 255", "255 255 255 255", "20 60 160 255", "2 300", "Blue", "1 Blue Star");

    /// <summary>A rule the user added, before their changes to it: no items yet, so it does nothing.</summary>
    public static FilterRule Blank(CustomRule c)
    {
        var category = FilterLayout.Categories.FirstOrDefault(x => x.Name == c.Category);
        var conditions = category?.OwnRules switch
        {
            OwnRule.Uniques => new[] { "Rarity Unique" },
            // Or it would catch the valuable uniques of the same base too.
            OwnRule.Gear => new[] { "Rarity Normal Magic Rare" },
            _ => Array.Empty<string>()
        };
        var numbers = category?.OwnRules switch
        {
            OwnRule.Items => new Dictionary<string, int> { ["StackSize >="] = 1 },
            OwnRule.Gear => new Dictionary<string, int> { ["ItemLevel >="] = 0 },
            _ => new()
        };
        return new(c.Key, c.Category, RuleState.Show, OwnLook, new List<string>(), numbers, conditions, false, category?.OwnRules == OwnRule.Uniques, 0, 0);
    }

    /// <summary>The user's own rules as filter text. They go before everything else.</summary>
    public static string OwnRules(IEnumerable<CustomRule> rules, IReadOnlyDictionary<string, RuleEdit> edits, ISet<string> known)
    {
        var text = new List<string>();
        foreach (var c in rules)
        {
            var blank = Blank(c);
            var r = With(blank, edits.TryGetValue(c.Key, out var e) && e is not null ? Known(e, known) : null);
            if (r.State == RuleState.Off) continue;
            text.Add($"{r.State} # Your rule {c.Id}");
            text.AddRange(r.Conditions.Select(x => "\t" + x));
            // The lowest number is no limit, and some items have no such number at all.
            text.AddRange(r.Numbers.Where(n => n.Value > blank.Numbers[n.Key]).Select(n => $"\t{n.Key} {n.Value}"));
            text.Add($"\t{ItemList} {string.Join(" ", r.Items!.Select(i => $"\"{i}\""))}");
            text.AddRange(Looks(r.Look));
            text.Add("");
        }
        return string.Concat(text.Select(l => l + "\n"));
    }

    static IEnumerable<string> Looks(RuleLook l) =>
        LookLines.Zip(new object?[] { l.Font, l.Text, l.Border, l.Back, l.Sound, l.Effect, l.Icon }).Where(x => x.Second is not null).Select(x => $"\t{x.First} {x.Second}");

    // ----- changing things -----

    /// <summary>Changes one rule and forgets whatever ends up the same as the filter.</summary>
    public static void Change(IDictionary<string, RuleEdit> edits, FilterRule rule, Action<RuleEdit> change)
    {
        var e = edits.TryGetValue(rule.Key, out var had) ? had : new RuleEdit();
        change(e);
        if (e.State == rule.State) e.State = null;
        if (e.Look == rule.Look) e.Look = null;
        foreach (var n in e.Numbers.Where(n => rule.Numbers.TryGetValue(n.Key, out var v) && v == n.Value).ToList()) e.Numbers.Remove(n.Key);
        if (e.IsEmpty) edits.Remove(rule.Key);
        else edits[rule.Key] = e;
    }

    /// <summary>Rules an item can be moved to: tiers of the same kind.</summary>
    public static List<FilterRule> Siblings(IEnumerable<FilterRule> rules, FilterRule rule) =>
        rules.Where(r => r.Items is not null && r.Key != rule.Key && Kind(r) == Kind(rule) && (Kind(r) != Own || r.Section == rule.Section)).ToList();

    static string Kind(FilterRule r) => r.Key[..r.Key.LastIndexOf(' ')];

    /// <summary>Whether an item of one rule can be put in another: the tiers of its kind, or a rule the user added beside it.</summary>
    public static bool CanMove(FilterRule from, FilterRule to) => from.Key != to.Key && from.Items is not null && to.Items is not null
        && (Kind(from) == Kind(to) ? Kind(to) != Own || from.Section == to.Section
            : Kind(to) == Own && FilterLayout.Of(from).Name == to.Section && from.IsUnique == to.IsUnique);

    /// <summary>Moves an item. It stays in the filter's own tier when it goes to a rule the user added, since that one is asked first.</summary>
    public static void MoveItem(IDictionary<string, RuleEdit> edits, IReadOnlyList<FilterRule> rules, FilterRule from, FilterRule to, string item)
    {
        if (!CanMove(from, to)) return;
        if (Kind(from) == Kind(to)) RemoveItem(edits, from, item);
        AddItem(edits, rules, to, item);
    }

    public static void RemoveItem(IDictionary<string, RuleEdit> edits, FilterRule rule, string item) => Change(edits, rule, e =>
    {
        e.Add.Remove(item);
        if (rule.Items!.Contains(item) && !e.Remove.Contains(item)) e.Remove.Add(item);
    });

    /// <summary>Puts an item in a rule and takes it out of the other tiers that match it under the same conditions, since the first match wins.</summary>
    public static void AddItem(IDictionary<string, RuleEdit> edits, IReadOnlyList<FilterRule> rules, FilterRule rule, string item)
    {
        foreach (var other in Siblings(rules, rule).Where(o => !o.Key.EndsWith(" " + FilterRule.LeftOver)).Where(o => o.Conditions.SequenceEqual(rule.Conditions) && o.Numbers.OrderBy(n => n.Key).SequenceEqual(rule.Numbers.OrderBy(n => n.Key))))
            if (With(other, edits.TryGetValue(other.Key, out var e) ? e : null).Items!.Contains(item)) RemoveItem(edits, other, item);
        Change(edits, rule, e =>
        {
            e.Remove.Remove(item);
            if (!rule.Items!.Contains(item) && !e.Add.Contains(item)) e.Add.Add(item);
        });
    }

    /// <summary>Whether the user's changes to a rule go before market highlights for all its items.</summary>
    public static bool Wins(FilterRule now, RuleEdit? e) => now.State != RuleState.Off && !now.IsDecorator && e is not null && (e.State is not null || e.Look is not null);

    /// <summary>
    /// Items the user placed by hand, and those in rules they restyled, showed or hid, as "unique" and base name.
    /// Market highlights leave them alone, or they would cover up the change.
    /// </summary>
    public static HashSet<(bool Unique, string BaseType)> Claimed(string filter, IReadOnlyDictionary<string, RuleEdit> edits)
    {
        var claimed = new HashSet<(bool, string)>();
        if (edits.Count == 0) return claimed;
        foreach (var r in Read(filter))
        {
            if (!edits.TryGetValue(r.Key, out var e) || e is null || r.IsDecorator) continue;
            var now = With(r, e);
            foreach (var item in Wins(now, e) ? now.Items ?? Array.Empty<string>() : e.Add) claimed.Add((r.IsUnique, item));
        }
        return claimed;
    }
}
