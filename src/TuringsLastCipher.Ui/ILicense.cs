namespace TuringsLastCipher.Ui;

/// <summary>
/// Whether the player owns the full game. Only the Windows Store build sells a trial; the web
/// build and the other app platforms resolve this to <see cref="FullLicense"/>.
/// </summary>
public interface ILicense
{
    /// <summary>True when every chapter is playable.</summary>
    Task<bool> IsFullVersionAsync();

    /// <summary>Runs the store's purchase flow. True when the full game is owned afterwards.</summary>
    Task<bool> PurchaseAsync();
}

/// <summary>Everything unlocked, nothing to buy.</summary>
public sealed class FullLicense : ILicense
{
    public Task<bool> IsFullVersionAsync() => Task.FromResult(true);

    public Task<bool> PurchaseAsync() => Task.FromResult(true);
}

public static class Trial
{
    /// <summary>The last chapter a trial can play. Entering a later chapter shows the unlock screen.</summary>
    public const int LastFreeChapter = 1;
}
