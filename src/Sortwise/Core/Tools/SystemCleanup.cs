using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Sortwise.Core.Tools;

/// <summary>
/// Windows-level clean-ups: Windows Temp, Windows Update leftovers, crash dumps, thumbnail cache and the Delivery
/// Optimization cache. Items Windows only lets admins delete are handled by a short-lived elevated copy of Sortwise
/// (one permission prompt). That copy accepts only category ids from the fixed list below — never file paths — so
/// nobody can use it to delete anything else.
/// Prefetch is deliberately not cleaned: deleting it makes apps start slower and frees almost no space.
/// </summary>
public static class SystemCleanup
{
    /// <summary>A place to clean. Recursive: remove everything inside Path (older than MinAgeDays). Otherwise only top-level files matching Pattern.</summary>
    public sealed record Target(string Path, bool Recursive, string Pattern = "*", int MinAgeDays = 0, bool Admin = false);

    public sealed record Info(string Id, string Title, string Description, string Icon, bool SelectedByDefault);

    private static string Win => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string ProgData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    public static readonly Info[] Categories =
    {
        new("wintemp", "Windows temporary files", "Leftovers in C:\\Windows\\Temp older than 2 days. Deleted for good; files in use are skipped.", "Broom24", true),
        new("winupdate", "Windows Update leftovers", "Update files Windows has already installed. Windows downloads again only if it ever needs them.", "ArrowSync24", true),
        new("crash", "Crash dumps & error reports", "Memory dumps and reports saved after apps or Windows crashed.", "Bug24", true),
        new("delivery", "Delivery Optimization cache", "Update pieces Windows shares with other PCs. Safe to remove.", "ArrowDownload24", true),
        new("thumbs", "Thumbnail cache", "Picture previews in File Explorer. Rebuilt automatically — also fixes wrong thumbnails.", "Image24", false),
    };

    public static bool IsSystemCategory(string id) => Categories.Any(c => c.Id == id);

    public static Target[] TargetsFor(string id) => id switch
    {
        "wintemp" => new[] { new Target(Path.Combine(Win, "Temp"), true, "*", 2, Admin: true) },
        "winupdate" => new[] { new Target(Path.Combine(Win, "SoftwareDistribution", "Download"), true, Admin: true) },
        "crash" => new[]
        {
            new Target(Path.Combine(Local, "CrashDumps"), true),
            new Target(Path.Combine(Local, "Microsoft", "Windows", "WER", "ReportArchive"), true),
            new Target(Path.Combine(Local, "Microsoft", "Windows", "WER", "ReportQueue"), true),
            new Target(Path.Combine(Win, "Minidump"), true, Admin: true),
            new Target(Path.Combine(ProgData, "Microsoft", "Windows", "WER", "ReportArchive"), true, Admin: true),
            new Target(Path.Combine(ProgData, "Microsoft", "Windows", "WER", "ReportQueue"), true, Admin: true),
            new Target(Win, false, "MEMORY.DMP", Admin: true),
        },
        "delivery" => new[] { new Target(Path.Combine(Win, "ServiceProfiles", "NetworkService", "AppData", "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache"), true, Admin: true) },
        "thumbs" => new[] { new Target(Path.Combine(Local, "Microsoft", "Windows", "Explorer"), false, "thumbcache_*.db") },
        _ => Array.Empty<Target>(),
    };

    // ---------------------------------------------------------------- measuring

    /// <summary>Bytes and item count at a target; Known = false when Windows won't let a normal user look inside.</summary>
    public static (long Bytes, int Count, bool Known) Measure(Target t)
    {
        try
        {
            if (!Directory.Exists(t.Path)) return (0, 0, true);
            long bytes = 0; int count = 0;
            foreach (var e in Entries(t, throwOnDenied: true))
            {
                count++;
                bytes += e is FileInfo f ? f.Length : SizeOf((DirectoryInfo)e);
            }
            return (bytes, count, true);
        }
        catch (UnauthorizedAccessException) { return (0, 0, false); }
        catch (IOException) { return (0, 0, false); }
    }

    private static List<FileSystemInfo> Entries(Target t, bool throwOnDenied)
    {
        var dir = new DirectoryInfo(t.Path);
        var opts = new EnumerationOptions { IgnoreInaccessible = !throwOnDenied, AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = false };
        var cutoff = DateTime.Now.AddDays(-t.MinAgeDays);
        IEnumerable<FileSystemInfo> items = t.Recursive ? dir.EnumerateFileSystemInfos(t.Pattern, opts) : dir.EnumerateFiles(t.Pattern, opts);
        return items.Where(e => t.MinAgeDays == 0 || e.LastWriteTime < cutoff).ToList();
    }

