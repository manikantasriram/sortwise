using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using Sortwise.Core;
using Velopack;

namespace Sortwise.UI.Pages;

public partial class SettingsPage : IPage
{
    // TODO before launch: where the Velopack release files are hosted (GitHub Releases or any static host).
    public const string UpdateFeed = "";

    private bool _loading;

    public SettingsPage() => InitializeComponent();

    public void Refresh()
    {
        _loading = true;
        var s = App.Settings.Current;
        StartupSwitch.IsChecked = s.LaunchAtStartup;
        NotifySwitch.IsChecked = s.Notifications;
        ExplorerSwitch.IsChecked = s.ExplorerMenu;
        LowDiskSwitch.IsChecked = s.LowDiskAlert;
        AutoCleanSwitch.IsChecked = s.AutoClean && App.License.State.IsPro;
        AutoCleanSwitch.IsEnabled = App.License.State.IsPro;
        AutoCleanText.Text = !App.License.State.IsPro ? "Part of Sortwise Pro." :
            s.LastAutoCleanUtc == default ? "Quietly clears old temp files and installers older than 2 weeks. Never anything else."
                                          : $"Last run {Ui.Ago(s.LastAutoCleanUtc.ToLocalTime())}. Clears old temp files and installers only.";
        ThemeBox.SelectedIndex = s.Theme switch { "Light" => 1, "Dark" => 2, _ => 0 };
        DefaultModeBox.SelectedIndex = (int)s.DefaultMode;
        SettleSlider.Value = s.SettleSeconds;
        SettleText.Text = $"{s.SettleSeconds} s";
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = $"Sortwise {v?.Major}.{v?.Minor}.{v?.Build}";
        if (Packaging.IsStore)
        {
            // Store package: Windows owns startup (user consent in Settings), no Explorer menu, Store delivers updates.
            StartupSwitch.Visibility = Visibility.Collapsed;
            StartupAppsButton.Visibility = Visibility.Visible;
            StartupText.Text = "Turn Sortwise on in Windows Settings › Startup apps.";
            ExplorerCard.Visibility = Visibility.Collapsed;
            UpdateButton.Visibility = Visibility.Collapsed;
        }
        _loading = false;
    }

    private void StartupApps_Click(object sender, RoutedEventArgs e) => Ui.Open("ms-settings:startupapps");

