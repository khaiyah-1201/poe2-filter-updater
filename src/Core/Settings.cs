using System.Text.Json;
using System.Text.Json.Serialization;

namespace Poe2Multitool;

public sealed class Settings
{
    /// <summary>Empty means the current softcore challenge league.</summary>
    public string League { get; set; } = "";
    /// <summary>Full path of the filter to build on. Empty means NeverSink's official one, downloaded.</summary>
    public string BaseFilter { get; set; } = "";
    public string OutputName { get; set; } = "MarketFilter";
    public int IntervalMinutes { get; set; } = 60;
    /// <summary>Index into RareStrictness.Levels. Null leaves the base filter's rare rules as they are.</summary>
    public int? RareStrictness { get; set; }
    /// <summary>What older versions called the highlight style. Only read, by KeepOldStyle.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HighlightStyle Highlight { get; set; }
    /// <summary>Labels edited by the user, by Highlights.Key. The others look like the filter's own tiers.</summary>
    public Dictionary<string, LabelStyle> Styles { get; set; } = new();
    /// <summary>The user's changes to the rules of the filter they build on, by the rule's tag.</summary>
    public Dictionary<string, RuleEdit> Rules { get; set; } = new();
    /// <summary>Rules the user added.</summary>
    public List<CustomRule> OwnRules { get; set; } = new();
    /// <summary>Items the user set a tier for, by Rule.Id: S, A, B, C, Hide, or Filter to leave them to the filter.</summary>
    public Dictionary<string, string> ItemTiers { get; set; } = new();
    /// <summary>Price the Ritual window. Off until the user turns it on, because it reads the screen.</summary>
    public bool RitualOverlay { get; set; }
    /// <summary>Mark items worth at least this many Divine Orbs as ones to defer.</summary>
    public double RitualDefer { get; set; } = 1;
    /// <summary>Virtual key code that scans again, for example after a reroll. F9 by default.</summary>
    public int RitualKey { get; set; } = 0x78;
    /// <summary>Scan again after a click on the reroll button, one picture per click.</summary>
    public bool RitualRescanOnReroll { get; set; }
    /// <summary>Seconds the new items get to appear after a click on reroll.</summary>
    public double RitualRerollWait { get; set; } = 1.5;
    /// <summary>Milliseconds the Ritual window gets to open before the picture is taken.</summary>
    public int RitualDelay { get; set; } = 450;
    /// <summary>Show prices in Chaos Orbs instead of Exalted Orbs. Display only: tiers are measured in Divine Orbs.</summary>
    public bool ShowChaos { get; set; }
    /// <summary>Below this many listings a price is not trusted enough for the top tiers.</summary>
    public int MinListings { get; set; } = 5;
    // Minimum value of each tier, in Divine Orbs.
    public double TierS { get; set; } = 5;
    public double TierA { get; set; } = 1;
    public double TierB { get; set; } = 0.2;
    public double TierC { get; set; } = 0.03;

    public double Floor(Tier tier) => tier switch { Tier.S => TierS, Tier.A => TierA, Tier.B => TierB, _ => TierC };

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    static string Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    static readonly string Now = Path.Combine(Documents, "POE2-Multitool"), Before = Path.Combine(Documents, "Poe2FilterUpdater");

    /// <summary>The app used to be called POE2 Filter Updater. Its folder is used until it has been renamed.</summary>
    public static string Folder => Directory.Exists(Now) || !Directory.Exists(Before) ? Now : Before;

    /// <summary>Renames the old folder. Only call this when no other copy of the app is running.</summary>
    public static void MoveOldFolder() => Move(Before, Now);

    public static void Move(string from, string to)
    {
        if (Directory.Exists(to) || !Directory.Exists(from)) return;
        try { Directory.Move(from, to); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // stays where it is and keeps working
    }

    /// <summary>The highlight style is no longer a setting. Labels it gave a look of their own keep it, as if edited by hand.</summary>
    public void KeepOldStyle()
    {
        if (Highlight == HighlightStyle.MatchFilter) return;
        var look = Highlights.Create(Highlight, "").With(Styles);
        foreach (var tier in Highlights.Tiers)
            foreach (var unique in new[] { true, false }) Styles[Highlights.Key(tier, unique)] = look.For(tier, unique);
        Highlight = HighlightStyle.MatchFilter;
    }

    static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        if (File.Exists(FilePath))
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            s.Styles ??= new();
            s.KeepOldStyle();
            s.Rules = (s.Rules ?? new()).Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value);
            foreach (var e in s.Rules.Values) (e.Numbers, e.Add, e.Remove) = (e.Numbers ?? new(), e.Add ?? new(), e.Remove ?? new());
            s.ItemTiers ??= new();
            s.OwnRules = (s.OwnRules ?? new()).Where(r => r is not null).DistinctBy(r => r.Id).ToList();
            s.RitualRerollWait = Math.Clamp(s.RitualRerollWait, 0.3, 5);
            s.RitualDelay = Math.Clamp(s.RitualDelay, 0, 3000);
            s.IntervalMinutes = Math.Clamp(s.IntervalMinutes, 30, 1440);
            if (s.RareStrictness is { } r && (r < 0 || r >= Poe2Multitool.RareStrictness.Levels.Length)) s.RareStrictness = null;
            return s;
        }
        // First run: build on the filter the game is using.
        var first = new Settings { BaseFilter = GameFolder.ActiveFilter() ?? "" };
        first.Save();
        return first;
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        AtomicFile.Write(FilePath, JsonSerializer.Serialize(this, Json));
    }
}

public static class AtomicFile
{
    /// <summary>Readers see the old file or the new one, never half of one.</summary>
    public static void Write(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
