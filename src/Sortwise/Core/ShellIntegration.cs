using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Sortwise.Core;

/// <summary>
/// Adds Sortwise to the Explorer right-click menu (per user, no admin). On Windows 11 these appear under
/// "Show more options" — the modern menu only accepts packaged (MSIX) apps.
/// </summary>
public static class ShellIntegration
{
    private sealed record Verb(string Key, string Label, string Args);

    private static readonly Verb[] Verbs =
    {
        new(@"Directory\shell\Sortwise.Organize", "Tidy with Sortwise", "--organize \"%1\""),
        new(@"Directory\Background\shell\Sortwise.Organize", "Tidy this folder with Sortwise", "--organize \"%V\""),
        new(@"Directory\shell\Sortwise.Duplicates", "Find duplicates with Sortwise", "--duplicates \"%1\""),
        new(@"SystemFileAssociations\image\shell\Sortwise.Images", "Convert or resize with Sortwise", "--images \"%1\""),
        new(@"SystemFileAssociations\.pdf\shell\Sortwise.Pdf", "Combine into PDF with Sortwise", "--pdf \"%1\""),
        new(@"SystemFileAssociations\image\shell\Sortwise.Pdf", "Combine into PDF with Sortwise", "--pdf \"%1\""),
        new(@"*\shell\Sortwise.Rename", "Bulk rename with Sortwise", "--rename \"%1\""),
        new(@"*\shell\Sortwise.Shelf", "Add to Sortwise Drop Shelf", "--shelf \"%1\""),
    };

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    public static void Apply(bool enabled)
    {
        if (AppPaths.HomeOverride != null) return; // isolated test copies never touch the real Explorer menu
        try
        {
            var exe = Environment.ProcessPath ?? "";
            using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
            foreach (var v in Verbs)
            {
                if (!enabled || exe.Length == 0) { classes.DeleteSubKeyTree(v.Key, throwOnMissingSubKey: false); continue; }
                using var k = classes.CreateSubKey(v.Key);
                k.SetValue("", v.Label);
                k.SetValue("Icon", $"\"{exe}\",0");
                k.SetValue("MultiSelectModel", "Player"); // allow selecting many files at once
                using var cmd = k.CreateSubKey("command");
                cmd.SetValue("", $"\"{exe}\" {v.Args}");
            }
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED
        }
        catch (Exception ex) { AppPaths.LogError("explorer menu", ex); }
    }
}
