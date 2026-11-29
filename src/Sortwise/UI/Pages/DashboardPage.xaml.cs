using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Sortwise.Core;
using Sortwise.Core.Tools;
using Sortwise.UI.Controls;
using Sortwise.UI.Dialogs;
using Wpf.Ui.Controls;

namespace Sortwise.UI.Pages;

public sealed record RecentItem(SymbolRegular Icon, string Title, string Detail, string When);
public sealed record TipItem(string Text, string PointsText, string Action);

public partial class DashboardPage : IPage, IAnimatedPage
{
    private WatchedFolder? _backlogFolder;
    private ActivityLog.Stats? _stats;
    private TidyReport? _tidy;
    private DiskReport? _disk;
    private bool _loadingInsights;

    public DashboardPage()
    {
        InitializeComponent();
        StatSpace.Formatter = v => Ui.Bytes((long)v);
        StatTime.Formatter = v => Ui.TimeSaved((int)v);
        FreeText.Formatter = v => v >= 100L * 1073741824 ? $"{v / 1073741824:0} GB" : v >= 1073741824 ? $"{v / 1073741824:0.#} GB" : Ui.Bytes((long)v);
    }

    // ---------- data ----------

    public void Refresh()
    {
        var s = App.Settings.Current;
        var lic = App.License.State;
        _stats = App.Log.GetStats();

        var h = DateTime.Now.Hour;
        Greeting.Text = h < 12 ? "Good morning" : h < 17 ? "Good afternoon" : "Good evening";
        Subtitle.Text = _stats.Today switch
        {
            0 => "Here's how tidy your PC is today.",
            1 => "Sortwise tidied 1 file for you today.",
            var n => $"Sortwise tidied {n} files for you today.",
        };

        bool on = App.Organizer.IsActive;
        ActiveSwitch.IsChecked = !s.Paused;
        ActiveSwitch.IsEnabled = lic.CanOrganize;
        SwitchLabel.Text = !lic.CanOrganize ? "Trial ended" : s.Paused ? "Paused" : App.Organizer.WatchedCount == 0 ? "No folders yet" : "Sorting on";
        StateDot.Fill = new SolidColorBrush(on ? Color.FromRgb(0x3C, 0xCB, 0x7F) : Color.FromRgb(0xF2, 0xA9, 0x3B));
        ExpiredBanner.Visibility = lic.CanOrganize ? Visibility.Collapsed : Visibility.Visible;

        var missing = SystemFolders.All().Where(f => !SystemFolders.IsWatched(s, f.Path)).Select(f => f.Name).ToList();
        WholePcBanner.Visibility = missing.Count > 0 && lic.CanOrganize ? Visibility.Visible : Visibility.Collapsed;
        WholePcText.Text = $"Make Sortwise the default for your PC — {string.Join(", ", missing)} {(missing.Count == 1 ? "isn't" : "aren't")} covered yet.";
        UpdateBacklog();

        var recent = App.Log.Snapshot().Where(e => !e.Undone).Take(5).Select(e => new RecentItem(
            Ui.Icon(FileKinds.IconFor(e.Kind)),
            e.FinalPath.Length > 0 ? Path.GetFileName(e.FinalPath) : Path.GetFileName(e.OriginalPath),
            e.FinalPath.Length > 0 ? $"{e.RuleName} · {OrganizerService.Relative(e.Folder, Path.GetDirectoryName(e.FinalPath)!)}" : e.Note,
            Ui.Ago(e.Time))).ToList();
        RecentList.ItemsSource = recent;
        RecentEmpty.Visibility = recent.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        ShowNumbers(fromZero: false);
        BuildChart(animate: false);
        _ = LoadInsightsAsync(animate: false);
    }

    /// <summary>Called each time the page comes on screen: everything fills and counts up.</summary>
    public void OnShown()
    {
        if (Content is ScrollViewer sv) sv.ScrollToTop();
        ShowNumbers(fromZero: true);
        BuildChart(animate: true);
        if (_tidy != null) ShowTidy(_tidy, fromZero: true);
        if (_disk != null) ShowDisk(_disk, fromZero: true);
        _ = LoadInsightsAsync(animate: true);
    }

