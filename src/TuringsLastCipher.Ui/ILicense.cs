namespace TuringsLastCipher.Ui;

/// <summary>
/// Whether the player owns the full game. The Windows Store build sells it through the Store,
/// the web build through PayPal (when the server has it configured); Android and iOS resolve
/// this to <see cref="FullLicense"/>.
/// </summary>
public interface ILicense
{
    /// <summary>True when every chapter is playable.</summary>
    Task<bool> IsFullVersionAsync();

    /// <summary>
    /// Runs the purchase. A store buys in place and returns true when the game is owned
    /// afterwards; the web hands the page over to PayPal, which returns the player to
    /// <paramref name="resumeSceneId"/>, and returns false only if that could not start.
    /// </summary>
    Task<bool> PurchaseAsync(string resumeSceneId);

    /// <summary>
    /// Sold by us rather than by a store: the unlock screen then shows the price, asks for the
    /// consent EU law requires before digital content is delivered, and offers receipt restore.
    /// </summary>
    bool IsDirectSale { get; }

    /// <summary>The price as shown to the buyer, when this licence sells directly.</summary>
    Task<string?> PriceAsync();

    /// <summary>Unlocks with a payment reference (a PayPal order or transaction id). True on success.</summary>
    Task<bool> RestoreAsync(string receiptCode);
}

/// <summary>Everything unlocked, nothing to buy.</summary>
public sealed class FullLicense : ILicense
{
    public Task<bool> IsFullVersionAsync() => Task.FromResult(true);

    public Task<bool> PurchaseAsync(string resumeSceneId) => Task.FromResult(true);

    public bool IsDirectSale => false;

    public Task<string?> PriceAsync() => Task.FromResult<string?>(null);

    public Task<bool> RestoreAsync(string receiptCode) => Task.FromResult(true);
}

public static class Trial
{
    /// <summary>The last chapter a trial can play. Entering a later chapter shows the unlock screen.</summary>
    public const int LastFreeChapter = 1;
}

/// <summary>The server refused a scene past the trial (HTTP 402): show the unlock screen.</summary>
public sealed class TrialLockedException() : Exception("This scene needs the full game.");
