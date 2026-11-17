using TuringsLastCipher.Ui;
using Windows.Services.Store;

namespace TuringsLastCipher.Maui;

/// <summary>
/// Microsoft Store licence for the Windows build. The listing offers an unlimited free trial
/// (set in Partner Center → Pricing); a trial licence plays up to <see cref="Trial.LastFreeChapter"/>
/// and the unlock screen buys the app itself through the Store.
/// </summary>
public sealed class StoreLicense : ILicense
{
    /// <summary>The app's own Store ID (Partner Center → Product identity).</summary>
    private const string StoreId = "9PCNZL4TJWLM";

    private StoreContext? _context;
    private bool _owned;

    public async Task<bool> IsFullVersionAsync()
    {
        if (_owned) return true;

#if DEBUG
        // Lets the unlock screen be tried out locally: set TLC_FORCE_TRIAL=1 before launching.
        if (Environment.GetEnvironmentVariable("TLC_FORCE_TRIAL") == "1") return false;
#endif

        try
        {
            StoreAppLicense license = await MainThread.InvokeOnMainThreadAsync(() => Context().GetAppLicenseAsync().AsTask());

            // Only a Store-issued trial licence restricts the game. The full licence, a sideloaded
            // or dev build without any Store licence, and every error play in full: locking out a
            // paying customer is worse than letting a free copy slip through.
            _owned = !(license.IsActive && license.IsTrial);
        }
        catch
        {
            _owned = true;
        }

        return _owned;
    }

    /// <summary>The Store sells, prices and restores (per Microsoft account) the app itself.</summary>
    public bool IsDirectSale => false;

    public Task<string?> PriceAsync() => Task.FromResult<string?>(null);

    public Task<bool> RestoreAsync(string receiptCode) => IsFullVersionAsync();

    public async Task<bool> PurchaseAsync(string resumeSceneId)
    {
        try
        {
            StorePurchaseResult result = await MainThread.InvokeOnMainThreadAsync(() => Context().RequestPurchaseAsync(StoreId).AsTask());
            if (result.Status is StorePurchaseStatus.Succeeded or StorePurchaseStatus.AlreadyPurchased)
            {
                _owned = true;
                return true;
            }
        }
        catch
        {
            // Fall through: re-reading the licence below is the honest answer either way.
        }

        return await IsFullVersionAsync();
    }

    /// <summary>
    /// A desktop (WinUI) app has no CoreWindow, so the Store's purchase dialog must be bound to
    /// the app window explicitly or it fails to appear.
    /// </summary>
    private StoreContext Context()
    {
        if (_context is not null) return _context;

        _context = StoreContext.GetDefault();
        if (Application.Current?.Windows.FirstOrDefault()?.Handler?.PlatformView is MauiWinUIWindow window)
            WinRT.Interop.InitializeWithWindow.Initialize(_context, window.WindowHandle);

        return _context;
    }
}