    // Switch handlers run on Checked/Unchecked (mouse, keyboard, screen readers). Each is idempotent and skips
    // changes made by Refresh(), so loading the page never flips a setting.
    private void StartupSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || App.Settings.Current.LaunchAtStartup == (StartupSwitch.IsChecked == true)) return;
        App.Settings.Current.LaunchAtStartup = StartupSwitch.IsChecked == true;
        App.Settings.Save();
        StartupManager.Apply(App.Settings.Current.LaunchAtStartup);
    }

    private void ExplorerSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || App.Settings.Current.ExplorerMenu == (ExplorerSwitch.IsChecked == true)) return;
        App.Settings.Current.ExplorerMenu = ExplorerSwitch.IsChecked == true;
        App.Settings.Save();
        ShellIntegration.Apply(App.Settings.Current.ExplorerMenu);
        Ui.Toast(App.Settings.Current.ExplorerMenu ? "Added to the right-click menu" : "Removed from the right-click menu");
    }

    private void AutoCleanSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || App.Settings.Current.AutoClean == (AutoCleanSwitch.IsChecked == true)) return;
        App.Settings.Current.AutoClean = AutoCleanSwitch.IsChecked == true;
        App.Settings.Save();
        Ui.Toast(App.Settings.Current.AutoClean ? "Weekly clean-up is on" : "Weekly clean-up is off");
    }

    private void LowDiskSwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || App.Settings.Current.LowDiskAlert == (LowDiskSwitch.IsChecked == true)) return;
        App.Settings.Current.LowDiskAlert = LowDiskSwitch.IsChecked == true;
        App.Settings.Save();
    }

    private void NotifySwitch_Click(object sender, RoutedEventArgs e)
    {
        if (_loading || App.Settings.Current.Notifications == (NotifySwitch.IsChecked == true)) return;
        App.Settings.Current.Notifications = NotifySwitch.IsChecked == true;
        App.Settings.Save();
    }

    private void DefaultModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || DefaultModeBox.SelectedIndex < 0) return;
        App.Settings.Current.DefaultMode = (FolderMode)DefaultModeBox.SelectedIndex;
        App.Settings.Save();
    }

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var theme = ThemeBox.SelectedIndex switch { 1 => "Light", 2 => "Dark", _ => "System" };
        App.Settings.Current.Theme = theme;
        App.Settings.Save();
        App.ApplyTheme(theme);
    }

    private void SettleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || SettleText == null) return;
        App.Settings.Current.SettleSeconds = (int)SettleSlider.Value;
        SettleText.Text = $"{App.Settings.Current.SettleSeconds} s";
        App.Settings.Save();
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { FileName = "sortwise-rules.json", Filter = "Sortwise rules (*.json)|*.json" };
        if (dlg.ShowDialog(App.Shell) != true) return;
        File.WriteAllText(dlg.FileName, App.Settings.ExportRules());
        Ui.Toast("Rules exported");
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Sortwise rules (*.json)|*.json" };
        if (dlg.ShowDialog(App.Shell) != true) return;
        try
        {
            App.Settings.ImportRules(File.ReadAllText(dlg.FileName));
            App.Organizer.Reload();
            Ui.Toast("Rules imported");
        }
        catch (Exception ex) { await Ui.Alert("Couldn't import", ex.Message); }
    }

    private void OpenData_Click(object sender, RoutedEventArgs e) => Ui.Open(AppPaths.Local);

    private void Author_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        Ui.Open(e.Uri.AbsoluteUri);
        e.Handled = true;
    }

    // Shown inside the app: handing a .txt to Windows depends on the user's default text app, which can silently fail.
    private async void Notices_Click(object sender, RoutedEventArgs e)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Assets", "THIRD-PARTY-NOTICES.txt");
        var text = File.Exists(file) ? File.ReadAllText(file) : "The licence notices file is missing from this install.";
        var view = new System.Windows.Controls.TextBox
        {
            Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 360, Width = 520,
            VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
        };
        System.Windows.Automation.AutomationProperties.SetName(view, "Licence notices");
        var box = new Wpf.Ui.Controls.MessageBox { Title = "Open-source licences", Content = view, CloseButtonText = "Close" };
        ((Window)box).Title = "Open-source licences";
        System.Windows.Automation.AutomationProperties.SetName(box, "Open-source licences");
        if (App.Shell != null) box.Owner = App.Shell;
        await box.ShowDialogAsync();
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        if (UpdateFeed.Length == 0) { UpdateText.Text = "You're on the latest version."; return; }
        try
        {
            UpdateButton.IsEnabled = false;
            var mgr = new UpdateManager(UpdateFeed);
            if (!mgr.IsInstalled) { UpdateText.Text = "Updates work in the installed version."; return; }
            UpdateText.Text = "Checking…";
            var info = await mgr.CheckForUpdatesAsync();
            if (info == null) { UpdateText.Text = "You're on the latest version."; return; }
            UpdateText.Text = $"Downloading {info.TargetFullRelease.Version}…";
            await mgr.DownloadUpdatesAsync(info);
            if (await Ui.Confirm("Update ready", $"Sortwise {info.TargetFullRelease.Version} is ready. Restart now?", "Restart"))
                mgr.ApplyUpdatesAndRestart(info);
            else UpdateText.Text = "The update installs next time Sortwise starts.";
        }
        catch (Exception ex) { UpdateText.Text = "Update check failed: " + ex.Message; }
        finally { UpdateButton.IsEnabled = true; }
    }
}
