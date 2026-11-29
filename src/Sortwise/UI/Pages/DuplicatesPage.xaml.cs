using System.IO;
using System.Windows;
using System.Windows.Controls;
using Sortwise.Core;
using Sortwise.Core.Tools;

namespace Sortwise.UI.Pages;

public sealed class DupFileVM : Observable
{
    private bool _checked;
    public DupFileVM(DupFile f, Action changed) { F = f; _changed = changed; }
    private readonly Action _changed;
    public DupFile F { get; }
    public string Name => Path.GetFileName(F.Path);
    public string Folder => Path.GetDirectoryName(F.Path) ?? "";
    public string Info => $"{Ui.Bytes(F.Size)} · {F.Modified:d MMM yyyy}";
    public bool IsChecked { get => _checked; set { if (Set(ref _checked, value)) _changed(); } }
    public void SetQuiet(bool v) { _checked = v; Raise(nameof(IsChecked)); }
}

public sealed class DupGroupVM
{
    public List<DupFileVM> Files { get; init; } = new();
    public string Badge { get; init; } = "";
    public string Header { get; init; } = "";
}

public partial class DuplicatesPage : IPage
{
    private CancellationTokenSource? _cts;
    private List<DupGroupVM> _groups = new();

    public DuplicatesPage() => InitializeComponent();

    public void Refresh() { }

