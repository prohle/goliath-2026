# Brief 63 — the first impression: the name FIRST, a skip that is deliberate, a mic you can see

**kimi-work (the agent), 1 Dec.** The founder's playtest verdict, verbatim:

> i dont see the intro with goliath name coming out, currently, the ghost does not talk back

## Diagnosis (from the code, the manifest and the headset)

1. **The title was the 52-second mark of a 61-second intro, and any pinch deleted it.** The GOLIATH
   slam lived at the end of the opening; `Pinching()` was ONE hand for 0.25 s — an instinctive grab
   killed the whole intro, title included.
2. **The APK bundled the 1.5B brain** (manifest: `llm/qwen2.5-1.5b-instruct-q4_k_m.gguf`,
   1 117 320 736 bytes) — brief 61's 0.5B speed swap never made the build. A held ghost answered in
   ~10-20 s: reads as silence.
3. **A clean install wipes RECORD_AUDIO.** Denied or missed, the argue channel died SILENTLY — the
   exact degradation brief 62 banned.

## What shipped

- **The name FIRST** (`StoryMode.TitleFirst`): GOLIATH slams in the first five seconds of every
  opening — the thud, the gust, the drifting-blood card — THEN the story beats. The closing slam
  stays as the bookend. The blood-quad build is factored out (`EnsureBloodQuad`) and shared.
- **A skip is deliberate**: both hands pinching, held 1 s (was: one hand, 0.25 s). A skip no longer
  clears the GOLIATH text mid-intro; the blood card is parked clean at the intro's end either way.
- **The 0.5B brain is bundled** (`unity/fetch-ai.ps1 -Brain 0.5b`, manifest re-written, 675 MB total;
  LocalAI already prefers the 0.5b when present). Build with `build-and-install.ps1 -Brain 0.5b`.
- **No silent channel** (`GhostArgue`): the first held ghost with the mic off puts it on the HUD once
  ("The mic is off — the ghosts can't hear you. Shake, squeeze and shout: your hands still reach
  them."); when the ear opens on a phrase, the ghost's bubble shows *perks up* BEFORE the thinking
  beat, so the player sees they were heard.

## Verify

Fresh boot capture: `[GOLIATH b63] SOAK SHOT intro-title-first` inside 6 s of the opening; a one-hand
pinch does NOT skip; a two-hand 1 s pinch does. On-device: hold a ghost, say its name — the bubble
shows *perks up*, then *leans in*, first word under ~4 s on the 0.5B.
