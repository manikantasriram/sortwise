using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace Sortwise.UI;

/// <summary>Global shortcut Ctrl + Alt + D toggles the Drop Shelf from anywhere in Windows.</summary>
public static class HotKeys
{
    public const string ShelfLabel = "Ctrl + Alt + D";
    private const int ShelfId = 0x5357;
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000, VK_D = 0x44;
    private const int WM_HOTKEY = 0x0312;

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private static HwndSource? _src;
    public static bool ShelfRegistered { get; private set; }

    public static void Register()
    {
        if (_src != null) return;
        _src = new HwndSource(new HwndSourceParameters("SortwiseHotKeys") { Width = 0, Height = 0, WindowStyle = 0, ParentWindow = new IntPtr(-3) }); // message-only window
        _src.AddHook(Hook);
        ShelfRegistered = RegisterHotKey(_src.Handle, ShelfId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_D);
    }

    public static void Unregister()
    {
        if (_src == null) return;
        UnregisterHotKey(_src.Handle, ShelfId);
        _src.Dispose();
        _src = null;
    }

    private static IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == ShelfId)
        {
            handled = true;
            if (App.License.State.IsPro) ShelfWindow.Toggle();
            else App.ShowMain("shelf");
        }
        return IntPtr.Zero;
    }
}
