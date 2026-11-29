using System.IO;
using System.Windows;
using Sortwise.Core;
using Sortwise.Core.Tools;
using Wpf.Ui.Controls;

namespace Sortwise.UI.Pages;

public sealed class CleanItemVM : Observable
{
    private bool _checked;
    private readonly Action _changed;
    public CleanItemVM(CleanItem i, bool on, Action changed) { I = i; _checked = on; _changed = changed; }
    public CleanItem I { get; }
    public string Path => I.Path;
    public string Name => I.Path == "Recycle Bin" ? "Everything in the Recycle Bin" : System.IO.Path.GetFileName(I.Path.TrimEnd('\\'));
    public string Detail => !I.Known ? "size shown after cleaning (Windows-protected)" : I.Ref.Length > 0 ? Ui.Bytes(I.Size) : $"{Ui.Bytes(I.Size)} · {I.Modified:d MMM yyyy}";
    public bool IsChecked { get => _checked; set { if (Set(ref _checked, value)) _changed(); } }
    public void SetQuiet(bool v) { _checked = v; Raise(nameof(IsChecked)); }
}

public sealed class CleanCategoryVM : Observable
{
    private bool _expanded;
    private readonly Action _changed;

    public CleanCategoryVM(CleanCategory c, Action changed)
    {
        Cat = c;
        _changed = changed;
        Items = c.Items.Select(i => new CleanItemVM(i, c.SelectedByDefault, OnItemChanged)).ToList();
    }

    public CleanCategory Cat { get; }
    public List<CleanItemVM> Items { get; }
    public IEnumerable<CleanItemVM> Shown => Items.Take(150);
    public string Title => Cat.Title;
    public string Description => Cat.Description;
    public SymbolRegular Icon => Ui.Icon(Cat.Icon);
    public bool Permanent => Cat.Permanent;
    public bool HasItems => Items.Count > 0;
    public bool NeedsAdmin => Cat.NeedsAdmin;
    public string SizeText => !HasItems ? "Clean" : Cat.AllKnown ? Ui.Bytes(Cat.Total) : Cat.Total > 0 ? Ui.Bytes(Cat.Total) + "+" : "Protected";
    public string CountText => Cat.Id == "bin" ? "" : Items.Count == 0 ? "nothing found" : $"{Items.Count:N0} item{(Items.Count == 1 ? "" : "s")}";
    public bool Expanded { get => _expanded; set { if (Set(ref _expanded, value)) Raise(nameof(ToggleText)); } }
    public string ToggleText => Expanded ? "Hide" : "Review";
    public IEnumerable<CleanItemVM> Selected => Items.Where(i => i.IsChecked);

    public bool? AllChecked
    {
        get => Items.Count == 0 ? false : Items.All(i => i.IsChecked) ? true : Items.Any(i => i.IsChecked) ? null : false;
        set
        {
            bool v = value ?? false;
            foreach (var i in Items) i.SetQuiet(v);
            Raise();
            _changed();
        }
    }

    private void OnItemChanged() { Raise(nameof(AllChecked)); _changed(); }
}

public partial class CleanerPage : IPage
{
    private List<CleanCategoryVM> _cats = new();

    public CleanerPage() => InitializeComponent();

    public void Refresh() { }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        ScanButton.IsEnabled = false;
        Intro.Visibility = Results.Visibility = Footer.Visibility = Visibility.Collapsed;
        Busy.Visibility = Visibility.Visible;
        try
        {
            var cats = await StorageScanner.ScanAsync(CancellationToken.None);
            _cats = cats.Select(c => new CleanCategoryVM(c, UpdateFooter)).ToList();
            Categories.ItemsSource = _cats;
            Results.Visibility = Footer.Visibility = Visibility.Visible;
            UpdateFooter();
        }
        catch (Exception ex) { await Ui.Alert("Scan failed", ex.Message); Intro.Visibility = Visibility.Visible; }
        finally { Busy.Visibility = Visibility.Collapsed; ScanButton.IsEnabled = true; ScanButton.Content = "Scan again"; }
    }

    private void UpdateFooter()
    {
        var sel = _cats.SelectMany(c => c.Selected).ToList();
        long bytes = sel.Sum(i => i.I.Size);
        FooterText.Text = sel.Count == 0 ? "Tick what you'd like to clean." : $"{sel.Count:N0} item{(sel.Count == 1 ? "" : "s")} selected · {Ui.Bytes(bytes)}";
        CleanButton.Content = $"Clean {Ui.Bytes(bytes)}";
        CleanButton.IsEnabled = sel.Count > 0;
    }

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is CleanCategoryVM c) c.Expanded = !c.Expanded;
    }

    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is CleanItemVM i && i.Path != "Recycle Bin") Ui.Reveal(i.Path);
    }

    private async void Clean_Click(object sender, RoutedEventArgs e)
    {
        var work = _cats.Select(c => (c, items: c.Selected.Select(i => i.I).ToList())).Where(w => w.items.Count > 0).ToList();
        long bytes = work.Sum(w => w.items.Sum(i => i.Size));
        bool anyPermanent = work.Any(w => w.c.Permanent);
        bool anyAdmin = work.Any(w => w.items.Any(i => i.Admin));
        var msg = $"Clean {Ui.Bytes(bytes)}{(work.Any(w => w.items.Any(i => !i.Known)) ? " or more" : "")}?" + Environment.NewLine + Environment.NewLine +
                  (anyPermanent ? "Temporary files, Windows clean-ups and the Recycle Bin are deleted for good. Everything else goes to the Recycle Bin." : "Everything goes to the Recycle Bin, so you can restore it.") +
                  (anyAdmin ? Environment.NewLine + Environment.NewLine + "Windows will ask for permission once for the protected items." : "");
        if (!await Ui.Confirm("Clean up", msg, "Clean")) return;

        CleanButton.IsEnabled = false;
        long freed = 0;

        // All Windows-level items together: one permission prompt, however many categories are ticked.
        var system = work.Where(w => SystemCleanup.IsSystemCategory(w.c.Cat.Id)).SelectMany(w => w.items).ToList();
        if (system.Count > 0)
        {
            try { freed += await SystemCleanup.CleanAsync(system); }
            catch (OperationCanceledException ex) { await Ui.Alert("Windows clean-ups skipped", ex.Message); }
            catch (Exception ex) { AppPaths.LogError("system clean", ex); }
        }

        foreach (var (c, items) in work.Where(w => !SystemCleanup.IsSystemCategory(w.c.Cat.Id)))
        {
            try
            {
                freed += await StorageScanner.CleanAsync(c.Cat, items);
                if (!c.Cat.Permanent)
                    App.Log.AddRange(items.Select(i => new ActivityEntry
                    {
                        Folder = Path.GetDirectoryName(i.Path) ?? "", RuleName = "Storage Cleaner", OriginalPath = i.Path,
                        Kind = FileKinds.Of(Path.GetExtension(i.Path)), Size = i.Size, Note = $"{c.Cat.Title} — sent to Recycle Bin",
                        Ops = { new FileOp(OpKind.Recycle, i.Path, "") },
                    }).ToList());
            }
            catch (Exception ex) { AppPaths.LogError("clean " + c.Cat.Id, ex); }
        }
        Ui.Toast($"Freed {Ui.Bytes(freed)}");
        Scan_Click(sender, e);
    }
}
