using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

/// <summary>
/// Score, wave counter, three lives, the red vignette, game over and restart. No menus. Brief 26: the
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
    [Tooltip("product.md / tasks.md 2.2: three lives")]
    [SerializeField] int startLives = 3;
    [Tooltip("design.md juice table: life lost = red vignette 0.3 s")]
    [SerializeField] float vignetteMs = 300f;
    [Tooltip("A grab restarts only this long after game over (same length as the web WAVE_PAUSE_MS).")]
    [SerializeField] float restartLockMs = 2000f;
    [SerializeField] string prompt = "Grab one.";
    [SerializeField] string gameOverText = "GAME OVER \u2014 grab a ghost to restart";
    [Tooltip("Brief 31: shown (top centre, small) while the room could not be read, instead of a silent floor-ring fallback.")]
    [SerializeField] string noScanText = "no room scan \u2014 floor only";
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
    [SerializeField] Color vignetteColor = Color.red;
    [Tooltip("Heart height in virtual web-screen px; the row sits under the wave counter.")]
    [SerializeField] float heartPx = 16f;
    [SerializeField] float heartGapPx = 6f;
    [SerializeField] Color heartColor = new Color32(0xd0, 0x10, 0x1c, 0xff);
    [SerializeField] Color heartLostColor = new Color32(0x50, 0x18, 0x1c, 0x60);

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
    public const string KillMenu = "kill: throw · slap down · clap between palms · fist crush · fist pound · pull apart · grave · bubble";
    RoomScene room;
    bool shownNoScan;
    int attacksUnlogged;
    int shownScore = -1;
    int shownWave = -1;
    int shownLives = -1;
    State shownState = (State)(-1);
    bool shownPrompt;
    readonly List<Material> heartMats = new List<Material>();
    readonly List<MeshRenderer> hearts = new List<MeshRenderer>();
    bool everGrabbed;
    Material vignetteMat;
    MeshRenderer vignetteRenderer;
    readonly List<Ghost> killed = new List<Ghost>();
    State state = State.Ready;
    int score;
    int lives;
    float popAt = -1e9f;
    float vignetteAt = -1e9f;
    float overAt = -1e9f;
    bool hudBuilt;

    public bool IsPlaying => state == State.Playing;

    // ---------------------------------------------------------------- brief 40: the world waits for the player

    /// <summary>Brief 40: the headset is off (its proximity sensor: OVRManager.isUserPresent). Every monster
    /// freezes (Time.timeScale 0: no march, climb, attack, spawn or flight), the audio is paused to silence,
    /// and it all resumes exactly where it was on wear. GhostReached refuses attacks while paused.</summary>
    public static bool Paused { get; private set; }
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
        if (!Paused && (AudioListener.pause || AudioListener.volume < 0.999f))
        {
            Debug.Log($"[GOLIATH audio] t={now:F2}: MUTE OUTSIDE A PAUSE found (pause {AudioListener.pause}, volume {AudioListener.volume:F2}): forced back on");
            AudioListener.pause = false;
            AudioListener.volume = 1f;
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
        string why = "proximity sensor: headset off, the head still, no hand tracked";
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
        bool off = !sensor && sensorOffSince >= 0f && now - sensorOffSince >= OffConfirmS && still && !AnyHandTracked();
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
            AudioListener.volume = 1f;
            Debug.Log($"[GOLIATH pause] t={Time.unscaledTime:F2}: RESUME on wear after {Time.unscaledTime - pausedAt:F1} s: " +
                      $"{factory.Live.Count} ghosts carry on exactly where they stood, audio back");
        }
    }

    public int Score => score;
    public int Lives => lives;

    void Awake()
    {
        recognizer = GetComponent<FlickRecognizer>();
        factory = GetComponent<GhostFactory>();
        waves = GetComponent<WaveManager>();
        juice = GetComponent<KillJuice>();
        room = GetComponent<RoomScene>();
        wards = GetComponent<Wards>();
        grave = GetComponent<Grave>();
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
    /// into wave 1; after game over (and restartLockMs) a grab restarts with a fresh board: every other
    /// ghost sinks under the floor, g stays in the hand as wave 1's first.
    /// </summary>
    public void OnGrab(Ghost g)
    {
        float now = Time.unscaledTime * 1000f;
        everGrabbed = true; // the prompt has done its job
        if (state == State.Ready)
        {
            Debug.Log($"[GOLIATH game] t={Time.unscaledTime:F2}: first grab ({g.name}): start, {factory.Live.Count} on the board adopted");
            StartGame(factory.Live.Count);
        }
        else if (state == State.Over && now - overAt >= restartLockMs)
        {
            Debug.Log($"[GOLIATH game] t={Time.unscaledTime:F2}: grab after game over ({g.name}): restart, the others sink");
            if (restartBtn != null) restartBtn.gameObject.SetActive(false);
            factory.Dismiss(g);
            StartGame(1);
        }
    }

    /// <summary>Brief 26, the perf soak (FrameStats, adb intent extra goliath_soak): play from wave n with
    /// lives that never run out, so a full wave stays alive with nobody in the headset.</summary>
    public void Soak(int wave)
    {
        everGrabbed = true;
        soak = true;
        StartGame(0);
        waves.BeginAt(wave);
        Debug.Log($"[GOLIATH fps] soak: wave {wave}, {waves.Remaining} ghosts, lives never run out");
    }

    bool soak;

    void StartGame(int adopt)
    {
        score = 0;
        lives = startLives;
        state = State.Playing;
        factory.Frozen = false;
        waves.Begin(adopt);
    }

    /// <summary>
    /// Called by GhostFactory when a thrown ghost lands, or hits others in flight. Each takes 1 damage;
    /// the ones it killed score and get the juice. Brief 26: the flick no longer calls this.
    /// </summary>
    public void DamageKills(List<Ghost> hits)
    {
        if (state != State.Playing || hits.Count == 0) return;
        killed.Clear();
        for (int i = 0; i < hits.Count; i++)
        {
            if (Intangible(hits[i], "a hit")) continue;
            if (hits[i].Hit()) killed.Add(hits[i]);
        }
        if (killed.Count == 0) return;
        waves.Killed(Counted(killed));
        score += killed.Count * juice.PointsPerKill;
        popAt = Time.unscaledTime * 1000f;
        juice.Kill(killed);
    }

    /// <summary>
    /// Instant kills whatever the hp: HandSmash's squash and fist smash (brief 24), GhostGrab's squish and
    /// pull-apart (brief 26), the trap bubble's pop and the burial (brief 27). Scored like any kill, no
    /// bonus; big = the fist's big shake, shakeK scales the shake (the burial's is the biggest).
    /// </summary>
    public void InstantKills(List<Ghost> hits, bool big, float shakeK = 1f)
    {
        if (state != State.Playing || hits.Count == 0) return;
        killed.Clear();
        for (int i = 0; i < hits.Count; i++)
        {
            if (!hits[i].Alive || Intangible(hits[i], big ? "the fist" : "a kill")) continue;
            hits[i].Kill();
            killed.Add(hits[i]);
        }
        if (killed.Count == 0) return;
        waves.Killed(Counted(killed));
        score += killed.Count * juice.PointsPerKill;
        popAt = Time.unscaledTime * 1000f;
        juice.Kill(killed, big, shakeK);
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

    /// <summary>Brief 34: an archer's arrow hit the head: a life, the vignette, the squeal.</summary>
    public void ArrowHit(string from)
    {
        if (state != State.Playing) return;
        if (!soak) lives--;
        vignetteAt = Time.unscaledTime * 1000f;
        juice.LifeLost();
        Debug.Log($"[GOLIATH archer] t={Time.unscaledTime:F2}: an arrow from {from} HITS the head, lives {lives}");
        if (lives <= 0) GameOver();
    }

    /// <summary>Called by GhostFactory when a ghost reaches the player. Brief 26: an attack, not a
    /// death. True when it cost a life (the ghost hops back); false outside play (it stands and watches).</summary>
    public bool GhostReached(Ghost g)
    {
        if (!g.Alive || state != State.Playing || Paused) return false;
        if (!soak) lives--;
        vignetteAt = Time.unscaledTime * 1000f;
        juice.LifeLost();
        float t = Time.unscaledTime;
        if (t - g.AttackLogAt >= attackLogEveryS || lives <= 0)
        {
            g.AttackLogAt = t;
            Debug.Log($"[GOLIATH game] t={t:F2}: {g.name} attacked {g.Where}, lives {lives}" +
                      (attacksUnlogged > 0 ? $" ({attacksUnlogged} more attacks unlogged since the last line)" : ""));
            attacksUnlogged = 0;
        }
        else attacksUnlogged++;
        if (lives <= 0) GameOver();
        return true;
    }

    // ---------------------------------------------------------------- brief 43: the RESTART button

    /// <summary>Brief 43 (the founder: "dont force people to grasp a ghost to restart"): game over puts a RESTART
    /// button in the world, 42 cm ahead of the eyes and a little below them, facing you; it follows lazily if you
    /// look away. A pinch on it (GhostGrab: RestartHot, PressRestart) starts a new run. The grab-restart stays.</summary>
    Transform restartBtn;
    Material restartRim;
    float restartHoverAt = -1e9f;
    const float BtnW = 0.17f, BtnH = 0.07f;

    void BuildRestart()
    {
        var root = new GameObject("RESTART button").transform;
        Material unlit = factory.UnlitMaterial;
        GameObject rim = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(rim.GetComponent<Collider>());
        rim.name = "rim";
        rim.transform.SetParent(root, false);
        rim.transform.localScale = new Vector3(BtnW + 0.008f, BtnH + 0.008f, 1f);
        rim.transform.localPosition = new Vector3(0f, 0f, 0.001f);
        restartRim = new Material(unlit) { renderQueue = 3990 };
        restartRim.SetColor("_BaseColor", new Color(0.62f, 0.06f, 0.06f, 1f));
        rim.GetComponent<MeshRenderer>().sharedMaterial = restartRim;
        GameObject face = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(face.GetComponent<Collider>());
        face.name = "face";
        face.transform.SetParent(root, false);
        face.transform.localScale = new Vector3(BtnW, BtnH, 1f);
        var fm = new Material(unlit) { renderQueue = 3991 };
        fm.SetColor("_BaseColor", new Color(0.05f, 0.02f, 0.025f, 1f));
        face.GetComponent<MeshRenderer>().sharedMaterial = fm;
        foreach (MeshRenderer mr in root.GetComponentsInChildren<MeshRenderer>())
        {
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }
        TextMeshPro big = juice.MakeText("RESTART", root, messageColor, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        big.fontSize = juice.FontSizeFor(34f, 0.42f);
        big.text = "RESTART";
        big.transform.localPosition = new Vector3(0f, 0.008f, -0.002f);
        big.transform.localRotation = Quaternion.identity;
        TextMeshPro small = juice.MakeText("pinch to restart", root, hudColor, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        small.fontSize = juice.FontSizeFor(14f, 0.42f);
        small.text = "pinch to restart";
        small.transform.localPosition = new Vector3(0f, -0.021f, -0.002f);
        small.transform.localRotation = Quaternion.identity;
        restartBtn = root;
        root.gameObject.SetActive(false);
    }

    /// <summary>In front of the eyes, a little low, facing them (the quads' front is -z: it looks back along the gaze).</summary>
    void PlaceRestart(bool force)
    {
        Transform head = recognizer.Head;
        if (head == null || restartBtn == null) return;
        Vector3 fwd = head.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
        Vector3 to = restartBtn.position - head.position;
        if (!force && Vector3.Angle(head.forward, to) < 40f && to.magnitude < 0.8f) return;
        Vector3 at = head.position + fwd * 0.42f + Vector3.down * 0.1f;
        restartBtn.SetPositionAndRotation(at, Quaternion.LookRotation(at - head.position, Vector3.up));
        if (force) Debug.Log($"[GOLIATH game] RESTART button at {at.ToString("F2")} (42 cm ahead, 10 cm under the eyes): pinch to restart");
    }

    /// <summary>GhostGrab, every free pinch point: true when it is on the RESTART button (the button owns the pinch).</summary>
    public bool RestartHot(Vector3 p)
    {
        if (state != State.Over || restartBtn == null || !restartBtn.gameObject.activeSelf) return false;
        Vector3 l = restartBtn.InverseTransformPoint(p);
        bool hot = Mathf.Abs(l.x) < BtnW * 0.5f + 0.03f && Mathf.Abs(l.y) < BtnH * 0.5f + 0.03f && Mathf.Abs(l.z) < 0.07f;
        if (hot) restartHoverAt = Time.unscaledTime;
        return hot;
    }

    /// <summary>The RESTART button's centre (the soak pinches it), or null when not shown.</summary>
    public Vector3? RestartAt => restartBtn != null && restartBtn.gameObject.activeSelf ? restartBtn.position : (Vector3?)null;
    public bool Over => state == State.Over;

    /// <summary>A pinch on RESTART: a new run. The frozen horde sinks under the floor (never a mass delete).</summary>
    public bool PressRestart(string who)
    {
        float now = Time.unscaledTime * 1000f;
        if (state != State.Over) return false;
        if (now - overAt < restartLockMs)
        {
            Debug.Log($"[GOLIATH game] t={Time.unscaledTime:F2}: RESTART pinched ({who}) {(now - overAt) / 1000f:F1} s after game over: locked for {restartLockMs / 1000f:F1} s");
            return false;
        }
        Debug.Log($"[GOLIATH game] t={Time.unscaledTime:F2}: RESTART pinched ({who}): a new run, the frozen horde sinks");
        if (factory.Voices != null) factory.Voices.Play(Sfx.Pop, restartBtn.position, 1f, 1.2f);
        restartBtn.gameObject.SetActive(false);
        factory.Dismiss(null);
        soak = false;
        StartGame(0);
        return true;
    }

    /// <summary>Brief 43, the soak: the third life goes now (game over with the button up).</summary>
    public void SoakGameOver()
    {
        if (state != State.Playing) StartGame(0);
        soak = false;
        lives = 0;
        GameOver();
    }

    void GameOver()
    {
        state = State.Over;
        overAt = Time.unscaledTime * 1000f;
        if (restartBtn == null) BuildRestart();
        restartBtn.gameObject.SetActive(true);
        PlaceRestart(true);
        waves.Stop();
        factory.Frozen = true; // the horde stays, watching
        Debug.Log($"[GOLIATH game] t={Time.unscaledTime:F2}: GAME OVER, score {score}, wave {waves.Wave}, " +
                  $"{factory.Live.Count} ghosts stay frozen");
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
            waveText.gameObject.SetActive(state == State.Playing);
            centreText.text = state == State.Over ? "GAME OVER" : ""; // brief 43: the RESTART button carries the how
            for (int i = 0; i < hearts.Count; i++) hearts[i].enabled = state != State.Ready;
        }
        if (score != shownScore)
        {
            shownScore = score;
            scoreText.SetText("{0}", score);
        }
        if (waves.Wave != shownWave)
        {
            shownWave = waves.Wave;
            waveText.SetText("WAVE {0}", waves.Wave);
        }
        float pop = juice.PopScale(now - popAt);
        if (scoreText.transform.localScale.x != pop) scoreText.transform.localScale = Vector3.one * pop;
        bool showPrompt = !everGrabbed;
        if (showPrompt != shownPrompt || messageText.text.Length == 0 && showPrompt)
        {
            shownPrompt = showPrompt;
            messageText.text = showPrompt ? prompt : "";
        }
        if (lives != shownLives)
        {
            shownLives = lives;
            for (int i = 0; i < heartMats.Count; i++)
                heartMats[i].SetColor("_BaseColor", i < lives ? heartColor : heartLostColor);
        }

        bool noScan = room != null && room.NoScan;
        if (noScan != shownNoScan)
        {
            shownNoScan = noScan;
            roomText.text = noScan ? noScanText : "";
            Debug.Log(noScan ? $"[GOLIATH game] HUD: {noScanText} ({room.NoScanWhy})" : "[GOLIATH game] HUD: room scan read");
        }

        Guide();
        if (state == State.Over && restartBtn != null && restartBtn.gameObject.activeSelf)
        {
            PlaceRestart(false);
            bool hover = Time.unscaledTime - restartHoverAt < 0.15f;
            restartRim.SetColor("_BaseColor", hover ? new Color(1f, 0.22f, 0.18f, 1f) : new Color(0.62f, 0.06f, 0.06f, 1f));
        }

        float v = now - vignetteAt;
        Color c = vignetteColor;
        c.a = v >= 0f && v < vignetteMs ? 1f - v / vignetteMs : 0f;
        vignetteMat.SetColor("_BaseColor", c);
        vignetteRenderer.enabled = c.a > 0f; // no full-screen overdraw while idle
    }

    /// <summary>Brief 35: once the wards and the grave are down, say where they are and the kill menu, GuideS seconds.</summary>
    void Guide()
    {
        if (guideDone) return;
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

    // --- head-locked HUD: score and wave top-right, the prompt bottom-centre, the vignette ---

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

        waveText = juice.MakeText("HUD Wave", head, hudColor, TextAlignmentOptions.TopRight, new Vector2(1f, 1f));
        waveText.fontSize = juice.FontSizeFor(hudFontPx, d);
        waveText.transform.localPosition = new Vector3((halfW - hudRightPx) * m, (halfH - hudTopPx - hudFontPx * 1.4f) * m, d);

        messageText = juice.MakeText("HUD Message", head, messageColor, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f));
        messageText.fontSize = juice.FontSizeFor(messageFontPx, d);
        messageText.transform.localPosition = new Vector3(0f, -(halfH - messageBottomPx) * m, d);

        centreText = juice.MakeText("HUD Centre", head, messageColor, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        centreText.fontSize = juice.FontSizeFor(messageFontPx, d);
        centreText.transform.localPosition = new Vector3(0f, 0f, d);

        roomText = juice.MakeText("HUD Room", head, hudColor, TextAlignmentOptions.Top, new Vector2(0.5f, 1f));
        roomText.fontSize = juice.FontSizeFor(hudFontPx, d);
        roomText.transform.localPosition = new Vector3(0f, (halfH - hudTopPx) * m, d);

        guideText = juice.MakeText("HUD Guide", head, hudColor, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f));
        guideText.fontSize = juice.FontSizeFor(hudFontPx, d);
        guideText.transform.localPosition = new Vector3(0f, -(halfH - messageBottomPx - messageFontPx * 1.8f) * m, d);
        guideText.rectTransform.sizeDelta = new Vector2(1.1f * d, 0.3f * d);
        guideText.text = "";

        // Lives: three hearts right-aligned under the wave counter.
        float hy = (halfH - hudTopPx - hudFontPx * 2.8f - heartPx * 0.5f) * m;
        for (int i = 0; i < startLives; i++)
        {
            float hx = (halfW - hudRightPx - heartPx * 0.5f - i * (heartPx + heartGapPx)) * m;
            BuildHeart(head, new Vector3(hx, hy, d), heartPx * m);
        }

        BuildVignette(head);
        hudBuilt = true;
    }

    /// <summary>One head-locked heart: a fan of the classic heart curve, unlit, over the ghosts.</summary>
    void BuildHeart(Transform head, Vector3 at, float height)
    {
        const int n = 32;
        var verts = new Vector3[n + 1];
        var tris = new int[n * 3];
        verts[0] = new Vector3(0f, 0.1f, 0f);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n * Mathf.PI * 2f;
            float x = 16f * Mathf.Pow(Mathf.Sin(t), 3f);
            float y = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t);
            verts[i + 1] = new Vector3(x / 34f, (y + 2.5f) / 34f, 0f); // ~1 unit tall, centred
            tris[i * 3] = 0;
            tris[i * 3 + 1] = i + 1;
            tris[i * 3 + 2] = (i + 1) % n + 1;
        }
        var mesh = new Mesh { name = "Heart", vertices = verts, triangles = tris };
        mesh.RecalculateBounds();
        var go = new GameObject("HUD Heart");
        go.transform.SetParent(head, false);
        go.transform.localPosition = at;
        go.transform.localScale = Vector3.one * height;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var mat = new Material(factory.UnlitMaterial) { renderQueue = 4000 };
        mat.SetColor("_BaseColor", heartColor);
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        heartMats.Add(mat);
        hearts.Add(mr);
    }

    void BuildVignette(Transform head)
    {
        Camera cam = head.GetComponent<Camera>();
        float near = cam != null ? cam.nearClipPlane : 0.1f;
        float fov = cam != null ? cam.fieldOfView : 100f;
        float d = near * 2f;
        float h = 2f * d * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 1.5f;

        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(q.GetComponent<Collider>());
        q.name = "Vignette";
        q.transform.SetParent(head, false);
        q.transform.localPosition = new Vector3(0f, 0f, d);
        q.transform.localScale = new Vector3(h * 2f, h, 1f);

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f;
                float w = (y + 0.5f) / size - 0.5f;
                float r = Mathf.Clamp01(Mathf.Sqrt(u * u + w * w) * 2f); // 0 centre, 1 at the edge midpoints
                px[y * size + x] = new Color(1f, 1f, 1f, r * r);
            }
        }
        tex.SetPixels(px);
        tex.Apply();

        vignetteMat = new Material(factory.UnlitMaterial);
        vignetteMat.SetTexture("_BaseMap", tex);
        vignetteMat.mainTexture = tex;
        vignetteMat.renderQueue = 4000; // over the ghosts
        vignetteRenderer = q.GetComponent<MeshRenderer>();
        vignetteRenderer.sharedMaterial = vignetteMat;
        vignetteRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        vignetteRenderer.receiveShadows = false;
        vignetteRenderer.enabled = false;
    }
}
