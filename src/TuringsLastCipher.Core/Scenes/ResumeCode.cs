using System.Text;

namespace TuringsLastCipher.Core.Scenes;

/// <summary>
/// A short code a player can write down to continue at a scene on any device — the old
/// console "password save". It is derived from the scene id alone, so the server, the offline
/// app and every future build agree on it without storing anything, and adding scenes never
/// changes the codes of existing ones.
///
/// <para>Not a secret and not a gate: a code only says where to continue. Chapters past the
/// trial stay locked by the licence check, whatever code is entered.</para>
/// </summary>
public static class ResumeCode
{
    /// <summary>32 symbols without the look-alikes 0/O and 1/I, so a handwritten code reads back.</summary>
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private const int Length = 6;

    /// <summary>The code for a scene, formatted for display as <c>XXX-XXX</c>.</summary>
    public static string For(string sceneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        // FNV-1a: stable across runtimes and processes, unlike string.GetHashCode.
        ulong hash = 14695981039346656037;
        foreach (byte b in Encoding.UTF8.GetBytes("tlc-resume:" + sceneId))
        {
            hash ^= b;
            hash *= 1099511628211;
        }

        var code = new StringBuilder(Length + 1);
        for (int i = 0; i < Length; i++)
        {
            if (i == Length / 2) code.Append('-');
            code.Append(Alphabet[(int)(hash & 31)]);
            hash >>= 5;
        }
        return code.ToString();
    }

    /// <summary>Uppercases and drops everything but letters and digits, so "k7m q2p" matches "K7M-Q2P".</summary>
    public static string Normalize(string? code) =>
        string.Concat((code ?? string.Empty).Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();

    public static bool Matches(string sceneId, string? code) =>
        Normalize(code) is { Length: Length } entered && Normalize(For(sceneId)) == entered;
}
