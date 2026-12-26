using System.Text.Json;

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
    /// <summary>The user's changes to the rules of the filter they build on, by the rule's tag.</summary>
    public Dictionary<string, RuleEdit> Rules { get; set; } = new();
    /// <summary>Rules the user added.</summary>
    public List<CustomRule> OwnRules { get; set; } = new();
    /// <summary>Categories of the editor whose items stay in the filter's tiers instead of following their price.</summary>
    public List<string> AutoOff { get; set; } = new();
    /// <summary>Items the user set a tier for, by AutoTiers.Id: S, A, B, C, D, Hide, or Filter to leave them to the filter.</summary>
    public Dictionary<string, string> ItemTiers { get; set; } = new();
    /// <summary>Price the Ritual window. Off until the user turns it on, because it reads the screen.</summary>
    public bool RitualOverlay { get; set; }
    /// <summary>Mark items worth at least this many of RitualDeferIn as ones to defer.</summary>
    public double RitualDefer { get; set; } = 1;
    /// <summary>Divine, Chaos or Exalted.</summary>
    public string RitualDeferIn { get; set; } = Coins.InDivine;
    /// <summary>Virtual key code that scans again, for example after a reroll. F9 by default.</summary>
    public int RitualKey { get; set; } = 0x78;
    /// <summary>Scan again after a click on the reroll button, one picture per click.</summary>
    public bool RitualRescanOnReroll { get; set; }
    /// <summary>Seconds the new items get to appear after a click on reroll.</summary>
    public double RitualRerollWait { get; set; } = 1.5;
    /// <summary>Milliseconds the Ritual window gets to open before the picture is taken.</summary>
    public int RitualDelay { get; set; } = 450;
    /// <summary>Price an item when the game copies it. Off until the user turns it on, because it reads the clipboard.</summary>
    public bool PriceCheck { get; set; }
    /// <summary>Show prices in Chaos Orbs instead of Exalted Orbs. Display only.</summary>
    public bool ShowChaos { get; set; }
    /// <summary>Below this many listings a price is not trusted enough for the top tier.</summary>
    public int MinListings { get; set; } = 5;
    // What an item has to be worth for each tier. S is in Divine Orbs, A in Coins.Second, B and C in Coins.Third.
    public double TierSDivine { get; set; } = 1;
    public double TierASecond { get; set; } = 1;
    public double TierBThird { get; set; } = 3;
    public double TierCThird { get; set; } = 1;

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

    static string FilePath => Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        if (File.Exists(FilePath))
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            s.AutoOff ??= new();
            s.Rules = (s.Rules ?? new()).Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value);
            foreach (var e in s.Rules.Values) (e.Numbers, e.Add, e.Remove) = (e.Numbers ?? new(), e.Add ?? new(), e.Remove ?? new());
            s.ItemTiers ??= new();
            s.OwnRules = (s.OwnRules ?? new()).Where(r => r is not null).DistinctBy(r => r.Id).ToList();
            if (!Coins.Units.Contains(s.RitualDeferIn)) s.RitualDeferIn = Coins.InDivine;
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
