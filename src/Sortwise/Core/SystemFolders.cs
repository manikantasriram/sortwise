using System.IO;
using System.Runtime.InteropServices;

namespace Sortwise.Core;

/// <summary>
/// The user's personal Windows folders, each with a rule that suits it. Used by "Organize my whole PC".
/// Only loose files at the top of each folder are touched; existing sub-folders are never entered.
/// </summary>
public static class SystemFolders
{
    public sealed record Entry(string Name, string Path, string Icon, string Description, Func<Rule> CreateRule);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out string path);

    private static string Known(Guid id, Environment.SpecialFolder fallback, string fallbackSub = "")
    {
        try { if (SHGetKnownFolderPath(id, 0, IntPtr.Zero, out var p) == 0 && Directory.Exists(p)) return p; } catch { }
        var f = Environment.GetFolderPath(fallback);
        return fallbackSub.Length > 0 ? System.IO.Path.Combine(f, fallbackSub) : f;
    }

    // Known-folder ids follow OneDrive / folder redirection automatically.
    public static string Downloads => Known(new("374DE290-123F-4565-9164-39C4925E467B"), Environment.SpecialFolder.UserProfile, "Downloads");
    public static string Desktop => Known(new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641"), Environment.SpecialFolder.DesktopDirectory);
    public static string Documents => Known(new("FDD39AD0-238F-46AF-ADB4-6C85480369C7"), Environment.SpecialFolder.MyDocuments);
    public static string Pictures => Known(new("33E28130-4E1E-4676-835A-98395C3BC3BB"), Environment.SpecialFolder.MyPictures);
    public static string Videos => Known(new("18989B1D-99B5-455B-841C-AB7C74E4DDFC"), Environment.SpecialFolder.MyVideos);
    public static string Music => Known(new("4BD8D571-6D19-48D3-BE97-422220080E43"), Environment.SpecialFolder.MyMusic);

    private static Condition NotShortcut() => new() { Field = ConditionField.Extension, Op = ConditionOp.IsNot, Value = "lnk, url, ini, appref-ms" };

    public static IReadOnlyList<Entry> All() => new List<Entry>
    {
        new("Downloads", Downloads, "ArrowDownload24",
            "Readable names, then into photos, pdfs, installers and more", Presets.SmartSort),
        new("Desktop", Desktop, "Desktop24",
            "Loose files into Desktop\\Sorted\\<type>. Shortcuts stay put", () => new Rule
            {
                Name = "Tidy the Desktop",
                Conditions = { NotShortcut() },
                Actions = { new() { Type = ActionType.MoveTo, Value = @"Sorted\{kind}" } },
            }),
        new("Documents", Documents, "Document24",
            "Loose files into Documents\\<type>. Your own folders are never touched", () => new Rule
            {
                Name = "Sort loose documents by type",
                Conditions = { NotShortcut() },
                Actions = { new() { Type = ActionType.MoveTo, Value = "{kind}" } },
            }),
        new("Pictures", Pictures, "Image24",
            "Photos into Pictures\\2026\\11 by the date they were taken", () => new Rule
            {
                Name = "Photos by date taken",
                Conditions = { new() { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "Photos" } },
                Actions = { new() { Type = ActionType.MoveTo, Value = @"{taken:yyyy}\{taken:MM}" } },
            }),
        new("Videos", Videos, "Video24",
            "Videos into Videos\\2026 by year", () => new Rule
            {
                Name = "Videos by year",
                Conditions = { new() { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "Videos" } },
                Actions = { new() { Type = ActionType.MoveTo, Value = "{year}" } },
            }),
        new("Music", Music, "MusicNote224",
            "Songs into Music\\<Artist>\\<Album> using their tags", () => new Rule
            {
                Name = "Music by artist and album",
                Conditions = { new() { Field = ConditionField.Kind, Op = ConditionOp.Is, Value = "Audio" } },
                Actions = { new() { Type = ActionType.MoveTo, Value = @"{artist}\{album}" } },
            }),
    }.Where(e => Directory.Exists(e.Path)).ToList();

    public static bool IsWatched(AppSettings s, string path) =>
        s.Folders.Any(f => string.Equals(f.Path.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds the chosen folders (skipping ones already watched). Returns how many were added.</summary>
    public static int Apply(AppSettings s, IEnumerable<Entry> chosen)
    {
        int added = 0;
        foreach (var e in chosen)
        {
            if (IsWatched(s, e.Path)) continue;
            s.Folders.Add(new WatchedFolder { Path = e.Path, Mode = s.DefaultMode, Rules = { e.CreateRule() } });
            added++;
        }
        return added;
    }
}
