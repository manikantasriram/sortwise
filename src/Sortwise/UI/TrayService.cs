using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Sortwise.Core;

namespace Sortwise.UI;

/// <summary>System tray icon, its menu, and batched "files sorted" notifications.</summary>
public sealed class TrayService : IDisposable
{
    private TaskbarIcon? _icon;
    private readonly DispatcherTimer _flush = new() { Interval = TimeSpan.FromSeconds(3) };
    private int _batch;
    private string _lastName = "", _lastWhere = "";

    public void Create()
    {
        _icon = new TaskbarIcon
        {
            ToolTipText = "Sortwise",
            IconSource = new BitmapImage(new Uri("pack://application:,,,/Assets/app.ico")),
            NoLeftClickDelay = true,
        };
        _icon.TrayLeftMouseUp += (_, _) => App.ShowMain();
        RefreshMenu();
        _icon.ForceCreate(enablesEfficiencyMode: false);
        _flush.Tick += (_, _) => Flush();
    }

    public void RefreshMenu()
    {
        if (_icon == null) return;
        var paused = App.Settings.Current.Paused;
        var menu = new ContextMenu();
        menu.Items.Add(Item("Open Sortwise", () => App.ShowMain()));
        menu.Items.Add(Item($"Drop Shelf  ({HotKeys.ShelfLabel})", () => { if (App.License.State.IsPro) ShelfWindow.Toggle(); else App.ShowMain("shelf"); }));
        menu.Items.Add(Item(paused ? "Resume sorting" : "Pause sorting", TogglePause));
        // Only checks for new files — organizing files that were already there always goes through a preview.
        menu.Items.Add(Item("Check folders now", async () =>
        {
            await App.Organizer.ScanAllAsync();
            Notify("Sortwise", "Checked your folders for new files.");
        }));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Quit Sortwise", App.Quit));
        _icon.ContextMenu = menu;
        _icon.ToolTipText = paused ? "Sortwise — paused" : $"Sortwise — watching {App.Organizer?.WatchedCount ?? 0} folder(s)";
    }

    private static MenuItem Item(string header, Action onClick)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => onClick();
        return mi;
    }

    public static void TogglePause()
    {
        App.Settings.Current.Paused = !App.Settings.Current.Paused;
        App.Settings.Save();
        App.Organizer.Reload();
        App.Tray.RefreshMenu();
    }

    /// <summary>Called from the organizer thread for every processed file.</summary>
    public void OnProcessed(ActivityEntry e) => Application.Current.Dispatcher.BeginInvoke(() =>
    {
        _batch++;
        _lastName = e.FinalPath.Length > 0 ? Path.GetFileName(e.FinalPath) : Path.GetFileName(e.OriginalPath);
        _lastWhere = e.FinalPath.Length > 0 ? OrganizerService.Relative(e.Folder, Path.GetDirectoryName(e.FinalPath)!) : "Recycle Bin";
        _flush.Stop();
        _flush.Start();
    });

    private void Flush()
    {
        _flush.Stop();
        if (_batch == 0) return;
        if (App.Settings.Current.Notifications && App.Shell?.IsActive != true)
        {
            if (_batch == 1) Notify("Sorted 1 file", $"{_lastName} → {_lastWhere}");
            else Notify($"Sorted {_batch} files", $"Latest: {_lastName}");
        }
        _batch = 0;
    }

    public void Notify(string title, string message)
    {
        try { _icon?.ShowNotification(title, message, NotificationIcon.None); } catch { }
    }

    public void Dispose() { _flush.Stop(); _icon?.Dispose(); _icon = null; }
}
