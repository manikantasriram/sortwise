using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Sortwise.Core;
using Sortwise.UI.Dialogs;
using Wpf.Ui.Controls;
using MenuItem = System.Windows.Controls.MenuItem;

namespace Sortwise.UI.Pages;

public sealed record FolderItem(WatchedFolder F, string Name, string Path, string Detail, SymbolRegular Icon);
public sealed record RuleItem(Rule R, int Number, string Name, string Summary, bool Enabled);

public partial class FoldersPage : IPage
{
    private Guid? _selectedId;
    private bool _refreshing;

    public FoldersPage() => InitializeComponent();

    private WatchedFolder? Selected => App.Settings.Current.Folders.FirstOrDefault(f => f.Id == _selectedId);

    public void Refresh()
    {
        _refreshing = true;
        var folders = App.Settings.Current.Folders;
        var items = folders.Select(f => new FolderItem(f, f.DisplayName, f.Path,
            !Directory.Exists(f.Path) ? "Folder missing" : !f.Enabled ? "Off" : f.Rules.Count(r => r.Enabled) switch { 0 => "No active rules", 1 => "1 rule", var n => $"{n} rules" },
            f.Enabled && Directory.Exists(f.Path) ? SymbolRegular.FolderOpen24 : SymbolRegular.Folder24)).ToList();
        FolderList.ItemsSource = items;
        if (_selectedId == null || Selected == null) _selectedId = folders.FirstOrDefault()?.Id;
        FolderList.SelectedItem = items.FirstOrDefault(i => i.F.Id == _selectedId);
        _refreshing = false;
        ShowSelected();
    }

