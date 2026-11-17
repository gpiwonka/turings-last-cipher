using Microsoft.JSInterop;

namespace TuringsLastCipher.Ui;

/// <summary>
/// The autosave: the id of the scene the player last reached, kept in <c>localStorage</c> of the
/// browser or of the app's web view. Nothing else is stored and nothing leaves the device; the
/// resume code (<c>Core.Scenes.ResumeCode</c>) is the way to carry progress elsewhere.
///
/// <para>Best effort throughout: if storage is blocked (private mode, site data disabled) the
/// game simply plays without a save, exactly as it did before there was one.</para>
/// </summary>
public sealed class SavedGame
{
    private const string StorageKey = "tlc-progress";

    private readonly IJSRuntime _js;

    public SavedGame(IJSRuntime js) => _js = js;

    public async Task<string?> LoadAsync()
    {
        try
        {
            return await _js.InvokeAsync<string?>("localStorage.getItem", StorageKey);
        }
        catch (JSException)
        {
            return null;
        }
    }

    public Task SaveAsync(string sceneId) => TryAsync("localStorage.setItem", StorageKey, sceneId);

    public Task ClearAsync() => TryAsync("localStorage.removeItem", StorageKey);

    private async Task TryAsync(string fn, params object[] args)
    {
        try
        {
            await _js.InvokeVoidAsync(fn, args);
        }
        catch (JSException)
        {
            // See the class remarks: no save, game unaffected.
        }
    }
}
