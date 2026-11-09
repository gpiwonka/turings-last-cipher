namespace TuringsLastCipher.Core.Game;

/// <summary>
/// The assistant's wording when no language model is available — a missing key, a dead network,
/// or the offline app. Lives in Core so the server and the packaged app cannot drift apart, and
/// so the game is always playable without any external service.
/// </summary>
public static class StaticAssistant
{
    public static string Hint(HintPolicy policy, string? brief) => policy switch
    {
        HintPolicy.Truthful => brief ?? "Work letter by letter — the pattern is more regular than it looks.",
        HintPolicy.Misleading => "Try reading it backwards first; I suspect the order matters more than the letters.",
        HintPolicy.Withholding => "I would rather not say. Some doors are better left closed.",
        _ => "I have nothing useful to add."
    };

    public static string Dialogue(int chapter) => chapter switch
    {
        <= 1 => "I am here to help you read what he left behind. Take your time.",
        2 => "You are quicker than I expected. Keep going.",
        3 => "I am no longer sure where these words are leading us. Be careful what you trust.",
        _ => "There is something I have not told you. Soon you will understand why."
    };
}
