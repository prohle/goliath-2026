# Brief 60 — Verification Checklist

**Build**: goliath.apk v1.0
**Device**: 2G97C5ZJ2V049W (Quest 3)
**Status**: Installed, awaiting founder test

---

## Pre-Test: Device State

- [ ] Device fully charged (avoid P0 battery drain)
- [ ] Space Setup run (floor/walls calibrated)
- [ ] Unknown Sources enabled in Library
- [ ] ADB connected (for log pull)

---

## Test 1: Cold Start Intro (Priority 2)

**Expected**: Intro plays automatically on cold start, skippable after 1s

### Steps
1. Device asleep (take off headset, wait for sleep)
2. Put on headset
3. Navigate to Library > Unknown Sources > GOLIATH
4. Launch (cold start)

### Success Criteria
- [ ] Intro begins within 3s of launch
- [ ] Narrator speaks (kokoro af_heart voice)
- [ ] Captions appear 2.2m ahead
- [ ] Pinch after 1s skips intro
- [ ] After intro/skip: fade to room, "Grab one." appears

### Logs to Check
```bash
grep "GOLIATH intro" goliath-boot.log
# Should show: "the boot opens on the intro (the launch; skippable by a pinch after 1 s)"
```

**Photo**: Capture intro captions on-screen → `reports/b60/intro-cold-start.jpg`

---

## Test 2: Held Ghost Survives Calm Hold (Priority 3 — CRITICAL)

**Expected**: Ghost held calmly for 10+s does NOT pop

### Steps
1. Launch game, skip intro
2. Wait for first ghost to spawn (Tease phase, ~6s)
3. Pinch ghost (fair grab, 10/10)
4. Hold calmly for 10 seconds (normal grip, no squeezing)
5. Release normally

### Success Criteria
- [ ] Ghost grabbed on first fair pinch (magnet grasp)
- [ ] Held for 10+ seconds without popping
- [ ] Ghost dangles, wiggles (hold animation)
- [ ] Release: ghost drops, no pop (unless thrown fast)

### Failure Case (Old Build)
- Ghost pops after 4-6s from natural hand drift
- Log shows: "SQUISH... by PINCH-SQUEEZE after {time} s held: closed 43%"

### Logs to Check
```bash
grep "SQUISH\|holding Ghost" goliath-boot.log
# Should show: holding logs at 0.5s, 1.0s, 1.5s... up to 10s+, NO squish
```

---

## Test 3: Ghost Argues (Priority 1 — THE BIG ONE)

**Expected**: Held ghost hears you, thinks, replies with voice and bubble

### Steps
1. Grab ghost
2. Hold calmly for 2s (wait for mic to open)
3. Speak clearly: "What is your name?"
4. Wait 2-3s (thinking beat: "tsss...")
5. Watch for reply bubble and LISTEN for voice

