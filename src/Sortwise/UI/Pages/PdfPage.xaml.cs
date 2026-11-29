using System.IO;
using System.Windows;
using Sortwise.Core;
using Sortwise.Core.Tools;
using Wpf.Ui.Controls;

namespace Sortwise.UI.Pages;

public sealed record PdfRow(string Path, int Number, string Name, string Detail, SymbolRegular Icon);

public partial class PdfPage : IPage
{
    private readonly List<string> _files = new();
    private string? _lastOutput;

    public PdfPage()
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
                try { foreach (var f in Directory.EnumerateFiles(p).Where(PdfTools.CanUse).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)) AddOne(f); } catch { }
            }
            else if (File.Exists(p) && PdfTools.CanUse(p)) AddOne(p);
        }
        UpdateList();
    }

    private void AddOne(string f) { if (!_files.Contains(f, StringComparer.OrdinalIgnoreCase)) _files.Add(f); }

    private void UpdateList()
    {
        List.ItemsSource = _files.Select((f, i) =>
        {
            bool pdf = PdfTools.IsPdf(f);
            string detail;
            try { detail = pdf ? $"PDF · {PdfTools.CountPages(f)} page(s) · {Ui.Bytes(new FileInfo(f).Length)}" : $"Image · {Ui.Bytes(new FileInfo(f).Length)} · becomes 1 page"; }
            catch { detail = pdf ? "PDF · can't be opened (protected or damaged)" : "Image"; }
            return new PdfRow(f, i + 1, Path.GetFileName(f), detail, pdf ? SymbolRegular.DocumentPdf24 : SymbolRegular.Image24);
        }).ToList();
        CountText.Text = _files.Count == 0 ? "No files yet" : $"{_files.Count} file{(_files.Count == 1 ? "" : "s")} · top to bottom = page order";
        DropHint.Visibility = _files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        bool allPdf = _files.Count > 0 && _files.All(PdfTools.IsPdf), allImg = _files.Count > 0 && !_files.Any(PdfTools.IsPdf);
        GoButton.Content = allPdf ? "Merge PDFs" : allImg ? "Create PDF" : "Combine into PDF";
        GoButton.IsEnabled = _files.Count > 0 && !(allPdf && _files.Count < 2);
    }

    private void Move(object sender, int d)
    {
        if ((sender as FrameworkElement)?.Tag is not PdfRow r) return;
        int i = _files.IndexOf(r.Path), j = i + d;
        if (i < 0 || j < 0 || j >= _files.Count) return;
        (_files[i], _files[j]) = (_files[j], _files[i]);
        UpdateList();
    }

    private void Up_Click(object sender, RoutedEventArgs e) => Move(sender, -1);
    private void Down_Click(object sender, RoutedEventArgs e) => Move(sender, +1);
    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is PdfRow r) { _files.Remove(r.Path); UpdateList(); }
    }

    private async void Go_Click(object sender, RoutedEventArgs e)
    {
        var name = Templates.CleanFileName(string.IsNullOrWhiteSpace(NameBox.Text) ? "Combined" : NameBox.Text.Trim());
        if (!name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) name += ".pdf";
        var dir = Path.GetDirectoryName(_files[0])!;
        var output = NativeFile.FreePath(dir, name);
        var size = SizeBox.SelectedIndex switch { 1 => PdfPageSize.Letter, 2 => PdfPageSize.FitImage, _ => PdfPageSize.A4 };

        GoButton.IsEnabled = false;
        ErrorText.Visibility = OpenButton.Visibility = Visibility.Collapsed;
        Progress.Visibility = Visibility.Visible;
        Progress.Maximum = _files.Count;
        try
        {
            var r = await PdfTools.CombineAsync(_files.ToList(), output, size, new Progress<int>(i => Progress.Value = i));
            _lastOutput = r.OutputPath;
            ResultText.Text = $"Saved {Path.GetFileName(r.OutputPath)} · {r.Pages} page{(r.Pages == 1 ? "" : "s")} · {Ui.Bytes(new FileInfo(r.OutputPath).Length)}" + (r.Skipped > 0 ? $" · {r.Skipped} skipped" : "");
            if (r.FirstError != null) { ErrorText.Text = r.FirstError; ErrorText.Visibility = Visibility.Visible; }
            OpenButton.Visibility = Visibility.Visible;
            Ui.Toast($"Created {Path.GetFileName(r.OutputPath)}");
        }
        catch (Exception ex) { await Ui.Alert("Couldn't create the PDF", ex.Message); }
        finally { Progress.Visibility = Visibility.Collapsed; UpdateList(); }
    }

    private void Open_Click(object sender, RoutedEventArgs e) { if (_lastOutput != null) Ui.Reveal(_lastOutput); }

    private void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Multiselect = true, Title = "Choose PDFs and images",
            Filter = "PDFs and images|*.pdf;*.jpg;*.jpeg;*.jfif;*.png;*.bmp;*.gif;*.tif;*.tiff;*.heic;*.heif;*.webp",
        };
        if (dlg.ShowDialog(App.Shell) == true) AddFiles(dlg.FileNames);
    }

    private void Clear_Click(object sender, RoutedEventArgs e) { _files.Clear(); ResultText.Text = ""; UpdateList(); }

    private void Page_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files) AddFiles(files);
    }
}
