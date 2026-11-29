using System.Windows;
using System.Windows.Input;
using Sortwise.Licensing;
using Wpf.Ui.Controls;

namespace Sortwise.UI.Pages;

public partial class LicensePage : IPage
{
    public LicensePage() => InitializeComponent();

    public void Refresh()
    {
        var st = App.License.State;
        bool store = App.License.IsStore;
        PriceText.Text = App.License.AppPrice;
        ProPriceText.Text = App.License.ProPrice;
        MachineText.Text = store ? "Bought through the Microsoft Store: purchases follow your Microsoft account." : $"PC id for support: {LicenseManager.MachineId[..12]}";

        bool licensed = st.Status == LicenseStatus.Licensed;
        bool basic = licensed && !st.IsPro;
        // Store version: no keys, so no key, activation or deactivation panels
        LicensedPanel.Visibility = licensed && !store ? Visibility.Visible : Visibility.Collapsed;
        ActivatePanel.Visibility = store || (licensed && !basic) ? Visibility.Collapsed : Visibility.Visible;
        BuyPanel.Visibility = licensed && !basic ? Visibility.Collapsed : Visibility.Visible;
        BasicCard.Visibility = basic ? Visibility.Collapsed : Visibility.Visible; // Basic owners only see the Pro upgrade
        BuyProButton.Content = basic ? "Upgrade to Pro" : "Buy Sortwise Pro";

        switch (st.Status)
        {
            case LicenseStatus.Licensed:
                StatusIcon.Symbol = SymbolRegular.ShieldCheckmark24;
                StatusTitle.Text = st.IsPro ? "Sortwise Pro is activated" : "Sortwise is activated";
                StatusText.Text = st.IsPro
                    ? "Every tool is unlocked. Thank you for supporting independent software — all future updates are included."
                    : "Sorting is unlocked. Upgrade to Pro for the Duplicate Finder, Storage Cleaner, Bulk Renamer, Image Tools and Drop Shelf.";
                KeyText.Text = st.MaskedKey;
                EmailText.Text = st.Email.Length > 0 ? $"Registered to {st.Email}" : "";
                break;
            case LicenseStatus.Trial:
                StatusIcon.Symbol = SymbolRegular.Clock24;
                StatusTitle.Text = $"Free trial — {st.TrialDaysLeft} day{(st.TrialDaysLeft == 1 ? "" : "s")} left";
                StatusText.Text = "Everything, including the Pro tools, is unlocked during the trial. Buy once to keep it.";
                break;
            default:
                StatusIcon.Symbol = SymbolRegular.LockClosed24;
                StatusTitle.Text = "Your trial has ended";
                StatusText.Text = "Your folders and rules are saved. Activate to switch sorting back on.";
                break;
        }
    }

    private async void Activate_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        ActivateButton.IsEnabled = false;
        Busy.Visibility = Visibility.Visible;
        try
        {
            var error = await App.License.ActivateAsync(KeyBox.Text);
            if (error != null)
            {
                ErrorText.Text = error;
                ErrorText.Visibility = Visibility.Visible;
            }
            else
            {
                KeyBox.Text = "";
                Ui.Toast("Sortwise is activated — thank you!");
            }
        }
        finally
        {
            ActivateButton.IsEnabled = true;
            Busy.Visibility = Visibility.Collapsed;
            Refresh();
        }
    }

    private void KeyBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) Activate_Click(sender, e);
    }

    private async void Deactivate_Click(object sender, RoutedEventArgs e)
    {
        if (!await Ui.Confirm("Deactivate this PC?", "Sorting stops here and the activation is freed so you can use your key on another PC.", "Deactivate")) return;
        DeactivateButton.IsEnabled = false;
        var error = await App.License.DeactivateAsync();
        DeactivateButton.IsEnabled = true;
        if (error != null) await Ui.Alert("Couldn't deactivate", error);
        else Ui.Toast("This PC is deactivated");
        Refresh();
    }

    private async void Buy_Click(object sender, RoutedEventArgs e)
    {
        if (!App.License.IsStore) { Ui.Open(LicenseConfig.BuyUrl); return; }
        bool pro = ReferenceEquals(sender, BuyProButton);
        var error = await App.License.BuyInStoreAsync(pro);
        if (error != null) await Ui.Alert("Purchase not completed", error);
        Refresh();
    }
}
