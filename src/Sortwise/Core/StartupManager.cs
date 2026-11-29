using Microsoft.Win32;

namespace Sortwise.Core;

/// <summary>Start with Windows via the per-user Run key (no admin rights needed).</summary>
public static class StartupManager
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Sortwise";

    public static void Apply(bool enabled)
    {
        if (AppPaths.HomeOverride != null) return; // isolated test copies never touch the real startup entry
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled && Environment.ProcessPath is { } exe) key.SetValue(Name, $"\"{exe}\" --background");
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
        catch (Exception ex) { AppPaths.LogError("startup registration", ex); }
    }
}
