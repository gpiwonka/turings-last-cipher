# Windows Store package (MSIX)

## Build

```bash
dotnet publish src/TuringsLastCipher.Maui -f net9.0-windows10.0.19041.0 -c Release \
  -p:WindowsPackageType=MSIX -p:RuntimeIdentifierOverride=win10-x64 \
  -p:AppxPackageSigningEnabled=false
```

Output (~21 MB):

```
src/TuringsLastCipher.Maui/bin/Release/net9.0-windows10.0.19041.0/win10-x64/
  AppPackages/TuringsLastCipher.Maui_1.0.2.0_Test/TuringsLastCipher.Maui_1.0.2.0_x64.msix
```

`WindowsPackageType` is `None` in the csproj so the app runs straight from the build output;
the property above flips it for this one command. **Unsigned is correct here** — the Store signs
submissions itself, and the certificate would have to match the Partner Center publisher anyway.
For sideloading, sign it with your own cert and install that cert as trusted first.

Verified in the built package: `story.json` ships inside it (so the game plays with no server),
the icons are the rotor mark, `internetClient` + `runFullTrust` are the only capabilities, and
the version is **1.0.3.0** — the Store rejects a non-zero fourth component, which is why the
csproj carries separate Windows version properties. Every new submission needs a higher version:
bump the third part (`ApplicationDisplayVersion` in the Windows property group).

**After a version bump, check the version the package actually got** — its folder is named
`AppPackages/TuringsLastCipher.Maui_<version>_Test/`. MAUI's resizetizer caches the processed
manifest in `obj/Release/.../resizetizer/m/Package.appxmanifest` and rewrites it only when
`Platforms/Windows/Package.appxmanifest` itself changes, so a bump in the csproj alone can ship
the *old* version (Dec 2026: the 1.0.3 build came out as 1.0.1.0). Fix: `touch` the source
manifest and publish again — never delete `obj` (see CLAUDE.md).

## Free trial (since 1.0.2)

The app checks its Store licence (`Platforms/Windows/StoreLicense.cs`): a **trial** licence plays
Chapter 1, then shows an unlock screen that buys the app through the Store. For that to do
anything, Partner Center must offer the trial: **Pricing and availability → Free trial →
Trial never expires**. The price stays as it is — the trial is an extra button on the listing.

Everything that is not a Store trial licence plays in full (bought copy, sideloaded/dev build,
any Store error) — deliberately, so a paying customer can never be locked out. To see the
unlock screen in a Debug run, launch with the environment variable `TLC_FORCE_TRIAL=1`; the
purchase then fails (no Store licence) and the screen says so.

## Identity — already set, do not "fix" it

`Platforms/Windows/Package.appxmanifest` carries the values Partner Center issued for **Store ID
9PCNZL4TJWLM**, and the built package was verified to contain them:

| Field | Value |
| --- | --- |
| `Identity/@Name` | `54076piwonka.TURINGSLASTCIPHER` |
| `Identity/@Publisher` | `CN=83C65A29-5AA0-4851-A520-6663B04A6E98` |
| `Properties/PublisherDisplayName` | `piwonka` |

`Identity/@Name` is written out rather than left as `maui-package-name-placeholder`; that token
is what MAUI used to replace with `ApplicationId`, which produced the wrong identity. The Android
and iOS `ApplicationId` (`com.gpiwonka.turingslastcipher`) is unaffected and must stay.

## Listing

The listing CSV in `src/Store/` carries the text — title, description, short description,
release notes, developer, copyright, 5 features, 7 search terms — plus the five desktop
screenshots with their captions and the two store logos. Every other row is empty, which Partner
Center reads as "unset". The untouched download is kept beside it as `.csv.original`.

### Import it as a **folder**, not as a .csv

Selecting the bare `.csv` cannot work here, because the image rows reference files that Partner
Center has never seen. Choose **Import folder** and pick `src/Store/` — the CSV and all seven
images sit there together, and that folder holds exactly one `.csv` (the backup's extension is
`.csv.original`), which the importer requires.

