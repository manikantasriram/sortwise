using System.IO;

namespace Sortwise.Core.Tools;

/// <summary>
/// Background care that keeps Sortwise useful between visits: a low-disk warning and (Pro) a weekly quiet clean-up
/// of old temp files and old installers. The automatic clean-up never touches anything that needs a permission
/// prompt, large files, or the Recycle Bin.
/// </summary>
public static class Maintenance
{
    public static readonly string[] AutoCleanCategories = { "temp", "installers" };

    /// <summary>Warn when below 10% or below 10 GB free, at most once a day.</summary>
    public static bool ShouldWarnLowDisk(long free, long total, DateTime lastWarnUtc, DateTime nowUtc) =>
        total > 0 && (free < total / 10 || free < 10L * 1073741824) && nowUtc - lastWarnUtc >= TimeSpan.FromHours(24);

    public static bool AutoCleanDue(bool enabled, DateTime lastUtc, DateTime nowUtc) =>
        enabled && nowUtc - lastUtc >= TimeSpan.FromDays(7);

    public static (long Free, long Total, string Drive) SystemDrive()
    {
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
            return (d.AvailableFreeSpace, d.TotalSize, d.Name.TrimEnd('\\'));
        }
        catch { return (0, 0, "C:"); }
    }

    /// <summary>Runs the safe categories and returns bytes freed.</summary>
    public static async Task<long> RunAutoCleanAsync(CancellationToken ct = default)
    {
        var cats = await StorageScanner.ScanAsync(ct);
        long freed = 0;
        foreach (var c in cats.Where(c => AutoCleanCategories.Contains(c.Id)))
        {
            if (c.Items.Count == 0) continue;
            try { freed += await StorageScanner.CleanAsync(c, c.Items); }
            catch (Exception ex) { AppPaths.LogError("auto clean " + c.Id, ex); }
        }
        return freed;
    }
}