    private void ShowNumbers(bool fromZero)
    {
        if (_stats == null) return;
        void Count(CountUp c, double v, int delay)
        {
            if (fromZero) c.Value = 0;
            Motion.To(c, CountUp.ValueProperty, v, 1100, fromZero ? delay : 0);
        }
        Count(StatTotal, _stats.Total, 150);
        Count(StatWeek, _stats.ThisWeek, 230);
        Count(StatSpace, _stats.BytesReclaimed, 310);
        Count(StatTime, _stats.Total, 390);
    }

    private async Task LoadInsightsAsync(bool animate)
    {
        if (_loadingInsights) return;
        _loadingInsights = true;
        try
        {
            var tidy = await Insights.TidinessAsync(App.Settings.Current);
            bool firstTidy = _tidy == null;
            _tidy = tidy;
            ShowTidy(tidy, fromZero: firstTidy || animate);

            var disk = await Insights.DiskAsync();
            bool firstDisk = _disk == null;
            _disk = disk;
            ShowDisk(disk, fromZero: firstDisk || animate);
        }
        catch (Exception ex) { AppPaths.LogError("insights", ex); }
        finally { _loadingInsights = false; }
    }

    private void ShowTidy(TidyReport t, bool fromZero)
    {
        if (fromZero) { ScoreRing.Value = 0; ScoreText.Value = 0; }
        Motion.To(ScoreRing, Ring.ValueProperty, t.Score / 100.0, 1400, fromZero ? 200 : 0);
        Motion.To(ScoreText, CountUp.ValueProperty, t.Score, 1400, fromZero ? 200 : 0);
        ScoreMood.Text = t.Score switch { >= 95 => "Spotless ✨", >= 80 => "Looking tidy", >= 60 => "A little cluttered", _ => "Time for a tidy-up" };
        ScoreHint.Text = t.Tips.Count == 0 ? "Nothing to fix — Sortwise is keeping up with everything." : "Each fix below raises your score:";
        TipsList.ItemsSource = t.Tips.Take(3).Select(x => new TipItem(x.Text, $"+{x.Points}", x.Action)).ToList();
    }

