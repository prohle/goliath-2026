# Brief 70 — creepy font, held protest, always-visible hands, grab/squish fix, resonating voices

Date: 2 Dec 2026, ~17:00 EST. Status: code done, UNVERIFIED on device until the founder playtests.

## Why

Five founder requests from 2 Dec 2026:

1. "The font is not creepy, it should be something like Rubik Glitch" (with a Google Fonts link).
2. "When the user grasp on a ghost, they should protest with their hand, and moving their feet —
   currently it just look like glitching random."
3. "The hands are disappearing sometimes especially when hold on to a ghost — make the hand appears
   at all time (use real hand with white transparent rim during mixed reality)."
4. "I can't grasp/ squish some ghosts, fix that."
5. "The voice is not scary enough, does not sound like ghosts, resonating."

## What changed — the font (`Assets/Editor/GoliathAssembly.cs`, `Assets/Fonts/`)

- **Rubik Glitch (OFL 1.1)** downloaded from Google Fonts into `Assets/Fonts/RubikGlitch-Regular.ttf`.
- New assembly step **4b "creepy font"**: builds a dynamic-SDF TMP font asset from it
  (LiberationSans SDF kept as its fallback for the glyphs it lacks — ✦, ◆, —) and sets it as the
  TMP **default font asset**. Every TextMeshPro in the game (intro captions, night cards, bubbles,
  banners, the gear) uses the default, so the whole face of the game becomes the distressed face.
- Attribution added to `THIRD_PARTY_NOTICES.md`.

## What changed — held protest (`Ghost.cs` Scruff + constants)

Root cause of "glitching random": the kitten-hold wiggles were 7° hips / 10° knees / 4° arms over
**five incommensurate oscillator rates** — sub-visible noise.

- Amplitudes raised to 22° hips, 28° knees, 40° arms; pedal rate 0.9 → 1.1 Hz.
- **One phase family**: the stepping kick (hips counter-phase, knees pump on the step), the arm
  protest (the hands PUSH at your covering fingers, alternating bells at half the kick's rate, with
  an outward shove), and the face nuzzle all ride the same pedal phase — a coordinated struggle
  with a visible beat, not random jitter.

## What changed — hands always visible (`RealHands.cs`, `M_GhostHand.mat`, `GhostHand.shader`)

Root causes found:

- The **tracking-confidence gate**: both REAL and GHOST looks hid the skin whenever
  `IsDataHighConfidence` dropped — and confidence always dips when fingers wrap around a ghost
  (self-occlusion). Fixed: both drawn looks now take the OVRMeshRenderer off its own loop and show
  the skin whenever the pose is valid (`IsDataValid`) — the high-confidence gate is gone.
- The **2 cm hold clip**: the GhostHand shader clipped the glove within 2 cm of a held ghost's
  bounds — most of the hand when holding. The yield shrank to 6 mm (fading to 2 cm): only
  fingertips literally on the ghost clip; the hand stays drawn around the hold.
- The MR look is the real tracked hand skin with a **white transparent rim** (the GHOST glove —
  exactly the requested look); its visibility raised (rim alpha 0.32 → 0.45, body 0.015 → 0.03) so
  the hand reads at all times.

## What changed — grab & squish (`GhostGrab.cs`, `SmugRoast.cs`)

Root causes found:

- **Smug ghosts are intangible by design** (grabs whiff) and nothing told the player why. Fixed:
  the whiff now also shows a throttled telegraph hint — "SMUG — your hands pass through it. STARE
  it down or SHOUT, then grab it fast." The flinch window grew 2 → 3.5 s, the stare crack 2.5 →
  1.6 s, so the crack path is discoverable and reachable.
- **The assist radius shrank to ~3 cm on slim ghosts** (`VisualHalfWidth + pad`): now floored at
  5 cm — every ghost is grabbable.
- **The squish bar was absolute** (fist curl under 10 cm): a fat body FILLS the fist, so big ghosts
  could never be squished. The bar now scales with the held body (`10 cm + 0.5 × its height`) and
  the intent drop with the grab baseline (`max(2.5 cm, 12% of the grab curl)`) — small ghosts
  squish as before, big ones squish at last. The hold log reports the scaled bar.

## What changed — resonating voices (`GhostVoices.cs`, `NightsManager.cs`)

Root cause: piper/Kokoro speech played through the signature filters but had **no reverb/echo** —
the "reverb" in the timbre table only affects the synthesized cries' baked PCM, so spoken replies
sounded dry and flat.

- Every voice slot gains an `AudioEchoFilter`, configured per theme: delay 130–220 ms (the cave's
  depth) from the timbre's Reverb, decay 0.45–0.65, wet mix 0.28–0.5. Even the driest creature
  keeps a floor of resonance. Speech and cries both resonate.
- The narrator / boss-taunt 2D source gets its own echo (220 ms, 0.55 decay, 0.38 wet) — the
  cathedral's stone speaks too.

## Verification plan (next playtest)

- Font: intro captions, night cards and bubbles in the distressed Rubik Glitch face; logcat:
  `4b … Rubik Glitch is the TMP default font`.
- Hold a ghost: it visibly pedals a stepping kick and alternately pushes at your fingers — a beat,
  not noise. Panic still takes over when earned.
- Hands: visible in MR at all times, white rim readable; they stay drawn while holding a ghost
  (only the fingertips on the body clip).
- Grab: pinch a slim ghost — assist floor logs ≥ 5 cm. Whiff a smug one — the telegraph explains
  the stare/shout crack; stare ~1.6 s → it flickers (pulses) → grab cracks it.
- Squish: hold a big ghost, close a fist — `SQUISH … bar NN cm for its height`.
- Voice: ask a held ghost a question — the reply resonates with a cave tail; boss taunts too.
