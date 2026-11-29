using System.Windows;
using Sortwise.Core;
using Wpf.Ui.Controls;

namespace Sortwise.UI.Dialogs;

public sealed record PreviewRow(SymbolRegular Icon, string FileName, string RuleName, string Result);

/// <summary>Dry run of a folder's rules on the files already in it, then a one-click "Organize".</summary>
public partial class PreviewWindow
{
    private readonly WatchedFolder _folder;
    public int Organized { get; private set; }

    private PreviewWindow(WatchedFolder folder)
    {
        InitializeComponent();
        _folder = folder;
        Bar.Title = $"Preview — {folder.DisplayName}";
        Heading.Text = $"What Sortwise would do in {folder.DisplayName}";
        Loaded += async (_, _) => await LoadAsync();
    }

    public static async Task RunAsync(WatchedFolder folder)
    {
        if (!App.License.State.CanOrganize)
        {
            await Ui.Alert("Trial ended", "Activate Sortwise to organize files.");
            App.Shell?.Navigate("license");
            return;
        }
        var w = new PreviewWindow(folder) { Owner = App.Shell };
        w.ShowDialog();
        if (w.Organized > 0) Ui.Toast($"Organized {w.Organized} file{(w.Organized == 1 ? "" : "s")} · undo any time in Activity");
    }

    private async Task LoadAsync()
    {
        var items = await App.Organizer.PreviewAsync(_folder);
        Loading.Visibility = Visibility.Collapsed;
        List.Visibility = Visibility.Visible;
        List.ItemsSource = items.Select(i => new PreviewRow(Ui.Icon(FileKinds.IconFor(i.Kind)), i.FileName, i.RuleName, i.Result)).ToList();
        Summary.Text = items.Count switch
        {
            0 => "Everything here is already tidy — no rule would change any file.",
            1 => "1 file would be renamed or moved.",
            var n => $"{n:N0} files would be renamed or moved.",
        };
        GoButton.IsEnabled = items.Count > 0;
        GoButton.Content = items.Count > 0 ? $"Organize {items.Count:N0} file{(items.Count == 1 ? "" : "s")}" : "Organize";
    }

    private async void Go_Click(object sender, RoutedEventArgs e)
    {
        GoButton.IsEnabled = false;
        List.Visibility = Visibility.Collapsed;
        Loading.Visibility = Visibility.Visible;
        LoadingText.Text = "Organizing…";
        var done = await App.Organizer.RunNowAsync(_folder);
        Organized = done.Count;
        DialogResult = true;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
