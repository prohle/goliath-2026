using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

/// <summary>
/// Score and wave counter. No menus. Brief 44 (the founder: "remove the game over features"): no lives, no game-over
/// state, no restart flow, no red vignette, no hearts: an endless toy. An attack still lands (the squeal, the flinch)
/// and the ghost hops back; nothing is ever lost. The old notes, for the history: Brief 26: the
/// bare air flick does nothing; the game starts on the first successful grab. Before it, the lure
/// (WaveManager.Lure) puts a few ghosts on the board and the HUD says "Grab one."; after it the bottom
/// stays empty for good. The corner holds the score, the wave and three hearts, nothing else.
/// A ghost that reaches the player (GhostFactory.ReachM) attacks: a life and the vignette; it hops back
/// and lives on (brief 26: ghosts die only by throw, squash, squish or pull-apart). On the third life the
/// horde stays where it is, frozen and watching, waves stop, and the centre says "GAME OVER - grab a
/// ghost to restart"; grabbing one (after restartLockMs) restarts: the rest sink under the floor and the
/// one in the hand becomes wave 1's first ghost. Nothing is ever mass-deleted.
/// Also applies the Quest display settings (90 Hz, eye-buffer scale, foveation, sharpening) on device.
/// </summary>
[RequireComponent(typeof(FlickRecognizer), typeof(GhostFactory), typeof(WaveManager))]
[RequireComponent(typeof(KillJuice))]
public class GameManager : MonoBehaviour
{
    enum State { Ready, Playing, Over }

    [Header("Rules")]
    [SerializeField] string prompt = "Grab one.";
    [Tooltip("Brief 31: shown (top centre, small) while the room could not be read, instead of a silent floor-ring fallback.")]
    [SerializeField] string noScanText = "no room read \u2014 switch to WORLD"; // brief 48: no floor spawning, the gear offers the ghost world
    [Tooltip("Brief 31: one attack log line per ghost per this many seconds (they flooded logcat and rotated the buffer).")]
    [SerializeField] float attackLogEveryS = 2f;

    [Header("HUD (web index.html, px on the virtual web screen)")]
    [Tooltip("Unity-only. Metres in front of the eyes for the head-locked HUD.")]
    [SerializeField] float hudDepth = 1f;
    [SerializeField] float hudFontPx = 18f;
    [SerializeField] float hudTopPx = 12f;
    [SerializeField] float hudRightPx = 16f;
    [SerializeField] Color hudColor = new Color32(0xcf, 0xe8, 0xd8, 0xff); // #cfe8d8
    [SerializeField] float messageFontPx = 28f;
    [SerializeField] float messageBottomPx = 24f;
    [SerializeField] Color messageColor = new Color32(0xe6, 0xff, 0xf0, 0xff); // #e6fff0

    [Header("Quest display (applied on device only)")]
    [SerializeField] float displayHz = 90f;
    [Tooltip("Brief 23: eye buffer at 1.25x the runtime's recommended size, about the Quest 3 panel's native " +
             "resolution (1.0 is under it, the founder saw blur). Costs ~56% more pixels; drop to 1.0 if frames slip.")]
    [SerializeField] float eyeTextureScale = 1.25f;
    [Tooltip("Camera near clip, metres (brief 19). The assembly sets it on the camera too.")]
    [SerializeField] float nearClipM = 0.01f;

    FlickRecognizer recognizer;
    GhostFactory factory;
    WaveManager waves;
    KillJuice juice;
    TextMeshPro scoreText;
    TextMeshPro waveText;
    TextMeshPro messageText;
    TextMeshPro centreText;
    TextMeshPro roomText;
    // brief 35: where the weapons are and every way to kill, for the first guideS after they are placed
    TextMeshPro guideText;
    Wards wards;
    Grave grave;
    float guideAt = -1f;
    bool guideDone;
    const float GuideS = 20f;
    public const string KillMenu = "grab · slap · clap · squish · throw · bubble · black hole · tornado · galaxy · garlic · cross  (the list stays on the gear)"; // brief 51
    RoomScene room;
    bool shownNoScan;
    int attacksUnlogged;
    int shownScore = -1;
    int shownWave = -1;
    int shownKills = -1, shownCoach = -2;
    string shownStory;
    State objState = (State)(-1);
    State shownState = (State)(-1);
    bool shownPrompt;
    bool everGrabbed;
    readonly List<Ghost> killed = new List<Ghost>();
    State state = State.Ready;
    int score;
    int attacks; // brief 44: attacks that landed (nothing is lost by them)
    int kills; // brief 51: the objective line's count
    float playedAt = -1f;

    // ---------------------------------------------------------------- brief 51: the player always knows what is going on

    /// <summary>Brief 51: story mode's objective line (brief 49 sets it, e.g. "ERADICATE THE DEAD \u2014 7 remain");
    /// null = endless mode ("SURVIVE \u2014 wave N, X kills").</summary>
    public static string StoryObjective;
    public int Kills => kills;
    public string Objective { get; private set; } = "";
    /// <summary>Brief 56 (brief 51's coaching, made to fire): one line per mechanic, each shown ONCE per session for
    /// CoachShowS, never during the opening, on its own trigger; several due at once show one after another in this order.
    /// 1 a ghost in arm's reach (before the first grab; it takes the prompt's slot), 2 a palm held up (arming or charging a
    /// spell), 3 a circle drawn (a black hole opened), 4 a ward on the rack in view (within 50 deg of the gaze, 3 m),
    /// 5 a held ghost near the face (within 0.42 m of the eye).</summary>
    public static readonly string[] CoachLines =
    {
        "Pinch to grab",
        "Charge the tornado",
        "A black hole opens",
        "Garlic and cross on the rack",
        "Talk to it \u2014 it answers.",
    };
    const int CoachGrab = 0, CoachPalm = 1, CoachCircle = 2, CoachWards = 3, CoachTalk = 4;
    const float CoachShowS = 4f, CoachGapS = 1.2f;
    readonly float[] coachShownAt = { -1f, -1f, -1f, -1f, -1f };
    readonly bool[] coachDue = new bool[5];
    int coachNow = -1;
    float coachUntil = -1f, coachNextCheck, coachFreeAt;
    int coachFired;
    float heldSince = -1f;
    Spells spells;
    /// <summary>Brief 51: coaching lines shown this session (the soak's verdict).</summary>
    public int CoachFired => coachFired;
    public string CoachNow => coachNow >= 0 ? CoachLines[coachNow] : "";
    /// <summary>Brief 56: how many times line i showed this session (must end at exactly 1).</summary>
    public string CoachCensus()
    {
        var b = new System.Text.StringBuilder();
        for (int i = 0; i < CoachLines.Length; i++)
            b.Append(i > 0 ? "; " : "").Append(i + 1).Append(" \"").Append(CoachLines[i]).Append("\" ").Append(coachShownAt[i] >= 0f ? $"shown once at t={coachShownAt[i]:F1}" : "NOT shown");
        return b.ToString();
    }

