using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sortwise.Core.Tools;

public sealed record DupFile(string Path, long Size, DateTime Modified);

public sealed class DupGroup
{
    public List<DupFile> Files { get; init; } = new();
    public bool LookAlike { get; init; }
    /// <summary>Bytes freed if all but one copy are removed.</summary>
    public long Reclaimable => Files.Sum(f => f.Size) - Files.Max(f => f.Size);
}

public sealed record ScanProgress(string Stage, int Done, int Total);

/// <summary>
/// Finds duplicate files fast: group by size, then by a hash of the first and last 64 KB, then by a full
/// SHA-256 only for files that still match. Optional look-alike photo search uses a 64-bit difference hash.
/// </summary>
public static class DuplicateScanner
{
    private const int Edge = 64 * 1024;
    private static readonly HashSet<string> PhotoExt = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".gif", ".tif", ".tiff", ".heic", ".webp" };

    public static Task<List<DupGroup>> ScanAsync(string root, bool lookAlikePhotos, long minSize, IProgress<ScanProgress> progress, CancellationToken ct) =>
        Task.Run(() => Scan(root, lookAlikePhotos, minSize, progress, ct), ct);

    private static List<DupGroup> Scan(string root, bool lookAlike, long minSize, IProgress<ScanProgress> progress, CancellationToken ct)
    {
        // 1) list files — skipping Windows/app folders entirely, and OneDrive cloud-only files (hashing would download them)
        var files = new List<DupFile>();
        foreach (var fi in SafeFiles(root, ct))
        {
            try { if (fi.Length >= Math.Max(1, minSize)) files.Add(new DupFile(fi.FullName, fi.Length, fi.LastWriteTime)); } catch { }
            if (files.Count % 500 == 0) progress.Report(new ScanProgress("Listing files", files.Count, 0));
        }

        // 2) same size -> same edge hash -> same full hash
        var bySize = files.GroupBy(f => f.Size).Where(g => g.Count() > 1).ToList();
        int total = bySize.Sum(g => g.Count()), done = 0;
        var groups = new List<DupGroup>();
        foreach (var sizeGroup in bySize)
        {
            ct.ThrowIfCancellationRequested();
            var byEdge = sizeGroup.GroupBy(f => { done++; if (done % 50 == 0) progress.Report(new ScanProgress("Comparing files", done, total)); return Hash(f.Path, edgesOnly: true); })
                .Where(g => g.Key != null && g.Count() > 1);
            foreach (var edgeGroup in byEdge)
            {
                var candidates = edgeGroup.ToList();
                if (candidates[0].Size <= 2 * Edge) { groups.Add(new DupGroup { Files = candidates }); continue; } // edges covered the whole file
                foreach (var full in candidates.GroupBy(f => Hash(f.Path, edgesOnly: false)).Where(g => g.Key != null && g.Count() > 1))
                    groups.Add(new DupGroup { Files = full.ToList() });
            }
        }

        // 3) look-alike photos (resized / re-saved copies) among photos not already exact duplicates
        if (lookAlike)
        {
            var exact = new HashSet<string>(groups.SelectMany(g => g.Files).Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
            var photos = files.Where(f => PhotoExt.Contains(Path.GetExtension(f.Path)) && !exact.Contains(f.Path) && f.Size > 20_000).Take(8000).ToList();
            var hashes = new List<(DupFile f, ulong h)>();
            for (int i = 0; i < photos.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (DHash(photos[i].Path) is { } h) hashes.Add((photos[i], h));
                if (i % 20 == 0) progress.Report(new ScanProgress("Looking at photos", i, photos.Count));
            }
            // ≤ 8 of 64 bits: resized / re-saved copies typically land at 2–6, unrelated photos at 20+.
            groups.AddRange(ClusterSimilar(hashes, maxDistance: 8));
        }

        progress.Report(new ScanProgress("Done", total, total));
        return groups.OrderByDescending(g => g.Reclaimable).ToList();
    }

    /// <summary>Walks a folder tree, never entering protected system folders, hidden/system items or links.</summary>
    public static IEnumerable<FileInfo> SafeFiles(string root, CancellationToken ct)
    {
        var skip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint;
        var stack = new Stack<DirectoryInfo>();
        if (!Safety.IsProtected(root)) stack.Push(new DirectoryInfo(root));
        var shallow = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = skip, RecurseSubdirectories = false };
        while (stack.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var dir = stack.Pop();
            FileInfo[] files;
            DirectoryInfo[] subs;
            try { files = dir.GetFiles("*", shallow); subs = dir.GetDirectories("*", shallow); }
            catch { continue; }
            foreach (var f in files)
                if (!Safety.IsCloudOnly(f.Attributes)) yield return f;
            foreach (var s in subs)
                if (!Safety.IsProtected(s.FullName)) stack.Push(s);
        }
    }

    private static string? Hash(string path, bool edgesOnly)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, FileOptions.SequentialScan);
            if (!edgesOnly) return Convert.ToHexString(SHA256.HashData(fs));
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buf = new byte[Edge];
            int n = fs.ReadAtLeast(buf, (int)Math.Min(fs.Length, Edge), throwOnEndOfStream: false);
            sha.AppendData(buf, 0, n);
            if (fs.Length > Edge)
            {
                fs.Seek(Math.Max(Edge, fs.Length - Edge), SeekOrigin.Begin);
                n = fs.ReadAtLeast(buf, 1, throwOnEndOfStream: false);
                sha.AppendData(buf, 0, n);
            }
            return Convert.ToHexString(sha.GetHashAndReset());
        }
        catch { return null; }
    }

    /// <summary>Difference hash: shrink to 9x8 grey, compare neighbouring pixels. Robust to resizing and recompression.</summary>
    public static ulong? DHash(string path)
    {
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(path);
            bi.DecodePixelWidth = 64;
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bi.EndInit();
            bi.Freeze();
            var scaled = new TransformedBitmap(bi, new ScaleTransform(9.0 / bi.PixelWidth, 8.0 / bi.PixelHeight));
            var grey = new FormatConvertedBitmap(scaled, PixelFormats.Gray8, null, 0);
            if (grey.PixelWidth < 9 || grey.PixelHeight < 8) return null;
            int stride = (grey.PixelWidth + 3) & ~3;
            var px = new byte[stride * grey.PixelHeight];
            grey.CopyPixels(px, stride, 0);
            ulong h = 0;
            for (int y = 0; y < 8; y++)
                for (int x = 0; x < 8; x++)
                    if (px[y * stride + x] > px[y * stride + x + 1]) h |= 1UL << (y * 8 + x);
            return h;
        }
        catch { return null; }
    }

    private static IEnumerable<DupGroup> ClusterSimilar(List<(DupFile f, ulong h)> items, int maxDistance)
    {
        var parent = Enumerable.Range(0, items.Count).ToArray();
        int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        for (int i = 0; i < items.Count; i++)
            for (int j = i + 1; j < items.Count; j++)
                if (BitOperations.PopCount(items[i].h ^ items[j].h) <= maxDistance) parent[Find(i)] = Find(j);
        return Enumerable.Range(0, items.Count).GroupBy(Find).Where(g => g.Count() > 1)
            .Select(g => new DupGroup { LookAlike = true, Files = g.Select(i => items[i].f).ToList() });
    }
}
