using Microsoft.AspNetCore.HttpOverrides;
using TuringsLastCipher.Api;
using TuringsLastCipher.Core.Ciphers;

var builder = WebApplication.CreateBuilder(args);

// Local, never-committed overrides. Loaded in every environment (unlike appsettings.Production
// .json) so `dotnet run` picks up secrets too, and gitignored so they cannot leave the machine.
builder.Configuration.AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: true);

// Behind a reverse proxy every request appears to come from the proxy, which would collapse
// the whole internet into one rate limit bucket. Only enable this when a proxy really does sit
// in front: it makes X-Forwarded-For authoritative, and a directly exposed app could be spoofed.
bool trustProxy = builder.Configuration.GetValue("TRUST_PROXY", false);
if (trustProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownNetworks.Clear();
        o.KnownProxies.Clear();
    });
}

builder.Services.AddSingleton<StoryProvider>();
builder.Services.AddSingleton<AssistantService>();
builder.Services.AddSingleton<ClaudeClient>();
builder.Services.AddHttpClient(nameof(WebPurchase));
builder.Services.AddSingleton<WebPurchase>();
builder.Services.AddApiGate(builder.Configuration);

var app = builder.Build();

// Fail fast: load and validate story content before serving anything.
var story = app.Services.GetRequiredService<StoryProvider>().Story;

if (trustProxy)
    app.UseForwardedHeaders();

app.UseRateLimiter();

// Host the Blazor WebAssembly client from this same app.
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();

// The shared key is optional: unset means an open API (the public web build), set means only
// callers that ship the key — i.e. the native app — get through.
string? sharedKey = builder.Configuration["GAME_API_KEY"];
if (string.IsNullOrWhiteSpace(sharedKey))
    app.Logger.LogWarning("GAME_API_KEY is not set: /api is reachable by anyone. Rate limits still apply.");
else
    app.Logger.LogInformation("GAME_API_KEY is set: /api requires the {Header} header.", ApiGate.HeaderName);

var api = app.MapGroup("/api")
    .RequireRateLimiting(ApiGate.DefaultPolicy)
    .RequireSharedKey(sharedKey);

api.MapGet("/start", () => story.Get(story.StartId).ToView());

// Past the trial chapters, the web build serves scenes, answers and the Enigma tool only to a
// licensed browser (see WebPurchase). 402 is what the client turns into the unlock screen. The
// hint endpoints stay open: they reveal nothing without the ciphertext, and the packaged app,
// licensed by its store, calls them without a key.
api.MapGet("/scene/{id}", (string id, HttpRequest http, WebPurchase shop) =>
    !story.TryGet(id, out var scene) ? Results.NotFound()
    : !shop.MayPlay(scene, http) ? Results.StatusCode(StatusCodes.Status402PaymentRequired)
    : Results.Ok(scene.ToView()));

// A written-down resume code → the scene it continues at. Only an id comes back; the scene itself
// is still fetched through /scene, so the licence check applies as usual.
api.MapGet("/resume/{code}", (string code) =>
    story.TryResume(code, out var scene) ? Results.Ok(new ResumeResult(scene.Id)) : Results.NotFound());

// The solution oracle lives entirely server-side; the plaintext never leaves this process.
api.MapPost("/solve", (SolveRequest req, HttpRequest http, WebPurchase shop) =>
{
    if (!story.TryGet(req.SceneId, out var scene) || scene.Puzzle is not { } puzzle)
        return Results.NotFound();
    if (!shop.MayPlay(scene, http))
        return Results.StatusCode(StatusCodes.Status402PaymentRequired);
    bool solved = puzzle.IsSolvedBy(req.Answer ?? string.Empty);
    return Results.Ok(new SolveResult(solved, solved ? puzzle.Next : null));
});

// These two reach Claude, so they carry the tighter per-minute window plus a daily ceiling
// rather than the group's limit.
api.MapPost("/hint", async (HintRequest req, AssistantService assistant, CancellationToken ct) =>
    story.TryGet(req.SceneId, out var scene)
        ? Results.Ok(await assistant.HintAsync(scene, ct))
        : Results.NotFound())
    .RequireRateLimiting(ApiGate.LlmPolicy)
    .RequireDailyQuota();

api.MapPost("/dialogue", async (DialogueRequest req, AssistantService assistant, CancellationToken ct) =>
    story.TryGet(req.SceneId, out var scene)
        ? Results.Ok(await assistant.DialogueAsync(scene, ct))
        : Results.NotFound())
    .RequireRateLimiting(ApiGate.LlmPolicy)
    .RequireDailyQuota();

// Frequency analysis is a player tool, computed by Core (never the LLM).
api.MapPost("/frequency", (FrequencyRequest req) =>
    Results.Ok(FrequencyAnalysis.Ranked(req.Text ?? string.Empty)
        .Select(e => new { Letter = e.Letter.ToString(), e.Count })));

// Enigma decode tool: run the puzzle's ciphertext through the machine with the player's chosen
// rotor positions. The secret rings stay server-side; readable output means the dials are right.
api.MapPost("/enigma", (EnigmaToolRequest req, HttpRequest http, WebPurchase shop) =>
{
    if (!story.TryGet(req.SceneId, out var scene) || scene.Puzzle?.Cipher.Enigma is not { } settings)
        return Results.NotFound();
    if (!shop.MayPlay(scene, http))
        return Results.StatusCode(StatusCodes.Status402PaymentRequired);
    if (req.Positions is null || req.Positions.Count != settings.Rotors.Count)
        return Results.BadRequest($"Expected {settings.Rotors.Count} rotor positions.");

    string decoded = Enigma.Transform(scene.Puzzle.Ciphertext, settings.WithPositions(req.Positions));
    return Results.Ok(new EnigmaToolResult(decoded));
});

// ---- Buying the full game in the browser (PayPal). All three answer 404 while it is not configured.

api.MapGet("/purchase/offer", (WebPurchase shop) =>
    shop.PriceLabel is { } price && shop.Enabled ? Results.Ok(new OfferResult(price)) : Results.NotFound());

// PayPal sends the player back to /?scene=<id>&token=<order id>; the client claims the order and
// continues at that scene. Cancelling returns to the same scene's unlock screen.
api.MapPost("/purchase", async (PurchaseRequest req, HttpRequest http, WebPurchase shop, CancellationToken ct) =>
{
    if (!shop.Enabled || !story.TryGet(req.SceneId, out _))
        return Results.NotFound();

    string back = $"{http.Scheme}://{http.Host}{http.PathBase}/?scene={Uri.EscapeDataString(req.SceneId)}";
    string? url = await shop.StartAsync(back, back + "&cancelled=1", ct);
    return url is null ? Results.StatusCode(StatusCodes.Status502BadGateway) : Results.Ok(new PurchaseStarted(url));
})
    .RequireRateLimiting(ApiGate.PaymentPolicy);

// Takes the order id from the PayPal return, or the transaction id from a PayPal receipt.
api.MapPost("/purchase/claim", async (ClaimRequest req, WebPurchase shop, CancellationToken ct) =>
{
    if (!shop.Enabled)
        return Results.NotFound();
    string? key = await shop.ClaimAsync(req.Code ?? string.Empty, ct);
    return key is null ? Results.UnprocessableEntity() : Results.Ok(new LicenseResult(key));
})
    .RequireRateLimiting(ApiGate.PaymentPolicy);

app.MapFallbackToFile("index.html");

app.Run();
