using System.IO;

namespace Sortwise.Core.Tools;

public sealed record FolderSize(string Name, string Path, long Bytes);
public sealed record TidyTip(string Text, int Points, string Action);
public sealed record TidyReport(int Score, IReadOnlyList<TidyTip> Tips, int LooseFiles, int OldInstallers);
public sealed record DiskReport(string Drive, long Total, long Free, IReadOnlyList<FolderSize> Folders);

/// <summary>Numbers for the dashboard: disk space, which of your folders are biggest, and a Tidiness Score.</summary>
public static class Insights
{
    private static DiskReport? _diskCache;
    private static DateTime _diskAt;

    private static readonly EnumerationOptions Deep = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint,
    };

    /// <summary>Disk usage of the Windows drive plus sizes of the personal folders. Cached for 10 minutes.</summary>
    public static Task<DiskReport> DiskAsync(bool force = false) => Task.Run(() =>
    {
        if (!force && _diskCache != null && DateTime.UtcNow - _diskAt < TimeSpan.FromMinutes(10)) return _diskCache;
        var sys = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
        var folders = SystemFolders.All().AsParallel().Select(e => new FolderSize(e.Name, e.Path, SizeOf(e.Path)))
            .OrderByDescending(f => f.Bytes).ToList();
        _diskCache = new DiskReport(sys.Name.TrimEnd('\\'), sys.TotalSize, sys.AvailableFreeSpace, folders);
        _diskAt = DateTime.UtcNow;
        return _diskCache;
    });

    private static long SizeOf(string dir)
    {
        long sum = 0;
        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(20); // huge folders: an estimate is fine for a dashboard
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", Deep))
            {
                try { sum += f.Length; } catch { }
                if (DateTime.UtcNow > deadline) break;
            }
        }
        catch { }
        return sum;
    }

    /// <summary>
    /// 0–100. Loses points for loose files piling up in Downloads/Desktop, personal folders Sortwise doesn't
    /// look after yet, and old installers. Every lost point comes with a one-click fix.
    /// </summary>
    public static Task<TidyReport> TidinessAsync(AppSettings s) => Task.Run(() =>
    {
        var tips = new List<TidyTip>();
        int loose = 0;
        foreach (var (name, path) in new[] { ("Downloads", SystemFolders.Downloads), ("Desktop", SystemFolders.Desktop) })
        {
            int n = CountLoose(path);
            loose += n;
            int pts = Math.Min(25, n / 2);
            if (pts > 0) tips.Add(new TidyTip($"Tidy {n} loose file{(n == 1 ? "" : "s")} on {name}", pts, "tidy:" + path));
        }

        var all = SystemFolders.All();
        var missing = all.Where(e => !SystemFolders.IsWatched(s, e.Path)).ToList();
        if (missing.Count > 0)
            tips.Add(new TidyTip($"Let Sortwise look after {string.Join(", ", missing.Take(3).Select(m => m.Name))}{(missing.Count > 3 ? "…" : "")}",
                (int)Math.Round(30.0 * missing.Count / Math.Max(1, all.Count)), "wholepc"));

        int installers = 0;
        try
        {
            var cutoff = DateTime.Now.AddDays(-14);
            installers = new DirectoryInfo(SystemFolders.Downloads).EnumerateFiles("*", Deep)
                .Count(f => f.Extension.ToLowerInvariant() is ".exe" or ".msi" or ".msix" && f.LastWriteTime < cutoff);
        }
        catch { }
        if (installers > 0) tips.Add(new TidyTip($"Clear {installers} old installer{(installers == 1 ? "" : "s")}", Math.Min(15, installers * 2), "cleaner"));

        int score = Math.Clamp(100 - tips.Sum(t => t.Points), 0, 100);
        return new TidyReport(score, tips.OrderByDescending(t => t.Points).ToList(), loose, installers);
    });

    private static int CountLoose(string dir)
    {
        try
        {
            return Directory.EnumerateFiles(dir).Count(p =>
            {
                var ext = Path.GetExtension(p).ToLowerInvariant();
                if (ext is ".lnk" or ".url" or ".ini" or ".appref-ms") return false;
                try { return (File.GetAttributes(p) & (FileAttributes.Hidden | FileAttributes.System)) == 0; } catch { return false; }
            });
        }
        catch { return 0; }
    }

    /// <summary>Files organized per day for the last <paramref name="days"/> days (oldest first).</summary>
    public static int[] DailyActivity(IReadOnlyList<ActivityEntry> log, int days = 14)
    {
        var counts = new int[days];
        var start = DateTime.Today.AddDays(-(days - 1));
        foreach (var e in log)
        {
            if (e.Undone || e.Time < start) continue;
            int i = (int)(e.Time.Date - start).TotalDays;
            if (i >= 0 && i < days) counts[i]++;
        }
        return counts;
    }
}