    private void ShowDisk(DiskReport d, bool fromZero)
    {
        double used = d.Total > 0 ? 1 - (double)d.Free / d.Total : 0;
        if (fromZero) { DiskRing.Value = 0; FreeText.Value = 0; }
        Motion.To(DiskRing, Ring.ValueProperty, used, 1400, fromZero ? 300 : 0);
        Motion.To(FreeText, CountUp.ValueProperty, d.Free, 1400, fromZero ? 300 : 0);
        DiskRing.Fill = used > 0.9 ? new SolidColorBrush(Color.FromRgb(0xE8, 0x5D, 0x5D)) : (Brush)FindResource("AccentFillColorDefaultBrush");
        DiskTitle.Text = $"{d.Drive} drive";
        DiskHint.Text = $"{Ui.Bytes(d.Total - d.Free)} of {Ui.Bytes(d.Total)} used" + (used > 0.9 ? " — running low" : "");

        FoldersLoading.Visibility = Visibility.Collapsed;
        FolderBars.Children.Clear();
        long max = Math.Max(1, d.Folders.Select(f => f.Bytes).DefaultIfEmpty(1).Max());
        int i = 0;
        foreach (var f in d.Folders.Take(5))
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 9), Cursor = System.Windows.Input.Cursors.Hand, Background = Brushes.Transparent, ToolTip = $"Open {f.Path}" };
            row.MouseLeftButtonUp += (_, _) => Ui.Open(f.Path);
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var name = new System.Windows.Controls.TextBlock { Text = f.Name, FontSize = 12, Foreground = (Brush)FindResource("TextFillColorPrimaryBrush") };
            var size = new System.Windows.Controls.TextBlock { Text = Ui.Bytes(f.Bytes), FontSize = 12, HorizontalAlignment = HorizontalAlignment.Right, Foreground = (Brush)FindResource("TextFillColorSecondaryBrush") };
            var bar = new Bar { Horizontal = true, Height = 6, Margin = new Thickness(0, 5, 0, 0), Fill = (Brush)FindResource("BrandBrush") };
            Grid.SetRow(bar, 1);
            row.Children.Add(name); row.Children.Add(size); row.Children.Add(bar);
            FolderBars.Children.Add(row);
            if (fromZero) bar.Fraction = 0;
            Motion.To(bar, Bar.FractionProperty, (double)f.Bytes / max, 1000, fromZero ? 350 + 70 * i : 0);
            i++;
        }
    }

    private void BuildChart(bool animate)
    {
        var days = Insights.DailyActivity(App.Log.Snapshot(), 14);
        int max = Math.Max(1, days.Max());
        Chart.Children.Clear();
        ChartLabels.Children.Clear();
        var accent = (Brush)FindResource("AccentFillColorDefaultBrush");
        var brand = (Brush)FindResource("BrandBrush");
        for (int i = 0; i < days.Length; i++)
        {
            var date = DateTime.Today.AddDays(i - days.Length + 1);
            var bar = new Bar { Margin = new Thickness(4, 0, 4, 0), Fill = i == days.Length - 1 ? brand : accent, ToolTip = $"{date:ddd d MMM}: {days[i]} file(s)" };
            Chart.Children.Add(bar);
            double target = days[i] == 0 ? 0 : 0.12 + 0.88 * days[i] / max;
            if (animate) { bar.Fraction = 0; Motion.To(bar, Bar.FractionProperty, target, 900, 250 + 35 * i); }
            else bar.Fraction = target;
            ChartLabels.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = i == days.Length - 1 ? "Today" : date.ToString("ddd")[..1], FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)FindResource("TextFillColorTertiaryBrush"),
            });
        }
        int streak = 0;
        for (int i = days.Length - 1; i >= 0 && days[i] > 0; i--) streak++;
        StreakText.Text = streak >= 2 ? $"🔥 {streak}-day tidy streak" : $"{days.Sum()} file(s) in 2 weeks";
    }

    private void UpdateBacklog()
    {
        _backlogFolder = null;
        BacklogBanner.Visibility = Visibility.Collapsed;
        if (!App.License.State.CanOrganize) return;
        foreach (var f in App.Settings.Current.Folders.Where(f => f.Enabled && f.Rules.Any(r => r.Enabled) && Directory.Exists(f.Path)))
        {
            int old;
            try { old = Directory.EnumerateFiles(f.Path).Count(p => File.GetCreationTimeUtc(p) < f.AddedUtc && File.GetLastWriteTimeUtc(p) < f.AddedUtc); }
            catch { continue; }
            if (old < 5) continue;
            _backlogFolder = f;
            BacklogTitle.Text = $"{old:N0} older files are still loose in {f.DisplayName}";
            BacklogBanner.Visibility = Visibility.Visible;
            return;
        }
    }

    // ---------- actions ----------

    private void ActiveSwitch_Click(object sender, RoutedEventArgs e)
    {
        bool wantOn = ActiveSwitch.IsChecked == true;
        if (App.Settings.Current.Paused == !wantOn) return; // already in that state (e.g. set by Refresh)
        TrayService.TogglePause();
        Ui.Toast(App.Settings.Current.Paused ? "Sorting paused" : "Sorting is back on");
    }

    private async void Tip_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not TipItem tip) return;
        if (tip.Action == "wholepc") WholePc_Click(sender, e);
        else if (tip.Action == "cleaner") App.Shell?.Navigate("cleaner");
        else if (tip.Action.StartsWith("tidy:"))
        {
            var path = tip.Action[5..];
            var folder = App.Settings.Current.Folders.FirstOrDefault(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase))
                         ?? new WatchedFolder { Path = path, Rules = { SystemFolders.All().FirstOrDefault(x => string.Equals(x.Path, path, StringComparison.OrdinalIgnoreCase))?.CreateRule() ?? Presets.SmartSort() } };
            await PreviewWindow.RunAsync(folder);
        }
        _tidy = null;
        Refresh();
    }

    private void WholePc_Click(object sender, RoutedEventArgs e)
    {
        int n = SystemFoldersWindow.Show();
        if (n > 0) Ui.Toast($"Now keeping {n} more folder{(n == 1 ? "" : "s")} tidy");
        Refresh();
    }

    private async void Backlog_Click(object sender, RoutedEventArgs e)
    {
        if (_backlogFolder != null) await PreviewWindow.RunAsync(_backlogFolder);
        Refresh();
    }

    private void Quick_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string key) App.Shell?.Navigate(key);
    }

    private void Cleaner_Click(object sender, RoutedEventArgs e) => App.Shell?.Navigate("cleaner");
    private void ViewAll_Click(object sender, RoutedEventArgs e) => App.Shell?.Navigate("activity");
    private void Activate_Click(object sender, RoutedEventArgs e) => App.Shell?.Navigate("license");
}
