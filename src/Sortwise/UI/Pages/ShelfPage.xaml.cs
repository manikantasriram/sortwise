using System.Windows;

namespace Sortwise.UI.Pages;

public partial class ShelfPage : IPage
{
    public ShelfPage() => InitializeComponent();

    public void Refresh() =>
        HotkeyTitle.Text = HotKeys.ShelfRegistered ? $"Shortcut: {HotKeys.ShelfLabel}" : $"{HotKeys.ShelfLabel} is used by another app — open the shelf from here or the tray";

    private void Open_Click(object sender, RoutedEventArgs e) => ShelfWindow.Open();
}
