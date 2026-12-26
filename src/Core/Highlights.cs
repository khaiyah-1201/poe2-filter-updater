using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poe2Multitool;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum HighlightStyle { MatchFilter, Dark, Bright }

/// <summary>How a label looks and sounds. Values are written to the filter as they are; null leaves the game's default.</summary>
public sealed record LabelStyle(int Font, string Text, string Border, string? Back, string? Sound, string? Effect, string? Icon)
{
    public const int MinFont = 18, MaxFont = 45, MaxVolume = 300, Sounds = 16;

    static readonly Regex Colour = new(@"^[0-9]{1,3}( [0-9]{1,3}){2,3}\z"), SoundText = new(@"^[0-9]{1,2}( [0-9]{1,3})?\z"),
        EffectText = new(@"^[A-Za-z]+( Temp)?\z"), IconText = new(@"^[0-2] [A-Za-z]+ [A-Za-z]+\z");

    /// <summary>One bad value makes the game reject the whole filter, and settings.json can be edited by hand.</summary>
    [JsonIgnore]
    public bool IsValid => Font is >= MinFont and <= MaxFont && IsColour(Text) && IsColour(Border) && (Back is null || IsColour(Back))
        && (Sound is null || SoundText.IsMatch(Sound) && Numbers(Sound) is var n && n[0] is >= 1 and <= Sounds && n.Skip(1).All(v => v <= MaxVolume))
        && (Effect is null || EffectText.IsMatch(Effect)) && (Icon is null || IconText.IsMatch(Icon));

    static bool IsColour(string? s) => s is not null && Colour.IsMatch(s) && Numbers(s).All(v => v <= 255);
    static int[] Numbers(string s) => s.Split(' ').Select(int.Parse).ToArray();
}

/// <summary>The look of each value tier, with uniques separate from everything else.</summary>
public sealed class Highlights
{
    public static readonly Tier[] Tiers = { Tier.S, Tier.A, Tier.B, Tier.C };

    readonly LabelStyle[] uniques, items;
    Highlights(LabelStyle[] uniques, LabelStyle[] items) => (this.uniques, this.items) = (uniques, items);

    public static string Key(Tier tier, bool unique) => $"{tier} {(unique ? "unique" : "item")}";

    /// <summary>The same look with the user's own labels in place. Labels they did not edit keep following the filter.</summary>
    public Highlights With(IReadOnlyDictionary<string, LabelStyle>? edited)
    {
        LabelStyle[] Apply(LabelStyle[] from, bool unique) => Tiers.Select((t, n) =>
            edited is not null && edited.TryGetValue(Key(t, unique), out var s) && s is { IsValid: true } ? s : from[n]).ToArray();
        return new(Apply(uniques, true), Apply(items, false));
    }

    public LabelStyle For(Tier tier, bool unique) => (unique ? uniques : items)[(int)tier];

    static readonly LabelStyle[] BrightAll =
    {
        new(45, "255 0 0 255", "255 0 0 255", "255 255 255 255", "6 300", "Red", "0 Red Star"),
        new(45, "255 255 255 255", "255 255 255 255", "200 40 40 255", "1 300", "Red", "0 Orange Star"),
        new(42, "0 0 0 255", "255 255 255 255", "240 160 40 255", "2 300", "Yellow", "1 Yellow Circle"),
        new(38, "0 0 0 255", "0 0 0 255", "215 195 130 255", null, null, "2 White Circle"),
    };
    static readonly Highlights Bright = new(BrightAll, BrightAll);

    static readonly Highlights Dark = new(
        new LabelStyle[]
        {
            new(45, "255 60 60 255", "255 60 60 255", "45 0 0 255", "6 300", "Red", "0 Red Star"),
            new(45, "240 130 55 255", "240 130 55 255", "45 18 5 255", "1 300", "Red", "0 Yellow Star"),
            new(45, "200 105 45 255", "200 105 45 255", "20 10 5 255", "3 300", "Blue", "1 Blue Star"),
            new(40, "165 90 45 255", "90 50 25 255", "15 10 5 240", null, "Brown", "1 Brown Star"),
        },
        new LabelStyle[]
        {
            new(45, "255 60 60 255", "255 60 60 255", "45 0 0 255", "6 300", "Red", "0 Red Star"),
            new(45, "245 105 90 255", "245 105 90 255", "35 10 10 255", "1 300", "Red", "0 Red Circle"),
            new(45, "245 140 90 255", "245 140 90 255", "15 10 5 255", "2 300", "Yellow", "1 Yellow Circle"),
            new(40, "215 175 130 255", "90 70 50 255", "10 10 10 240", null, "White", "2 White Circle"),
        });

    // The rules in a NeverSink filter whose look means the same as our tiers.
    static readonly string[] UniqueTags = { "uniques t1", "uniques t2", "uniques multispecial", "uniques earlyleague" };
    static readonly string[] ItemTags = { "currency s", "currency a", "currency b", "currency c" };

    public static Highlights Create(HighlightStyle style, string baseFilter) => style switch
    {
        HighlightStyle.Bright => Bright,
        HighlightStyle.Dark => Dark,
        _ => Match(FilterEditor.Read(baseFilter))
    };

    // Works for any colours made with FilterBlade, since it reads them instead of knowing them.
    // Tiers the filter does not have keep the dark look.
    public static Highlights Match(IEnumerable<FilterRule> filter)
    {
        var wanted = UniqueTags.Concat(ItemTags).ToHashSet();
        var found = new Dictionary<string, LabelStyle>();
        foreach (var r in filter)
            if (wanted.Contains(r.Key) && r.Look is { Text: { } text } l)
                found[r.Key] = new(l.Font ?? 40, text, l.Border ?? text, l.Back, l.Sound, l.Effect, l.Icon);
        LabelStyle[] Pick(string[] tags, bool unique) =>
            Tiers.Select((t, n) => found.TryGetValue(tags[n], out var s) ? s : Dark.For(t, unique)).ToArray();
        return new(Pick(UniqueTags, true), Pick(ItemTags, false));
    }
}
