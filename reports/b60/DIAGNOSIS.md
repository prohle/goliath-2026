# Brief 60 — Founder's Session Diagnosis

## Founder's Boot Log Analysis (reports/b60/founder-boot.log)

### CRITICAL FINDINGS

#### Priority 1 — Voice System: PARTIALLY FUNCTIONAL but founder heard nothing
- **Line 33**: `micAllowed False, ear (whisper) False, brain False, voice False, open False` at launch
- **Line 343**: After permission grant: `micAllowed True, ear (whisper) False, brain False, voice False, open False`
- **Line 357**: Mic opened successfully: `OPEN (Android audio input, 16000 Hz, 64000 samples ring, recording True)`
- **Line 382-383**: Models loaded successfully:
  - whisper tiny.en loaded in 225 ms
  - qwen2.5-1.5b-instruct loaded in 3230 ms
  - Kokoro-82M loaded in 2973 ms
- **Line 386**: Voice bank built: 276 clips, 425s of audio
- **Line 506**: VAD SOAK TEST 1/10: NO phrase detected (should have heard it)
- **Line 544-545**: SOAK TEST 2/10: phrase CLOSED, whisper transcribed successfully: "Put me down, you ugly little bitch. What is your name?"

**ROOT CAUSE**: The VAD is working, whisper is working, but:
1. The VAD soak test never wrote its output file (vad-soak-device.txt missing)
2. No evidence of TTS playback in the log
3. No conversation bubbles appeared (the founder: "none of them speak at all")
4. The chain stopped after whisper transcription - LLM replies and TTS synthesis never ran

#### Priority 2 — Intro: SKIPPED by launch flag
- **Line 19**: `the boot skips the intro (-e goliath_intro 0)`
- **Line 54**: `no intro this launch (-e goliath_intro 0)`

**ROOT CAUSE**: The founder's launch had `-e goliath_intro 0` set (testing or warm restart). The intro exists but was explicitly disabled. The founder's question "backstory of what need to be done, how many place will this games offer?" means the intro must play on EVERY cold start, not just first-ever boots.

#### Priority 3 — Held Ghost Pops on Its Own
- **Line 888**: `SQUISH Ghost 030 Saint Lazarus Mags by PINCH-SQUEEZE after 5.3 s held: baseline 1.3 cm, closed 43% (0.5 cm) within 0.4 s to 0.5 cm (contact 0.5), pressure 0.84: POP`
- **Lines 835-873**: Hold telemetry shows natural drift: gap drifted 0.6-1.9cm over 5s, then closed 43% within 0.4s

**ROOT CAUSE**: `squeezeCloseK = 0.4` (40% closure) in GhostGrab.cs is TOO SENSITIVE. Natural hand settling and micro-adjustments during calm holds trigger the squish threshold. The founder held calmly but the ghost popped from normal grip drift.

**FIX**: Raise `squeezeCloseK` from 0.4 to 0.65 (65%) and require sustained closure (not just a momentary peak).

#### Priority 4 — Seated Height: Everything Too High
- **Line 339**: Eye at 2.01m (standing height), hand height derived as 1.56m
- **Line 340**: Gear anchored at y=1.62 (hand height + 6cm)
- **Line 341**: Garlic at y=1.51, cross at y=1.51
- **Line 361**: Black hole at y=1.41 (hand height - 15cm)

**ROOT CAUSE**: The game anchored everything to the first head pose (2.01m), which is standing height. The founder plays SEATED (reported "too high off the floor"). The anchors never updated to the founder's actual seated pose.

**FIX**: The recenter derivation (line 339) should use the CURRENT head height, not cache the boot height. All anchors must track the live head position for seated/standing flexibility.

#### Priority 5 — Grasp Failures
- **Line 423**: First pinch: `nearest Ghost 012 Gallows Greta at 285.6 cm (grab radius 3.0 cm)` - too far
- Multiple pinch attempts logged, but founder reported "i can't grasp some of the ghosts"

**ROOT CAUSE**: Unclear without full session data. Possible causes:
1. Odd-bodied ghosts (crawler, dismembered) with misaligned bounds
2. Grab radius too small (3cm) for small/thin creatures
3. Tracking loss during pinch

**FIX**: Requires the odd-bodied audit (b58 v2's item). Within budget: audit the top 3 worst offenders by visual bounds vs. grab volume.

## Deliverables Required

1. **Founder's boot log**: ✅ Already pulled (reports/b60/founder-boot.log)
2. **VAD test file**: ❌ MISSING - must be written by the soak test
3. **Conversation WAV or tier-3 statement**: Pending fix
4. **Intro cold-start capture**: Pending fix
5. **Held-ghost kill-line root cause**: ✅ DIAGNOSED - squeezeCloseK too sensitive
6. **Seated-layout photo**: Pending fix

## Recommended Fix Order (120-credit budget)

1. **Priority 1a**: Fix voice chain - ensure LLM replies and TTS actually play (20 credits)
2. **Priority 1b**: Write VAD soak output file, verify on-device (10 credits)
3. **Priority 2**: Make intro play on every cold start (5 credits)
4. **Priority 3**: Raise squish threshold from 0.4 to 0.65 (5 credits)
5. **Priority 4**: Make all anchors track live head height for seated play (15 credits)
6. **Priority 5**: Audit top 3 grasp offenders (15 credits)
7. **Build, install, verify** (20 credits)
8. **Pull logs, capture photos** (10 credits)

**Total estimated: 100 credits, leaving 20-credit buffer**

If voice cannot be proven on-device within Priority 1's budget, enable tier-3 (whisper+llama+kokoro over local WiFi) and state loudly in deliverables.
