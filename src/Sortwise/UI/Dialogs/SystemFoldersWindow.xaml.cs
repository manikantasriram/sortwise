using System.Windows;
using Sortwise.Core;
using Wpf.Ui.Controls;

namespace Sortwise.UI.Dialogs;

public sealed class SystemFolderRow : Observable
{
    private bool _checked;
    public SystemFolderRow(SystemFolders.Entry e, bool watched)
    {
        Entry = e;
        AlreadyWatched = watched;
        _checked = true;
    }

    public SystemFolders.Entry Entry { get; }
    public bool AlreadyWatched { get; }
    public string Name => Entry.Name;
    public string Path => Entry.Path;
    public string Description => Entry.Description;
    public SymbolRegular Icon => Ui.Icon(Entry.Icon);
    public bool CanChange => !AlreadyWatched;
    public string Status => AlreadyWatched ? "Already tidy" : "";
    public double Fade => AlreadyWatched ? 0.7 : 1.0;
    public bool IsChecked { get => _checked; set => Set(ref _checked, value); }
}

/// <summary>"Organize my whole PC": one-click setup for Downloads, Desktop, Documents, Pictures, Videos and Music.</summary>
public partial class SystemFoldersWindow
{
    private readonly List<SystemFolderRow> _rows;
    public int Added { get; private set; }

    private SystemFoldersWindow(bool firstRun)
    {
        InitializeComponent();
        var s = App.Settings.Current;
        _rows = SystemFolders.All().Select(e => new SystemFolderRow(e, SystemFolders.IsWatched(s, e.Path))).ToList();
        List.ItemsSource = _rows;
        SkipButton.Visibility = firstRun ? Visibility.Visible : Visibility.Collapsed;
        if (firstRun) Heading.Text = "Welcome! Let Sortwise keep your PC tidy";
        if (_rows.All(r => r.AlreadyWatched)) { ApplyButton.Content = "All set"; }
        Loaded += (_, _) => { Scroller.ScrollToTop(); ApplyButton.Focus(); };
    }

    /// <summary>Shows the setup. Returns how many folders were added.</summary>
    public static int Show(bool firstRun = false)
    {
        var w = new SystemFoldersWindow(firstRun);
        if (App.Shell is { IsVisible: true } owner) w.Owner = owner;
        else w.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        w.ShowDialog();
        return w.Added;
    }

    private void Commit(IEnumerable<SystemFolders.Entry> chosen)
    {
        Added = SystemFolders.Apply(App.Settings.Current, chosen);
        App.Settings.Save();
        App.Organizer.Reload();
        DialogResult = true;
    }

    private void Apply_Click(object sender, RoutedEventArgs e) =>
        Commit(_rows.Where(r => r.IsChecked && !r.AlreadyWatched).Select(r => r.Entry));

    private void Skip_Click(object sender, RoutedEventArgs e) =>
        Commit(_rows.Where(r => r.Name == "Downloads").Select(r => r.Entry));

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
