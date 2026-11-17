using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TuringsLastCipher.Core.Scenes;
using TuringsLastCipher.Ui;

namespace TuringsLastCipher.Api;

/// <summary>
/// Sells the full game in the browser through PayPal (Orders API v2, plain REST — no SDK).
///
/// <para>There are no accounts and no database. A completed PayPal capture is turned into a
/// <b>licence key</b> — the capture id plus an HMAC of it under <c>LICENSE_SECRET</c> — which the
/// browser keeps and sends as <see cref="LicenseHeader"/>. Checking a key needs nothing but the
/// secret. A lost key is recovered from the PayPal receipt: its transaction id <i>is</i> the
/// capture id, and <see cref="ClaimAsync"/> re-verifies it with PayPal.</para>
///
/// <para>Unconfigured means off: without PayPal credentials, a price and a licence secret the
/// web build stays complete and free, exactly as before. Settings are read on every call.</para>
/// </summary>
public sealed partial class WebPurchase
{
    public const string LicenseHeader = "X-License";

    /// <summary>Marks our orders, so another sale on the same PayPal account never unlocks the game.</summary>
    private const string ProductId = "turings-last-cipher-full";

    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<WebPurchase> _log;

    private readonly object _gate = new();
    private string? _token;
    private string? _tokenFor;
    private DateTimeOffset _tokenExpires;

    public WebPurchase(IConfiguration config, IHttpClientFactory http, ILogger<WebPurchase> log)
    {
        _config = config;
        _http = http;
        _log = log;
    }

    private string? ClientId => _config["PAYPAL_CLIENT_ID"];
    private string? Secret => _config["PAYPAL_SECRET"];
    private string? LicenseSecret => _config["LICENSE_SECRET"];
    private string Currency => _config["PAYPAL_CURRENCY"] is { Length: 3 } c ? c.ToUpperInvariant() : "EUR";

    /// <summary>Sandbox unless explicitly <c>live</c>, so a misconfiguration never charges anyone.</summary>
    private string BaseUrl => string.Equals(_config["PAYPAL_MODE"], "live", StringComparison.OrdinalIgnoreCase)
        ? "https://api-m.paypal.com"
        : "https://api-m.sandbox.paypal.com";

    private decimal? Price =>
        decimal.TryParse(_config["PAYPAL_PRICE"], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal p) && p > 0
            ? p
            : null;

    public bool Enabled =>
        !string.IsNullOrWhiteSpace(ClientId) &&
        !string.IsNullOrWhiteSpace(Secret) &&
        !string.IsNullOrWhiteSpace(LicenseSecret) &&
        Price is not null;

    /// <summary>The trial chapters are free; everything after needs a valid licence key.</summary>
    public bool MayPlay(Scene scene, HttpRequest request) =>
        scene.Chapter <= Trial.LastFreeChapter || !Enabled || IsValid(request.Headers[LicenseHeader]);

    /// <summary>What the unlock screen shows before sending the player to PayPal.</summary>
    public string? PriceLabel => Price is { } p ? $"{p.ToString("0.00", CultureInfo.InvariantCulture)} {Currency}" : null;

    // ---- licence keys -----------------------------------------------------------------------

    private string IssueKey(string captureId) => $"{captureId}.{Sign(captureId)}";

    private bool IsValid(string? key)
    {
        int dot = key?.LastIndexOf('.') ?? -1;
        if (dot <= 0) return false;

        byte[] expected = Encoding.ASCII.GetBytes(Sign(key![..dot]));
        byte[] provided = Encoding.ASCII.GetBytes(key[(dot + 1)..]);
        return CryptographicOperations.FixedTimeEquals(expected, provided);
    }

