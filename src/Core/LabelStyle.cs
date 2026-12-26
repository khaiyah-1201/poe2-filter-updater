using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Poe2Multitool;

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
