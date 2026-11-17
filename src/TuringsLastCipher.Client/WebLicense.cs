using System.Net.Http.Json;
using Microsoft.JSInterop;
using TuringsLastCipher.Ui;

namespace TuringsLastCipher.Client;

/// <summary>
/// The browser's licence. The server is the authority — it answers 402 for a scene past the
/// trial unless the request carries a valid key — so this class only keeps that key (in
/// <c>localStorage</c>, so it survives a reload) and runs the PayPal round trip that earns it.
/// When the server has no PayPal configured it never answers 402, and none of this shows.
/// </summary>
public sealed class WebLicense : ILicense
{
    private const string StorageKey = "tlc-license";

    private readonly HttpClient _http;
    private readonly IJSRuntime _js;

    public WebLicense(HttpClient http, IJSRuntime js)
    {
        _http = http;
        _js = js;
    }

    /// <summary>Sent as <c>X-License</c> by <see cref="LicenseHeaderHandler"/>.</summary>
    public string? Key { get; private set; }

    public bool IsDirectSale => true;

    /// <summary>Reads a stored key. Called once before the app starts rendering.</summary>
    public async Task LoadAsync()
    {
        try
        {
            Key = await _js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
        }
        catch (JSException)
        {
            // Storage blocked (private mode, site data disabled): the player can still restore
            // from the receipt; it just will not outlive the tab.
        }
    }

    /// <summary>The server decides; a locked scene arrives as <see cref="TrialLockedException"/>.</summary>
    public Task<bool> IsFullVersionAsync() => Task.FromResult(true);

    public async Task<string?> PriceAsync()
    {
        using var resp = await _http.GetAsync("api/purchase/offer");
        return resp.IsSuccessStatusCode ? (await resp.Content.ReadFromJsonAsync<Offer>())?.Price : null;
    }

    public async Task<bool> PurchaseAsync(string resumeSceneId)
    {
        using var resp = await _http.PostAsJsonAsync("api/purchase", new { sceneId = resumeSceneId });
        if (!resp.IsSuccessStatusCode) return false;

        string? url = (await resp.Content.ReadFromJsonAsync<Started>())?.Url;
        if (url is null) return false;

        await _js.InvokeVoidAsync("location.assign", url);

        // The page is unloading. Keep the buttons disabled meanwhile; if the navigation somehow
        // never happens, give the screen back after a while.
        await Task.Delay(TimeSpan.FromSeconds(20));
        return false;
    }

    public async Task<bool> RestoreAsync(string receiptCode)
    {
        using var resp = await _http.PostAsJsonAsync("api/purchase/claim", new { code = receiptCode });
        if (!resp.IsSuccessStatusCode) return false;

        string? key = (await resp.Content.ReadFromJsonAsync<Licence>())?.Key;
        if (key is null) return false;

        Key = key;
        try
        {
            await _js.InvokeVoidAsync("localStorage.setItem", StorageKey, key);
        }
        catch (JSException)
        {
            // See LoadAsync: unlocked for this tab only.
        }
        return true;
    }

    private sealed record Offer(string Price);
    private sealed record Started(string Url);
    private sealed record Licence(string Key);
}

/// <summary>Adds the licence key to every request the game makes to its own server.</summary>
public sealed class LicenseHeaderHandler : DelegatingHandler
{
    private readonly WebLicense _license;

    public LicenseHeaderHandler(WebLicense license, HttpMessageHandler inner) : base(inner) => _license = license;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (_license.Key is { } key)
            request.Headers.TryAddWithoutValidation("X-License", key);
        return base.SendAsync(request, ct);
    }
}
