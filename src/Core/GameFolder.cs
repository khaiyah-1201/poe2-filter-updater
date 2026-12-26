namespace Poe2Multitool;

public sealed record FilterFile(string Path, string Label)
{
    public override string ToString() => Label;
}

public static class GameFolder
{
    public static string Root => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games", "Path of Exile 2");

    static string Online => System.IO.Path.Combine(Root, "OnlineFilters");

    /// <summary>Filters that can be built on: local files plus the ones followed on the PoE website.</summary>
    public static List<FilterFile> Filters()
    {
        var found = new List<FilterFile>();
        if (Directory.Exists(Root))
            foreach (var f in Directory.GetFiles(Root, "*.filter"))
                if (!IsOurs(f)) found.Add(new(f, System.IO.Path.GetFileName(f)));
        if (Directory.Exists(Online))
            foreach (var f in Directory.GetFiles(Online))
            {
                var name = File.ReadLines(f).Take(12).FirstOrDefault(l => l.StartsWith("#name:"))?[6..];
                if (name is not null) found.Add(new(f, $"{name} (online, {System.IO.Path.GetFileName(f)})"));
            }
        return found;
    }

    static string Config => System.IO.Path.Combine(Root, "poe2_production_Config.ini");

    /// <summary>The keys that open the Ritual window in game, as virtual key codes, from the game's config (read only).</summary>
    public static HashSet<int> RitualKeys() => File.Exists(Config) ? RitualKeys(File.ReadLines(Config)) : new();

    public static HashSet<int> RitualKeys(IEnumerable<string> config) => config
        .Where(l => l.StartsWith("ritual_rewards_window=") || l.StartsWith("generic_league_key="))
        // A second number stands for Ctrl, Shift or Alt.
        .Select(l => int.TryParse(l.Split('=')[1].Trim().Split(' ')[0], out var k) ? k : 0)
        .Where(k => k is > 0 and < 256).ToHashSet();

    /// <summary>The filter selected in game, from the game's own config file (read only).</summary>
    public static string? ActiveFilter()
    {
        if (!File.Exists(Config)) return null;
        var name = File.ReadLines(Config).LastOrDefault(l => l.StartsWith("item_filter="))?[12..].Trim();
        if (string.IsNullOrEmpty(name)) return null;
        return Filters().FirstOrDefault(f =>
            string.Equals(System.IO.Path.GetFileName(f.Path), name, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(System.IO.Path.GetFileNameWithoutExtension(f.Path), name, StringComparison.OrdinalIgnoreCase))?.Path;
    }

    public static bool IsOurs(string path) =>
        File.Exists(path) && File.ReadLines(path).FirstOrDefault() is FilterWriter.Marker or FilterWriter.OldMarker;
}
