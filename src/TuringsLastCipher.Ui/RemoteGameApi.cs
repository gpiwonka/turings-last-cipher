using System.Net.Http.Json;

namespace TuringsLastCipher.Ui;

/// <summary>
/// Plays the game against the server: all puzzle truth stays there and the plaintext never
/// reaches this process. Used by the web build. Paths are relative, so the host decides the base
/// address — same-origin for the browser client.
/// </summary>
public sealed class RemoteGameApi : IGameApi
{
    private readonly HttpClient _http;

    public RemoteGameApi(HttpClient http) => _http = http;

    public Task<SceneView?> StartAsync()
        => _http.GetFromJsonAsync<SceneView>("api/start");

    public async Task<SceneView?> SceneAsync(string id)
    {
        using var resp = await _http.GetAsync($"api/scene/{Uri.EscapeDataString(id)}");
        if (resp.StatusCode == System.Net.HttpStatusCode.PaymentRequired)
            throw new TrialLockedException();
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
            return null;
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<SceneView>();
    }

    public async Task<string?> ResumeAsync(string code)
    {
        string normalized = UrlSafe(code);
        if (normalized.Length == 0) return null;
        using var resp = await _http.GetAsync($"api/resume/{normalized}");
        return resp.IsSuccessStatusCode ? (await resp.Content.ReadFromJsonAsync<ResumeResult>())?.SceneId : null;
    }

    /// <summary>Keeps only letters and digits so the code is safe in a URL path; the server normalizes the rest.</summary>
    private static string UrlSafe(string code) => string.Concat(code.Where(char.IsAsciiLetterOrDigit));

    public async Task<SolveResult> SolveAsync(string sceneId, string answer)
    {
        var resp = await _http.PostAsJsonAsync("api/solve", new { sceneId, answer });
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<SolveResult>())!;
    }

    public async Task<HintResult> HintAsync(string sceneId)
    {
        var resp = await _http.PostAsJsonAsync("api/hint", new { sceneId });
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<HintResult>())!;
    }

    public async Task<IReadOnlyList<LetterCount>> FrequencyAsync(string text)
    {
        var resp = await _http.PostAsJsonAsync("api/frequency", new { text });
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<List<LetterCount>>())!;
    }

    public async Task<string> EnigmaDecodeAsync(string sceneId, IReadOnlyList<int> positions)
    {
        var resp = await _http.PostAsJsonAsync("api/enigma", new { sceneId, positions });
        resp.EnsureSuccessStatusCode();
        return (await resp.Content.ReadFromJsonAsync<EnigmaToolResult>())!.Text;
    }
}