    private void ShowSelected()
    {
        var f = Selected;
        EmptyPanel.Visibility = f == null ? Visibility.Visible : Visibility.Collapsed;
        DetailPanel.Visibility = f == null ? Visibility.Collapsed : Visibility.Visible;
        if (f == null) return;

        FolderName.Text = f.DisplayName;
        FolderPath.Text = f.Path;
        FolderSwitch.IsChecked = f.Enabled;
        _refreshing = true;
        ModeBox.SelectedIndex = (int)f.Mode;
        _refreshing = false;
        MissingText.Visibility = Directory.Exists(f.Path) ? Visibility.Collapsed : Visibility.Visible;
        RulesList.ItemsSource = f.Rules.Select((r, i) => new RuleItem(r, i + 1, r.Name, RuleEngine.Describe(r), r.Enabled)).ToList();
        NoRules.Visibility = f.Rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Commit(string? toast = null)
    {
        App.Settings.Save();
        App.Organizer.Reload();
        Refresh();
        if (toast != null) Ui.Toast(toast);
    }

    private void FolderList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing) return;
        if (FolderList.SelectedItem is FolderItem item) { _selectedId = item.F.Id; ShowSelected(); }
    }

    private void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var path = Ui.PickFolder();
        if (path == null) return;
        if (Safety.WhyNotWatchable(path) is { } why) { _ = Ui.Alert("Pick a different folder", why); return; }
        var existing = App.Settings.Current.Folders.FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
        if (existing != null) { _selectedId = existing.Id; Refresh(); return; }

        bool isDesktop = string.Equals(path, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), StringComparison.OrdinalIgnoreCase);
        var rule = isDesktop ? Presets.All.First(p => p.Title == "Tidy the Desktop").Create() : Presets.SmartSort();
        var folder = new WatchedFolder { Path = path, Mode = App.Settings.Current.DefaultMode, Rules = { rule } };
        App.Settings.Current.Folders.Add(folder);
        _selectedId = folder.Id;
        Commit($"Now watching {folder.DisplayName}");
    }

    private void WholePc_Click(object sender, RoutedEventArgs e)
    {
        int n = SystemFoldersWindow.Show();
        Refresh();
        if (n > 0) Ui.Toast($"Now keeping {n} more folder{(n == 1 ? "" : "s")} tidy");
    }

    private async void RemoveFolder_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } f) return;
        if (!await Ui.Confirm("Stop watching this folder?", $"Sortwise will forget the rules for {f.DisplayName}. Files already sorted stay where they are.", "Stop watching")) return;
        App.Settings.Current.Folders.Remove(f);
        _selectedId = null;
        Commit($"Stopped watching {f.DisplayName}");
    }

    private void FolderSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_refreshing || Selected is not { } f) return;
        bool want = FolderSwitch.IsChecked == true;
        if (f.Enabled == want) return; // already in that state
        f.Enabled = want;
        if (f.Enabled) f.AddedUtc = DateTime.UtcNow; // don't surprise-sort files that piled up while it was off
        Commit(f.Enabled ? $"Watching {f.DisplayName}" : $"{f.DisplayName} is off");
    }

    private void ModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_refreshing || Selected is not { } f || ModeBox.SelectedIndex < 0) return;
        var mode = (FolderMode)ModeBox.SelectedIndex;
        if (f.Mode == mode) return;
        f.Mode = mode;
        Commit($"{f.DisplayName}: {RuleEngine.ModeLabel(mode).ToLowerInvariant()}");
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e) { if (Selected is { } f) Ui.Open(f.Path); }

    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is { } f) await PreviewWindow.RunAsync(f);
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } f) return;
        var rule = new Rule { Name = "New rule", Actions = { new RuleAction { Type = ActionType.MoveTo, Value = "{kind}" } } };
        if (RuleEditorWindow.Edit(rule, isNew: true) is not { } saved) return;
        f.Rules.Add(saved);
        Commit("Rule added");
    }

    private void Recipes_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } f) return;
        var menu = new ContextMenu { PlacementTarget = RecipesButton, Placement = PlacementMode.Bottom };
        foreach (var p in Presets.All)
        {
            var header = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
            header.Children.Add(new System.Windows.Controls.TextBlock { Text = p.Title, FontWeight = FontWeights.SemiBold });
            header.Children.Add(new System.Windows.Controls.TextBlock { Text = p.Description, FontSize = 12, Opacity = 0.7 });
            var mi = new MenuItem { Header = header };
            mi.Click += (_, _) => { f.Rules.Add(p.Create()); Commit($"Added “{p.Title}”"); };
            menu.Items.Add(mi);
        }
        menu.IsOpen = true;
    }

    private static Rule? RuleOf(object sender) => (sender as FrameworkElement)?.Tag is RuleItem ri ? ri.R : null;

    private void RuleToggle_Click(object sender, RoutedEventArgs e)
    {
        if (RuleOf(sender) is not { } r || sender is not System.Windows.Controls.Primitives.ToggleButton tb) return;
        bool want = tb.IsChecked == true;
        if (r.Enabled == want) return; // binding just set the switch to the current value
        r.Enabled = want;
        Commit(r.Enabled ? $"“{r.Name}” is on" : $"“{r.Name}” is off");
    }

    private void EditRule_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } f || RuleOf(sender) is not { } r) return;
        if (RuleEditorWindow.Edit(r.Clone(), isNew: false) is not { } saved) return;
        f.Rules[f.Rules.IndexOf(r)] = saved;
        Commit("Rule saved");
    }

    private void Move(object sender, int delta)
    {
        if (Selected is not { } f || RuleOf(sender) is not { } r) return;
        int i = f.Rules.IndexOf(r), j = i + delta;
        if (j < 0 || j >= f.Rules.Count) return;
        (f.Rules[i], f.Rules[j]) = (f.Rules[j], f.Rules[i]);
        Commit();
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => Move(sender, -1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => Move(sender, +1);

    private async void DeleteRule_Click(object sender, RoutedEventArgs e)
    {
        if (Selected is not { } f || RuleOf(sender) is not { } r) return;
        if (!await Ui.Confirm("Delete this rule?", $"“{r.Name}” will be removed from {f.DisplayName}.", "Delete")) return;
        f.Rules.Remove(r);
        Commit("Rule deleted");
    }
}