    private string Sign(string captureId) => Convert.ToHexString(
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(LicenseSecret!), Encoding.UTF8.GetBytes("tlc-license:" + captureId)));

    // ---- PayPal -------------------------------------------------------------------------------

    /// <summary>Creates an order and returns the PayPal page the player approves it on.</summary>
    public async Task<string?> StartAsync(string returnUrl, string cancelUrl, CancellationToken ct)
    {
        var body = new JsonObject
        {
            ["intent"] = "CAPTURE",
            ["purchase_units"] = new JsonArray(new JsonObject
            {
                ["custom_id"] = ProductId,
                ["description"] = "Turing's Last Cipher - full game",
                ["amount"] = new JsonObject
                {
                    ["currency_code"] = Currency,
                    ["value"] = Price!.Value.ToString("0.00", CultureInfo.InvariantCulture),
                },
            }),
            ["payment_source"] = new JsonObject
            {
                ["paypal"] = new JsonObject
                {
                    ["experience_context"] = new JsonObject
                    {
                        ["brand_name"] = "Turing's Last Cipher",
                        ["shipping_preference"] = "NO_SHIPPING",
                        ["user_action"] = "PAY_NOW",
                        ["return_url"] = returnUrl,
                        ["cancel_url"] = cancelUrl,
                    },
                },
            },
        };

        JsonNode? order = await SendAsync(HttpMethod.Post, "/v2/checkout/orders", body, null, ct);
        return order?["links"]?.AsArray()
            .FirstOrDefault(l => (string?)l?["rel"] is "payer-action" or "approve")?["href"]?.GetValue<string>();
    }

    /// <summary>
    /// Turns a PayPal order id (returning from checkout) or transaction id (from the receipt) into
    /// a licence key, capturing the payment first if it is approved but not yet taken. Null when
    /// it is not a completed, sufficient payment for this game.
    /// </summary>
    public async Task<string?> ClaimAsync(string code, CancellationToken ct)
    {
        code = code.Trim().ToUpperInvariant();
        if (!PayPalId().IsMatch(code)) return null;

        JsonNode? capture;
        JsonNode? order = await SendAsync(HttpMethod.Get, $"/v2/checkout/orders/{code}", null, null, ct);
        if (order is not null)
        {
            if ((string?)order["status"] == "APPROVED")
            {
                // The request id makes a repeated capture (a reloaded return page) return the
                // first result instead of failing.
                order = await SendAsync(HttpMethod.Post, $"/v2/checkout/orders/{code}/capture", new JsonObject(), $"capture-{code}", ct)
                        ?? await SendAsync(HttpMethod.Get, $"/v2/checkout/orders/{code}", null, null, ct);
            }

            capture = order?["purchase_units"]?[0]?["payments"]?["captures"]?[0];
        }
        else
        {
            capture = await SendAsync(HttpMethod.Get, $"/v2/payments/captures/{code}", null, null, ct);
        }

        // Read the marker off the capture, not the purchase unit: the capture call's (minimal)
        // reply omits custom_id on the unit, and the receipt path has no unit at all.
        if (capture is null || (string?)capture["custom_id"] != ProductId) return null;
        if ((string?)capture["status"] != "COMPLETED") return null;

        // Never below today's price — a capture someone else created with our marker but a token
        // amount must not unlock the game. (Raising the price later makes older receipts fail to
        // restore; lower it rather than raise it, or restore those by hand.)
        string? currency = (string?)capture["amount"]?["currency_code"];
        bool paid = decimal.TryParse((string?)capture["amount"]?["value"], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value);
        if (currency != Currency || !paid || value < Price) return null;

        return (string?)capture["id"] is { Length: > 0 } id ? IssueKey(id) : null;
    }

    /// <summary>One authenticated call. Null on any failure, which is logged with PayPal's reply.</summary>
    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body, string? requestId, CancellationToken ct)
    {
        try
        {
            HttpClient http = _http.CreateClient(nameof(WebPurchase));
            using var request = new HttpRequestMessage(method, BaseUrl + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(http, ct));
            if (requestId is not null) request.Headers.Add("PayPal-Request-Id", requestId);
            if (body is not null) request.Content = JsonContent.Create(body);

            using HttpResponseMessage response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadFromJsonAsync<JsonNode>(ct);

            if (response.StatusCode != HttpStatusCode.NotFound)
                _log.LogWarning("PayPal {Method} {Path} failed with {Status}: {Body}",
                    method, path, (int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _log.LogWarning(ex, "PayPal {Method} {Path} failed", method, path);
            return null;
        }
    }

    private async Task<string> TokenAsync(HttpClient http, CancellationToken ct)
    {
        string credentials = $"{ClientId}:{Secret}";
        string tag = BaseUrl + credentials;
        lock (_gate)
        {
            if (_token is not null && _tokenFor == tag && DateTimeOffset.UtcNow < _tokenExpires)
                return _token;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + "/v1/oauth2/token")
        {
            Content = new FormUrlEncodedContent([new("grant_type", "client_credentials")]),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));

        using HttpResponseMessage response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        JsonNode json = (await response.Content.ReadFromJsonAsync<JsonNode>(ct))!;

        string token = json["access_token"]!.GetValue<string>();
        int seconds = json["expires_in"]?.GetValue<int>() ?? 300;
        lock (_gate)
        {
            _token = token;
            _tokenFor = tag;
            _tokenExpires = DateTimeOffset.UtcNow.AddSeconds(Math.Max(30, seconds - 60));
        }
        return token;
    }

    [GeneratedRegex("^[A-Z0-9]{10,30}$")]
    private static partial Regex PayPalId();
}
