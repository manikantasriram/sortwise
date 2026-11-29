using System.IO;
using System.Windows;
using System.Windows.Controls;
using Sortwise.Core;
using Wpf.Ui.Controls;

namespace Sortwise.UI.Pages;

public sealed record ActivityItem(ActivityEntry E, SymbolRegular Icon, string Title, string Detail, string Status, bool CanUndo, double Fade);

public partial class ActivityPage : IPage
{
    public ActivityPage() => InitializeComponent();

    public void Refresh()
    {
        var q = SearchBox.Text?.Trim() ?? "";
        var items = App.Log.Snapshot()
            .Where(e => q.Length == 0
                        || e.OriginalPath.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || e.FinalPath.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || e.RuleName.Contains(q, StringComparison.OrdinalIgnoreCase))
            .Take(1500)
            .Select(ToItem)
            .ToList();
        List.ItemsSource = items;
        Empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = q.Length == 0 ? "No activity yet. New files in your watched folders will show up here." : "Nothing matches that search.";
    }

    private static ActivityItem ToItem(ActivityEntry e)
    {
        var from = Path.GetFileName(e.OriginalPath);
        string title, detail;
        if (e.FinalPath.Length == 0 || e.Recycled)
        {
            title = from;
            detail = $"{e.Note} · {e.RuleName}";
        }
        else
        {
            var to = Path.GetFileName(e.FinalPath);
            title = to == from ? to : $"{from}  →  {to}";
            detail = $"{Path.GetFileName(e.Folder.TrimEnd('\\'))} → {OrganizerService.Relative(e.Folder, Path.GetDirectoryName(e.FinalPath)!)} · {e.RuleName}";
        }
        var status = e.Undone ? "Undone" : e.Recycled ? "In Recycle Bin" : Ui.Ago(e.Time);
        return new ActivityItem(e, Ui.Icon(FileKinds.IconFor(e.Kind)), title, detail, status, e.CanUndo, e.Undone ? 0.55 : 1.0);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => Refresh();

    private async void Undo_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActivityItem item) return;
        try
        {
            App.Organizer.Undo(item.E);
            Ui.Toast($"Put back {Path.GetFileName(item.E.OriginalPath)}");
        }
        catch (Exception ex) { await Ui.Alert("Couldn't undo", ex.Message); }
        Refresh();
    }

    private async void UndoBatch_Click(object sender, RoutedEventArgs e)
    {
        var all = App.Log.Snapshot().Where(x => x.CanUndo).ToList();
        if (all.Count == 0) { Ui.Toast("Nothing to undo"); return; }
        var newest = all[0].Time;
        var batch = all.TakeWhile(x => newest - x.Time < TimeSpan.FromMinutes(2)).ToList();
        if (!await Ui.Confirm("Undo the last batch?", $"{batch.Count} file(s) sorted around {newest:t} will go back where they were.", "Undo")) return;
        int ok = 0;
        foreach (var x in batch) { try { App.Organizer.Undo(x); ok++; } catch { } }
        Ui.Toast($"Put back {ok} file{(ok == 1 ? "" : "s")}");
        Refresh();
    }

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not ActivityItem item) return;
        var e2 = item.E;
        Ui.Reveal(e2.Undone || e2.FinalPath.Length == 0 ? e2.OriginalPath : e2.FinalPath);
    }

    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (!await Ui.Confirm("Clear activity history?", "Your files are not touched, but you won't be able to undo past actions.", "Clear")) return;
        App.Log.Clear();
        Refresh();
    }
}
