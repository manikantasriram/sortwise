using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Interop;
using Windows.Services.Store;

namespace Sortwise.Licensing;

/// <summary>
/// Licensing for the Microsoft Store version. The Store price buys Sortwise (basic); Pro is a durable add-on whose
/// product id (InAppOfferToken) in Partner Center is <see cref="ProToken"/>. The Store runs the free trial, so no
/// licence key, licence server or local trial is used here. Only called when <see cref="Core.Packaging.IsStore"/>.
/// </summary>
[SupportedOSPlatform("windows10.0.10586.0")]
internal sealed class StoreLicensing
{
    public const string ProToken = "sortwise_pro";

    public sealed record Snapshot(bool Active, bool Trial, int TrialDaysLeft, bool Pro);

    private StoreContext? _ctx;
    public event Action? Changed;

    /// <summary>Price strings from the Store for the user's market, once loaded (null until then).</summary>
    public string? AppPrice { get; private set; }
    public string? ProPrice { get; private set; }

    private StoreContext Ctx
    {
        get
        {
            if (_ctx != null) return _ctx;
            _ctx = StoreContext.GetDefault();
            // Desktop apps must give the Store a window to parent its purchase dialog on.
            var hwnd = Application.Current?.MainWindow is { } w ? new WindowInteropHelper(w).Handle : IntPtr.Zero;
            if (hwnd == IntPtr.Zero) hwnd = GetActiveWindow();
            if (hwnd != IntPtr.Zero) WinRT.Interop.InitializeWithWindow.Initialize(_ctx, hwnd);
            _ctx.OfflineLicensesChanged += (_, _) => Changed?.Invoke();
            return _ctx;
        }
    }

    public async Task<Snapshot?> GetAsync()
    {
        try
        {
            var lic = await Ctx.GetAppLicenseAsync();
            bool pro = lic.AddOnLicenses.Values.Any(a => a.IsActive && string.Equals(a.InAppOfferToken, ProToken, StringComparison.OrdinalIgnoreCase));
            int days = lic.IsTrial ? (int)Math.Ceiling(Math.Max(0, lic.TrialTimeRemaining.TotalDays)) : 0;
            _ = LoadPricesAsync();
            return new Snapshot(lic.IsActive, lic.IsTrial, days, pro);
        }
        catch { return null; } // Store unreachable: caller keeps the last known state
    }

    private async Task LoadPricesAsync()
    {
        if (AppPrice != null && ProPrice != null) return;
        try
        {
            var app = await Ctx.GetStoreProductForCurrentAppAsync();
            if (app.Product != null) AppPrice = app.Product.Price.FormattedPrice;
            var pro = await FindProAsync();
            if (pro != null) ProPrice = pro.Price.FormattedPrice;
        }
        catch { }
    }

    private async Task<StoreProduct?> FindProAsync()
    {
        var r = await Ctx.GetAssociatedStoreProductsAsync(new[] { "Durable" });
        return r.Products.Values.FirstOrDefault(p => string.Equals(p.InAppOfferToken, ProToken, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Opens the Store purchase dialog. Returns null on success or cancel, otherwise a message for the user.</summary>
    public async Task<string?> BuyAsync(bool pro)
    {
        try
        {
            StoreProduct? product = pro ? await FindProAsync() : (await Ctx.GetStoreProductForCurrentAppAsync()).Product;
            if (product == null) return "Couldn't load this product from the Microsoft Store. Check your connection and try again.";
            var r = await product.RequestPurchaseAsync();
            return r.Status switch
            {
                StorePurchaseStatus.Succeeded or StorePurchaseStatus.AlreadyPurchased or StorePurchaseStatus.NotPurchased => null,
                StorePurchaseStatus.NetworkError => "Couldn't reach the Microsoft Store. Check your connection and try again.",
                _ => "The Microsoft Store couldn't complete the purchase. Please try again.",
            };
        }
        catch (Exception ex) { return "The Microsoft Store couldn't complete the purchase: " + ex.Message; }
        finally { Changed?.Invoke(); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetActiveWindow();
}
