# Brief 80 — founder batch 2: hold-visible hands, exact-part grabs, limb struggle, seen attacks, draggable gear, no-repeat talk, title only before the story, and a reachable level-up (3 Dec 2026, EST)

The founder's 19:01 batch: "1. hands are still disappearing when holding a ghost in the cathedral 2. the user is attacked but could not see the ghosts, ensure ghosts are not on the floor 3. gear should be pinch and draggable to not interfering with the play 4. The name of the game should not appear in the background during the text intro 5. the ghosts do not repeat text, llm should work for them randomly 6. the grasp does not allow the hold at the back of the neck, a leg, or a hand 7. they are not struggling by moving individual leg or hand 8. level up still not show".

## Evidence (from `_local/b80-session.txt`, pid 29569, boot 18:07, NIGHT 2 — The Hanged)

- **No night has ever cleared**: 286k lines, ZERO `SceneEnded` lines, zero ascension. Encounter 1 sat in Crossfire with 10-12 alive and 1-2 kills; the scene-over rule demanded EVERY spawned ghost dead (or the 80 s timeout, which the pause froze). Item 8 was a progression bug, not a display bug.
- **Attacks land from below the eye line**: token grants logged attackers hovering 0.70-0.88 m up — waist height. The hover floor was 0.8 m, and the rise-to-face only kicked in inside 1.1 m. Item 2.
- **Every seize logged at 85% (the head)**: the brief-79 anatomical snap to three fixed levels (neck 0.85 / hand 0.55 / leg 0.20) made any pinch at face height map to the neck — the user could never hold a leg or a hand. Item 6.
- **The glove-yield box was active but too big**: `[GOLIATH glove] … a 12 cm box at the pinch` plus the shader's 2 cm clip lip and 4.5 cm fade took most of a hand away at the hold. Item 1.

## Fixes

1. **Hands stay drawn at the hold** (`GhostGrab`, `GoliathWorld.shader`, `GhostHand.shader`): the yield box shrinks from ±6 cm to ±3.5 cm at the pinch midpoint (the ghost dangles BELOW the pinch, so only the fingers closing on the seized point need to yield). The REAL skin's clip lip 0.02 → 0.008 m (cathedral), the glove's yield band 0.006/0.02 → 0.004/0.012 m (room). The hand is drawn whole at every hold.
2. **Attackers rise to the face early** (`Ghost.Hover`): hover floor 0.8 → 1.05 m (never at the floor's level), and a token-holding attacker starts rising to face height from 2.2 m out (was 1.1 m), so the bite is seen coming. Ground walkers still latch and climb to torso bite height (unchanged).
3. **Gear is pinch-and-pull** (`GhostGear`): the grab IS the drag — pinching the cog moves it with the hand from the first frame (no 0.5 s rim-hold gate). A quick pinch in place (< 2 cm, < 0.5 s) still toggles the panel. GhostGrab already treats the gear zone as `gearHot` (no ghost grabs there), so the gear never eats a ghost pinch.
4. **The name only precedes the story** (`StoryMode.TitleFirst`): after the opening slam's 1.6 s hold, the blood GOLIATH card fades out over 0.8 s as intro_01 begins — no card behind the text beats. Brief 68's hold still applies to the CLOSING slam (`Title`, before play begins), so the name returns before the game starts and clears at the intro's end.
5. **No ghost repeats itself** (`GhostArgue`): a reply that matches ANY of the ghost's recent lines (last 4, normalized — was only the immediately previous line) is asked again ONCE with a "something completely new" nudge and a hotter temperature (+0.15); only a second repeat falls to the corpus (itself fresh via SaidLines). The retry flag clears on every served line.
6. **Exact-part grabs** (`Ghost.Grab`): the hard three-level anatomical snap is removed — the seize holds the EXACT part pinched (clamped 6-94% of the body). Pinch a leg and it hangs from that leg; the cat-by-the-scruff dangle already hangs the body from the seized point. Combined with fix 2 (ghosts hover higher), the neck/hand/leg are all at comfortable pinch height.
7. **Individual-limb struggle** (`Ghost.Scruff`, `Ghost.HeldShape`): the arm protest now alternates — left shove, then right — instead of both hands together, same rate family so it never reads as glitch. Rig-less held bodies (blobs without a WalkRig, e.g. the Hanged) previously had NO limb motion; they now struggle limb-wise through the body: an alternating roll beat (the stepping kicks) and a pitch beat (the arm shove), same rate family and kitten calm as the rigged bodies.
8. **The level-up is reachable** (`CombatDirector`): scene-over now also succeeds when `encounterKills >= sceneQuota` — the quota is a kill count, not a death toll; banish that many of the cast and the scene ends, whatever is still standing. Troop quota 8-12 → 6-10 (the founder never reached a night clear; a tighter column keeps the pace). Nights need 3 encounters, so a night now ends in minutes of real play instead of never.

## Verification

UNVERIFIED until a worn session. Look for:
- `[GOLIATH director] … SCENE … over after …` lines and `[GOLIATH nights] … encounter N/3 cleared` — then the ascension relic (brief 79) and banner.
- `[GOLIATH hold] … seized at …% of its height (a leg|the body|the head)` varying with the pinch part.
- `[GOLIATH glove] … a 7 cm box at the pinch with a tight lip` and hands drawn whole at holds.
- `[GOLIATH brain] … asking again, nudged and hotter` on the rare repeat; no served line twice.
- Attackers logged `hovering … 1.0+ m up` before bites; bites logged at face height.
- `[GOLIATH gear] … pinch-grabs the cog: it follows the hand at once`.
- `[GOLIATH intro] … the name slammed and fades OUT as the story begins`.
