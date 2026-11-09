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

api.MapGet("/scene/{id}", (string id) =>
    story.TryGet(id, out var scene) ? Results.Ok(scene.ToView()) : Results.NotFound());

// The solution oracle lives entirely server-side; the plaintext never leaves this process.
api.MapPost("/solve", (SolveRequest req) =>
{
    if (!story.TryGet(req.SceneId, out var scene) || scene.Puzzle is not { } puzzle)
        return Results.NotFound();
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
api.MapPost("/enigma", (EnigmaToolRequest req) =>
{
    if (!story.TryGet(req.SceneId, out var scene) || scene.Puzzle?.Cipher.Enigma is not { } settings)
        return Results.NotFound();
    if (req.Positions is null || req.Positions.Count != settings.Rotors.Count)
        return Results.BadRequest($"Expected {settings.Rotors.Count} rotor positions.");

    string decoded = Enigma.Transform(scene.Puzzle.Ciphertext, settings.WithPositions(req.Positions));
    return Results.Ok(new EnigmaToolResult(decoded));
});

app.MapFallbackToFile("index.html");

app.Run();