    /// <summary>Brief 51's soak flag. Brief 56: the lines are per session now (nothing is stored), so this only logs.</summary>
    public static void ResetCoaching()
    {
        Debug.Log($"[GOLIATH coach] reset requested: the {CoachLines.Length} lines are per session (brief 56): each shows once this launch");
    }

    void CoachTick(float now)
    {
        if (coachNow >= 0 && now >= coachUntil)
        {
            Debug.Log($"[GOLIATH coach] t={now:F2}: line {coachNow + 1} \"{CoachLines[coachNow]}\" gone after {now - coachShownAt[coachNow]:F1} s");
            coachNow = -1;
            coachFreeAt = now + CoachGapS;
        }
        if (StoryMode.Opening) return; // never over the opening
        if (now >= coachNextCheck)
        {
            coachNextCheck = now + 0.2f;
            if (coachShownAt[CoachGrab] < 0f && !coachDue[CoachGrab] && !everGrabbed && GhostInReach()) Due(CoachGrab, now, "a ghost in arm's reach");
            if (coachShownAt[CoachPalm] < 0f && !coachDue[CoachPalm] && spells != null && spells.PalmUpHeld) Due(CoachPalm, now, "a palm held up");
            if (coachShownAt[CoachCircle] < 0f && !coachDue[CoachCircle] && grave != null && grave.DrawnOpened > 0) Due(CoachCircle, now, "a circle drawn: a black hole opened");
            if (coachShownAt[CoachWards] < 0f && !coachDue[CoachWards] && WardInView()) Due(CoachWards, now, "a ward on the rack in view");
            if (coachShownAt[CoachTalk] < 0f && !coachDue[CoachTalk] && HeldNearFace()) Due(CoachTalk, now, "a held ghost near the face");
        }
        // the grab line is moot once the player has grabbed
        if (coachDue[CoachGrab] && everGrabbed && coachNow != CoachGrab) { coachDue[CoachGrab] = false; coachShownAt[CoachGrab] = -2f; Debug.Log($"[GOLIATH coach] t={now:F2}: line 1 dropped: the player grabbed first"); }
        if (coachNow >= 0 || now < coachFreeAt) return;
        int want = -1;
        for (int i = 0; i < coachDue.Length; i++) if (coachDue[i]) { want = i; break; }
        if (want < 0) return;
        coachDue[want] = false;
        coachNow = want;
        coachUntil = now + CoachShowS;
        coachShownAt[want] = now;
        coachFired++;
        Debug.Log($"[GOLIATH coach] t={now:F2}: line {want + 1}/{CoachLines.Length} FIRES ONCE: \"{CoachLines[want]}\" for {CoachShowS:F0} s ({coachFired} this session)");
    }

    void Due(int i, float now, string why)
    {
        coachDue[i] = true;
        Debug.Log($"[GOLIATH coach] t={now:F2}: line {i + 1} due ({why})");
    }

    bool WardInView()
    {
        if (wards == null || recognizer == null || recognizer.Head == null) return false;
        Transform head = recognizer.Head;
        IReadOnlyList<Ward> all = wards.All;
        for (int i = 0; i < all.Count; i++)
        {
            Ward w = all[i];
            if (w == null || !w.InRack) continue;
            Vector3 d = w.transform.position - head.position;
            float m = d.magnitude;
            if (m < 0.05f || m > 3f) continue;
            if (Vector3.Dot(d / m, head.forward) >= 0.643f) return true; // 50 deg off the gaze: in the Quest 3's view
        }
        return false;
    }

    bool HeldNearFace()
    {
        Vector3 eye = factory.HeadWorld;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
            if (live[i].Held && live[i].Alive && (live[i].Centre - eye).sqrMagnitude <= 0.42f * 0.42f) return true;
        return false;
    }

