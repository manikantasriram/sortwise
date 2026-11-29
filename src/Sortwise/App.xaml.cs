using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Sortwise.Core;
using Sortwise.Licensing;
using Sortwise.UI;
using Sortwise.UI.Dialogs;
using Wpf.Ui.Appearance;

namespace Sortwise;

public partial class App : Application
{
    public static SettingsStore Settings { get; } = new();
    public static ActivityLog Log { get; } = new();
    public static LicenseManager License { get; private set; } = null!;
    public static OrganizerService Organizer { get; private set; } = null!;
    public static TrayService Tray { get; private set; } = null!;
    public static MainWindow? Shell { get; private set; }

    private DispatcherTimer? _hourly;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        UI.Ui.HookA11y();
        DispatcherUnhandledException += (_, a) => { AppPaths.LogError("ui", a.Exception); a.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => { if (a.ExceptionObject is Exception ex) AppPaths.LogError("fatal", ex); };
        TaskScheduler.UnobservedTaskException += (_, a) => { AppPaths.LogError("task", a.Exception); a.SetObserved(); };

        Settings.Load();
        Log.Load();
        License = new LicenseManager(Settings);
        License.Load();

        bool firstRun = !Settings.Current.FirstRunDone;
        if (firstRun) SetUpFirstRun();

        ApplyTheme(Settings.Current.Theme);

        Organizer = new OrganizerService(Settings, Log, () => License.State.CanOrganize);
        Tray = new TrayService();
        Tray.Create();
        Organizer.Processed += Tray.OnProcessed;
        License.Changed += () => Dispatcher.BeginInvoke(() => { Organizer.Reload(); Tray.RefreshMenu(); });
        Organizer.Reload();

        if (AppPaths.HomeOverride == null) // isolated test copies never touch system-wide registrations
        {
            if (!Packaging.IsStore) // the Store package can't (and mustn't) write these; Windows' Startup apps handles startup there
            {
                StartupManager.Apply(Settings.Current.LaunchAtStartup);
                ShellIntegration.Apply(Settings.Current.ExplorerMenu);
            }
            HotKeys.Register();
        }
        _ = License.RevalidateIfDueAsync();

        _hourly = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        _hourly.Tick += async (_, _) => { License.Tick(); await License.RevalidateIfDueAsync(); await MaintenanceTickAsync(); Settings.Save(); };
        _hourly.Start();
        // First check a couple of minutes after start-up, so it never slows down sign-in.
        var first = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        first.Tick += async (_, _) => { first.Stop(); await MaintenanceTickAsync(); };
        first.Start();

        var actionArgs = e.Args.Where(a => a != "--background").ToArray();
        if (actionArgs.Length > 0) Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => HandleArgs(actionArgs));
        else if (firstRun || !e.Args.Contains("--background")) ShowMain();
        if (firstRun)
        {
            // Welcome: offer to make Sortwise the default for all personal folders (all ticked by default).
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                int n = SystemFoldersWindow.Show(firstRun: true);
                if (n > 0) Ui.Toast($"Sortwise is now keeping {n} folder{(n == 1 ? "" : "s")} tidy");
            });
        }
    }

    /// <summary>Low-disk warning and the weekly quiet clean-up (Pro).</summary>
    private static async Task MaintenanceTickAsync()
    {
        try
        {
            var s = Settings.Current;
            var now = DateTime.UtcNow;
            var (free, total, drive) = Core.Tools.Maintenance.SystemDrive();
            if (s.LowDiskAlert && Core.Tools.Maintenance.ShouldWarnLowDisk(free, total, s.LastLowDiskAlertUtc, now))
            {
                s.LastLowDiskAlertUtc = now;
                Tray.Notify($"Your {drive} drive is almost full", $"Only {Ui.Bytes(free)} left. Open Sortwise → Storage Cleaner to free up space.");
            }
            if (License.State.IsPro && Core.Tools.Maintenance.AutoCleanDue(s.AutoClean, s.LastAutoCleanUtc, now))
            {
                s.LastAutoCleanUtc = now;
                long freed = await Core.Tools.Maintenance.RunAutoCleanAsync();
                if (freed > 0 && s.Notifications) Tray.Notify("Weekly clean-up done", $"Freed {Ui.Bytes(freed)} of old temp files and installers.");
            }
            Settings.Save();
        }
        catch (Exception ex) { AppPaths.LogError("maintenance", ex); }
    }

    private static void SetUpFirstRun()
    {
        Settings.Current.FirstRunDone = true;
        Settings.Save();
    }

    public static void ApplyTheme(string theme)
    {
        switch (theme)
        {
            case "Light": ApplicationThemeManager.Apply(ApplicationTheme.Light); break;
            case "Dark": ApplicationThemeManager.Apply(ApplicationTheme.Dark); break;
            default: ApplicationThemeManager.ApplySystemTheme(); break;
        }
    }

    // ---------- command line / Explorer right-click ----------

    // Explorer starts one process per selected file; collect them for a moment so 30 files open as one batch.
    private static readonly Dictionary<string, List<string>> Pending = new();
    private static DispatcherTimer? _batchTimer;

    public static void HandleArgs(string[] args)
    {
        if (args.Length == 0 || args[0] == "--show") { ShowMain(); return; }
        for (int i = 0; i + 1 < args.Length; i += 2)
        {
            var verb = args[i];
            var path = args[i + 1].Trim().Trim('"');
            if (verb == "--organize") { OrganizeFolder(path); continue; }
            if (verb == "--duplicates") { ShowMain("duplicates"); (Shell?.CurrentPage as UI.Pages.DuplicatesPage)?.StartScan(path); continue; }
            if (!Pending.TryGetValue(verb, out var list)) Pending[verb] = list = new();
            list.Add(path);
        }
        if (Pending.Count == 0) return;
        _batchTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Normal, (_, _) => FlushPending(), Current.Dispatcher);
        _batchTimer.Stop();
        _batchTimer.Start();
    }

    private static void FlushPending()
    {
        _batchTimer?.Stop();
        foreach (var (verb, files) in Pending)
        {
            switch (verb)
            {
                case "--images": ShowMain("images"); (Shell?.CurrentPage as UI.Pages.ImagesPage)?.AddFiles(files); break;
                case "--rename": ShowMain("rename"); (Shell?.CurrentPage as UI.Pages.RenamerPage)?.AddFiles(files); break;
                case "--pdf": ShowMain("pdf"); (Shell?.CurrentPage as UI.Pages.PdfPage)?.AddFiles(files); break;
                case "--shelf":
                    if (License.State.IsPro) ShelfWindow.Open().AddFiles(files);
                    else ShowMain("shelf");
                    break;
            }
        }
        Pending.Clear();
    }

    private static async void OrganizeFolder(string path)
    {
        if (!Directory.Exists(path)) return;
        ShowMain();
        if (Safety.WhyNotWatchable(path) is { } why) { await Ui.Alert("Sortwise stays out of this folder", why); return; }
        var folder = Settings.Current.Folders.FirstOrDefault(f => string.Equals(f.Path.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                     ?? new WatchedFolder { Path = path, Rules = { Presets.SmartSort() } }; // one-off tidy with the smart rule
        await PreviewWindow.RunAsync(folder);
    }

    public static void ShowMain(string? page = null)
    {
        if (Shell == null)
        {
            Shell = new MainWindow();
            Shell.Closed += (_, _) => Shell = null;
        }
        Shell.Show();
        if (Shell.WindowState == WindowState.Minimized) Shell.WindowState = WindowState.Normal;
        Shell.Activate();
        if (page != null) Shell.Navigate(page);
    }

    public static void Quit()
    {
        try { Settings.Save(); } catch { }
        HotKeys.Unregister();
        ShelfWindow.CloseIfOpen();
        Tray.Dispose();
        Organizer.Dispose();
        Current.Shutdown();
    }
}

public static class KnownFolders
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out string path);

    public static string Downloads
    {
        get
        {
            try { if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0) return p; }
            catch { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        }
    }
}
