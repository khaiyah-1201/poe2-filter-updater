using System.Text.RegularExpressions;

namespace Poe2FilterUpdater;

/// <summary>
/// Applies one of NeverSink's strictness levels to the rare gear rules of a NeverSink-based filter.
/// Every NeverSink filter holds the same tagged rules; strictness only comments some of them out.
/// Switching them in place keeps the filter's own base ranks, styles and special cases.
/// </summary>
public static class RareStrictness
{
    public static readonly string[] Levels =
        { "Soft", "Regular", "Semi-strict", "Strict", "Very strict", "Uber strict", "Uber plus strict" };

    static readonly Regex Header = new(@"^(#?)(?:Show|Hide)\b.*?\$type->(\S+) \$tier->(\S+)");
    static readonly Regex Selector = new(@"^#?\s*(?:BaseType|Class)\b");
    static readonly Dictionary<string, int> ShownIn = Load();

    static Dictionary<string, int> Load()
    {
        using var s = typeof(RareStrictness).Assembly.GetManifestResourceStream("rare-rules.txt")!;
        return new StreamReader(s).ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(l => l[0] != '#').Select(l => l.Split(' ')).ToDictionary(p => $"{p[0]} {p[1]}", p => int.Parse(p[2]));
    }

    public static int RuleCount => ShownIn.Count;

    /// <summary>True when the filter has enough of NeverSink's rare rules for a level to mean something.</summary>
    public static bool Supports(IEnumerable<string> lines) =>
        lines.Select(Key).Where(k => k is not null && ShownIn.ContainsKey(k)).Distinct().Count() >= ShownIn.Count / 2;

    static string? Key(string line) =>
        Header.Match(line) is { Success: true } m ? $"{m.Groups[2].Value} {m.Groups[3].Value}" : null;

    public static string Apply(string filter, int level)
    {
        if (level < 0 || level >= Levels.Length) throw new ArgumentOutOfRangeException(nameof(level));
        var lines = filter.Replace("\r\n", "\n").Split('\n');
        if (!Supports(lines))
            throw new InvalidOperationException(
                "Rare strictness needs a filter made by NeverSink or FilterBlade. Choose another filter to build on, or set rare strictness to \"Same as my filter\".");

        for (var i = 0; i < lines.Length; i++)
        {
            if (Key(lines[i]) is not { } key || !ShownIn.TryGetValue(key, out var shownIn)) continue;
            var end = i + 1;
            while (end < lines.Length && lines[end].Trim() != "" && Key(lines[end]) is null) end++;

            var isOn = lines[i][0] != '#';
            var wanted = level < shownIn;
            // Without a base or class list the rule would match every rare in the game.
            if (wanted && !isOn && !lines[i..end].Any(l => Selector.IsMatch(l))) wanted = false;
            if (wanted != isOn)
                for (var n = i; n < end; n++)
                    lines[n] = wanted ? Uncomment(lines[n]) : lines[n].StartsWith('#') ? lines[n] : "#" + lines[n];
            i = end - 1;
        }
        return string.Join('\n', lines);
    }

    // "#Rule" and "#<tab>Rule" are switched-off rules; "# text" is a remark and stays one.
    static string Uncomment(string line) => line.StartsWith('#') && !line.StartsWith("# ") ? line[1..] : line;
}
