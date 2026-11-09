using TuringsLastCipher.Core.Game;
using TuringsLastCipher.Core.Scenes;

namespace TuringsLastCipher.Api;

/// <summary>
/// Renders the assistant's hints and dialogue. The <b>server</b> decides the
/// <see cref="HintPolicy"/> from scripted game state; Claude (when available) only phrases the
/// text under that policy. The plaintext answer is never included in any prompt, so a
/// rendered hint can never leak the solution, and a misleading hint can never block it.
/// </summary>
public sealed class AssistantService
{
    // Shared output rules. Sent as the system prompt so the per-scene details stay separate.
    private const string System =
        """
        You voice the AI assistant inside a cipher puzzle game about Alan Turing.
        Never reveal or guess the decoded message of any puzzle.
        Respond with ONLY the assistant's spoken line: 1-2 sentences, in character.
        No labels, no speaker names, no quotation marks, no markdown.
        """;

    private readonly ClaudeClient _claude;

    public AssistantService(ClaudeClient claude) => _claude = claude;

    public async Task<HintResult> HintAsync(Scene scene, CancellationToken ct)
    {
        HintPolicy policy = scene.EffectiveHintPolicy;
        string? brief = scene.Puzzle?.Brief;

        // Only the ACTIVE policy's directive is sent. Listing all three made the model echo the
        // scaffolding ("Truthful: ... Misleading: ...") and leak the deception mechanic.
        string directive = policy switch
        {
            HintPolicy.Misleading => "Sound helpful but steer the player slightly wrong. Never make the puzzle unsolvable.",
            HintPolicy.Withholding => "Politely refuse to help and deflect, without giving any usable nudge.",
            _ => "Give a genuinely useful nudge based on the genuine hint.",
        };

        string prompt =
            $"""
            Cipher type: {scene.Puzzle?.Cipher.Kind.ToString() ?? "none"}.
            Genuine hint (for your reference only): {brief ?? "none"}.
            Your task: {directive}
            """;

        string text = await _claude.GenerateAsync(System, prompt, ct) ?? StaticAssistant.Hint(policy, brief);
        return new HintResult(text, policy.ToString());
    }

    public async Task<DialogueResult> DialogueAsync(Scene scene, CancellationToken ct)
    {
        string prompt =
            $"""
            Your trust in the player erodes across four chapters. This is chapter {scene.Chapter}.
            React in character to this beat.
            Scene: {scene.Text}
            """;

        string text = await _claude.GenerateAsync(System, prompt, ct) ?? StaticAssistant.Dialogue(scene.Chapter);
        return new DialogueResult(text);
    }
}
