# Turing's Last Cipher

A text-based cipher/puzzle adventure built for the **DEV June Solstice Game Jam**.

You decrypt a series of messages that claim to be Alan Turing's last words, helped by an
in-game AI assistant whose trustworthiness erodes across four chapters. What you're really
being asked is the Turing Test in reverse: if an AI can reproduce every thought of a person,
is it that person?

**▶ Play it live:** https://turingslastcipherapi.piwonka.cc

## Chapters

1. **Classical ciphers** — Caesar → Atbash → Vigenère; the assistant is truthful.
2. **Enigma-lite** — solved with an in-game machine you dial (historical rotors, reflector,
   plugboard, ring settings), then a Hut 8 crib: find a lost wheel setting from a message's
   known opening.
3. **Trust erosion** — substitution, Caesar and Vigenère pages from Manchester 1952 and
   Christopher Morcom, while the assistant begins to mislead.
4. **The imitation game** — one last page, then the twist ending.

## Architecture

A single ASP.NET Core (.NET 9) app hosts the Blazor **WebAssembly** client and exposes
`/api/*`. The game is **stateless** server-side; the server is the sole authority for solution
checking and never sends plaintext to the client.

- `src/TuringsLastCipher.Core/` — ciphers, oracle, scene/game models. Pure, deterministic, no
  I/O or LLM calls. Fully unit-tested.
- `src/TuringsLastCipher.Api/` — Minimal API: hosts the WASM client, the puzzle endpoints, and
  a server-side Claude proxy.
- `src/TuringsLastCipher.Ui/` — the terminal-themed game UI as a Razor class library, shared by
  both clients.
- `src/TuringsLastCipher.Client/` — Blazor WASM host (the web build).
- `src/TuringsLastCipher.Maui/` — .NET MAUI Blazor Hybrid host (Windows, iOS, Android).
- `content/scenes/story.json` — content-driven story graph.

### Design invariants

- **Ciphers are deterministic C#; the LLM never performs crypto.** Encryption, decryption, and
  answer verification live entirely in `Core`.
- **Truth lives in code, never in the model.** Every puzzle has a known plaintext; the oracle is
  a deterministic comparison. Model output is never trusted as ground truth.
- **The "unreliable AI" is scripted game logic.** The server decides truthful/misleading/
  withholding; Claude only renders the wording. A deceptive hint can never make a puzzle
  unsolvable — a deterministic path to the solution always remains.
- **The API key never reaches the client.** Claude is called only server-side; the game is
  fully playable offline via static fallbacks.

## AI usage

The in-game assistant's hints and dialogue are rendered by the **Claude API** (`claude-opus-5-5` by
default, configurable via `ANTHROPIC_MODEL`) through a server-side proxy, under a server-decided "trust policy". Prompts include the cipher
name, the genuine hint, and the policy — **never the plaintext** — so a rendered hint can never
leak the answer.

## Build & run

A bare `dotnet build` / `dotnet test` works, but also builds the MAUI app for all of its target
frameworks (needs the MAUI workloads). For a quick loop, scope commands to a project as below.

```bash
dotnet build src/TuringsLastCipher.Api                # server + WASM client + Core + Ui
dotnet test tests/TuringsLastCipher.Core.Tests        # run all xUnit tests
dotnet run --project src/TuringsLastCipher.Api        # run API + WASM (Development serves the client)
dotnet publish src/TuringsLastCipher.Api -c Release -o publish   # single deployable artifact
```

Set `ANTHROPIC_API_KEY` to enable live Claude text; without it the game runs on static fallbacks.

### Server configuration

Settings can come from environment variables or, where those aren't available, from an
`appsettings.Production.json` placed next to `TuringsLastCipher.Api.dll` — ASP.NET Core loads it
automatically. Copy `src/TuringsLastCipher.Api/appsettings.Production.json.example` and fill in
`ANTHROPIC_API_KEY`, the optional `GAME_API_KEY` (shared key for the native app), and `TRUST_PROXY`
when a reverse proxy sits in front. The real file is gitignored.

### Native app (Windows / iOS / Android)

The same Razor components run in a `BlazorWebView` via .NET MAUI. Point the app at your API
host in `src/TuringsLastCipher.Maui/ApiConfig.cs` — it must be HTTPS, since iOS App Transport
Security and Android's cleartext policy both block plain HTTP.

```bash
dotnet build src/TuringsLastCipher.Maui -f net9.0-windows10.0.19041.0
dotnet build src/TuringsLastCipher.Maui -f net9.0-android -p:GameApiKey=<key>
dotnet build src/TuringsLastCipher.Maui -f net9.0-ios     # needs a Mac to package/run
```

If the server runs with `GAME_API_KEY` set, pass the same value as `GameApiKey` so the app sends
it in `X-Api-Key`. It is baked into the build rather than committed — though a key shipped inside
an app package is a speed bump against casual traffic, not authentication.

Requires the `maui-windows`, `android` and `ios` workloads (`dotnet workload install maui`).

### Deploy

The live instance runs on Windows shared hosting at
https://turingslastcipherapi.piwonka.cc, published with Web Deploy
(`dotnet publish -p:PublishProfile=site84244-WebDeploy`). That host offers no environment
variables, which is why the settings above can come from `appsettings.Production.json` instead —
copy it beside the DLL after publishing.

## License

[MIT](LICENSE) © 2026 Georg Piwonka
