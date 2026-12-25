namespace Poe2FilterUpdater;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // One update without a window, for scripts and Task Scheduler. The result goes to the log file.
        if (args.Contains("--once"))
        {
            try
            {
                var r = Task.Run(() => new Updater(new PriceClient()).Run(Settings.Load())).GetAwaiter().GetResult();
                Log.Add(Log.Describe(r));
                return 0;
            }
            catch (Exception e) { Log.Add("FAILED: " + e.Message); return 1; }
        }

        using var single = new Mutex(true, "Poe2FilterUpdater", out var first);
        if (!first)
        {
            MessageBox.Show("POE2 Filter Updater is already running. Look for its icon next to the clock.", "POE2 Filter Updater");
            return 0;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args.Contains("--tray")));
        return 0;
    }
}

static class Log
{
    static string FilePath => Path.Combine(Settings.Folder, "log.txt");

    public static void Add(string line)
    {
        Directory.CreateDirectory(Settings.Folder);
        if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 500_000) File.Delete(FilePath);
        File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
    }

    public static string Describe(UpdateResult r) =>
        $"{r.League}: {r.Items.Count(i => i.Price > 0)} prices, {r.TierChanges} tier changes, " +
        (r.Changed ? "filter written" : "filter already up to date") +
        (r.Skipped.Count > 0 ? $". Skipped unknown names: {string.Join(", ", r.Skipped)}" : "");
}