    private static long SizeOf(DirectoryInfo d)
    {
        long sum = 0;
        foreach (var f in SafeEnum(d)) try { sum += f.Length; } catch { }
        return sum;
    }

    private static List<FileInfo> SafeEnum(DirectoryInfo d)
    {
        try { return d.EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }).ToList(); }
        catch { return new(); }
    }

    /// <summary>Read-only scan: one category per entry in <see cref="Categories"/>, one item per place that has something to clean.</summary>
    public static List<CleanCategory> Scan()
    {
        var list = new List<CleanCategory>();
        foreach (var c in Categories)
        {
            var targets = TargetsFor(c.Id);
            if (Packaging.IsStore && targets.All(t => t.Admin)) continue; // Store apps may not ask for administrator rights
            var items = new List<CleanItem>();
            for (int i = 0; i < targets.Length; i++)
            {
                var t = targets[i];
                if (t.Admin && Packaging.IsStore) continue;
                var (bytes, count, known) = Measure(t);
                if (known && count == 0) continue;
                items.Add(new CleanItem(t.Recursive ? t.Path : Path.Combine(t.Path, t.Pattern), known ? bytes : 0, DateTime.Now,
                    IsFolder: true, Admin: t.Admin, Known: known, Ref: $"{c.Id}:{i}"));
            }
            list.Add(new CleanCategory
            {
                Id = c.Id, Title = c.Title, Description = c.Description, Icon = c.Icon, Permanent = true,
                SelectedByDefault = c.SelectedByDefault, Items = items,
            });
        }
        return list;
    }

    // ---------------------------------------------------------------- cleaning

    /// <summary>
    /// Deletes what a target covers (files in use are skipped). Returns bytes freed.
    /// Places like Windows\Temp are writable by every user while this may run elevated, so a folder could be swapped
    /// for a link mid-clean. Every delete therefore goes through a handle opened WITHOUT following links, and only
    /// happens if Windows reports that handle's real location is inside the target. Links are removed as links and
    /// never walked into.
    /// </summary>
    public static long Delete(Target t)
    {
        long freed = 0;
        if (!Directory.Exists(t.Path)) return 0;
        var root = RealPath(t.Path);
        if (root == null) return 0;
        root = root.TrimEnd('\\') + "\\";
        List<FileSystemInfo> entries;
        try { entries = Entries(t, throwOnDenied: false); } catch { return 0; }
        foreach (var e in entries)
            freed += e is FileInfo ? DeleteInside(e.FullName, root, depth: 0) : DeleteTree(e.FullName, root, depth: 0);
        return freed;
    }

    private static long DeleteTree(string dir, string root, int depth)
    {
        if (depth > 64) return 0;
        using (var h = OpenNoFollow(dir))
        {
            if (h.IsInvalid || !IsInside(h, root)) return 0;
            if (!GetFileInformationByHandle(h, out var info)) return 0;
            if ((info.Attributes & (uint)FileAttributes.ReparsePoint) != 0) { DeleteHandle(h); return 0; } // remove the link itself, never its target
        }
        long freed = 0;
        string[] children;
        try { children = Directory.GetFileSystemEntries(dir); } catch { return 0; }
        foreach (var c in children)
        {
            bool isDir;
            try { isDir = (File.GetAttributes(c) & FileAttributes.Directory) != 0; } catch { continue; }
            freed += isDir ? DeleteTree(c, root, depth + 1) : DeleteInside(c, root, depth + 1);
        }
        using (var h = OpenNoFollow(dir)) if (!h.IsInvalid && IsInside(h, root)) DeleteHandle(h); // only succeeds once empty
        return freed;
    }

    private static long DeleteInside(string path, string root, int depth)
    {
        using var h = OpenNoFollow(path);
        if (h.IsInvalid || !IsInside(h, root)) return 0;
        GetFileSizeEx(h, out var size);
        return DeleteHandle(h) ? size : 0;
    }

    private static string? RealPath(string path)
    {
        using var h = OpenNoFollow(path);
        return h.IsInvalid ? null : FinalPath(h);
    }

    private static bool IsInside(Microsoft.Win32.SafeHandles.SafeFileHandle h, string root) =>
        FinalPath(h) is { } p && p.Length > root.Length && p.StartsWith(root, StringComparison.OrdinalIgnoreCase);

    private static string? FinalPath(Microsoft.Win32.SafeHandles.SafeFileHandle h)
    {
        var sb = new System.Text.StringBuilder(1024);
        uint n = GetFinalPathNameByHandle(h, sb, (uint)sb.Capacity, 0);
        if (n == 0 || n >= sb.Capacity) return null;
        var p = sb.ToString();
        return p.StartsWith(@"\\?\UNC\") ? @"\\" + p[8..] : p.StartsWith(@"\\?\") ? p[4..] : p;
    }

    private static Microsoft.Win32.SafeHandles.SafeFileHandle OpenNoFollow(string path) =>
        CreateFile(path, DELETE | FILE_READ_ATTRIBUTES, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open,
            FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);

    /// <summary>Marks the opened item for deletion (ignoring read-only); it disappears when the handle closes.</summary>
    private static bool DeleteHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h)
    {
        uint ex = 0x1 | 0x2 | 0x10; // DELETE | POSIX_SEMANTICS | IGNORE_READONLY_ATTRIBUTE
        if (SetFileInformationByHandle(h, 21 /*FileDispositionInfoEx*/, ref ex, 4)) return true;
        uint legacy = 1; // older Windows: plain FileDispositionInfo
        return SetFileInformationByHandle(h, 4 /*FileDispositionInfo*/, ref legacy, 4);
    }

    private const uint DELETE = 0x00010000, FILE_READ_ATTRIBUTES = 0x80;
    private const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000, FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ByHandleInfo
    {
        public uint Attributes; public long Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true, EntryPoint = "GetFinalPathNameByHandleW")]
    private static extern uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, System.Text.StringBuilder path, uint size, uint flags);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out ByHandleInfo info);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileSizeEx(Microsoft.Win32.SafeHandles.SafeFileHandle h, out long size);
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, int infoClass, ref uint info, uint size);

    /// <summary>
    /// Cleans the chosen items: normal ones straight away, admin ones in a single elevated run (one prompt).
    /// Returns bytes freed. Throws OperationCanceledException if the user declines the permission prompt.
    /// </summary>
    public static async Task<long> CleanAsync(IEnumerable<CleanItem> items)
    {
        var chosen = items.Where(i => Resolve(i.Ref) != null).ToList();
        long freed = 0;
        foreach (var i in chosen.Where(i => !i.Admin)) freed += await Task.Run(() => Delete(Resolve(i.Ref)!));
        var admin = chosen.Where(i => i.Admin).Select(i => i.Ref).Distinct().ToList();
        if (admin.Count > 0) freed += await RunElevatedAsync(admin);
        return freed;
    }

    /// <summary>"winupdate:0" → its Target. Anything not on the fixed list resolves to null.</summary>
    public static Target? Resolve(string reference)
    {
        var parts = (reference ?? "").Split(':');
        if (parts.Length != 2 || !IsSystemCategory(parts[0]) || !int.TryParse(parts[1], out var idx)) return null;
        var targets = TargetsFor(parts[0]);
        var t = idx >= 0 && idx < targets.Length ? targets[idx] : null;
        return t is { Admin: true } && Packaging.IsStore ? null : t;
    }

    private static async Task<long> RunElevatedAsync(IReadOnlyList<string> refs)
    {
        var req = Path.Combine(AppPaths.Local, "elevated-clean.req");
        var res = Path.Combine(AppPaths.Local, "elevated-clean.res");
        File.WriteAllLines(req, refs);
        try { File.Delete(res); } catch { }
        Process? p;
        try
        {
            p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--elevated-clean \"{req}\" \"{res}\"")
            {
                UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden,
            });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // user said No
        {
            throw new OperationCanceledException("Windows permission was declined, so system files were left alone.");
        }
        if (p == null) return 0;
        await p.WaitForExitAsync();
        return File.Exists(res) && long.TryParse(File.ReadAllText(res), out var n) ? n : 0;
    }

    /// <summary>
    /// Entry point of the elevated copy (Program.Main: --elevated-clean req res). Reads category references,
    /// accepts only ones on the fixed list, cleans them, writes the bytes freed. Returns the process exit code.
    /// </summary>
    public static int RunElevated(string reqPath, string resPath)
    {
        try
        {
            // Both files must live in Sortwise's own data folder.
            var home = Path.GetFullPath(AppPaths.Local).TrimEnd('\\') + "\\";
            if (!Path.GetFullPath(reqPath).StartsWith(home, StringComparison.OrdinalIgnoreCase) ||
                !Path.GetFullPath(resPath).StartsWith(home, StringComparison.OrdinalIgnoreCase)) return 2;
            long freed = 0;
            foreach (var line in File.ReadAllLines(reqPath).Take(50))
                if (Resolve(line.Trim()) is { } t) freed += Delete(t);
            File.WriteAllText(resPath, freed.ToString());
            return 0;
        }
        catch (Exception ex) { AppPaths.LogError("elevated clean", ex); return 1; }
    }
}
