using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using Wpf.Ui.Controls;

namespace Sortwise.UI;

public interface IPage { void Refresh(); }

/// <summary>Pages with entrance animations (rings filling, numbers counting up) implement this.</summary>
public interface IAnimatedPage { void OnShown(); }

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Raise(name);
        return true;
    }
}

public sealed record Option<T>(T Value, string Label);

public static class Ui
{
    public static SymbolRegular Icon(string name) => Enum.TryParse<SymbolRegular>(name, out var s) ? s : SymbolRegular.Document24;

    public static string Bytes(long b) => b switch
    {
        < 1024 => $"{b} B",
        < 1024 * 1024 => $"{b / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{b / 1048576.0:0.#} MB",
        _ => $"{b / 1073741824.0:0.##} GB",
    };

    public static string Ago(DateTime t)
    {
        var d = DateTime.Now - t;
        if (d.TotalSeconds < 60) return "just now";
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes} min ago";
        if (d.TotalHours < 24) return $"{(int)d.TotalHours} h ago";
        if (d.TotalDays < 7) return $"{(int)d.TotalDays} d ago";
        return t.ToString("d MMM yyyy");
    }

    /// <summary>~8 seconds saved per file someone would otherwise rename and move by hand.</summary>
    public static string TimeSaved(int files)
    {
        var t = TimeSpan.FromSeconds(files * 8);
        return t.TotalMinutes < 1 ? "0 min" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min" : $"{(int)t.TotalHours} h {t.Minutes} min";
    }

    public static async Task<bool> Confirm(string title, string text, string yes = "OK")
    {
        var box = new Wpf.Ui.Controls.MessageBox { Title = title, Content = text, PrimaryButtonText = yes, CloseButtonText = "Cancel" };
        Name(box, title, text);
        if (App.Shell != null) box.Owner = App.Shell;
        return await box.ShowDialogAsync() == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }

    public static async Task Alert(string title, string text)
    {
        var box = new Wpf.Ui.Controls.MessageBox { Title = title, Content = text, CloseButtonText = "OK" };
        Name(box, title, text);
        if (App.Shell != null) box.Owner = App.Shell;
        await box.ShowDialogAsync();
    }

    /// <summary>Screen readers (and UI tests) announce the dialog by its title, with the message as help text.
    /// The library otherwise names the window after its content and hides Window.Title.</summary>
    private static void Name(Wpf.Ui.Controls.MessageBox box, string title, string text)
    {
        ((System.Windows.Window)box).Title = title;
        System.Windows.Automation.AutomationProperties.SetName(box, title);
        System.Windows.Automation.AutomationProperties.SetHelpText(box, text);
    }

    public static void Toast(string text) => App.Shell?.ShowToast(text);

    /// <summary>After a list gets new items, WPF can keep serving screen readers its old accessibility tree
    /// (new rows and their buttons stay invisible to them). Once layout settles, drop the cached children of the
    /// list and every ancestor so the next query rebuilds them.</summary>
    private static readonly HashSet<System.Windows.DependencyObject> _a11yPending = new();

    /// <summary>Call once at startup: every time a list row appears anywhere, its list is refreshed (batched per layout pass).</summary>
    public static void HookA11y() =>
        System.Windows.EventManager.RegisterClassHandler(typeof(System.Windows.FrameworkElement), System.Windows.FrameworkElement.LoadedEvent,
            new System.Windows.RoutedEventHandler((s, _) =>
            {
                if (s is System.Windows.DependencyObject d && System.Windows.Controls.ItemsControl.ItemsControlFromItemContainer(d) is { } list)
                    QueueA11y(list);
            }));

    private static void QueueA11y(System.Windows.Controls.ItemsControl list)
    {
        if (!_a11yPending.Add(list) || _a11yPending.Count > 1) return;
        list.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            foreach (var el in _a11yPending.ToList()) ResetUp(el);
            _a11yPending.Clear();
        });
    }

    private static void ResetUp(System.Windows.DependencyObject? d)
    {
        while (d != null)
        {
            if (d is System.Windows.UIElement u && System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(u) is { } p)
                p.ResetChildrenCache();
            d = d is System.Windows.Media.Visual ? System.Windows.Media.VisualTreeHelper.GetParent(d) : null;
        }
    }

    public static void Open(string pathOrUrl)
    {
        try { Process.Start(new ProcessStartInfo(pathOrUrl) { UseShellExecute = true }); } catch { }
    }

    /// <summary>Opens Explorer with the file selected (or the folder if the file is gone).</summary>
    public static void Reveal(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Path.GetDirectoryName(path) is { } dir && Directory.Exists(dir)) Open(dir);
        }
        catch { }
    }

    public static string? PickFolder(string? initial = null)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Choose a folder" };
        if (initial != null && Directory.Exists(initial)) dlg.InitialDirectory = initial;
        return dlg.ShowDialog(App.Shell) == true ? dlg.FolderName : null;
    }
}
