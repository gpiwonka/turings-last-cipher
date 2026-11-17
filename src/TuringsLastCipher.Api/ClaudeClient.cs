using Anthropic;
using Anthropic.Models.Beta.Messages;

namespace TuringsLastCipher.Api;

/// <summary>
/// Thin server-side proxy to the Claude API. The API key lives only here (configuration) and
/// never reaches the client. Every call is best-effort: any failure — missing key, network
/// error, refusal, bad response — returns null so callers fall back to static text and the
/// game stays fully playable offline.
/// </summary>
/// <remarks>
/// Key and model are read from <see cref="IConfiguration"/> on every call, and
/// appsettings*.json reload on change, so swapping the key in appsettings.Production.json takes
/// effect without restarting the app.
/// </remarks>
public sealed class ClaudeClient
{
    public const string DefaultModel = "claude-opus-5-5";

    private readonly IConfiguration _config;
    private readonly ILogger<ClaudeClient> _log;
    private readonly object _gate = new();
    private AnthropicClient? _client;
    private string? _clientKey;

    public ClaudeClient(IConfiguration config, ILogger<ClaudeClient> log)
    {
        _config = config;
        _log = log;
    }

    private string? ApiKey => _config["ANTHROPIC_API_KEY"];
    private string Model => _config["ANTHROPIC_MODEL"] is { Length: > 0 } m ? m : DefaultModel;

    public bool Enabled => !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>Render a short line from a prompt, or null if Claude is unavailable or errors out.</summary>
    public async Task<string?> GenerateAsync(string system, string prompt, CancellationToken ct)
    {
        AnthropicClient? client = GetClient();
        if (client is null) return null;

        string model = Model;
        // Haiku has no server-side fallback and would reject the parameter with a 400.
        bool fallback = !model.StartsWith("claude-haiku", StringComparison.Ordinal);

        try
        {
            BetaMessage response = await client.Beta.Messages.Create(new MessageCreateParams
            {
                Model = model,
                // 1-2 sentence flavor lines: low effort keeps thinking (which can't be switched
                // off on current models) short, and the cap leaves room for it plus the line.
                MaxTokens = 2048,
                OutputConfig = new BetaOutputConfig { Effort = Effort.Low },
                // If a safety classifier declines, the server re-serves the request on a
                // suitable model inside the same call instead of returning nothing.
                Betas = fallback ? ["server-side-fallback-2026-07-01"] : null,
                Fallbacks = fallback ? (BetaFallbacksParam)new Default() : null,
                System = system,
                Messages = [new BetaUserMessageParam { Content = prompt }],
            }, ct);

            if (response.StopReason == "refusal")
            {
                _log.LogWarning("Claude declined the request; falling back to static text.");
                return null;
            }

            string text = string.Concat(response.Content
                .Select(b => b.Value)
                .OfType<BetaTextBlock>()
                .Select(t => t.Text)).Trim();

            return text.Length == 0 ? null : text;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Claude call failed; falling back to static text.");
            return null;
        }
    }

    /// <summary>One client per key; rebuilt only when the configured key changes.</summary>
    private AnthropicClient? GetClient()
    {
        string? key = ApiKey;
        if (string.IsNullOrWhiteSpace(key)) return null;

        lock (_gate)
        {
            if (_client is null || _clientKey != key)
            {
                _client = new AnthropicClient { ApiKey = key };
                _clientKey = key;
            }
            return _client;
        }
    }
}
