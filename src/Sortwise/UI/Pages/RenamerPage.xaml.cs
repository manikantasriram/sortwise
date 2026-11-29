using System.IO;
using System.Windows;
using System.Windows.Threading;
using Sortwise.Core;
using Sortwise.Core.Tools;

namespace Sortwise.UI.Pages;

public sealed record RenameRow(string Old, string New, string? Problem, FontWeight Weight)
{
    public bool HasProblem => Problem != null;
}

public partial class RenamerPage : IPage
{
    private readonly List<string> _files = new();
    private List<RenamePlan> _plans = new();
    private List<ActivityEntry> _lastBatch = new();
    private readonly DispatcherTimer _debounce;

    public RenamerPage()
    {
        InitializeComponent();
        _debounce = new DispatcherTimer(TimeSpan.FromMilliseconds(180), DispatcherPriority.Background, (_, _) => { _debounce!.Stop(); UpdatePreview(); }, Dispatcher);
        UpdatePreview();
    }

    public void Refresh() { }

    public void AddFiles(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                try { foreach (var f in Directory.EnumerateFiles(p).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) AddOne(f); } catch { }
            }
            else if (File.Exists(p)) AddOne(p);
        }
        UpdatePreview();
    }

    private void AddOne(string f)
    {
        if (!_files.Contains(f, StringComparer.OrdinalIgnoreCase)) _files.Add(f);
    }

    private RenameOptions Options() => new()
    {
        Pattern = PatternBox.Text ?? "{name}",
        Find = FindBox.Text ?? "",
        Replace = ReplaceBox.Text ?? "",
        UseRegex = RegexCheck.IsChecked == true,
        Case = (NameCase)Math.Max(0, CaseBox.SelectedIndex),
        Start = int.TryParse(StartBox.Text, out var s) ? s : 1,
    };

    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        if (_debounce == null) return;
        _debounce.Stop();
        _debounce.Start();
    }

    private void UpdatePreview()
    {
        if (Preview == null) return;
        _plans = _files.Count == 0 ? new() : BulkRename.Plan(_files, Options());
        Preview.ItemsSource = _plans.Select(p => new RenameRow(Path.GetFileName(p.From), Path.GetFileName(p.To), p.Problem,
            p.Changes ? FontWeights.SemiBold : FontWeights.Normal)).ToList();
        int changes = _plans.Count(p => p.Changes), problems = _plans.Count(p => p.Problem != null);
        CountText.Text = _files.Count == 0 ? "No files yet" : $"{_files.Count:N0} file{(_files.Count == 1 ? "" : "s")}";
        DropHint.Visibility = _files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = problems > 0 ? $"{problems} name(s) need attention — they'll be skipped." : changes == 0 && _files.Count > 0 ? "Nothing would change with these settings." : "";
        ApplyButton.Content = $"Rename {changes:N0} file{(changes == 1 ? "" : "s")}";
        ApplyButton.IsEnabled = changes > 0;
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        var plans = _plans.Where(p => p.Changes).ToList();
        if (!await Ui.Confirm("Rename files?", $"{plans.Count:N0} files will be renamed. You can undo this afterwards.", "Rename")) return;
        _lastBatch = BulkRename.Apply(plans);
        App.Log.AddRange(_lastBatch);
        // Keep working with the renamed files.
        var map = _lastBatch.ToDictionary(x => x.OriginalPath, x => x.FinalPath, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _files.Count; i++) if (map.TryGetValue(_files[i], out var to)) _files[i] = to;
        UndoButton.Visibility = _lastBatch.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Ui.Toast($"Renamed {_lastBatch.Count:N0} file{(_lastBatch.Count == 1 ? "" : "s")}");
        UpdatePreview();
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        int ok = 0;
        foreach (var entry in Enumerable.Reverse(_lastBatch))
        {
            try
            {
                App.Organizer.Undo(entry);
                int i = _files.FindIndex(f => string.Equals(f, entry.FinalPath, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) _files[i] = entry.OriginalPath;
                ok++;
            }
            catch (Exception ex) { AppPaths.LogError("undo rename", ex); }
        }
        _lastBatch.Clear();
        UndoButton.Visibility = Visibility.Collapsed;
        Ui.Toast($"Put back {ok} name{(ok == 1 ? "" : "s")}");
        UpdatePreview();
    }

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Choose files to rename" };
        if (dlg.ShowDialog(App.Shell) == true) AddFiles(dlg.FileNames);
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        if (Ui.PickFolder() is { } p) AddFiles(new[] { p });
    }

    private void Clear_Click(object sender, RoutedEventArgs e) { _files.Clear(); UpdatePreview(); }

    private void Page_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files);
    }
}
