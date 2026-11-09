using System.Reflection;

namespace TuringsLastCipher.Maui;

/// <summary>
/// Where the app looks for the game server, and what it sends to get in. The game itself runs on
/// the device (see <see cref="LocalGameApi"/>); the server is contacted only to phrase the
/// assistant's hints, and the app stays fully playable when it cannot be reached.
/// </summary>
public static class ApiConfig
{
    /// <summary>
    /// The hosted <c>TuringsLastCipher.Api</c>. Must be <b>HTTPS</b>: iOS App Transport Security
    /// and Android's cleartext policy both block plain HTTP by default. The trailing slash
    /// matters — requests use relative paths like <c>api/hint</c>.
    /// </summary>
    private const string HostedBaseUrl = "https://turingslastcipherapi.piwonka.cc/";

    /// <summary>Flip to true to test against a locally running API instead of the hosted one.</summary>
    private const bool UseLocalApi = false;

    public static string BaseUrl => UseLocalApi ? LocalBaseUrl : HostedBaseUrl;

    /// <summary>
    /// The shared key the server expects in <c>X-Api-Key</c>, injected at build time
    /// (<c>-p:GameApiKey=...</c> or a <c>GAME_API_KEY</c> environment variable) so it stays out
    /// of source control. Null when the build did not supply one, in which case the app sends no
    /// header and only works against a server that has no key configured.
    /// </summary>
    public static string? ApiKey { get; } = typeof(ApiConfig).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "GameApiKey")?.Value is { Length: > 0 } key
        ? key
        : null;

    /// <summary>
    /// `dotnet run --project src/TuringsLastCipher.Api` on the dev machine. The Android emulator
    /// reaches the host's loopback through 10.0.2.2, and needs cleartext HTTP allowed in
    /// <c>Platforms/Android/AndroidManifest.xml</c> to talk to it.
    /// </summary>
    private static string LocalBaseUrl => DeviceInfo.Platform == DevicePlatform.Android
        ? "http://10.0.2.2:5259/"
        : "http://localhost:5259/";
}
