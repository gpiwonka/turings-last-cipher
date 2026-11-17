namespace TuringsLastCipher.Ui;

/// <summary>
/// Everything the UI needs from the game, regardless of where the game logic runs. The web build
/// resolves this to <see cref="RemoteGameApi"/> and talks to the server; the packaged app
/// resolves it to a local implementation that runs the ciphers on the device.
/// </summary>
public interface IGameApi
{
    Task<SceneView?> StartAsync();

    /// <summary>Null when no scene has that id (e.g. a save from an older story version).</summary>
    Task<SceneView?> SceneAsync(string id);

    /// <summary>The scene id a written-down resume code stands for, or null if it matches none.</summary>
    Task<string?> ResumeAsync(string code);

    Task<SolveResult> SolveAsync(string sceneId, string answer);

    Task<HintResult> HintAsync(string sceneId);

    Task<IReadOnlyList<LetterCount>> FrequencyAsync(string text);

    Task<string> EnigmaDecodeAsync(string sceneId, IReadOnlyList<int> positions);
}