    bool GhostInReach()
    {
        Vector3 eye = factory.HeadWorld;
        float r = factory.ArmReachM + 0.1f;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Entombed || g.Trapped) continue;
            Vector3 d = g.Centre - eye;
            if (d.x * d.x + d.z * d.z <= r * r) return true;
        }
        return false;
    }

    void ObjectiveTick()
    {
        // brief 56: the Ready line no longer repeats "grab one" (the founder: "the wording grab one constantly show")
        // brief 57: the live count, always ("ERADICATE THE DEAD - 7 remain"), updating on every kill and every spawn
        int left = Remaining();
        string o;
        if (StoryObjective != null)
            o = StoryObjective.StartsWith("ERADICATE THE DEAD") && left >= 0 ? $"{StoryObjective}: {left} remain" : StoryObjective;
        else if (state == State.Playing) o = $"ERADICATE THE DEAD \u2014 {Mathf.Max(left, 0)} remain\n<size=70%>wave {waves.Wave} \u00b7 {kills} kills</size>";
        else o = $"THE DEAD ARE COMING \u2014 {Mathf.Max(left, 0)} in sight";
        if (!StoryMode.Active && NightsManager.Instance != null && NightsManager.Instance.ProgressText.Length > 0) {
            var combat = GetComponent<CombatDirector>();
            o += "\n<size=65%>" + NightsManager.Instance.ProgressText;
            if (combat != null) o += $" · {combat.EncounterProgress}/{combat.EncounterTarget} banished";
            o += "</size>";
        }
        if (o == Objective) return;
        Objective = o;
        waveText.text = o;
        Debug.Log($"[GOLIATH objective] t={Time.unscaledTime:F2}: {o}");
    }
    float popAt = -1e9f;
    bool hudBuilt;

    public bool IsPlaying => state == State.Playing;

    // ---------------------------------------------------------------- brief 40: the world waits for the player

    /// <summary>Brief 40: the headset is off (its proximity sensor: OVRManager.isUserPresent). Every monster
    /// freezes (Time.timeScale 0: no march, climb, attack, spawn or flight), the audio is paused to silence,
    /// and it all resumes exactly where it was on wear. GhostReached refuses attacks while paused.</summary>
    public static bool Paused { get; private set; }
    bool lifecyclePaused;
    void OnApplicationPause(bool paused) {
        lifecyclePaused = paused;
        if (factory != null && waves != null) PauseTick();
    }
    float pausedAt;
    float timeScaleWas = 1f;
    string soakOff; // the soak's synthetic "headset off" (prox_close keeps the real sensor reading worn)

    /// <summary>Brief 40, the soak: take the headset off (why != null) or put it back on (null).</summary>
    public void SoakProximity(string why) => soakOff = why;

    // Brief 43: the pause is the prime suspect for "i cant hear any sound": AudioListener.pause silences the whole mix
    // while Unity's mixer keeps streaming frames, and the sensor alone (OVRManager.isUserPresent) could hold it with
    // the headset on the founder's head. Now the sensor must read "off" for offConfirmS WITH the head still (a worn
    // headset never holds still to 1.5 mm / 0.3 deg for a second) and no hand tracked; any head motion or a tracked
    // hand resumes at once. The mute is only ever the pause's: every frame out of pause forces it back off (logged).
    const float OffConfirmS = 1f;
    float sensorOffSince = -1f, stillSince = -1f, nextAudioLog;
    Vector3 stillPos;
    Quaternion stillRot = Quaternion.identity;
    bool sensorWas = true;
    int audioKey = -1;

    bool HeadStill(float now)
    {
        Transform head = recognizer != null ? recognizer.Head : null;
        if (head == null) return false;
        bool moved = (head.position - stillPos).sqrMagnitude > 0.0015f * 0.0015f || Quaternion.Angle(head.rotation, stillRot) > 0.3f;
        if (moved || stillSince < 0f)
        {
            stillPos = head.position;
            stillRot = head.rotation;
            stillSince = now;
            return false;
        }
        return now - stillSince >= OffConfirmS;
    }

    static bool AnyHandTracked()
    {
        foreach (OVRHand h in OVRHandCache)
            if (h != null && h.IsTracked) return true;
        return false;
    }

    static OVRHand[] handCache;
    static float handCacheAt = -1f;
    static OVRHand[] OVRHandCache
    {
        get
        {
            if (handCache == null || Time.unscaledTime - handCacheAt > 5f)
            {
                handCache = FindObjectsByType<OVRHand>(FindObjectsSortMode.None);
                handCacheAt = Time.unscaledTime;
            }
            return handCache;
        }
    }

    /// <summary>Brief 43: the mix chain's state, logged at launch and on every change: the voices' master, the
    /// listener's volume, the pause duck and its trigger.</summary>
    public string AudioState()
    {
        GhostVoices v = factory != null ? factory.Voices : null;
        return $"master {(v != null ? v.Master : -1f):F2} duck {(AudioListener.pause ? "ON (AudioListener.pause)" : "off")} " +
               $"(listener volume {AudioListener.volume:F2}, game paused {Paused}, proximity sensor {(sensorWas ? "worn" : "OFF")}" +
               $"{(sensorOffSince >= 0f ? $" for {Time.unscaledTime - sensorOffSince:F1} s" : "")}, trigger {(Paused ? "engaged" : sensorOffSince >= 0f ? "armed (head moving: ignored)" : "idle")}" +
               $"{(DuckOff ? ", duck disabled by -e goliath_duck off" : "")}, timeScale {Time.timeScale:F2})";
    }

    /// <summary>Brief 43, the bisect: -e goliath_duck off never pauses the audio.</summary>
    public static bool DuckOff;

    void AudioWatch(float now)
    {
        float want = GoliathAudio.ListenerVolume; // brief 57: the MASTER slider (no longer forced to 1)
        if (!Paused && (AudioListener.pause || Mathf.Abs(AudioListener.volume - want) > 0.001f))
        {
            if (AudioListener.pause || AudioListener.volume < want - 0.001f)
                Debug.Log($"[GOLIATH audio] t={now:F2}: MUTE OUTSIDE A PAUSE found (pause {AudioListener.pause}, volume {AudioListener.volume:F2}): forced back to MASTER {want:F2}");
            AudioListener.pause = false;
            AudioListener.volume = want;
        }
        // allocation-free per frame: the line is built only when the state changes (and every 30 s)
        GhostVoices v = factory != null ? factory.Voices : null;
        int key = (AudioListener.pause ? 1 : 0) | (Paused ? 2 : 0) | (sensorWas ? 4 : 0) | (DuckOff ? 8 : 0) | (sensorOffSince >= 0f ? 16 : 0) |
                  (Mathf.RoundToInt((v != null ? v.Master : -1f) * 100f) << 8);
        if (key != audioKey || now >= nextAudioLog)
        {
            audioKey = key;
            nextAudioLog = now + 30f;
            Debug.Log($"[GOLIATH audio] t={now:F2}: {AudioState()}");
        }
    }

    void PauseTick()
    {
        float now = Time.unscaledTime;
        bool sensor = true;
        string why = lifecyclePaused ? "Horizon OS suspended the app" : "headset removed";
#if UNITY_ANDROID && !UNITY_EDITOR
        sensor = OVRManager.instance == null || OVRManager.instance.isUserPresent;
#endif
        if (sensor != sensorWas)
        {
            sensorWas = sensor;
            sensorOffSince = sensor ? -1f : now;
            Debug.Log($"[GOLIATH pause] t={now:F2}: proximity sensor reads {(sensor ? "WORN" : "OFF")} (OVRManager.isUserPresent {sensor})");
        }
        bool still = HeadStill(now);
        bool off = lifecyclePaused || !sensor;
        bool present = !off;
        if (soakOff != null)
        {
            present = false;
            why = soakOff;
        }
        AudioWatch(now);
        if (!present == Paused) return;
        if (!present)
        {
            Paused = true;
            pausedAt = Time.unscaledTime;
            timeScaleWas = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            if (!DuckOff) AudioListener.pause = true;
            Debug.Log($"[GOLIATH pause] t={pausedAt:F2}: PAUSE ({why}): {factory.Live.Count} ghosts frozen where they are " +
                      $"({factory.GlassCount} on the glass), waves held at wave {waves.Wave}, audio paused, state {state}");
        }
        else
        {
            Paused = false;
            Time.timeScale = timeScaleWas;
            AudioListener.pause = false;
            AudioListener.volume = GoliathAudio.ListenerVolume;
            Debug.Log($"[GOLIATH pause] t={Time.unscaledTime:F2}: RESUME on wear after {Time.unscaledTime - pausedAt:F1} s: " +
                      $"{factory.Live.Count} ghosts carry on exactly where they stood, audio back");
        }
    }

    public int Score => score;

    // ---------------------------------------------------------------- brief 57: the count, the telegraph, the flick

    static readonly Color ObjectiveColor = new Color(1f, 0.93f, 0.78f, 1f);
    static readonly Color TelegraphColor = new Color(1f, 0.55f, 0.35f, 1f);
    TextMeshPro teleText;
    float teleUntil = -1f, nextRemainCheck;
    int shownRemain = int.MinValue;

    /// <summary>Brief 57: the dead left to eradicate: alive now plus the current scene's cast still to come (-1: unknown).</summary>
    public int Remaining()
    {
        CombatDirector d = factory != null ? factory.Director : null;
        if (d != null) return d.Remaining();
        int n = 0;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++) if (live[i].Alive) n++;
        return n;
    }

    /// <summary>Brief 57: the Director's next scene, announced 2-3 s before it arrives (threat, direction, scale).</summary>
    public void Telegraph(string line, float seconds)
    {
        if (teleText == null) return;
        teleText.text = line;
        teleUntil = Time.unscaledTime + seconds;
        Debug.Log($"[GOLIATH telegraph] t={Time.unscaledTime:F2}: \"{line}\" for {seconds:F1} s");
    }

    /// <summary>Brief 65: a telegraph in the night's own colour (the night's card reads as ITS night, not any night's).</summary>
    public void Telegraph(string line, float seconds, Color col)
    {
        if (teleText == null) return;
        teleText.color = col;
        Telegraph(line, seconds);
    }

    void TelegraphTick(float now)
    {
        if (teleText == null || teleUntil < 0f) return;
        float left = teleUntil - now;
        if (left <= 0f)
        {
            teleText.text = "";
            teleUntil = -1f;
            if (teleText.color != TelegraphColor) teleText.color = TelegraphColor; // brief 65: the night's colour goes with the card
            return;
        }
        float a = Mathf.Clamp01(left / 0.5f) * (0.75f + 0.25f * Mathf.Sin(now * 9f));
        if (Mathf.Abs(teleText.alpha - a) > 0.02f) teleText.alpha = a;
    }

    float nextFlickLog;
    /// <summary>Brief 57: flicks that landed since launch, and how many of them killed (the soak's evidence).</summary>
    public static int Flicks, FlickKills;

    /// <summary>
    /// Brief 57, the flick hurts (the founder: "when i flick them with any finger, they dont get hurt or disappear"): a
    /// fingertip flicked into a ghost is 1 damage and a knockback stagger: it reels away from the finger (the ward's
    /// repel, 0.3 s), flashes (the hit pulse), shrieks and gets a thump. Never a no-op: a smug ghost still bounces it
    /// (the boing), a 1-hp ghost dies to it (scored and juiced like any kill), and during the opening it only reels.
    /// The first flick on the Ready board starts play, as a grab does.
    /// </summary>
    public bool FlickHit(Ghost g, Vector3 at, Vector3 vel, string who)
    {
        if (g == null || !g.Alive || GhostArgue.Protects(g)) return false;
        float now = Time.unscaledTime;
        Flicks++;
        int hp0 = g.Hp;
        if (factory.Voices != null) factory.Voices.Play(Sfx.Thump, at, 0.75f, 1.6f);
        if (StoryMode.Opening)
        {
            g.Repel(at - vel.normalized * 0.05f);
            Debug.Log($"[GOLIATH flick] t={now:F2}: {who} FLICKS {g.name} at {vel.magnitude:F2} m/s during the opening: it reels (no damage in the opening)");
            return false;
        }
        if (state == State.Ready)
        {
            PromptDone($"the first flick ({g.name})");
            Debug.Log($"[GOLIATH game] t={now:F2}: first flick ({g.name}): start, {factory.Live.Count} on the board adopted");
            StartGame(factory.Live.Count);
        }
        if (Intangible(g, "a flick"))
        {
            Debug.Log($"[GOLIATH flick] t={now:F2}: {who} FLICKS {g.name} at {vel.magnitude:F2} m/s: smug, it BOUNCES (roast it first)");
            return false;
        }
        bool died = g.Hit();
        if (died)
        {
            FlickKills++;
            killed.Clear();
            killed.Add(g);
            waves.Killed(Counted(killed));
            Tell(killed, "flick");
            kills++;
            score += juice.PointsPerKill;
            popAt = now * 1000f;
            juice.Kill(killed);
        }
        else
        {
            g.Knockback(vel, 2.8f); // Visible shove, no extra landing damage.
            if (factory.Voices != null) factory.Voices.Say(g, VoiceKind.Shriek);
        }
        if (now >= nextFlickLog || died)
        {
            nextFlickLog = now + 0.25f;
            Debug.Log($"[GOLIATH flick] t={now:F2}: {who} FLICKS {g.name} at {vel.magnitude:F2} m/s: hp {hp0} -> {g.Hp}, " +
                      (died ? "it DIES (the flick finished it: scored)" : "knocked back, flashing, shrieking") + $" ({Flicks} flicks, {FlickKills} flick kills)");
        }
        return died;
    }
    /// <summary>Brief 44: attacks that landed since the start (no lives: the count is all they cost).</summary>
    public int Attacks => attacks;
    /// <summary>Brief 53: seconds of play so far (the show-runner's state).</summary>
    public float PlayedS => playedAt >= 0f ? Time.unscaledTime - playedAt : 0f;

    void Awake()
    {
        recognizer = GetComponent<FlickRecognizer>();
        factory = GetComponent<GhostFactory>();
        waves = GetComponent<WaveManager>();
        juice = GetComponent<KillJuice>();
        room = GetComponent<RoomScene>();
        wards = GetComponent<Wards>();
        grave = GetComponent<Grave>();
        spells = GetComponent<Spells>();
        if (GetComponent<GoliathAudio>() == null) gameObject.AddComponent<GoliathAudio>(); // brief 57: volumes, music bed, sting, heal
        QuestDisplaySetup();
    }

    void Start()
    {
        waves.Lure(); // something to grab before the first game
        StartCoroutine(QualityLine());
    }

    /// <summary>Brief 35: every launch, once the eye buffers exist, what the headset actually renders at.</summary>
    System.Collections.IEnumerator QualityLine()
    {
        yield return new WaitForSecondsRealtime(4f);
        float urpScale = GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp ? urp.renderScale : -1f;
        string fov = "n/a (editor)";
#if UNITY_ANDROID && !UNITY_EDITOR
        var displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        string xr = displays.Count > 0 ? displays[0].foveatedRenderingLevel.ToString("F2") : "no display";
        fov = $"{OVRManager.foveatedRenderingLevel}, dynamic {OVRManager.useDynamicFoveatedRendering}, XR display level {xr}";
#endif
        Debug.Log($"[GOLIATH quality] eye buffer {XRSettings.eyeTextureWidth}x{XRSettings.eyeTextureHeight} " +
                  $"(XR scale {XRSettings.eyeTextureResolutionScale:F2}, URP render scale {urpScale:F2}, wanted {eyeTextureScale:F2}), " +
                  $"foveation {fov}, MSAA {QualitySettings.antiAliasing}x, near clip {(Camera.main != null ? Camera.main.nearClipPlane : -1f):F3} m");
        factory.LogMaterials();
    }

    [Header("Brief 38: the head-lamp (one soft light that moves with your head, no shadows)")]
    [SerializeField] float headLampIntensity = 1.1f;
    [SerializeField] Color headLampColor = new Color(1f, 0.95f, 0.88f, 1f);
    [Tooltip("Degrees the lamp points below the gaze, and to the right of it (light from above-left of the eye).")]
    [SerializeField] Vector2 headLampTiltDeg = new Vector2(28f, -12f);

    /// <summary>Brief 38, "look like real": the creatures carry real light response as you move. A directional
    /// lamp on the eye becomes the main light (RenderSettings.sun); the scene's fixed directional is switched
    /// off so it stays one light.</summary>
    void HeadLamp(Camera eye)
    {
        if (eye == null) return;
        var lamp = new GameObject("Head Lamp").AddComponent<Light>();
        lamp.type = LightType.Directional;
        lamp.transform.SetParent(eye.transform, false);
        lamp.transform.localRotation = Quaternion.Euler(headLampTiltDeg.x, headLampTiltDeg.y, 0f);
        lamp.intensity = headLampIntensity;
        lamp.color = headLampColor;
        lamp.shadows = LightShadows.None;
        int off = 0;
        foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l != lamp && l.type == LightType.Directional && l.enabled) { l.enabled = false; off++; }
        RenderSettings.sun = lamp;
        Debug.Log($"[GOLIATH quality] head-lamp on the eye: directional {headLampIntensity:F2}, tilt {headLampTiltDeg.x:F0}/{headLampTiltDeg.y:F0} deg, " +
                  $"no shadows, the main light; {off} fixed directional light(s) switched off");
    }

    void QuestDisplaySetup()
    {
        // 5 cm ghosts in the hand sit 0.2-0.4 m from the eye: a 0.1 m near plane would cut them.
        Camera eye = Camera.main;
        if (eye != null && eye.nearClipPlane > nearClipM) eye.nearClipPlane = nearClipM;
        HeadLamp(eye);
#if UNITY_ANDROID && !UNITY_EDITOR
        // Brief 23, "not crisp": High + dynamic foveation rendered everything off the lens centre at a
        // fraction of the resolution, and the ghosts are mostly off-centre (on the floor, in the hand).
        // Brief 35: foveation OFF entirely. A held ghost sits low in the view, in the periphery that even
        // Low foveation renders coarser; the GPU uses 1-3 ms of the 11 ms budget, so spend it on sharpness.
        OVRManager.foveatedRenderingLevel = OVRManager.FoveatedRenderingLevel.Off;
        OVRManager.useDynamicFoveatedRendering = false;
        // ...and through Unity's own XR display (the OpenXR foveation features read this one).
        var displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        foreach (XRDisplaySubsystem d in displays) d.foveatedRenderingLevel = 0f;
        // Brief 30: XRSettings.eyeTextureResolutionScale never stuck: URP writes the XR display's scale from
        // the pipeline asset's renderScale every frame (UniversalRenderPipeline: XRSystem.SetRenderScale(
        // cameraData.renderScale)). The asset's renderScale is the knob; in XR it sizes the eye buffers
        // directly (no intermediate texture, no extra blit).
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp) urp.renderScale = eyeTextureScale;
        else XRSettings.eyeTextureResolutionScale = eyeTextureScale;
        if (OVRManager.instance != null) OVRManager.instance.sharpenType = OVRPlugin.LayerSharpenType.Quality;
        if (OVRManager.display != null) OVRManager.display.displayFrequency = displayHz;
        Debug.Log($"GameManager: display {displayHz} Hz, render scale {eyeTextureScale} (URP asset; the eye buffers follow on the first frame), " +
                  $"foveation {OVRManager.foveatedRenderingLevel}, dynamic {OVRManager.useDynamicFoveatedRendering}, sharpen Quality");
