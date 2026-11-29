using System.Windows;
using Sortwise.Licensing;

namespace Sortwise.UI.Pages;

/// <summary>Shown in place of a Pro tool when the licence is Basic (or the trial has ended).</summary>
public partial class UpsellPage : IPage
{
    public string Key { get; }

    public UpsellPage(string key)
    {
        InitializeComponent();
        Key = key;
        var (title, text, icon) = key switch
        {
            "duplicates" => ("Duplicate Finder", "Find exact copies and look-alike photos across any folder or drive, and free gigabytes in one click.", "DocumentCopy24"),
            "cleaner" => ("Storage Cleaner", "Big files, forgotten downloads, old installers and temp junk — found and cleaned safely.", "Broom24"),
            "rename" => ("Bulk Renamer", "Rename hundreds of files with patterns, numbering and find & replace, with a live preview and undo.", "Rename24"),
            "images" => ("Image Tools", "Convert HEIC to JPG, resize and compress photos, and strip hidden location data in batches.", "ImageEdit24"),
            "pdf" => ("PDF Tools", "Merge PDFs and turn scans, receipts and photos into a single PDF in the order you choose.", "DocumentPdf24"),
            _ => ("Drop Shelf", "A floating tray to collect files from anywhere and drop them together — one shortcut away.", "BoxMultipleArrowLeft24"),
        };
        FeatureTitle.Text = $"{title} is part of Pro";
        FeatureText.Text = text;
        FeatureIcon.Symbol = Ui.Icon(icon);
        BuyButton.Content = $"Get Pro — {App.License.ProPrice}";
        if (App.License.IsStore) KeyButton.Content = "See plans"; // Store version has no keys
    }

    public void Refresh() { }

    private async void Buy_Click(object sender, RoutedEventArgs e)
    {
        if (!App.License.IsStore) { Ui.Open(LicenseConfig.BuyUrl); return; }
        var error = await App.License.BuyInStoreAsync(pro: true);
        if (error != null) await Ui.Alert("Purchase not completed", error);
    }
    private void Key_Click(object sender, RoutedEventArgs e) => App.Shell?.Navigate("license");
}