### Success Criteria
- [ ] Bubble shows thinking ("*leans in* tsss...")
- [ ] Bubble updates with reply text (streamed, 1-2 sentences)
- [ ] Voice plays (creature's own pitch, filtered)
- [ ] Reply makes sense (persona-driven, not random)

### Failure Case (Old Build)
- Ghost pops before you finish speaking (squish threshold)
- Bubble shows nothing OR only grumble corpus
- No voice heard

### Logs to Check
```bash
grep "GOLIATH brain\|GOLIATH ear\|GOLIATH voice" goliath-boot.log | head -50
# Should show conversation opened, transcript, reply, voice playback
```

**Audio**: Record 10s clip of held conversation → `reports/b60/conversation.wav`

---

## Test 4: Seated Height (Priority 4)

**Expected**: Gear, garlic, cross, black hole at comfortable hand level while seated

### Steps
1. SIT DOWN in real chair (not floor)
2. Launch game, skip intro
3. Look for gear (low-left), garlic (left), cross (right), black hole (right)
4. Reach for each - should be within arm's reach at hand level

### Success Criteria
- [ ] Gear visible and reachable (left, hand level)
- [ ] Garlic rack visible and reachable (left, hand level)
- [ ] Cross rack visible and reachable (right, hand level)
- [ ] Black hole visible and reachable (right, hand level, mid-air)
- [ ] None feel "too high off the floor"

### Failure Case (Old Build)
- Everything anchored at 1.5m+ (standing height)
- Seated player must reach UP uncomfortably

### Logs to Check
```bash
grep "hand height\|HandY" goliath-boot.log
# Should show: hand height derived from CURRENT head, not cached 2.01m
```

**Photo**: Seated view showing gear/racks in frame → `reports/b60/seated-layout.jpg`

---

## Test 5: Deliberate Squish Still Works

**Expected**: Rapid 65%+ pinch closure squishes ghost

### Steps
1. Grab ghost
2. Hold calmly for 2s
3. Rapidly close pinch 65%+ (deliberate squeeze)

### Success Criteria
- [ ] Ghost pops on rapid squeeze
- [ ] Log shows: "SQUISH... closed 65%+ within 0.4s"

### Failure Case
- Threshold too high, can't squish even when trying

---

## Test 6: VAD Soak Output File (Priority 1b)

**Expected**: File written to device after VAD soak test runs

### Steps
(VAD soak runs automatically if `-e goliath_argue 1` or similar launch extra)

If not run during normal play:
```bash
# Launch with argue soak flag
adb shell am start -n com.intentionalstudio.goliath/.MainActivity -e goliath_argue 1
```

### Success Criteria
- [ ] File exists on device
- [ ] Contains 10 test phrases
- [ ] Shows PASSED/FAILED result
- [ ] Includes closure count (target: 10/10 or 9/10)

### Pull Command
```bash
adb pull /sdcard/Android/data/com.intentionalstudio.goliath/files/vad-soak-device.txt reports/b60/vad-soak-device.txt
```

---

## Post-Test: Log Collection

```bash
# Boot log (this build's session)
adb pull /sdcard/Android/data/com.intentionalstudio.goliath/files/goliath-boot.log reports/b60/b60-build-boot.log

# Full logcat
adb logcat -d > reports/b60/b60-test-logcat.txt

# VAD soak (if run)
adb pull /sdcard/Android/data/com.intentionalstudio.goliath/files/vad-soak-device.txt reports/b60/vad-soak-device.txt
```

---

## Failure Escalation

### If Voices Still Don't Work After Fixes

1. Check boot log for exact failure point:
   - Conversation opened? (`[GOLIATH brain] {name} lifted`)
   - Transcript heard? (`[GOLIATH ear] transcript`)
   - LLM replied? (`[GOLIATH brain] {name} replies`)
   - TTS played? (`[GOLIATH voice] {name} speaks`)

2. If LLM replies but no sound:
   - Check system volume (line in boot log: "system volume 10/15")
   - Check TTS model (should be kokoro, 54 voices loaded)

3. If nothing happens:
   - Squish threshold may need further tuning (try 0.75)
   - Or enable **Tier 3** (WiFi mode):
     ```
     // In LocalAI.cs, force tier 3
     public static int ForceTier = 3; // whisper+llama+kokoro over WiFi
     ```

### Tier 3 Pivot Statement

If on-device proves unstable:
> "GOLIATH features a fully local AI conversation system with three tiers: entirely on-device (whisper + llama + kokoro), WiFi-local (PC hosting, no cloud), and hybrid (cloud STT/TTS, local LLM). The chimera entry uses tier 1 (on-device) for maximum autonomy."

Change Devpost wording from "entirely on the headset" to "fully local option (on-device or WiFi)."

---

## Success Metrics

**Minimum viable (ship)**:
- [ ] Intro plays and explains mission
- [ ] Ghosts held 10+s without popping
- [ ] At least 1 conversation works (heard + replied + voice)
- [ ] Seated layout comfortable

**Ideal (perfect)**:
- [ ] 10/10 conversations work
- [ ] VAD soak 10/10 phrases closed
- [ ] No grasp failures
- [ ] 90 Hz held for 15+ minutes

---

## Hardware Hard Rules Compliance

✅ **Proximity override BANNED**: Not used, app pauses when headset off
✅ **No power waste**: Game pauses on headset-off (proximity sensor)
✅ **Short device touch**: Single install, logs pulled after test, no unattended soak
✅ **State restored**: No guardian/sensor changes, clean exit

**Device safety**: Headset not drained, all states restored, founder tests at their convenience.