Image paths must include the **root folder name**, so they read `Store/01-envelope.png`, not
`01-envelope.png`. Bare filenames are what made earlier imports fail. After a successful folder
import Partner Center rewrites those paths to its own URLs, so the *next* export will carry URLs
instead — reuse them rather than re-uploading.

| Field | Value in the CSV | Caption |
| --- | --- | --- |
| `DesktopScreenshot1` | `Store/01-envelope.png` | The envelope that starts it — four chapters, no signature |
| `DesktopScreenshot2` | `Store/02-ciphers.png` | Caesar, Atbash and Vigenère, solved by your own hand |
| `DesktopScreenshot3` | `Store/03-frequency.png` | Frequency analysis for when you are stuck |
| `DesktopScreenshot4` | `Store/04-enigma.png` | Dial the Enigma rotors until the tape reads true |
| `DesktopScreenshot5` | `Store/05-assistant.png` | The assistant helping you starts to mislead |
| `StoreLogo300x300` | `Store/store-logo-300.png` | — |
| `StoreLogo1080x1080` | `Store/store-logo-1080.png` | — |

Captions go in `DesktopScreenshotCaption1…5`, which is why they are CSV rows and not a separate
step in the web UI. The masters for all seven live in `store/`; `src/Store/` holds the copies the
import consumes. Change a master, re-copy.

### The `en-us` column is what actually creates the listing

A fresh export from a product with no listing yet has only four columns — `Field`, `ID`,
`Type`, `default` — and importing it back **silently does nothing**: `default` is a fallback for
languages that already exist, so with no language column there is nothing for it to fall back
*to*. The fix is to add the language-locale code as a new column header; ours carries `en-us`
mirroring `default`. Never edit the `Field`, `ID` or `Type` columns — the import rejects a file
whose those have changed.

Two more things the importer does quietly: **Description and at least one screenshot are
required** per listing (a `Title` too, for languages with no package), and **nothing at all is
saved until the file is error-free** — a single bad row discards the whole import. If a run looks
like it did nothing, open **View errors for last import** before touching the file.

Two things the CSV cannot carry, to set in Partner Center itself:
- **Privacy policy URL** (required): `https://turingslastcipher.com/privacy`.
- **The Title must be a reserved app name.** The listing says *Turing's Last Cipher*, but the
  package identity suggests the reserved name is `TURINGSLASTCIPHER`. If the import rejects the
  title, reserve the spelled-out one under *Product identity → Manage app names* — it is the
  name buyers will see.

Desktop screenshots are 1920×1080 landscape (`screenshots/windows/`), not the 1080×1920 phone
set: the Store's `DesktopScreenshot*` slots want a desktop window. They carry no caption band,
because the Store takes captions as separate `DesktopScreenshotCaption*` fields.

## Architecture: x64 only

The submission is x64. Windows 11 on ARM runs it under emulation, so no device is excluded.

An arm64 package **can** be built, but not without a csproj change: the project declares no
`RuntimeIdentifiers`, and `-p:RuntimeIdentifierOverride=win-arm64` silently falls back to x64
for anything not listed. Passing the RID list on the command line instead fails — it reaches
`Core` and `Ui` as a single malformed identifier (`NETSDK1083`). The fix is to declare

```xml
<RuntimeIdentifiers Condition="…windows…">win-x64;win-arm64</RuntimeIdentifiers>
<RuntimeIdentifier  Condition="…windows… AND '$(RuntimeIdentifier)' == ''">win-x64</RuntimeIdentifier>
```

— both lines, because declaring the list alone stops the plain build from choosing an
architecture at all (`WindowsAppSDKSelfContained requires a supported Windows architecture`).
That combination is untested; treat it as the starting point, not the answer.

## When a MAUI build suddenly cannot find `Window`, `ContentPage`, `MauiApp`

A cleaned `obj/` leaves the project unable to resolve the MAUI types — the implicit global
usings are generated in there, and a plain `dotnet restore` does not put them back. Running the
publish command above regenerates them, after which normal builds work again. It looks like a
broken project and is not one.
