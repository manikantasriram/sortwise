using System.Runtime.InteropServices;
using System.Text;

namespace Sortwise.Core;

/// <summary>
/// True when Sortwise runs from its Microsoft Store (MSIX) package. Store rules and the package sandbox differ from
/// the website installer: no administrator rights, no self-registered startup entry or Explorer menu, and updates
/// come from the Store. Everything else is identical.
/// </summary>
public static class Packaging
{
    /// <summary>Tests only: force the Store behaviour on or off.</summary>
    public static bool? Override { get; set; }

    public static bool IsStore => Override ?? Detected.Value;

    private static readonly Lazy<bool> Detected = new(() =>
    {
        try
        {
            int len = 0;
            return GetCurrentPackageFullName(ref len, null) != AppModelErrorNoPackage;
        }
        catch { return false; } // API missing = not packaged
    });

    private const int AppModelErrorNoPackage = 15700;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, StringBuilder? name);
}
