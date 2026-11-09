# Store artwork

Generated from the same rotor mark as the app icon (`Maui/Resources/AppIcon/appiconfg.svg`),
in the `Ui/wwwroot/css/app.css` palette. All four files are **opaque sRGB with no alpha
channel** and **square corners** — every store applies its own mask, and a pre-rounded or
transparent icon gets rejected or double-masked.

| File | Slot | Notes |
| --- | --- | --- |
| `app-icon-1024.png` | App Store icon | 1024×1024. Apple rejects alpha outright. |
| `play-icon-512.png` | Play Store icon | 512×512. |
| `play-feature-graphic-1024x500.png` | Play feature graphic | 1024×500, required for a listing. |
| `../submission/cover-1000x420.png` | DEV post cover | 1000×420 (DEV's 100:42 ratio). |

## Screenshots

`screenshots/play/` (1080×1920), `screenshots/appstore/` (1290×2796, 6.7") and
`screenshots/windows/` (1920×1080), five each, English only — the game itself has no other
language. All are opaque, no alpha: Apple rejects screenshots with an alpha channel.

The phone sets carry a caption band above the screen; the Windows set does not, because the
Microsoft Store takes captions as separate listing fields. It is also landscape: those slots
want a desktop window, not a phone.

| # | Shows | Caption |
| --- | --- | --- |
| 01-envelope | the opening scene | One envelope. Four chapters. No signature. |
| 02-ciphers | Caesar ciphertext + a live assistant hint | Caesar, Atbash, Vigenère — solved by your own hand. |
| 03-frequency | the frequency-analysis tool | Frequency analysis for when you are stuck. |
| 04-enigma | the rotor dials and a decoded tape | Dial the Enigma rotors until the tape reads true. |
| 05-assistant | Chapter 3, the assistant misleading | The assistant helping you starts to mislead. |

**These are the real app, not mock-ups.** Each screen was captured out of a live playthrough in
Chrome against a locally running API — including the two assistant lines, which came from the
Gemini API at capture time. The captured DOM is re-rendered against the app's own stylesheet in
an iframe of true phone width, so the media queries resolve exactly as they do on a device.
Where a screen is shown mid-scroll, that is a scroll offset and nothing else: no element was
moved, hidden or restyled for the shot.

Two judgement calls worth knowing when you review them:
- **04-enigma shows a correctly decoded tape**, which means it also shows Chapter 2's solution.
  It is what makes the machine legible as a machine; swap in a wrong rotor setting if you would
  rather not give it away.
- **05-assistant advertises the deception.** Chapter 3's trust erosion is already public in the
  README, and it is the hook — but it is a story beat, so it is your call.

## Key graphics

The two wide graphics carry a wash of ciphertext — the game's opening line at a different
Caesar shift per row, with exactly one row left in the clear. It is scene text, not a puzzle
solution, so nothing is spoiled by it.

**The two wide graphics say different things on purpose.** The feature graphic sells the hook
without the twist, because a store listing is read *before* playing. The DEV cover uses the
post's own headline, twist included, because the write-up is about how it was built.

Regenerating: the plates are rendered from HTML at 2× and downsampled, not hand-composited, so
the type is the game's own Consolas at the game's own tracking. Ask Claude for the generator if
the wording changes — it is not checked in, since the PNGs are the deliverable.
