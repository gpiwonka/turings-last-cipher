using System.Net.Http.Json;
using TuringsLastCipher.Core.Ciphers;
using TuringsLastCipher.Core.Game;
using TuringsLastCipher.Core.Scenes;
using TuringsLastCipher.Ui;

namespace TuringsLastCipher.Maui;

/// <summary>
/// Runs the whole game on the device. The story ships inside the app package and every cipher,
/// the oracle and the Enigma machine come straight from <c>TuringsLastCipher.Core</c>, so a
/// bought copy keeps working with no server and no network at all.
///
/// <para>Only the assistant's <i>wording</i> is fetched from the server, and only when reachable:
/// generating it needs a language model. Any failure falls back to <see cref="StaticAssistant"/>,
/// the same text the server itself uses when Claude is unavailable.</para>
///
/// <para>This deliberately departs from the web build, where the server is the sole authority and
/// the plaintext never leaves it. In a packaged single-player game the answers sit in the app
/// bundle either way, and a player who digs them out only spoils their own game.</para>
/// </summary>
public sealed class LocalGameApi : IGameApi
{
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Story? _story;

    public LocalGameApi(HttpClient http) => _http = http;

    private async Task<Story> StoryAsync()
    {
        if (_story is not null)
            return _story;

        await _gate.WaitAsync();
        try
        {
            if (_story is null)
            {
                using var stream = await FileSystem.OpenAppPackageFileAsync(StoryAssetName);
                using var reader = new StreamReader(stream);
                _story = StoryJson.Parse(await reader.ReadToEndAsync());
            }
        }
        finally
        {
            _gate.Release();
        }

        return _story;
    }

    /// <summary>Bundled by the csproj as a MauiAsset under this logical name.</summary>
    private const string StoryAssetName = "story.json";

    public async Task<SceneView?> StartAsync()
    {
        var story = await StoryAsync();
        return ToView(story.Get(story.StartId));
    }

    public async Task<SceneView?> SceneAsync(string id)
    {
        var story = await StoryAsync();
        return story.TryGet(id, out var scene) ? ToView(scene) : null;
    }

    public async Task<string?> ResumeAsync(string code)
    {
        var story = await StoryAsync();
        return story.TryResume(code, out var scene) ? scene.Id : null;
    }

    public async Task<SolveResult> SolveAsync(string sceneId, string answer)
    {
        var story = await StoryAsync();
        if (!story.TryGet(sceneId, out var scene) || scene.Puzzle is not { } puzzle)
            return new SolveResult(false, null);

        bool solved = puzzle.IsSolvedBy(answer);
        return new SolveResult(solved, solved ? puzzle.Next : null);
    }

    public async Task<HintResult> HintAsync(string sceneId)
    {
        var story = await StoryAsync();
        if (!story.TryGet(sceneId, out var scene))
            return new HintResult(StaticAssistant.Hint(HintPolicy.Truthful, null), nameof(HintPolicy.Truthful));

        HintPolicy policy = scene.EffectiveHintPolicy;

        // The phrasing is the one thing this device cannot produce itself. Ask the server, but
        // never let the game depend on the answer.
        try
        {
            var resp = await _http.PostAsJsonAsync("api/hint", new { sceneId });
            if (resp.IsSuccessStatusCode)
            {
                var remote = await resp.Content.ReadFromJsonAsync<HintResult>();
                if (remote is not null && !string.IsNullOrWhiteSpace(remote.Text))
                    return remote;
            }
        }
        catch (Exception)
        {
            // Offline, blocked, or the server is gone. The fallback below keeps the game playable.
        }

        return new HintResult(StaticAssistant.Hint(policy, scene.Puzzle?.Brief), policy.ToString());
    }

    public async Task<IReadOnlyList<LetterCount>> FrequencyAsync(string text)
    {
        await Task.CompletedTask;
        return FrequencyAnalysis.Ranked(text)
            .Select(e => new LetterCount(e.Letter.ToString(), e.Count))
            .ToList();
    }

    public async Task<string> EnigmaDecodeAsync(string sceneId, IReadOnlyList<int> positions)
    {
        var story = await StoryAsync();
        if (!story.TryGet(sceneId, out var scene) || scene.Puzzle?.Cipher.Enigma is not { } settings)
            return string.Empty;
        if (positions.Count != settings.Rotors.Count)
            return string.Empty;

        return Enigma.Transform(scene.Puzzle.Ciphertext, settings.WithPositions(positions));
    }

    /// <summary>Projects a Core scene onto the DTO the shared UI renders.</summary>
    private static SceneView ToView(Scene scene)
    {
        var choices = scene.Options.Select(c => new ChoiceView(c.Text, c.Next)).ToList();

        PuzzleView? puzzle = null;
        if (scene.Puzzle is { } p)
        {
            EnigmaView? enigma = p.Cipher.Enigma is { } e
                ? new EnigmaView(e.Rotors, e.Reflector, e.Plugboard, e.Rotors.Count)
                : null;
            puzzle = new PuzzleView(p.Id, p.Cipher.Kind.ToString(), p.Ciphertext, p.Brief,
                scene.EffectiveHintPolicy.ToString(), enigma);
        }

        return new SceneView(scene.Id, scene.Text, scene.Chapter, choices, puzzle, scene.IsEnding,
            ResumeCode.For(scene.Id));
    }
}
