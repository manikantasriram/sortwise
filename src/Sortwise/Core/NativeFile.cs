using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Sortwise.Core;

public static class NativeFile
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT op);

    private const uint FO_DELETE = 3;
    private const ushort FOF_SILENT = 0x4, FOF_NOCONFIRMATION = 0x10, FOF_ALLOWUNDO = 0x40, FOF_NOERRORUI = 0x400;

    /// <summary>Sends a file or folder to the Recycle Bin (never deletes permanently).</summary>
    public static void Recycle(string path)
    {
        if (!Safety.HasRecycleBin(path))
            throw new IOException($"{Path.GetFileName(path)} is on a network or removable drive, which has no Recycle Bin — Sortwise won't delete it there.");
        var op = new SHFILEOPSTRUCT
        {
            wFunc = FO_DELETE,
            pFrom = path + '\0', // marshaller adds the second terminating null
            fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
        };
        int rc = SHFileOperation(ref op);
        if (rc != 0 || op.fAnyOperationsAborted) throw new IOException($"Could not move {Path.GetFileName(path)} to the Recycle Bin (code {rc}).");
    }

    /// <summary>Sends many files to the Recycle Bin in one shell call (fast for thousands of files).</summary>
    public static void RecycleMany(IReadOnlyCollection<string> paths)
    {
        if (paths.Count == 0) return;
        if (paths.FirstOrDefault(p => !Safety.HasRecycleBin(p)) is { } bad)
            throw new IOException($"{Path.GetFileName(bad)} is on a network or removable drive, which has no Recycle Bin — nothing was deleted.");
        foreach (var chunk in paths.Chunk(500))
        {
            var op = new SHFILEOPSTRUCT
            {
                wFunc = FO_DELETE,
                pFrom = string.Join('\0', chunk) + '\0',
                fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
            };
            int rc = SHFileOperation(ref op);
            if (rc != 0) throw new IOException($"Some files could not be moved to the Recycle Bin (code {rc}).");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHQueryRecycleBin(string? root, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);

    public static (long size, long items) RecycleBinInfo()
    {
        var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
        return SHQueryRecycleBin(null, ref info) == 0 ? (info.i64Size, info.i64NumItems) : (0, 0);
    }

    /// <summary>Permanently empties the Recycle Bin on all drives (no confirmation dialog, no sound).</summary>
    public static void EmptyRecycleBin() => SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4);

    /// <summary>"report.pdf" -> "report-2.pdf" if taken.</summary>
    public static string FreePath(string dir, string fileName)
    {
        var target = Path.Combine(dir, fileName);
        if (!File.Exists(target) && !Directory.Exists(target)) return target;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        for (int i = 2; ; i++)
        {
            target = Path.Combine(dir, $"{stem}-{i}{ext}");
            if (!File.Exists(target) && !Directory.Exists(target)) return target;
        }
    }

    public static bool SameContent(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a); var fb = new FileInfo(b);
            if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
            using var sa = fa.OpenRead(); using var sb = fb.OpenRead();
            return SHA256.HashData(sa).AsSpan().SequenceEqual(SHA256.HashData(sb));
        }
        catch { return false; }
    }

    /// <summary>True once a download has finished: not written to recently and not locked by another program.</summary>
    public static bool IsReady(FileInfo f, int settleSeconds)
    {
        f.Refresh();
        if (!f.Exists) return false;
        if (DateTime.Now - f.LastWriteTime < TimeSpan.FromSeconds(settleSeconds)) return false;
        try { using var s = f.Open(FileMode.Open, FileAccess.Read, FileShare.None); return true; }
        catch { return false; }
    }
}
