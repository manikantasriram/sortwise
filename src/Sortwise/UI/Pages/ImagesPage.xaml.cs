using System.IO;
using System.Windows;
using System.Windows.Controls;
using Sortwise.Core.Tools;

namespace Sortwise.UI.Pages;

public sealed record ImageRow(string Path, string Name, string Folder, string Size);

public partial class ImagesPage : IPage
{
    private readonly List<string> _files = new();
    private string? _outFolder;

    public ImagesPage()
    {
        InitializeComponent();
        UpdateList();
    }

    public void Refresh() { }

    public void AddFiles(IEnumerable<string> paths)
    {
        foreach (var p in paths)
        {
            if (Directory.Exists(p))
            {
                try { foreach (var f in Directory.EnumerateFiles(p).Where(f => ImageProcessor.Supported.Contains(Path.GetExtension(f)))) AddOne(f); } catch { }
            }
            else if (File.Exists(p) && ImageProcessor.Supported.Contains(Path.GetExtension(p))) AddOne(p);
        }
        UpdateList();
    }

    private void AddOne(string f) { if (!_files.Contains(f, StringComparer.OrdinalIgnoreCase)) _files.Add(f); }

    private void UpdateList()
    {
        List.ItemsSource = _files.Select(f => new ImageRow(f, Path.GetFileName(f), Path.GetDirectoryName(f) ?? "",
            File.Exists(f) ? Ui.Bytes(new FileInfo(f).Length) : "")).ToList();
        long total = _files.Where(File.Exists).Sum(f => new FileInfo(f).Length);
        CountText.Text = _files.Count == 0 ? "No images yet" : $"{_files.Count:N0} image{(_files.Count == 1 ? "" : "s")} · {Ui.Bytes(total)}";
        DropHint.Visibility = _files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        GoButton.Content = $"Process {_files.Count:N0} image{(_files.Count == 1 ? "" : "s")}";
        GoButton.IsEnabled = _files.Count > 0;
    }

    private void Quality_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (QualityLabel != null) QualityLabel.Text = $"Quality: {(int)QualitySlider.Value}";
    }

    private void Options_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (QualitySlider != null && FormatBox.SelectedItem is ComboBoxItem item)
            QualitySlider.IsEnabled = (string)item.Tag is "jpg" or "webp" or "same";
    }

    private async void Go_Click(object sender, RoutedEventArgs e)
    {
        var opts = new ImageOptions
        {
            Format = (string)((ComboBoxItem)FormatBox.SelectedItem).Tag,
            MaxSide = int.Parse((string)((ComboBoxItem)SizeBox.SelectedItem).Tag),
            Quality = (int)QualitySlider.Value,
            ReplaceOriginals = OutputBox.SelectedIndex == 1,
        };
        if (opts.ReplaceOriginals && !await Ui.Confirm("Replace originals?", "The original images go to the Recycle Bin and are replaced by the new versions.", "Replace")) return;

        GoButton.IsEnabled = false;
        ErrorText.Visibility = OpenButton.Visibility = Visibility.Collapsed;
        Progress.Visibility = Visibility.Visible;
        Progress.Maximum = _files.Count;
        var progress = new Progress<int>(i => { Progress.Value = i; ResultText.Text = $"Working… {i} of {_files.Count}"; });
        try
        {
            var r = await ImageProcessor.ProcessAsync(_files.ToList(), opts, progress, CancellationToken.None);
            int pct = r.BytesBefore > 0 ? (int)Math.Round(100 - 100.0 * r.BytesAfter / r.BytesBefore) : 0;
            ResultText.Text = r.Ok == 0 ? "No images could be processed." :
                $"Done: {r.Ok} image{(r.Ok == 1 ? "" : "s")} · {Ui.Bytes(r.BytesBefore)} → {Ui.Bytes(r.BytesAfter)}" + (pct > 0 ? $" ({pct}% smaller)" : "") + (r.Failed > 0 ? $" · {r.Failed} skipped" : "");
            if (r.FirstError != null) { ErrorText.Text = r.FirstError; ErrorText.Visibility = Visibility.Visible; }
            _outFolder = r.OutputFolder;
            OpenButton.Visibility = _outFolder != null ? Visibility.Visible : Visibility.Collapsed;
            if (r.Ok > 0) Ui.Toast($"Processed {r.Ok} image{(r.Ok == 1 ? "" : "s")}");
            if (opts.ReplaceOriginals) _files.RemoveAll(f => !File.Exists(f));
        }
        catch (Exception ex) { await Ui.Alert("Something went wrong", ex.Message); }
        finally { Progress.Visibility = Visibility.Collapsed; UpdateList(); }
    }

    private void Open_Click(object sender, RoutedEventArgs e) { if (_outFolder != null) Ui.Open(_outFolder); }

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Multiselect = true, Title = "Choose images",
            Filter = "Images|*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.tif;*.tiff;*.heic;*.heif;*.webp;*.ico",
        };
        if (dlg.ShowDialog(App.Shell) == true) AddFiles(dlg.FileNames);
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e) { if (Ui.PickFolder() is { } p) AddFiles(new[] { p }); }
    private void Clear_Click(object sender, RoutedEventArgs e) { _files.Clear(); ResultText.Text = ""; UpdateList(); }

    private void Page_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files);
    }
}