    public void StartScan(string folder)
    {
        FolderBox.Text = folder;
        Scan_Click(this, new RoutedEventArgs());
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (Ui.PickFolder(FolderBox.Text) is { } p) FolderBox.Text = p;
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (!Directory.Exists(FolderBox.Text))
        {
            if (Ui.PickFolder() is not { } p) return;
            FolderBox.Text = p;
        }
        if (Safety.IsProtected(FolderBox.Text))
        {
            await Ui.Alert("Pick a different folder", "That's a Windows or app folder. Removing “duplicates” there could break programs, so Sortwise won't scan it.");
            return;
        }
        _cts = new CancellationTokenSource();
        ScanButton.Visibility = Visibility.Collapsed;
        CancelButton.Visibility = Visibility.Visible;
        ProgressPanel.Visibility = Visibility.Visible;
        SummaryCard.Visibility = EmptyText.Visibility = Visibility.Collapsed;
        Groups.ItemsSource = null;
        Progress.IsIndeterminate = true;
        var progress = new Progress<ScanProgress>(p =>
        {
            Progress.IsIndeterminate = p.Total == 0;
            if (p.Total > 0) { Progress.Maximum = p.Total; Progress.Value = p.Done; }
            ProgressText.Text = p.Total == 0 ? $"{p.Stage}… {p.Done:N0} found" : $"{p.Stage}… {p.Done:N0} of {p.Total:N0}";
        });
        try
        {
            long min = long.Parse((string)((ComboBoxItem)MinSizeBox.SelectedItem).Tag);
            var groups = await DuplicateScanner.ScanAsync(FolderBox.Text, LookAlikeSwitch.IsChecked == true, min, progress, _cts.Token);
            Show(groups);
        }
        catch (OperationCanceledException) { EmptyText.Text = "Scan stopped."; EmptyText.Visibility = Visibility.Visible; }
        catch (Exception ex) { await Ui.Alert("Scan failed", ex.Message); }
        finally
        {
            ScanButton.Visibility = Visibility.Visible;
            CancelButton.Visibility = Visibility.Collapsed;
            ProgressPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void Show(List<DupGroup> groups)
    {
        _groups = groups.Select(g => new DupGroupVM
        {
            Badge = g.LookAlike ? "LOOK-ALIKE PHOTOS" : "EXACT COPIES",
            Header = g.LookAlike ? $"{g.Files.Count} similar photos" : $"{g.Files.Count} copies · {Ui.Bytes(g.Files[0].Size)} each",
            Files = g.Files.Select(f => new DupFileVM(f, UpdateSummary)).ToList(),
        }).ToList();
        Groups.ItemsSource = _groups;
        if (_groups.Count == 0)
        {
            EmptyText.Text = "No duplicates found — this folder is already clean.";
            EmptyText.Visibility = Visibility.Visible;
            return;
        }
        ApplyKeepRule();
        SummaryCard.Visibility = Visibility.Visible;
    }

    private void KeepBox_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (_groups.Count > 0) ApplyKeepRule(); }

    /// <summary>Ticks every copy except the one to keep. Look-alike photos keep the largest (best quality) copy.</summary>
    private void ApplyKeepRule()
    {
        foreach (var g in _groups)
        {
            DupFileVM? keep = KeepBox.SelectedIndex switch
            {
                3 => null,
                _ when g.Badge.StartsWith("LOOK") => g.Files.MaxBy(f => f.F.Size),
                1 => g.Files.MinBy(f => f.F.Modified),
                2 => g.Files.MinBy(f => f.F.Path.Length),
                _ => g.Files.MaxBy(f => f.F.Modified),
            };
            foreach (var f in g.Files) f.SetQuiet(KeepBox.SelectedIndex != 3 && f != keep);
        }
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var all = _groups.SelectMany(g => g.Files).ToList();
        var chosen = all.Where(f => f.IsChecked).ToList();
        long total = _groups.Sum(g => g.Files.Sum(f => f.F.Size) - g.Files.Max(f => f.F.Size));
        SummaryTitle.Text = $"{all.Count - _groups.Count:N0} extra copies in {_groups.Count:N0} groups · up to {Ui.Bytes(total)} to free";
        SummaryText.Text = chosen.Count == 0 ? "Tick the copies you want to remove." : $"{chosen.Count:N0} selected · {Ui.Bytes(chosen.Sum(f => f.F.Size))}";
        RecycleButton.Content = $"Remove {chosen.Count:N0}";
        RecycleButton.IsEnabled = chosen.Count > 0;
    }

    private async void Recycle_Click(object sender, RoutedEventArgs e)
    {
        // Never remove every copy in a group.
        if (_groups.Any(g => g.Files.All(f => f.IsChecked)))
        {
            await Ui.Alert("Keep at least one copy", "In some groups every copy is ticked. Untick the one you want to keep.");
            return;
        }
        var chosen = _groups.SelectMany(g => g.Files).Where(f => f.IsChecked).ToList();
        long bytes = chosen.Sum(f => f.F.Size);
        if (!await Ui.Confirm("Remove duplicates?", $"{chosen.Count:N0} files ({Ui.Bytes(bytes)}) will go to the Recycle Bin. You can restore them from there.", "Move to Recycle Bin")) return;
        try
        {
            await Task.Run(() => NativeFile.RecycleMany(chosen.Select(f => f.F.Path).ToList()));
            App.Log.AddRange(chosen.Select(f => new ActivityEntry
            {
                Folder = Path.GetDirectoryName(f.F.Path)!, RuleName = "Duplicate Finder", OriginalPath = f.F.Path,
                Kind = FileKinds.Of(Path.GetExtension(f.F.Path)), Size = f.F.Size, Note = "Duplicate sent to Recycle Bin",
                Ops = { new FileOp(OpKind.Recycle, f.F.Path, "") },
            }).ToList());
            Ui.Toast($"Freed {Ui.Bytes(bytes)}");
        }
        catch (Exception ex) { await Ui.Alert("Some files couldn't be removed", ex.Message); }
        // drop handled files and groups that no longer have duplicates
        var remaining = _groups.Select(g => g.Files.Where(f => File.Exists(f.F.Path)).Select(f => f.F).ToList()).Where(l => l.Count > 1)
            .Select(l => new DupGroup { Files = l }).ToList();
        Show(remaining);
    }

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is DupFileVM f) Ui.Reveal(f.F.Path);
    }
}
