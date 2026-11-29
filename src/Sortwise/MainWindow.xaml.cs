using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Sortwise.Licensing;
using Sortwise.UI;
using Sortwise.UI.Pages;
using Wpf.Ui.Appearance;

namespace Sortwise;

public partial class MainWindow
{
    private readonly Dictionary<string, FrameworkElement> _pages = new();
    private string _current = "";
    private static bool _closeHintShown;

    public MainWindow()
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);
        Loaded += (_, _) =>
        {
            if (_current.Length == 0) ((RadioButton)Nav.Children[0]).IsChecked = true; // a page may already be open (Explorer menu)
            RefreshStatus();
            StartPulse();
        };

        App.Log.Changed += OnDataChanged;
        App.Organizer.StateChanged += OnDataChanged;
        App.License.Changed += OnDataChanged;
        App.Settings.Saved += OnDataChanged;
        Closed += (_, _) =>
        {
            App.Log.Changed -= OnDataChanged;
            App.Organizer.StateChanged -= OnDataChanged;
            App.License.Changed -= OnDataChanged;
            App.Settings.Saved -= OnDataChanged;
        };
        Closing += (_, _) =>
        {
            if (_closeHintShown) return;
            _closeHintShown = true;
            App.Tray.Notify("Sortwise is still running", "It keeps your folders tidy from the system tray. Right-click the icon to quit.");
        };
    }

    private static readonly HashSet<string> ProKeys = new() { "duplicates", "cleaner", "rename", "images", "pdf", "shelf" };

    /// <summary>The page currently on screen (used to hand it files from the Explorer menu).</summary>
    public FrameworkElement? CurrentPage => PageHost.Content as FrameworkElement;

    // Many changes can arrive at once (a batch of files sorted): refresh at most every 250 ms.
    private System.Windows.Threading.DispatcherTimer? _refreshTimer;

    private void OnDataChanged() => Dispatcher.BeginInvoke(() =>
    {
        _refreshTimer ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(250), System.Windows.Threading.DispatcherPriority.Background,
            (_, _) => { _refreshTimer!.Stop(); RefreshNow(); }, Dispatcher);
        _refreshTimer.Stop();
        _refreshTimer.Start();
    });

    private void RefreshNow()
    {
        RefreshStatus();
        // Upgraded (or downgraded) while looking at a Pro tool: swap between the tool and the upsell page.
        if (ProKeys.Contains(_current) && (CurrentPage is UpsellPage) == App.License.State.IsPro) { ShowPage(_current); return; }
        if (CurrentPage is IPage page) page.Refresh();
    }

    public void Navigate(string key)
    {
        foreach (var rb in Nav.Children.OfType<RadioButton>())
            if ((string)rb.Tag == key)
            {
                if (rb.IsChecked == true) ShowPage(key); else rb.IsChecked = true;
                return;
            }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        var key = (string)((RadioButton)sender).Tag;
        if (key == _current) return;
        ShowPage(key);
    }

    private void ShowPage(string key)
    {
        _current = key;
        FrameworkElement page;
        if (ProKeys.Contains(key) && !App.License.State.IsPro) page = new UpsellPage(key);
        else if (!_pages.TryGetValue(key, out page!))
        {
            page = key switch
            {
                "folders" => new FoldersPage(),
                "activity" => new ActivityPage(),
                "settings" => new SettingsPage(),
                "license" => new LicensePage(),
                "duplicates" => new DuplicatesPage(),
                "cleaner" => new CleanerPage(),
                "rename" => new RenamerPage(),
                "images" => new ImagesPage(),
                "pdf" => new PdfPage(),
                "shelf" => new ShelfPage(),
                _ => new DashboardPage(),
            };
            _pages[key] = page;
        }
        (page as IPage)?.Refresh();
        if (PageHost.Content != page)
        {
            PageHost.Content = page;
            AnimateIn();
            // Cards glide in one after another once the page has laid out.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                Motion.PlayEntrance(page);
                (page as IAnimatedPage)?.OnShown();
            });
        }
    }

    private void AnimateIn()
    {
        if (!Motion.Enabled) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        PageShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = ease });
    }

    private void StartPulse()
    {
        var grow = new DoubleAnimation(1, 2.4, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var fade = new DoubleAnimation(0.45, 0, TimeSpan.FromSeconds(1.6)) { RepeatBehavior = RepeatBehavior.Forever };
        PulseScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        PulseScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        StatusPulse.BeginAnimation(OpacityProperty, fade);
    }

    public void RefreshStatus()
    {
        var lic = App.License.State;
        var s = App.Settings.Current;
        int n = App.Organizer.WatchedCount;
        bool active = App.Organizer.IsActive;

        var color = active ? Color.FromRgb(0x3C, 0xCB, 0x7F) : Color.FromRgb(0xF2, 0xA9, 0x3B);
        StatusDot.Fill = new SolidColorBrush(color);
        StatusPulse.Fill = new SolidColorBrush(color);
        StatusPulse.Visibility = active ? Visibility.Visible : Visibility.Hidden;

        if (!lic.CanOrganize) { StatusText.Text = "Trial ended"; StatusDetail.Text = "Activate to keep sorting"; }
        else if (s.Paused) { StatusText.Text = "Paused"; StatusDetail.Text = "Nothing is being moved"; }
        else if (n == 0) { StatusText.Text = "Not watching"; StatusDetail.Text = "Add a folder to begin"; }
        else { StatusText.Text = "Watching"; StatusDetail.Text = n == 1 ? "1 folder" : $"{n} folders"; }

        ProBadge.Visibility = lic.IsPro && lic.Status == LicenseStatus.Licensed ? Visibility.Collapsed : Visibility.Visible;
        switch (lic.Status)
        {
            case LicenseStatus.Trial:
                TrialButton.Visibility = Visibility.Visible;
                TrialButton.Content = $"Trial · {lic.TrialDaysLeft} day{(lic.TrialDaysLeft == 1 ? "" : "s")} left";
                break;
            case LicenseStatus.TrialExpired:
                TrialButton.Visibility = Visibility.Visible;
                TrialButton.Content = "Activate Sortwise";
                break;
            default:
                TrialButton.Visibility = Visibility.Collapsed;
                break;
        }
    }

    private void TrialButton_Click(object sender, RoutedEventArgs e) => Navigate("license");

    private int _toastId;

    /// <summary>Small confirmation bubble that slides up and fades away.</summary>
    public async void ShowToast(string text)
    {
        int id = ++_toastId;
        ToastText.Text = text;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(180)));
        ToastShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(280)) { EasingFunction = ease });
        await Task.Delay(2600);
        if (id != _toastId) return;
        Toast.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250)));
        ToastShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, TimeSpan.FromMilliseconds(250)));
    }
}