#endif
    }

    /// <summary>
    /// Brief 26, GhostGrab: a pinch closed on g. The first grab starts the game with the lure adopted
    /// into wave 1. Brief 44: there is no game over, so no restart.
    /// </summary>
    public void OnGrab(Ghost g)
    {
        heldSince = Time.unscaledTime;
        if (StoryMode.Opening && state == State.Ready) return; // brief 56: a ghost of the opening's column is a toy, not the start
        PromptDone($"the first grab ({g.name})");
        if (state == State.Ready)
        {
            Debug.Log($"[GOLIATH game] t={Time.unscaledTime:F2}: first grab ({g.name}): start, {factory.Live.Count} on the board adopted");
            StartGame(factory.Live.Count);
        }
    }

    /// <summary>Brief 48: the trap circle sealed round ghosts before the first grab: play starts as a grab would.</summary>
    public void OnTrapStart()
    {
        if (state != State.Ready || StoryMode.Opening) return;
        PromptDone("the first trap");
        Debug.Log($"[GOLIATH game] t={Time.unscaledTime:F2}: first trap: start, {factory.Live.Count} on the board adopted");
        StartGame(factory.Live.Count);
    }

    /// <summary>Brief 26, the perf soak (FrameStats, adb intent extra goliath_soak): play starts with nobody in the headset.</summary>
    public void Soak(int wave)
    {
        PromptDone("a soak starts play");
        StartGame(0);
        waves.BeginAt(wave);
        Debug.Log($"[GOLIATH fps] soak: play starts (the Director's encounters; no lives, brief 44)");
    }

    // ---------------------------------------------------------------- brief 56: "Grab one." shows once, then leaves

    float promptAt = -1f, promptShownAt = -1f;
    string promptWhy = "";

    /// <summary>Brief 56: StoryMode arms the prompt when the opening is over (0 s after the full intro, 3 s after a skip,
    /// 0 s on a launch without one). It shows from then until the first grab (or kill), then never again this session.</summary>
    public void ArmPrompt(float delayS, string why)
    {
        if (everGrabbed || promptAt >= 0f) return;
        promptAt = Time.unscaledTime + Mathf.Max(0f, delayS);
        promptWhy = why;
        Debug.Log($"[GOLIATH prompt] t={Time.unscaledTime:F2}: \"{prompt}\" armed: appears in {delayS:F1} s ({why})");
    }

    void PromptDone(string why)
    {
        if (everGrabbed) return;
        everGrabbed = true;
        float now = Time.unscaledTime;
        Debug.Log(promptShownAt >= 0f
            ? $"[GOLIATH prompt] t={now:F2}: \"{prompt}\" DIES on {why} after {now - promptShownAt:F1} s in view: gone for the session"
            : $"[GOLIATH prompt] t={now:F2}: \"{prompt}\" never needed: {why} came first; gone for the session");
    }

    bool PromptVisible(float now)
    {
        if (everGrabbed || StoryMode.Opening || promptAt < 0f || now < promptAt) return false;
        if (promptShownAt < 0f)
        {
            promptShownAt = now;
            Debug.Log($"[GOLIATH prompt] t={now:F2}: \"{prompt}\" APPEARS ({promptWhy}); it stays until the first grab");
        }
        return true;
    }

    void StartGame(int adopt)
    {
        score = 0;
        attacks = 0;
        kills = 0;
        playedAt = Time.unscaledTime;
        state = State.Playing;
        factory.Frozen = false;
        waves.Begin(adopt);
    }

    /// <summary>
    /// Called by GhostFactory when a thrown ghost lands, or hits others in flight. Each takes 1 damage;
    /// the ones it killed score and get the juice. Brief 26: the flick no longer calls this.
    /// </summary>
    public void DamageKills(List<Ghost> hits, int damage = 1, string attack = "throw", IReadOnlyDictionary<Ghost, int> damageByTarget = null)
    {
        if (state == State.Ready && !StoryMode.Opening) OnTrapStart();
        if (state != State.Playing || hits.Count == 0) return;
        killed.Clear();
        for (int i = 0; i < hits.Count; i++)
        {
            if (GhostArgue.Protects(hits[i]) || Intangible(hits[i], "a hit")) continue;
            int amount = damageByTarget != null && damageByTarget.TryGetValue(hits[i], out int assigned) ? assigned : damage;
            for (int point = 0; point < amount && hits[i].Alive; point++)
                if (hits[i].Hit()) killed.Add(hits[i]);
        }
        if (killed.Count == 0) return;
        waves.Killed(Counted(killed));
        Tell(killed, attack);
        kills += killed.Count;
        score += killed.Count * juice.PointsPerKill;
        popAt = Time.unscaledTime * 1000f;
        juice.Kill(killed);
    }

    /// <summary>
    /// Instant kills whatever the hp: HandSmash's squash and fist smash (brief 24), GhostGrab's squish and
    /// pull-apart (brief 26), the trap bubble's pop and the burial (brief 27). Scored like any kill, no
    /// bonus; big = the fist's big shake, shakeK scales the shake (the burial's is the biggest).
    /// </summary>
    public void InstantKills(List<Ghost> hits, bool big, float shakeK = 1f, bool mosquito = false)
    {
        if (hits.Count == 0) return;
        if (state == State.Ready && StoryMode.Opening) return; // brief 56: nothing dies during the opening
        if (state == State.Ready)
        {
            // Brief 48: a kill gesture (the slap, the trap, a spell) starts play as the first grab does: never a dead gesture
            PromptDone($"the first kill ({hits[0].name})");
            Debug.Log($"[GOLIATH game] t={Time.unscaledTime:F2}: first kill ({hits[0].name}): start, {factory.Live.Count} on the board adopted");
            StartGame(factory.Live.Count);
        }
        if (state != State.Playing) return;
        killed.Clear();
        for (int i = 0; i < hits.Count; i++)
        {
            if (!hits[i].Alive || GhostArgue.Protects(hits[i])) continue;
            if (mosquito && hits[i].Smug) hits[i].CrackSmug("slapped flat like a mosquito"); // brief 48: a slap never bounces
            else if (Intangible(hits[i], big ? "the fist" : "a kill")) continue;
            hits[i].Kill();
            killed.Add(hits[i]);
        }
        if (killed.Count == 0) return;
        waves.Killed(Counted(killed));
        if (factory.Voices != null)
            factory.Voices.Play(mosquito ? Sfx.Squelch : Sfx.Thump, killed[0].Centre, 1f, big ? 0.65f : 1.1f);
        Tell(killed, mosquito ? "slap" : big ? "fist" : "crush");
        kills += killed.Count;
        score += killed.Count * juice.PointsPerKill;
        popAt = Time.unscaledTime * 1000f;
        juice.Kill(killed, big || mosquito, shakeK);
        if (mosquito) juice.Splat(killed); // brief 48: the fattest splat in the juice layer
    }

    /// <summary>Brief 29: the smug rule, the only immunity: a smug ghost shrugs off every kill (a boing, a wobble).
    /// HandSmash's slap splits it instead (GhostFactory.SplitSmug) before it gets here.</summary>
    bool Intangible(Ghost g, string what)
    {
        if (!g.Smug) return false;
        g.Rebuff();
        if (Time.unscaledTime - g.AttackLogAt >= 1f)
        {
            g.AttackLogAt = Time.unscaledTime;
            Debug.Log($"[GOLIATH smug] t={Time.unscaledTime:F2}: {what} BOUNCES off {g.name} (smug: roast it first)");
        }
        return true;
    }

    /// <summary>Brief 44: the Director hears every kill (the Tease ends when its ghost is banished).</summary>
    void Tell(List<Ghost> ks, string verb)
    {
        ShowRunner.NoteKill(verb, ks.Count); // brief 53: the live Director's game state
        CombatDirector d = factory.Director;
        if (d == null) return;
        for (int i = 0; i < ks.Count; i++) d.Killed(ks[i]);
    }

    /// <summary>Kills that count toward the wave (a coven witch, a cluster pumpkin, a split's extra do not).</summary>
    int Counted(List<Ghost> ks)
    {
        int n = 0;
        for (int i = 0; i < ks.Count; i++) if (!ks[i].Extra) n++;
        return n;
    }

    /// <summary>Brief 32: a swatted bat (+2), straight onto the score.</summary>
    public void AddScore(int pts)
    {
        if (state != State.Playing) return;
        score += pts;
        popAt = Time.unscaledTime * 1000f;
    }

    /// <summary>Brief 34: an archer's arrow hit the head: the squeal. Brief 44: no life is lost, no vignette.</summary>
    public void ArrowHit(string from)
    {
        if (GhostArgue.ConversationActive) return;
        if (state != State.Playing) return;
        attacks++;
        juice.LifeLost();
        Debug.Log($"[GOLIATH archer] t={Time.unscaledTime:F2}: an arrow from {from} HITS the head ({attacks} attacks landed; no lives, brief 44)");
    }

    /// <summary>Called by GhostFactory when a ghost reaches the player. Brief 26: an attack, not a
    /// death. True when it cost a life (the ghost hops back); false outside play (it stands and watches).</summary>
    public bool GhostReached(Ghost g)
    {
        if (!g.Alive || state != State.Playing || Paused || GhostArgue.ConversationActive) return false;
        attacks++;
        juice.LifeLost();
        float t = Time.unscaledTime;
        if (t - g.AttackLogAt >= attackLogEveryS)
        {
            g.AttackLogAt = t;
            Debug.Log($"[GOLIATH game] t={t:F2}: {g.name} attacked {g.Where} ({attacks} attacks landed; no lives, brief 44)" +
                      (attacksUnlogged > 0 ? $" ({attacksUnlogged} more attacks unlogged since the last line)" : ""));
            attacksUnlogged = 0;
        }
        else attacksUnlogged++;
        return true;
    }

    void Update()
    {
        PauseTick();
        if (!hudBuilt) BuildHud();
        if (!hudBuilt) return;
        float now = Time.unscaledTime * 1000f;

        // Brief 26: text and hearts only when they change (a TMP text set every frame rebuilt the mesh and
        // allocated a string each frame).
        if (state != shownState)
        {
            shownState = state;
            scoreText.gameObject.SetActive(state != State.Ready);
            waveText.gameObject.SetActive(true); // brief 51: the objective line, always
            centreText.text = ""; // brief 44: no game over
        }
        if (score != shownScore)
        {
            shownScore = score;
            scoreText.SetText("{0}", score);
        }
        if (Time.unscaledTime >= nextRemainCheck)
        {
            nextRemainCheck = Time.unscaledTime + 0.25f;
            int r = Remaining();
            if (r != shownRemain) { shownRemain = r; shownWave = -2; } // forces the line below
        }
        TelegraphTick(Time.unscaledTime);
        if (waves.Wave != shownWave || kills != shownKills || StoryObjective != shownStory || state != objState)
        {
            shownWave = waves.Wave;
            shownKills = kills;
            shownStory = StoryObjective;
            objState = state;
            ObjectiveTick();
        }
        if (heldSince >= 0f && !AnyHeld()) heldSince = -1f;
        CoachTick(Time.unscaledTime);
        float pop = juice.PopScale(now - popAt);
        if (scoreText.transform.localScale.x != pop) scoreText.transform.localScale = Vector3.one * pop;
        // brief 56: armed after the opening, gone on the first grab; a safety net arms it if no StoryMode ever does
        if (promptAt < 0f && !everGrabbed && !StoryMode.Opening && StoryMode.Instance == null && Time.timeSinceLevelLoad > 3f) ArmPrompt(0f, "no StoryMode in the scene");
        bool showPrompt = PromptVisible(Time.unscaledTime);
        if (showPrompt != shownPrompt || coachNow != shownCoach || messageText.text.Length == 0 && showPrompt)
        {
            shownPrompt = showPrompt;
            shownCoach = coachNow;
            messageText.text = coachNow >= 0 ? CoachLines[coachNow] : showPrompt ? prompt : ""; // brief 51: a coaching line takes the slot
        }

        // Brief 48: no room read (no anchors, no depth surfaces, not the ghost world) = no spawns, and the HUD says so
        bool noScan = room != null && !room.RoomRead && (room.NoScan || Time.unscaledTime > 15f);
        if (noScan != shownNoScan)
        {
            shownNoScan = noScan;
            roomText.text = noScan ? noScanText : "";
            Debug.Log(noScan ? $"[GOLIATH game] HUD: {noScanText} ({room.RoomReadWhy})" : $"[GOLIATH game] HUD: room read ({room.RoomReadWhy})");
        }

        Guide();
    }

    bool AnyHeld()
    {
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
            if (live[i].Held) return true;
        return false;
    }

    /// <summary>Brief 35: once the wards and the grave are down, say where they are and the kill menu, GuideS seconds.</summary>
    void Guide()
    {
        if (guideDone || StoryMode.Opening) return; // brief 56: never over the opening
        float t = Time.unscaledTime;
        if (guideAt < 0f)
        {
            string w = wards != null ? wards.Summary : "";
            string g = grave != null ? grave.Where : "";
            bool ready = (wards == null || w.Length > 0) && (grave == null || g.Length > 0);
            if (!ready) return;
            guideAt = t;
            string where = w + (w.Length > 0 && g.Length > 0 ? " · " : "") + (g.Length > 0 ? "the grave is open " + g : "");
            guideText.text = where + "\n" + KillMenu;
            Debug.Log($"[GOLIATH game] HUD guide for {GuideS:F0} s: {where} | {KillMenu}");
            return;
        }
        if (t - guideAt < GuideS) return;
        guideDone = true;
        guideText.text = "";
    }

    // --- head-locked HUD: score and wave top-right, the prompt bottom-centre (brief 44: no hearts, no vignette) ---

    void BuildHud()
    {
        Transform head = recognizer.Head;
        if (head == null) return;
        float k = recognizer.PxPerUnitAt1;
        float halfW = recognizer.ReferenceScreenWidthPx * 0.5f;
        float halfH = recognizer.ReferenceScreenHeightPx * 0.5f;
        float d = hudDepth;
        float m = d / k; // metres per virtual px at the HUD depth

        scoreText = juice.MakeText("HUD Score", head, hudColor, TextAlignmentOptions.TopRight, new Vector2(1f, 1f));
        scoreText.fontSize = juice.FontSizeFor(hudFontPx, d);
        scoreText.transform.localPosition = new Vector3((halfW - hudRightPx) * m, (halfH - hudTopPx) * m, d);

        // brief 51: the objective line, top-left ("SURVIVE - wave N, X kills"; story mode: "ERADICATE THE DEAD - N remain")
        // brief 57 (the founder did not know how many were left): the objective is top-centre, inside the sharp part of
        // the lens (the corner sat in the Quest's blurry edge), larger, with a dark outline so it reads over any scene
        waveText = juice.MakeText("HUD Objective", head, ObjectiveColor, TextAlignmentOptions.Top, new Vector2(0.5f, 1f));
        waveText.fontSize = juice.FontSizeFor(hudFontPx * 1.45f, d);
        waveText.transform.localPosition = new Vector3(0f, (halfH - hudTopPx) * m * 0.62f, d);
        waveText.rectTransform.sizeDelta = new Vector2(1.2f * d, 0.2f * d);
        waveText.outlineWidth = 0.22f;
        waveText.outlineColor = new Color32(0, 0, 0, 230);
        if (waveText.fontMaterial != null) waveText.fontMaterial.renderQueue = 3110;
        // brief 57: what comes next, 2-3 s before it arrives ("A troop marches from the nave"), under the objective
        teleText = juice.MakeText("HUD Telegraph", head, TelegraphColor, TextAlignmentOptions.Top, new Vector2(0.5f, 1f));
        teleText.fontSize = juice.FontSizeFor(hudFontPx * 1.3f, d);
        teleText.transform.localPosition = new Vector3(0f, (halfH - hudTopPx) * m * 0.62f - hudFontPx * 3.4f * m, d);
        teleText.rectTransform.sizeDelta = new Vector2(1.2f * d, 0.15f * d);
        teleText.outlineWidth = 0.22f;
        teleText.outlineColor = new Color32(0, 0, 0, 230);
        teleText.fontStyle = TMPro.FontStyles.Bold | TMPro.FontStyles.Italic;
        if (teleText.fontMaterial != null) teleText.fontMaterial.renderQueue = 3110;
        teleText.text = "";

        messageText = juice.MakeText("HUD Message", head, messageColor, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f));
        messageText.fontSize = juice.FontSizeFor(messageFontPx, d);
        messageText.transform.localPosition = new Vector3(0f, -(halfH - messageBottomPx) * m, d);

        centreText = juice.MakeText("HUD Centre", head, messageColor, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        centreText.fontSize = juice.FontSizeFor(messageFontPx, d);
        centreText.transform.localPosition = new Vector3(0f, 0f, d);

        roomText = juice.MakeText("HUD Room", head, hudColor, TextAlignmentOptions.Top, new Vector2(0.5f, 1f));
        roomText.fontSize = juice.FontSizeFor(hudFontPx, d);
        roomText.transform.localPosition = new Vector3(0f, (halfH - hudTopPx) * m * 0.62f - hudFontPx * 5.4f * m, d); // brief 57: under the objective

        guideText = juice.MakeText("HUD Guide", head, hudColor, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f));
        guideText.fontSize = juice.FontSizeFor(hudFontPx, d);
        guideText.transform.localPosition = new Vector3(0f, -(halfH - messageBottomPx - messageFontPx * 1.8f) * m, d);
        guideText.rectTransform.sizeDelta = new Vector2(1.1f * d, 0.3f * d);
        guideText.text = "";

        hudBuilt = true;
    }


}
