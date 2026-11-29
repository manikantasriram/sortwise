using System.IO;

namespace Sortwise.Core;

/// <summary>Guard rails: places Sortwise must never organize or delete from, and files it must not read.</summary>
public static class Safety
{
    private static readonly string[] ProtectedRoots = BuildProtected();

    private static string[] BuildProtected()
    {
        var sysRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        var list = new List<string>
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), // ProgramData
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),       // AppData\Roaming
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),  // AppData\Local
            Path.Combine(sysRoot, "$Recycle.Bin"),
            Path.Combine(sysRoot, "System Volume Information"),
            Path.Combine(sysRoot, "Recovery"),
        };
        return list.Where(p => p.Length > 3).Select(p => p.TrimEnd('\\') + "\\").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>True for Windows, Program Files, ProgramData, AppData and other system locations (or anything inside them).</summary>
    public static bool IsProtected(string path)
    {
        try
        {
            var full = Path.GetFullPath(path).TrimEnd('\\') + "\\";
            return ProtectedRoots.Any(r => full.StartsWith(r, StringComparison.OrdinalIgnoreCase));
        }
        catch { return true; }
    }

    /// <summary>The Windows drive's root (C:\) can't be watched: too many system files live there.</summary>
    public static bool IsSystemDriveRoot(string path) =>
        string.Equals(Path.GetFullPath(path).TrimEnd('\\'), (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Why a folder can't be watched, or null if it's fine.</summary>
    public static string? WhyNotWatchable(string path)
    {
        if (IsSystemDriveRoot(path)) return "The whole Windows drive can't be watched — pick a folder inside it, like Downloads or Desktop.";
        if (IsProtected(path)) return "That's a Windows or app folder. Sortwise stays out of these so nothing breaks.";
        return null;
    }

    /// <summary>
    /// The Recycle Bin only exists on local fixed drives. On network shares and USB sticks "recycling" deletes
    /// for good, so Sortwise refuses to delete there.
    /// </summary>
    public static bool HasRecycleBin(string path)
    {
        try
        {
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            if (string.IsNullOrEmpty(root)) return false;
            return new DriveInfo(root).DriveType == DriveType.Fixed;
        }
        catch { return false; }
    }

    // OneDrive "cloud-only" files: reading their content downloads them.
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
    public const FileAttributes CloudOnlyMask = FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess;

    public static bool IsCloudOnly(FileAttributes a) => (a & CloudOnlyMask) != 0;

    public static bool IsCloudOnly(string path)
    {
        try { return IsCloudOnly(File.GetAttributes(path)); } catch { return false; }
    }
}
