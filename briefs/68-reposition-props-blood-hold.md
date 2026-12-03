# Brief 68 — repositionable wards & black hole, the name that never leaves

Date: 2 Dec 2026, ~15:10 EST. Status: code done, UNVERIFIED on device until the founder playtests.

## Why

The founder, 2 Dec 2026: "The beautiful bloody Goliath game name is no longer present, the boring
The Cathedral in normal font is shown… the garlic and cross are not on their left and right, the
blackhold is not in the user middle… the font to introduce at the beginning is not creepy, no
decoration, no animation" — then: "allow user to reposition the garlic, cross, and blackhole via
drag pull, hold or pinch to move".

Root causes found in source (not guessed):

- **"THE CATHEDRAL in normal font" was real.** `StoryMode.Title()` (the closing slam) faded the
  blood GOLIATH out and ended with `title.text = "THE CATHEDRAL"` in plain font. And
  `TitleFirst()` faded the blood card out after ~2.5 s. So the name was visible seconds at a time,
  then gone. Fixed: the blood name now HOLDS for the whole opening (`bloodHold`), dripping in a
  4 s loop (runs down, wells up again), and the plain-font THE CATHEDRAL card is deleted for good.
  If the blood texture is ever missing, the plain GOLIATH holds instead — the name is never lost.
- **The intro font was the plain TMP default.** Fixed: captions now render italic with wider
  letter-struck spacing, and every visible caption crawls — quiver jitter (±1.8 mm), a flicker
  breathing 0.88–1.0 alpha, and a slow colour pulse between bone and blood.
- **"The blackhole is not in the user middle."** The standing hole opened at hand height 18 cm to
  the RIGHT (brief 58). Fixed: dead ahead now (`HoleSide = 0`), and its `Where`/log say so.
- **Repositioning.** The black hole already had pinch-hold-rim drag (brief 48), but the rim was a
  5 cm band nobody could find. Fixed: pinch ANYWHERE on the swirl (within its rendered radius, at
  its height), hold 0.4 s, drag — the drop rule (never while a ghost is held) is unchanged.
  The wards had no plant at all: every release was a throw that spent them in seconds. Fixed below.

## What changed — wards (`Wards.cs` / `Ward`)

A **gentle let-go (≤ 0.9 m/s) PLANTS the ward**; a real swing still throws and spends it:

- Placed garlic: its stink aura stays on permanently — ghosts flee the spot until the bulb is
  pinched again. `Ward.Stinking` now includes the planted garlic.
- Placed cross: flares holy light every 2.5 s all round (a freeze, never a kill — brief 44 stands),
  driven by `Wards.Update` + `Ward.NextBurst`.
- Rests on a surface if one lies within 30 cm below (`GhostFactory.GroundBelow`), else floats where
  it was set. Pinch it again to pick it up (`Take()` clears `Planted`), carry it, gentle-release
  elsewhere. Planted wards are exempt from the MaxLoose retirement crumble.
- Every plant is logged `[GOLIATH ward] … PLANTED …`; the burst log already says why "planted".

## Diagnostics added

`EnsureBloodQuad` now logs exactly why a blood card cannot build (texture missing / TMP missing /
factory missing), and logs when it is built — so if the name is ever invisible again, the logcat
says why.

## Verification plan (next playtest)

- Opening: the blood GOLIATH stays up through every narrator line, dripping in a loop; captions
  quiver and flicker; no plain-font THE CATHEDRAL anywhere. Logcat: `the blood card is BUILT…` +
  `the name slammed first and HOLDS…`.
- Black hole: opens dead ahead at hand height; pinch the swirl itself (not a rim), hold 0.4 s,
  drag. Logcat: `the rim is held… dragging the black hole…`.
- Garlic: pinch off the rack, gentle-release on a table → it keeps the stink (ghosts flee the
  spot); pinch again, move it, release → it wards the new spot.
- Cross: same, and it flares every 2.5 s where planted. Logcat: `PLANTED …` + `CROSS BURSTS
  (planted)`.
