using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sortwise.Core;

namespace Sortwise.UI;

public sealed record ShelfItem(string Path, string Name, string Detail, ImageSource? Icon);

/// <summary>Floating, always-on-top shelf: drop files in from anywhere, drag them out together or move/copy them in one go.</summary>
public partial class ShelfWindow
{
    private static ShelfWindow? _instance;
    private static bool _quitting;
    private readonly ObservableCollection<ShelfItem> _items = new();
    private Point _dragStart;

    private ShelfWindow()
    {
        InitializeComponent();
        Items.ItemsSource = _items;
        _items.CollectionChanged += (_, _) => UpdateState();
        Closing += (_, e) => { if (!_quitting) { e.Cancel = true; Hide(); } }; // keep items while hidden
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - 24;
            Top = area.Bottom - Height - 24;
        };
        UpdateState();
    }

    public static ShelfWindow Open()
    {
        _instance ??= new ShelfWindow();
        _instance.Show();
        _instance.Activate();
        return _instance;
    }

    public static void Toggle()
    {
        if (_instance is { IsVisible: true }) _instance.Hide();
        else Open();
    }

    public static void CloseIfOpen()
    {
        _quitting = true;
        _instance?.Close();
    }

    private void UpdateState()
    {
        EmptyHint.Visibility = _items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Items.Visibility = _items.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        long total = _items.Sum(i => File.Exists(i.Path) ? new FileInfo(i.Path).Length : 0);
        Summary.Text = _items.Count == 0 ? $"Tip: {HotKeys.ShelfLabel} shows or hides the shelf" : $"{_items.Count} item{(_items.Count == 1 ? "" : "s")} · {Ui.Bytes(total)} · drag out to drop anywhere";
        Bar.Title = _items.Count == 0 ? "Drop Shelf" : $"Drop Shelf ({_items.Count})";
        Title = Bar.Title; // window title too (taskbar tooltip, screen readers)
    }

    public void AddFiles(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (!(File.Exists(p) || Directory.Exists(p)) || _items.Any(i => string.Equals(i.Path, p, StringComparison.OrdinalIgnoreCase))) continue;
            var isDir = Directory.Exists(p);
            var detail = isDir ? "Folder · " + System.IO.Path.GetDirectoryName(p) : $"{Ui.Bytes(new FileInfo(p).Length)} · {System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(p))}";
            _items.Add(new ShelfItem(p, System.IO.Path.GetFileName(p.TrimEnd('\\')), detail, ShellIcon(p)));
        }
    }

    // ---------- drag in ----------

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        DropZone.BorderBrush = (Brush)FindResource("AccentFillColorDefaultBrush");
        e.Handled = true;
    }

    private void Window_DragLeave(object sender, DragEventArgs e) => DropZone.BorderBrush = (Brush)FindResource("ControlStrokeColorDefaultBrush");

    private void Window_Drop(object sender, DragEventArgs e)
    {
        Window_DragLeave(sender, e);
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files);
    }

    // ---------- drag out ----------

    private void Items_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e) => _dragStart = e.GetPosition(null);

    private void Items_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _items.Count == 0) return;
        var d = e.GetPosition(null) - _dragStart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(d.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        var chosen = Items.SelectedItems.Count > 0 ? Items.SelectedItems.Cast<ShelfItem>().ToList() : _items.ToList();
        var data = new DataObject(DataFormats.FileDrop, chosen.Select(i => i.Path).ToArray());
        DragDrop.DoDragDrop(Items, data, DragDropEffects.Copy | DragDropEffects.Move);
        foreach (var i in chosen.Where(i => !File.Exists(i.Path) && !Directory.Exists(i.Path)).ToList()) _items.Remove(i); // moved away
    }

    // ---------- buttons ----------

    private void Transfer(bool move)
    {
        if (_items.Count == 0) return;
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = move ? "Move files to…" : "Copy files to…" };
        if (dlg.ShowDialog(this) != true) return;
        int n = 0;
        foreach (var item in _items.ToList())
        {
            try
            {
                var target = NativeFile.FreePath(dlg.FolderName, System.IO.Path.GetFileName(item.Path.TrimEnd('\\')));
                if (Directory.Exists(item.Path))
                {
                    if (!move) continue; // folders: move only
                    Directory.Move(item.Path, target);
                }
                else if (move) File.Move(item.Path, target);
                else File.Copy(item.Path, target);
                if (File.Exists(target))
                    App.Log.Add(new ActivityEntry
                    {
                        Folder = System.IO.Path.GetDirectoryName(item.Path)!, RuleName = "Drop Shelf", OriginalPath = item.Path, FinalPath = target,
                        Kind = FileKinds.Of(System.IO.Path.GetExtension(item.Path)), Size = new FileInfo(target).Length,
                        Ops = { new FileOp(move ? OpKind.Move : OpKind.Copy, item.Path, target) },
                    });
                if (move) _items.Remove(item);
                n++;
            }
            catch (Exception ex) { AppPaths.LogError("shelf", ex); }
        }
        Summary.Text = $"{(move ? "Moved" : "Copied")} {n} item{(n == 1 ? "" : "s")} to {System.IO.Path.GetFileName(dlg.FolderName)}";
    }

    private void MoveTo_Click(object sender, RoutedEventArgs e) => Transfer(move: true);
    private void CopyTo_Click(object sender, RoutedEventArgs e) => Transfer(move: false);
    private void Clear_Click(object sender, RoutedEventArgs e) => _items.Clear();

    // ---------- Windows file icons ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon; public int iIcon; public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO info, uint size, uint flags);

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);

    public static ImageSource? ShellIcon(string path)
    {
        var info = new SHFILEINFO();
        try
        {
            if (SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x100 /*ICON*/ | 0x1 /*SMALL*/) == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
            var src = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            src.Freeze();
            return src;
        }
        catch { return null; }
        finally { if (info.hIcon != IntPtr.Zero) DestroyIcon(info.hIcon); }
    }
}
