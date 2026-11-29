using System.IO;

namespace Sortwise.Core.Tools;

/// <summary>
/// Something the cleaner can remove. Admin: only Windows administrators may delete it (one permission prompt).
/// Known: false when Windows won't let a normal user measure it. Ref: fixed category reference for system items.
/// </summary>
public sealed record CleanItem(string Path, long Size, DateTime Modified, bool IsFolder = false, bool Admin = false, bool Known = true, string Ref = "");

public sealed class CleanCategory
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Icon { get; init; } = "Delete24";
    /// <summary>True when items are deleted for good (temp files, emptying the bin) instead of recycled.</summary>
    public bool Permanent { get; init; }
    /// <summary>Whether items start ticked. Big files are left for the user to choose.</summary>
    public bool SelectedByDefault { get; init; } = true;
    public List<CleanItem> Items { get; init; } = new();
    public long Total => Items.Sum(i => i.Size);
    public bool NeedsAdmin => Items.Any(i => i.Admin);
    public bool AllKnown => Items.All(i => i.Known);
}

/// <summary>Finds space you can safely get back: big files, old downloads, old installers, temp files, the Recycle Bin.</summary>
public static class StorageScanner
{
    private static readonly EnumerationOptions Deep = new()
    {
        RecurseSubdirectories = true, IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.System | FileAttributes.ReparsePoint,
    };

    public static Task<List<CleanCategory>> ScanAsync(CancellationToken ct) => Task.Run(() =>
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var downloads = SystemFolders.Downloads;
        var appData = Path.Combine(profile, "AppData");
        var list = new List<CleanCategory>();

        // Big files anywhere in the profile (skipping AppData, where apps keep their own data)
        var big = new List<CleanItem>();
        foreach (var top in SafeDirs(profile).Where(d => !d.StartsWith(appData, StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(d).StartsWith('.')))
            foreach (var f in SafeFiles(top, Deep, ct))
                if (f.Length >= 500L * 1024 * 1024) big.Add(new CleanItem(f.FullName, f.Length, f.LastWriteTime));
        list.Add(new CleanCategory
        {
            Id = "big", Title = "Large files", Icon = "DocumentArrowDown24", SelectedByDefault = false,
            Description = "Files over 500 MB in your folders. Nothing is ticked — pick what you no longer need.",
            Items = big.OrderByDescending(i => i.Size).Take(200).ToList(),
        });

        var cutoffDownloads = DateTime.Now.AddDays(-90);
        var cutoffInstallers = DateTime.Now.AddDays(-14);
        var installers = new List<CleanItem>();
        var oldDownloads = new List<CleanItem>();
        if (Directory.Exists(downloads))
            foreach (var f in SafeFiles(downloads, Deep, ct))
            {
                var ext = f.Extension.ToLowerInvariant();
                if (ext is ".exe" or ".msi" or ".msix" or ".msixbundle" or ".appx") { if (f.LastWriteTime < cutoffInstallers) installers.Add(new CleanItem(f.FullName, f.Length, f.LastWriteTime)); }
                else if (f.LastWriteTime < cutoffDownloads && f.LastAccessTime < cutoffDownloads) oldDownloads.Add(new CleanItem(f.FullName, f.Length, f.LastWriteTime));
            }
        list.Add(new CleanCategory
        {
            Id = "installers", Title = "Old installers", Icon = "AppsAddIn24",
            Description = "Setup files in Downloads older than 2 weeks. The apps stay installed.",
            Items = installers.OrderByDescending(i => i.Size).ToList(),
        });
        list.Add(new CleanCategory
        {
            Id = "olddownloads", Title = "Forgotten downloads", Icon = "ArrowDownload24", SelectedByDefault = false,
            Description = "Files in Downloads you haven't opened in 3 months.",
            Items = oldDownloads.OrderByDescending(i => i.Size).ToList(),
        });

        // Temp files older than 2 days (apps still using them are locked and skipped)
        var temp = new List<CleanItem>();
        var tempDir = Path.GetTempPath();
        var cutoffTemp = DateTime.Now.AddDays(-2);
        try
        {
            foreach (var e in new DirectoryInfo(tempDir).EnumerateFileSystemInfos("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                ct.ThrowIfCancellationRequested();
                if (e.LastWriteTime > cutoffTemp) continue;
                if (e is FileInfo fi) temp.Add(new CleanItem(fi.FullName, fi.Length, fi.LastWriteTime));
                else if (e is DirectoryInfo di) temp.Add(new CleanItem(di.FullName, FolderSize(di, ct), di.LastWriteTime, IsFolder: true));
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }
        list.Add(new CleanCategory
        {
            Id = "temp", Title = "Temporary files", Icon = "Broom24", Permanent = true,
            Description = "Leftovers apps forgot to clean up. Deleted for good; files still in use are skipped.",
            Items = temp.OrderByDescending(i => i.Size).ToList(),
        });

        // Windows-level clean-ups (Windows Temp, update leftovers, crash dumps, delivery cache, thumbnails)
        ct.ThrowIfCancellationRequested();
        list.AddRange(SystemCleanup.Scan());

        var (binSize, binItems) = NativeFile.RecycleBinInfo();
        list.Add(new CleanCategory
        {
            Id = "bin", Title = "Recycle Bin", Icon = "Delete24", Permanent = true, SelectedByDefault = false,
            Description = $"{binItems:N0} item(s) already in the Recycle Bin. Emptying it is permanent.",
            Items = binItems > 0 ? new() { new CleanItem("Recycle Bin", binSize, DateTime.Now) } : new(),
        });
        return list;
    }, ct);

    private static IEnumerable<string> SafeDirs(string root)
    {
        try { return Directory.EnumerateDirectories(root).ToList(); } catch { return Array.Empty<string>(); }
    }

    private static IEnumerable<FileInfo> SafeFiles(string root, EnumerationOptions opts, CancellationToken ct)
    {
        IEnumerator<FileInfo>? e = null;
        try { e = new DirectoryInfo(root).EnumerateFiles("*", opts).GetEnumerator(); } catch { yield break; }
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            FileInfo? f = null;
            try { if (!e.MoveNext()) break; f = e.Current; } catch { break; }
            if (f != null) yield return f;
        }
    }

    private static long FolderSize(DirectoryInfo d, CancellationToken ct)
    {
        long sum = 0;
        foreach (var f in SafeFiles(d.FullName, Deep, ct)) { try { sum += f.Length; } catch { } }
        return sum;
    }

    /// <summary>Cleans the given items. Returns bytes freed.</summary>
    public static Task<long> CleanAsync(CleanCategory cat, IReadOnlyList<CleanItem> items) => Task.Run(() =>
    {
        long freed = 0;
        if (SystemCleanup.IsSystemCategory(cat.Id)) return SystemCleanup.CleanAsync(items).GetAwaiter().GetResult();
        if (cat.Id == "bin")
        {
            NativeFile.EmptyRecycleBin();
            return items.Sum(i => i.Size);
        }
        if (cat.Permanent)
        {
            foreach (var i in items)
            {
                try
                {
                    if (i.IsFolder) Directory.Delete(i.Path, recursive: true); else File.Delete(i.Path);
                    freed += i.Size;
                }
                catch { /* in use: skip */ }
            }
            return freed;
        }
        var existing = items.Where(i => File.Exists(i.Path)).ToList();
        NativeFile.RecycleMany(existing.Select(i => i.Path).ToList());
        return existing.Sum(i => i.Size);
    });
}
