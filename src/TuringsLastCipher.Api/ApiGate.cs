using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;

namespace TuringsLastCipher.Api;

/// <summary>
/// Access control for <c>/api/*</c>. Two separate concerns:
///
/// <para><b>Rate limiting</b> caps the damage anyone can do. The endpoints worth protecting are
/// <c>/api/hint</c> and <c>/api/dialogue</c> — they spend real money on the Claude API — so they
/// carry both a tight per-minute window and a per-day ceiling. A player puzzling over a cipher
/// needs a few hints a minute; only a script needs thousands a day.</para>
///
/// <para><b>The shared key</b> keeps casual traffic out. It is a speed bump, not a lock: the key
/// ships inside the app package and can be extracted from an APK or read off the wire with a
/// proxy. Do not treat it as authentication, and never let it guard anything that matters.</para>
/// </summary>
public static class ApiGate
{
    public const string HeaderName = "X-Api-Key";

    /// <summary>Rate limit policy for ordinary game endpoints.</summary>
    public const string DefaultPolicy = "api";

    /// <summary>Per-minute policy for the endpoints that call Claude.</summary>
    public const string LlmPolicy = "api-llm";

    /// <summary>Per-minute policy for the purchase endpoints, which call PayPal and verify receipts.</summary>
    public const string PaymentPolicy = "api-pay";

    public static void AddApiGate(this IServiceCollection services, IConfiguration config)
    {
        int perMinute = config.GetValue("LLM_PER_MINUTE", 5);
        int perDay = config.GetValue("LLM_PER_DAY", 200);

        services.AddSingleton(new DailyQuota(perDay));

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Generous for a human playing quickly, useless for scraping the story graph.
            options.AddPolicy(DefaultPolicy, ctx => Window(ctx, permitLimit: 120));

            options.AddPolicy(LlmPolicy, ctx => Window(ctx, permitLimit: perMinute));

            // Enough to retry a failed checkout; too few to guess transaction ids.
            options.AddPolicy(PaymentPolicy, ctx => Window(ctx, permitLimit: 5));
        });
    }

    private static RateLimitPartition<string> Window(HttpContext ctx, int permitLimit) =>
        RateLimitPartition.GetFixedWindowLimiter(
            ClientKey(ctx),
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(1)
            });

    private static string ClientKey(HttpContext ctx) =>
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    /// <summary>
    /// Rejects requests without the shared key. Returns the group unchanged when no key is
    /// configured, so local development and the public web build stay open.
    /// </summary>
    public static RouteGroupBuilder RequireSharedKey(this RouteGroupBuilder group, string? expectedKey)
    {
        if (string.IsNullOrWhiteSpace(expectedKey))
            return group;

        byte[] expected = Encoding.UTF8.GetBytes(expectedKey);

        group.AddEndpointFilter(async (ctx, next) =>
        {
            string? provided = ctx.HttpContext.Request.Headers[HeaderName];
            if (provided is null ||
                !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(provided), expected))
            {
                return Results.StatusCode(StatusCodes.Status401Unauthorized);
            }
            return await next(ctx);
        });

        return group;
    }

    /// <summary>
    /// Adds the per-day ceiling on top of the per-minute window. The rate limiter middleware
    /// applies only one policy per endpoint, so the daily budget lives here as a filter instead.
    /// </summary>
    public static RouteHandlerBuilder RequireDailyQuota(this RouteHandlerBuilder builder) =>
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var quota = ctx.HttpContext.RequestServices.GetRequiredService<DailyQuota>();
            if (!quota.TryConsume(ClientKey(ctx.HttpContext)))
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            return await next(ctx);
        });
}

/// <summary>
/// A per-caller budget that resets at UTC midnight. Deliberately in-memory and per-instance:
/// this bounds a runaway bill, it is not an accounting ledger, and a restart simply forgives.
/// (Unrelated to the "no date gates" rule — this gates spending, never story progression.)
/// </summary>
public sealed class DailyQuota
{
    private readonly int _limit;
    private readonly Lock _sync = new();
    private readonly Dictionary<string, int> _counts = new(StringComparer.Ordinal);
    private DateOnly _day = DateOnly.FromDateTime(DateTime.UtcNow);

    public DailyQuota(int limit) => _limit = limit;

    public bool TryConsume(string key)
    {
        lock (_sync)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (today != _day)
            {
                // A new day: drop yesterday's counters, which also bounds memory growth.
                _day = today;
                _counts.Clear();
            }

            _counts.TryGetValue(key, out int used);
            if (used >= _limit)
                return false;

            _counts[key] = used + 1;
            return true;
        }
    }
}
