using System.Collections;
using TMPro;
using UnityEngine;
using Scene = CombatDirector.Scene;

/// <summary>
/// Brief 53, the story sliver (ONE setting, the intro, ONE duel): STORY MODE, "Eradicate".
/// 1. The opening (design/intro-script.md, cut to the cathedral): about a minute in-engine inside the cathedral. The
///    camera is the player's head and never moves; the world does the staging: total fog and every candle out, one altar
///    candle, the candles igniting from the altar toward the player, a 2 m dolly over 16 s (peak 0.17 m/s, eased), the fog
///    drawing back, a tear in reality down the nave and a column of the dead filing out of it (a Troop held at its halt),
///    the ghosts looking up at the giant, then sinking into the floor; the GOLIATH title slams in 5 m ahead with a sub-bass
///    thud and a candle gust. Every line is narrated by Kokoro-82M's af_heart (pre-rendered at full quality by
///    tools/bake_narration.py into Resources/Narration) and captioned 2.2 m ahead in large type. A pinch held 0.4 s
///    skips it.
/// 2. The cathedral: the Bone Baron's household first (THE TROOP), then the featured duel.
/// 3. The duel: Baron Ossory (bestiary 092, hp 5, smug: the roast is the fight). His backstory is told by the narrator as
///    he steps out of his tear; his own lines (bm_george) are his taunts every 9-13 s from where he stands, a hit line when
///    the giant takes him or cracks his smugness, his death line, then the narrator's call-out. Held, he argues live in a
///    persona built from his backstory, taunts and confession (GhostArgue).
/// 4. Eradicated: the narrator closes, the objective line says so, and the show-runner takes over (endless, in the cathedral).
/// Brief 56 (the founder: "there is no introduction of the game ... where are the beginning?"): the intro is THE BOOT again.
/// Every launch opens on it once XR and the head pose are up: the first launch plays it unskipped; every later launch
/// lets any pinch (0.25 s) skip it after its first second. It then fades into the player's real room (the hall sinks into
/// its fog, passthrough fades up: WorldMode.FadeToRoom) and "Grab one." appears (GameManager.ArmPrompt: at once after the
/// full intro, 3 s after a skip). The gear's STORY button (or -e goliath_story 1) replays it and stays in the cathedral
/// for the story. While it plays, Opening is true: the HUD prompt, the coaching, the scan offer and the guide all wait.
/// -e goliath_intro 0 boots without it; -e goliath_intro reset makes the next boot a first launch (unskipped); the old
/// soaks' extras boot without it (they start from the room). -e goliath_b53 1: the unattended story soak.
/// Logged as "[GOLIATH story]" and "[GOLIATH intro]".
/// </summary>
public class StoryMode : MonoBehaviour
{
    public static bool Active { get; private set; }
    public static StoryMode Instance { get; private set; }
    const string SeenKey = "goliath_intro_seen_b56"; // brief 56: a new key (the b53 one was set by STORY plays on the founder's headset)
    /// <summary>Brief 56: an intro is pending or playing; the HUD prompt, the coaching, the scan offer and the guide wait.</summary>
    public static bool Opening { get; private set; }
    /// <summary>Brief 56: the boot opened on the intro this launch (false: an old soak's extras, or -e goliath_intro 0).</summary>
    public static bool BootIntro { get; private set; }
    bool storyAfter; // the cathedral story follows the intro (STORY); false: fade into the player's room (the boot)
    bool skippable;
    static readonly string[] SoakKeys =
    {
        "goliath_argue", "goliath_b34", "goliath_b39", "goliath_b40", "goliath_b42", "goliath_b43", "goliath_b44", "goliath_b48",
        "goliath_b48world", "goliath_b51", "goliath_b55", "goliath_hold", "goliath_horror", "goliath_near", "goliath_show",
        "goliath_smash", "goliath_soak", "goliath_spells", "goliath_sweep",
    };
    string bootWhy = "";
    bool soakBoot; // brief 57: an old soak's extras: the saved mode is not applied (the soak picks its own)
    const int BaronId = 92;

    /// <summary>Brief 57: the narrator is speaking (GoliathAudio ducks the music bed under it).</summary>
    public bool Narrating => narrator != null && narrator.isPlaying;

    enum Beat { Off, Intro, Household, Baron, Clear }
    Beat beat = Beat.Off;
    GhostFactory factory;
    CombatDirector director;
    GameManager game;
    KillJuice juice;
    AudioSource narrator;
    TextMeshPro caption, title;
    TextMeshPro resumeLabel, restartLabel;
    int hoveredChoice = -1;
    bool resumeRequested;
    TextMeshPro skipLabel; // brief 79: the small SKIP affordance the founder asked for (pinch skips, now visibly)
    Vector3 captionBase; // brief 68: the crawl's jitter orbits this
    static readonly Color CaptionBone = new Color(0.93f, 0.9f, 0.82f);
    static readonly Color CaptionBlood = new Color(0.80f, 0.22f, 0.18f);
    MeshRenderer bloodQuad;
    Vector3 bloodBase = Vector3.zero;
    bool bloodHold; // brief 68: the blood name holds through the whole opening (it used to fade out after 2.5 s)
    Transform stage;
    bool skip;
    float pinchT;
    bool soak;
    Ghost baron;
    float nextTaunt;
    int taunt, hitLine;
    bool baronHeld, baronCracked;
    OVRHand[] hands;
    // brief 78 (the founder, 3 Dec: "when the game starts, there is no intro"): an NRE at launch killed BeginLater
    // mid-Start and the opening never played — a silent death no one saw. openingDue + beginLaterAlive let the
    // Update watchdog restart a dead opening coroutine the moment the head is trackable, so the intro can never
    // silently die again.
    bool openingDue;
    bool dueStory;       // the owed opening's kind (boot intro vs the story)
    float watchdogAt = -10f; // brief 78: the restart cooldown (a crash-on-start retry must not spam every frame)

    void Awake()
    {
        Instance = this;
        // Brief 56: decided before any other Start so the HUD never flashes "Grab one." under the opening
        bool boot = true;
        bootWhy = "the launch";
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
            {
                string i = intent.Call<string>("getStringExtra", "goliath_intro");
                if (i == "reset")
                {
                    PlayerPrefs.DeleteKey(SeenKey);
                    PlayerPrefs.Save();
                    bootWhy = "the launch (-e goliath_intro reset: a first launch again)";
                }
                if (i == "0") { boot = false; bootWhy = "-e goliath_intro 0"; }
                else if (i != "1" && i != "reset")
                    foreach (string k in SoakKeys)
                        if (!string.IsNullOrEmpty(intent.Call<string>("getStringExtra", k))) { boot = false; soakBoot = true; bootWhy = $"-e {k} (the soak starts from the room)"; break; }
                if (intent.Call<string>("getStringExtra", "goliath_story") == "1" || intent.Call<string>("getStringExtra", "goliath_b53") == "1") boot = false; // Start plays the story
            }
        }
        catch (System.Exception e) { Debug.LogWarning("[GOLIATH intro] intent extras unreadable: " + e.Message); }
#endif
        BootIntro = boot;
        Opening = boot;
        if (boot) CombatDirector.Hold = true; // no lure tears into the room in the 2.5 s before the opening takes the eyes
        // Brief 60: every cold start plays the intro (skippable after 1s) to answer "what need to be done, how many place will this games offer"
        Debug.Log(boot ? $"[GOLIATH intro] the boot opens on the intro ({bootWhy}; skippable by a pinch after 1 s)"
                       : $"[GOLIATH intro] the boot skips the intro ({bootWhy})");
    }

    void Start()
    {
        factory = GetComponent<GhostFactory>();
        director = GetComponent<CombatDirector>();
        game = GetComponent<GameManager>();
        juice = GetComponent<KillJuice>();
        narrator = gameObject.AddComponent<AudioSource>();
        narrator.playOnAwake = false;
        narrator.spatialBlend = 0f; // the narrator is not in the room
        narrator.volume = 1f;
        narrator.priority = 0;
        narrator.pitch = NarratorPitch; // brief 65: deeper, slower, scarier
        // Brief 73 (the founder, 2 Dec: "the sound intro is very low... the voice is not scary enough, does not
        // sound like ghosts, resonating"): the voice of the cathedral RESONATES — a slapback echo under every
        // narrator line, same recipe as the 2D narrator in NightsManager (brief 70).
        // Brief 78: GET-OR-ADD — NightsManager's narrator echo lives on this same Game object, and a duplicate
        // AddComponent returns null: the null echo NRE'd Start before the opening was ever started (the "no
        // intro, no sound, no ghosts" bug, 3 Dec). Whichever narrator starts second reuses the first's filter.
        var echo = GetComponent<AudioEchoFilter>();
        if (echo == null) echo = gameObject.AddComponent<AudioEchoFilter>();
        echo.delay = 260f;
        echo.decayRatio = 0.5f;
        echo.wetMix = 0.3f;
        echo.dryMix = 1f;
        if (director != null)
        {
            director.SceneGhost += OnSceneGhost;
            director.SceneEnded += OnSceneEnded;
        }
        // Brief 56 (the founder outranks brief 54's call): the boot opens on the intro, then fades into the room.
        bool want = false;
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
            {
                string s = intent.Call<string>("getStringExtra", "goliath_story");
                string b = intent.Call<string>("getStringExtra", "goliath_b53");
                if (s == "1" || b == "1") want = true;
                if (s == "0") want = false;
                soak = b == "1";
                // brief 58: the boot proof of both modes: -e goliath_mode room|world writes the saved mode before it is applied
                string m = intent.Call<string>("getStringExtra", "goliath_mode");
                if (m == "room") GoliathSettings.SetMode(false, "-e goliath_mode room");
                else if (m == "world") GoliathSettings.SetMode(true, "-e goliath_mode world");
            }
        }
        catch (System.Exception e) { Debug.LogWarning("[GOLIATH story] intent extras unreadable: " + e.Message); }
#endif
        if (want)
        {
            Opening = true;
            CombatDirector.Hold = true;
            openingDue = true;
            dueStory = true;
            StartCoroutine(BeginLater(soak ? "the b53 soak" : "goliath_story", true));
        }
        else if (BootIntro)
        {
            openingDue = true;
            dueStory = false;
            StartCoroutine(BeginLater(bootWhy, false));
        }
        else
        {
            if (game != null) game.ArmPrompt(0f, "no intro this launch (" + bootWhy + ")");
            if (!soakBoot) StartCoroutine(ApplySavedMode());
        }
    }

    /// <summary>Brief 57: a launch without the opening starts in the saved mode (the ghost world unless the player chose MR).</summary>
    IEnumerator ApplySavedMode()
    {
        while ((factory == null || factory.HeadTransform == null || Time.timeSinceLevelLoad < 2.5f) && Time.timeSinceLevelLoad < 20f) yield return null;
        WorldMode w = WorldMode.Instance;
        bool world = GoliathSettings.ModeWorld;
        Debug.Log($"[GOLIATH mode] t={Time.unscaledTime:F2}: the launch applies the saved mode {(world ? "WORLD" : "MR")} (no intro this launch)");
        if (w != null && world && !WorldMode.On) w.Select(0, "the saved mode: WORLD");
    }

    IEnumerator BeginLater(string why, bool story)
    {
        Debug.Log($"[GOLIATH intro] BeginLater running ({why})"); // brief 78: the NRE pinpoint — if this never logs, the throw is at the start
        // passthrough/XR and the head pose first (the eye buffers exist, the head is tracked)
        while ((factory == null || factory.HeadTransform == null || Time.timeSinceLevelLoad < 2.5f) && Time.timeSinceLevelLoad < 20f) yield return null;
        if (factory == null || factory.HeadTransform == null)
        {
            // never a dead boot: no head pose in 20 s, so no opening; the room and the prompt instead
            openingDue = false;
            Opening = false;
            Active = false;
            CombatDirector.Hold = false;
            Debug.LogWarning("[GOLIATH intro] no head pose after 20 s: the opening is dropped, the room plays");
            if (game != null) game.ArmPrompt(0f, "the opening was dropped (no head pose)");
            yield break;
        }
        // Brief 74 (the founder, 2 Dec: "game should not intro or play without player... where is the intro"):
        // the opening waits for the player — while the headset is off (proximity pause) the intro holds at zero,
        // so the name, the narration and the story play FOR the person wearing it, never to an empty room.
        bool waitLogged = false;
        while (GameManager.Paused)
        {
            if (!waitLogged) { waitLogged = true; Debug.Log($"[GOLIATH intro] t={Time.unscaledTime:F2}: the opening HOLDS: no player wearing the headset (proximity pause)"); }
            yield return null;
        }
        if (waitLogged) Debug.Log($"[GOLIATH intro] t={Time.unscaledTime:F2}: the player is here: the opening begins");
        var setup = GetComponent<ScanOffer>();
        while (BootIntro && setup != null && !setup.SetupComplete) yield return null;
        openingDue = false;
        Begin(why, story);
    }

    /// <summary>Story mode from the top: the intro, the household, the Baron. (The gear's STORY button, the first launch.)</summary>
    public void Begin(string why) => Begin(why, true);

    /// <summary>Brief 56: story = the cathedral story follows (STORY, -e goliath_story 1); false = the boot's opening, which
    /// fades into the player's room.</summary>
    public void Begin(string why, bool story)
    {
        if (beat == Beat.Intro) return;
        StopAllCoroutines();
        storyAfter = story;
        Active = story;
        Opening = true;
        // Brief 60: every cold start is skippable after 1s to let the player jump in
        skippable = true;
        Debug.Log(story ? $"[GOLIATH story] t={Time.unscaledTime:F2}: STORY MODE begins ({why}): the intro, the cathedral, the Bone Baron"
                        : $"[GOLIATH intro] t={Time.unscaledTime:F2}: THE OPENING begins ({why}): the cathedral, the narrator, the mission, then the player's room; " +
                          "skippable (any pinch, after 1 s)");
        StartCoroutine(Intro());
    }

    // ---------------------------------------------------------------- the opening

    // Brief 65 (the founder, 1 Dec: "the reading to intro the game should be scary and 5 times louder"): every baked
    // narration line runs through a x5 soft saturator once (tanh: louder without square-wave hash) and the narrator's
    // voice is pitched down 15% — deeper, slower, menacing. The cache keeps one loud copy per baked clip.
    static readonly System.Collections.Generic.Dictionary<AudioClip, AudioClip> loudCache = new System.Collections.Generic.Dictionary<AudioClip, AudioClip>();
    const float NarratorPitch = 0.85f;

    static AudioClip Loud(AudioClip c)
    {
        if (loudCache.TryGetValue(c, out AudioClip l)) return l;        var d = new float[c.samples * c.channels];
        c.GetData(d, 0);
        for (int i = 0; i < d.Length; i++) d[i] = (float)System.Math.Tanh(d[i] * 5f);
        l = AudioClip.Create(c.name + " loud", c.samples, c.channels, c.frequency, false);
        l.SetData(d, 0);
        loudCache[c] = l;
        return l;
    }

    AudioClip Line(string key)
    {
        var c = Resources.Load<AudioClip>("Narration/" + key);
        if (c == null) Debug.LogWarning($"[GOLIATH story] narration {key} missing (run tools/bake_narration.py): captions only");
        else c = Loud(c);
        return c;
    }

    float Say(string key, string text)
    {
        if (skip && beat == Beat.Intro) return 0f; // brief 56: a skipped intro says nothing more
        AudioClip c = Line(key);
        if (c != null) narrator.PlayOneShot(c, 3f); // brief 73 (the founder, 2 Dec: "the sound intro is very low"): the intro voice 3x louder
        // brief 65: pitch shifts the PLAYBACK duration; c.length is the unshifted clip
        float dur = c != null ? c.length / Mathf.Max(narrator != null ? narrator.pitch : NarratorPitch, 0.1f) : 3f;
        if (caption != null)
        {
            caption.text = text;
            caption.alpha = 0f;
        }
        captionAt = Time.unscaledTime;
        captionFor = c != null ? dur + 1.2f : 3.5f; // the caption outlives the line by a breath
        Debug.Log($"[GOLIATH story] t={Time.unscaledTime:F2}: narrator (kokoro af_heart{(c != null ? $", {dur:F1} s" : ", NO CLIP")}): \"{text}\"");
        return dur;
    }

    float captionAt = -100f, captionFor;

    void BuildStage()
    {
        if (stage != null) return;
        Transform eye = factory.HeadTransform;
        stage = new GameObject("Story Stage").transform;
        Vector3 fwd = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
        if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
        stage.position = eye.position;
        stage.rotation = Quaternion.LookRotation(fwd, Vector3.up);
        caption = juice.MakeText("Story Caption", stage, CaptionBone, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        caption.transform.localPosition = new Vector3(0f, -0.32f, 2.2f);
        captionBase = caption.transform.localPosition;
        caption.rectTransform.sizeDelta = new Vector2(1.7f, 0.42f);
        caption.textWrappingMode = TextWrappingModes.Normal;
        caption.enableAutoSizing = true;
        caption.fontSizeMin = 0.1f;
        caption.fontSizeMax = 1.4f; // ~14 cm capitals at 2.2 m
        // brief 68 (the founder, 2 Dec: "the font to introduce at the beginning is not creepy, no decoration, no
        // animation"): slanted, letter-struck, quivering, flickering, breathing between bone and blood
        caption.fontStyle = FontStyles.Italic;
        caption.characterSpacing = 6f;
        caption.outlineWidth = 0.18f;
        caption.outlineColor = new Color32(0, 0, 0, 220);
        title = juice.MakeText("Story Title", stage, new Color(0.86f, 0.12f, 0.08f, 1f), TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        title.transform.localPosition = new Vector3(0f, 0.2f, 5f);
        title.rectTransform.sizeDelta = new Vector2(5f, 1.3f);
        title.enableAutoSizing = true;
        title.fontSizeMin = 1f;
        title.fontSizeMax = 12f; // 1.1 m letters at 5 m
        title.characterSpacing = 12f;
        title.text = "";
        // brief 79: the small SKIP button — bone-white, low-right of the caption, shown from the intro's first
        // second (pinch anywhere still skips, brief 56; the label makes the affordance visible)
        skipLabel = juice.MakeText("Story Skip", stage, new Color(0.93f, 0.9f, 0.82f, 0.85f), TextAlignmentOptions.Center, new Vector2(0.5f, 0f));
        skipLabel.transform.localPosition = new Vector3(0.40f, -0.28f, 0.48f);
        skipLabel.rectTransform.sizeDelta = new Vector2(0.42f, 0.12f);
        skipLabel.enableAutoSizing = false;
        skipLabel.fontSize = juice.FontSizeFor(28f, 0.48f);
        skipLabel.fontStyle = FontStyles.Bold;
        skipLabel.characterSpacing = 0f;
        skipLabel.text = "SKIP INTRO";
        resumeLabel = Instantiate(skipLabel, stage);
        resumeLabel.name = "Resume saved game";
        resumeLabel.transform.localPosition += Vector3.up * 0.28f;
        resumeLabel.text = "RESUME NIGHT " + PlayerPrefs.GetInt("goliath_night", 1);
        restartLabel = Instantiate(skipLabel, stage);
        restartLabel.name = "Restart campaign";
        restartLabel.transform.localPosition += Vector3.up * 0.14f;
        restartLabel.text = "RESTART NIGHT 1";
        resumeLabel.gameObject.SetActive(false);
        restartLabel.gameObject.SetActive(false);
        skipLabel.gameObject.SetActive(false);
        foreach (TextMeshPro t in new[] { caption, title, skipLabel, resumeLabel, restartLabel })
            if (t.fontMaterial != null) t.fontMaterial.renderQueue = 3110;
    }

    void Update()
    {
        if (narrator != null) narrator.volume = Mathf.Clamp01(GoliathAudio.Voices / 0.7f); // brief 57: the VOICES slider (0.7 = full)
        // brief 78: the opening's watchdog — an NRE at launch kills BeginLater mid-Start (the coroutine's own
        // liveness flag was set before the throw, so a flag-based watchdog stays blind). Don't track the
        // coroutine: track the OUTCOME. If the opening is owed, the player is here (head trackable, unpaused)
        // and no beat has started, force the opening directly. Begin() no-ops if a beat already began.
        if ((!BootIntro || GetComponent<ScanOffer>() == null || GetComponent<ScanOffer>().SetupComplete) && openingDue && beat == Beat.Off && factory != null && factory.HeadTransform != null && !GameManager.Paused
            && Time.timeSinceLevelLoad > 3f && Time.unscaledTime - watchdogAt >= 3f)
        {
            watchdogAt = Time.unscaledTime;
            openingDue = false;
            Debug.LogWarning($"[GOLIATH intro] t={Time.unscaledTime:F2}: WATCHDOG: the opening never began with the player right here — forcing it now");
            Begin("the watchdog (brief 78)", dueStory);
        }
        if (caption != null)
        {
            float a = Time.unscaledTime - captionAt;
            caption.alpha = a < 0.4f ? a / 0.4f : a > captionFor ? Mathf.Clamp01(1f - (a - captionFor) / 0.6f) : 1f;
            // brief 68: the crawl — the words quiver and breathe like something written in the dark
            if (caption.alpha > 0.01f)
            {
                float tu = Time.unscaledTime;
                caption.alpha *= 0.88f + 0.12f * Mathf.Sin(tu * 9.7f) * Mathf.Sin(tu * 2.3f);
                caption.transform.localPosition = captionBase + new Vector3(Mathf.Sin(tu * 11.3f) * 0.0018f, Mathf.Sin(tu * 13.7f) * 0.0018f, 0f);
                caption.color = Color.Lerp(CaptionBone, CaptionBlood, 0.5f + 0.5f * Mathf.Sin(tu * 0.9f));
            }
        }
        // brief 68: the blood name's drip, looping while it holds (a slow run down, then it wells up again)
        if (bloodHold && bloodQuad != null && bloodQuad.gameObject.activeSelf)
        {
            float cyc = (Time.unscaledTime % 4f) / 4f;
            bloodQuad.transform.localPosition = bloodBase + Vector3.down * (0.15f * Mathf.SmoothStep(0f, 1f, cyc));
        }
        int choice = TouchingChoice();
        if (choice < 0 && Pinching()) choice = 2; // Existing two-hand pinch still skips only the intro.
        if (choice != hoveredChoice) { hoveredChoice = choice; pinchT = 0f; }
        if (beat == Beat.Intro && skippable && Time.unscaledTime > introAt + 1f && choice >= 0)
        {
            pinchT += Time.unscaledDeltaTime;
            if (pinchT > 0.4f && !skip)
            {
                resumeRequested = choice == 0;
                if (choice == 1) {
                    var nights = FindFirstObjectByType<NightsManager>();
                    if (nights != null) nights.RestartCampaign();
                }
                skip = true;
                if (resumeLabel != null) resumeLabel.gameObject.SetActive(false);
                if (restartLabel != null) restartLabel.gameObject.SetActive(false);
                if (narrator != null) narrator.Stop(); // brief 56: a skip cuts the narrator (the old skip fired every remaining line at once)
                if (caption != null) caption.text = "";
                if (title != null && title.text != "GOLIATH") title.text = ""; // brief 63: the name stays even on a skip
                if (skipLabel != null) skipLabel.gameObject.SetActive(false); // brief 79
                Debug.Log($"[GOLIATH intro] t={Time.unscaledTime:F2}: the intro choice {choice} is selected (touch held 0.4 s) after {Time.unscaledTime - introAt:F1} s");
            }
        }
        else pinchT = 0f;
        // brief 79: the small SKIP affordance rides the intro's first second
        if (skipLabel != null)
        {
            bool showSkip = beat == Beat.Intro && skippable && !skip && Time.unscaledTime > introAt + 1f;
            if (showSkip != skipLabel.gameObject.activeSelf) skipLabel.gameObject.SetActive(showSkip);
            if (resumeLabel != null) resumeLabel.gameObject.SetActive(showSkip && PlayerPrefs.HasKey("goliath_night"));
            if (restartLabel != null) restartLabel.gameObject.SetActive(showSkip);
        }
        if (beat == Beat.Baron) BaronTick();
    }

    OVRSkeleton[] skipHands;
    int TouchingChoice() {
        if (skipLabel == null || !skipLabel.gameObject.activeSelf) return -1;
        if (skipHands == null || skipHands.Length == 0) skipHands = FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None);
        foreach (var skeleton in skipHands) {
            if (skeleton == null || !skeleton.IsDataValid) continue;
            Transform tip = HandBones.IndexTip(skeleton);
            if (tip == null) continue;
            for (int i = 0; i < 3; i++) {
                var label = i == 0 ? resumeLabel : i == 1 ? restartLabel : skipLabel;
                if (label == null || !label.gameObject.activeSelf) continue;
                Vector3 local = label.transform.InverseTransformPoint(tip.position);
                if (Mathf.Abs(local.x) < 0.21f && local.y >= 0f && local.y < 0.12f && Mathf.Abs(local.z) < 0.035f) return i;
            }
        }
        return -1;
    }

    bool Pinching()
    {
        if (hands == null || hands.Length == 0) hands = FindObjectsByType<OVRHand>(FindObjectsSortMode.None);
        int n = 0;
        foreach (OVRHand h in hands)
            if (h != null && h.IsTracked && h.GetFingerIsPinching(OVRHand.HandFinger.Index)) n++;
        // Brief 63: a skip is DELIBERATE — both hands pinching at once (a single instinctive grab no longer kills the title)
        return n >= 2;
    }

    float introAt;

    IEnumerator Wait(float s)
    {
        float until = Time.unscaledTime + s;
        while (Time.unscaledTime < until && !skip)
        {
            if (GameManager.Paused) until += Time.unscaledDeltaTime; // brief 56: the headset off holds the opening where it is
            yield return null;
        }
    }

    IEnumerator Intro()
    {
        beat = Beat.Intro;
        skip = false;
        resumeRequested = false;
        introAt = Time.unscaledTime;
        if (GoliathAudio.Instance != null) GoliathAudio.Instance.Sting(storyAfter ? "story mode begins" : "the intro begins"); // brief 57
        CombatDirector.Hold = true;
        WorldMode w = WorldMode.Instance;
        // brief 78 (the founder, 3 Dec: "the user does not seat in the middle so point of view is off"): the
        // cathedral centers on the player's own eye and gaze at the opening's start, not the room's middle
        if (w != null) { WorldMode.FacePlayerOnce = true; w.Select(0, "story: the cathedral"); }
        yield return null;
        BuildStage();
        GameManager.StoryObjective = "";
        Vector3 altar = new Vector3(0f, 1.2f, 19.7f);
        // Brief 63 (the founder, 1 Dec: "i dont see the intro with goliath name coming out"): the name is the FIRST
        // thing, slammed in the first five seconds — it was the 52-second mark, deleted by any pinch. The story follows.
        yield return TitleFirst();
        // 1 (0-6 s): black; the fog total; one altar candle
        if (w != null) w.Stage(6f, altar, 0.6f);
        Debug.Log($"[GOLIATH b53] SOAK SHOT intro-black t={Time.unscaledTime:F2}");
        Say("intro_01", "Every death leaves something behind.");
        yield return Wait(6f);
        // 2 (6-13 s): the candles ignite two by two toward the player; the dolly begins (2 m over 16 s, eased)
        float t0 = Time.unscaledTime;
        Say("intro_02", "For a thousand years, the dead stayed where we put them.");
        StartCoroutine(Dolly(w, 2f, 16f));
        while (Time.unscaledTime - t0 < 7f && !skip)
        {
            if (GameManager.Paused) { t0 += Time.unscaledDeltaTime; yield return null; continue; } // brief 74: headset off holds the beat
            float k = (Time.unscaledTime - t0) / 7f;
            if (w != null) w.Stage(6f, altar, Mathf.Lerp(0.6f, 26f, k * k));
            yield return null;
        }
        // 3 (13-20 s): the fog draws back; the hall comes out of the dark
        t0 = Time.unscaledTime;
        Say("intro_03", "Tonight, they came back. Drowned. Hanged. Burned. Buried. Starved.");
        while (Time.unscaledTime - t0 < 7f && !skip)
        {
            if (GameManager.Paused) { t0 += Time.unscaledDeltaTime; yield return null; continue; } // brief 74
            float k = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - t0) / 7f);
            if (w != null) w.Stage(Mathf.Lerp(6f, 1f, k), altar, -1f);
            yield return null;
        }
        if (w != null) w.Stage(1f, altar, -1f);
        Debug.Log($"[GOLIATH b53] SOAK SHOT intro-hall t={Time.unscaledTime:F2}");
        // 4 (20-27 s): reality tears down the nave; the dead file out of it
        Say("intro_04", "They crawled out of the places where they died.");
        Troop column = null;
        if (!skip) column = StageColumn();
        yield return Wait(7f);
        // 5 (27-33 s): the column halts about 2.5 m out and looks up at the giant
        Say("intro_05", "And then, they saw you.");
        Debug.Log($"[GOLIATH b53] SOAK SHOT intro-column t={Time.unscaledTime:F2}");
        yield return Wait(6f);
        // 6-7 (33-45 s): a gust; the threat named
        if (w != null) w.Stage(1.6f, altar, -1f);
        Say("intro_06", "To them, you are a giant. Your hands are bigger than their graves.");
        yield return Wait(1.2f);
        if (w != null) w.Stage(1f, altar, -1f);
        yield return Wait(4.8f);
        Say("intro_07", "Pick them up. Throw them down. Crush them. Tear them apart.");
        yield return Wait(6f);
        // 8 (45-52 s): they sink into the floor; silence; the mission
        if (column != null) StageSink(column);
        Say("intro_08", "Eradicate every ghost in this cathedral, and the dead will rest for good.");
        yield return Wait(7f);
        // Brief 60 (the founder: "how many place will this games offer?"): the narration says it plainly
        float places = Say("intro_08b", "This game offers you two places. The cathedral, where the story is. And your own room, where the dead never stop coming.");
        yield return Wait(places + 0.6f);
        // 9 (52-57 s): GOLIATH slams in
        if (!skip) yield return Title();
        // 10 (57-61 s): grab one
        Say("intro_10", "Grab one.");
        yield return Wait(3f);
        if (title != null) title.text = "";
        bloodHold = false; // brief 68: the hold is over; the card clears with the intro
        if (bloodQuad != null) // brief 63: never a half-faded blood card left hanging over the room
        {
            Color bc = Color.white; bc.a = 0f;
            Material bm = bloodQuad.sharedMaterial;
            bm.SetColor(bm.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", bc);
            bloodQuad.transform.localPosition = bloodBase;
        }
        if (caption != null && skip) caption.text = "";
        bool skipped = skip;
        // brief 55: the intro's drift stays where it carried the player (it used to snap the hall 2 m back here)
        if (w != null) { w.Reapply("story: the intro is over"); w.Stage(1f, altar, -1f); }
        PlayerPrefs.SetInt(SeenKey, 1);
        PlayerPrefs.Save();
        Debug.Log($"[GOLIATH b53] SOAK SHOT intro-end t={Time.unscaledTime:F2}");
        skip = false;
        if (!storyAfter)
        {
            // Brief 56, the boot: the opening fades into the player's own room; the Director's lure comes in; "Grab one."
            // Brief 57, mode pinning: the opening leaves the ghost world only when the mode setting says MR
            bool toRoom = !GoliathSettings.ModeWorld;
            Debug.Log($"[GOLIATH intro] t={Time.unscaledTime:F2}: the opening ends after {Time.unscaledTime - introAt:F1} s{(skipped ? " (skipped)" : " (played in full)")}: " +
                      (toRoom ? "the mode setting is MR: fading into the player's room" : "the mode setting is WORLD: the game stays in the ghost world (no fade)"));
            Debug.Log($"[GOLIATH mode] t={Time.unscaledTime:F2}: after the opening: {(toRoom ? "MR (the setting): fade to the room" : "WORLD pinned (the setting): no automatic transition")}");
            if (toRoom && w != null && WorldMode.On) yield return w.FadeToRoom(2.4f, "the opening is over: the mode setting is MR");
            if (caption != null) caption.text = "";
            if (title != null) title.text = "";
            GameManager.StoryObjective = null;
            CombatDirector.Hold = false;
            beat = Beat.Off;
            Active = false;
            Opening = false;
            Debug.Log($"[GOLIATH intro] t={Time.unscaledTime:F2}: THE ROOM: play state (Ready), the lure tears in; prompt {(skipped ? "in 3 s (after a skip)" : "now")}");
            if (game != null) {
                if (resumeRequested) game.OnTrapStart();
                else game.ArmPrompt(skipped ? 3f : 0f, skipped ? "3 s after the skipped opening" : "the opening is over");
            }
            yield break;
        }
        Debug.Log($"[GOLIATH story] t={Time.unscaledTime:F2}: the intro ends after {Time.unscaledTime - introAt:F1} s{(skipped ? " (skipped)" : "")}: the Baron's household comes first");
        Opening = false;
        if (game != null) game.ArmPrompt(skipped ? 3f : 0f, "the story's intro is over");
        // the cathedral: the Baron's story, then his household marches (the troop opens the show)
        beat = Beat.Household;
        GameManager.StoryObjective = "ERADICATE THE DEAD \u2014 the Baron's household";
        Say("baron_story", "Baron Ossory buried three wives alive, for their dowries. His fourth buried him beside them. Nine days in the dark. By the end, he was not alone.");
        yield return new WaitForSecondsRealtime(4f);
        Say("story_minions", "His household comes first. Clear the nave.");
        CombatDirector.Hold = false;
        if (soak && game != null && !game.IsPlaying) game.Soak(1);
    }

    IEnumerator Dolly(WorldMode w, float metres, float seconds)
    {
        if (w == null) yield break;
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < seconds && !skip)
        {
            if (GameManager.Paused) { t0 += Time.unscaledDeltaTime; yield return null; continue; } // brief 74: headset off holds the dolly
            w.Dolly(metres * Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - t0) / seconds));
            yield return null;
        }
        if (!skip) w.Dolly(metres); // brief 55: a skip leaves the hall where it is (no 2 m snap back)
    }

    IEnumerator Title()
    {
        if (title == null) yield break;
        Say("intro_09", "Goliath.");
        if (caption != null) caption.text = "";
        title.text = "GOLIATH";
        title.alpha = 0f; // brief 65: the plain font only measures the blood card's bounds; the blood is the title
        bloodHold = false; // the slam re-animates the card from scratch (brief 68)
        if (factory.Voices != null)
        {
            factory.Voices.Play(Sfx.Thump, title.transform.position, 1f, 0.32f); // the sub-bass slam
            factory.Voices.Play(Sfx.Bang, title.transform.position, 0.6f, 0.5f);
        }
        WorldMode w = WorldMode.Instance;
        if (w != null) w.Stage(1.8f, Vector3.zero, -1f); // every candle gusts
        // Brief 62 (the founder, 28 Nov: "make the game name a little texture with drift
        // blood"): the slam is the dripping-blood GOLIATH, the blood drifting slowly downward through the beat.
        EnsureBloodQuad();
        if (bloodQuad == null) title.alpha = 1f; // no blood texture: the plain slam still lands
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 0.18f)
        {
            if (GameManager.Paused) { t0 += Time.unscaledDeltaTime; yield return null; continue; } // brief 74
            float k = (Time.unscaledTime - t0) / 0.18f;
            title.transform.localScale = Vector3.one * Mathf.Lerp(3f, 1f, k * k);
            if (bloodQuad != null)
            {
                Color c = Color.white; c.a = k;
                Material m = bloodQuad.sharedMaterial;
                m.SetColor(m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", c);
            }
            yield return null;
        }
        title.transform.localScale = Vector3.one;
        if (bloodQuad != null)
        {
            Material m = bloodQuad.sharedMaterial;
            m.SetColor(m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", Color.white);
        }
        Debug.Log($"[GOLIATH b53] SOAK SHOT intro-title t={Time.unscaledTime:F2}");
        yield return new WaitForSecondsRealtime(0.5f);
        if (w != null) w.Stage(1f, Vector3.zero, -1f);
        float th0 = Time.unscaledTime;
        while (Time.unscaledTime - th0 < 4f && !skip) // the hold: the blood drifts down, skippable like every beat
        {
            if (GameManager.Paused) { th0 += Time.unscaledDeltaTime; yield return null; continue; } // brief 74
            if (bloodQuad != null)
                bloodQuad.transform.localPosition = bloodBase + Vector3.down * (0.12f * Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - th0) / 4f));
            yield return null;
        }
        // Brief 68 (the founder, 2 Dec: "the beautiful bloody Goliath game name is no longer present, the boring The
        // Cathedral in normal font is shown"): the blood name never yields to a plain-font card — it HOLDS, dripping
        // in a loop, until the intro's end clears it. The plain-font THE CATHEDRAL card is gone for good.
        bloodHold = true;
        if (bloodQuad == null) { title.text = "GOLIATH"; title.alpha = 1f; } // no blood texture: the plain name holds too
        else { title.text = ""; title.alpha = 1f; }
    }

    /// <summary>Brief 63: the drifting-blood GOLIATH card over the slammed title (shared by the opening and closing slams).</summary>
    void EnsureBloodQuad()
    {
        if (bloodQuad != null) return;
        Texture2D tex = Resources.Load<Texture2D>("title-blood");
        TMPro.TMP_Text tm = title != null ? title.GetComponent<TMPro.TMP_Text>() : null;
        if (tex == null) { Debug.LogWarning("[GOLIATH b63] title-blood texture NOT FOUND in Resources: the plain font shows (brief 68 diagnostics)"); return; }
        if (tm == null || factory == null) { Debug.LogWarning($"[GOLIATH b63] the blood card cannot build (tm {(tm == null ? "null" : "ok")}, factory {(factory == null ? "null" : "ok")}): the plain font shows"); return; }
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(q.GetComponent<Collider>());
        q.name = "Title Blood";
        // Brief 73 (the founder, 2 Dec: "the game name (bloody font) is not seen at all... it was very big and
        // beautiful... recover the name of the game during intro"): tm.bounds read the same frame the text is set
        // (and at alpha 0) can be zero or stale -> a zero-scale invisible quad, and since title.text="" nothing
        // shows at all. Force the mesh update first; if the bounds still refuse to measure, DON'T build the card
        // (bloodQuad stays null) so the TitleFirst/Title fallback shows the plain name rather than nothing.
        tm.ForceMeshUpdate();
        Bounds tb = tm.bounds;
        if (tb.size.x < 0.01f)
        {
            Destroy(q);
            Debug.LogWarning($"[GOLIATH b73] the title bounds refuse to measure ({tb.size.x:F3} m): the plain-font name shows this time (the card will retry next slam)");
            return;
        }
        q.transform.SetParent(title.transform, false);
        q.transform.localPosition = new Vector3(tb.center.x, tb.center.y, 0.04f);
        q.transform.localRotation = Quaternion.identity;
        float wq = tb.size.x * 1.38f;
        q.transform.localScale = new Vector3(wq, wq * 1152f / 2048f, 1f);
        bloodQuad = q.GetComponent<MeshRenderer>();
        Material m = new Material(factory.UnlitMaterial);
        m.mainTexture = tex;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        m.renderQueue = 3100;
        Color c0 = Color.white; c0.a = 0f;
        m.SetColor(m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", c0);
        bloodQuad.sharedMaterial = m;
        bloodBase = q.transform.localPosition;
        Debug.Log($"[GOLIATH b63] the blood card is BUILT over the slammed title ({wq:F2} m wide, renderQueue 3100)");
    }

    /// <summary>Brief 63 (the founder, 1 Dec: "i dont see the intro with goliath name coming out"): THE NAME FIRST.
    /// GOLIATH slams in the first five seconds of every opening, blood card and all, before a single story beat;
    /// a skip afterwards can never cost the player the title. ~5 s, skippable like every beat.</summary>
    /// <summary>Brief 63 (the founder, 1 Dec: "i dont see the intro with goliath name coming out"): THE NAME FIRST.
    /// Brief 65 (the founder, 1 Dec: "remove the simple font Goliath at the beginning only keep the bloody title"):
    /// the plain font never shows — the text block stays invisible and only measures the blood card's bounds; the
    /// dripping-blood GOLIATH is what slams. ~5 s, skippable like every beat; a skip can never cost the player the title.</summary>
    IEnumerator TitleFirst()
    {
        if (title == null) yield break;
        WorldMode w = WorldMode.Instance;
        title.text = "GOLIATH";
        title.alpha = 0f; // the plain font is only the blood card's ruler (its bounds size the quad)
        if (factory.Voices != null)
        {
            factory.Voices.Play(Sfx.Thump, title.transform.position, 1f, 0.32f); // the sub-bass slam
            factory.Voices.Play(Sfx.Bang, title.transform.position, 0.6f, 0.5f);
        }
        if (w != null) w.Stage(1.8f, Vector3.zero, -1f); // every candle gusts
        EnsureBloodQuad();
        if (bloodQuad == null) title.alpha = 1f; // no blood texture: the plain slam still lands, the name is never lost
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 0.18f && !skip)
        {
            if (GameManager.Paused) { t0 += Time.unscaledDeltaTime; yield return null; continue; } // brief 74: headset off holds the slam
            float k = (Time.unscaledTime - t0) / 0.18f;
            title.transform.localScale = Vector3.one * Mathf.Lerp(3f, 1f, k * k); // the card rides the title's transform: the slam scales it
            if (bloodQuad != null)
            {
                Color c = Color.white; c.a = k; // the blood fades in WITH the slam, not after it
                Material m = bloodQuad.sharedMaterial;
                m.SetColor(m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", c);
            }
            yield return null;
        }
        title.transform.localScale = Vector3.one;
        if (bloodQuad != null)
        {
            Color c = Color.white; c.a = skip ? bloodQuad.sharedMaterial.GetColor(bloodQuad.sharedMaterial.HasProperty("_BaseColor") ? "_BaseColor" : "_Color").a : 1f;
            Material m = bloodQuad.sharedMaterial;
            if (!skip) m.SetColor(m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", c); // a mid-slam skip keeps the card where it is
        }
        Debug.Log($"[GOLIATH b63] SOAK SHOT intro-title-first t={Time.unscaledTime:F2}");
        float th0 = Time.unscaledTime; // the name holds, the blood drifting slowly down through the beat (brief 62's drift)
        while (Time.unscaledTime - th0 < 1.6f && !skip)
        {
            if (GameManager.Paused) { th0 += Time.unscaledDeltaTime; yield return null; continue; } // brief 74
            if (bloodQuad != null)
                bloodQuad.transform.localPosition = bloodBase + Vector3.down * (0.12f * Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - th0) / 1.6f));
            yield return null;
        }
        // Brief 80 (the founder, 3 Dec: "The name of the game should not appear in the background during
        // the text intro"): the name is the OPENING card — before the story, never behind it. It fades out
        // here as the narration begins; the closing slam (Title) brings it back before play begins, and
        // brief 68's hold keeps it up from then until the intro's end clears it.
        float tf0 = Time.unscaledTime;
        while (Time.unscaledTime - tf0 < 0.8f && !skip)
        {
            if (GameManager.Paused) { tf0 += Time.unscaledDeltaTime; yield return null; continue; } // brief 74
            float k = (Time.unscaledTime - tf0) / 0.8f;
            if (bloodQuad != null)
            {
                Color c = Color.white; c.a = 1f - k;
                Material m = bloodQuad.sharedMaterial;
                m.SetColor(m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", c);
            }
            yield return null;
        }
        bloodHold = false; // brief 80: the hold starts at the CLOSING slam (Title), not through the beats
        title.text = "";
        title.alpha = 1f;
        if (bloodQuad != null)
        {
            Color c = Color.white; c.a = 0f;
            Material m = bloodQuad.sharedMaterial;
            m.SetColor(m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", c);
            bloodQuad.transform.localPosition = bloodBase; // ready for the closing slam's drift
        }
        if (w != null) w.Stage(1f, Vector3.zero, -1f);
        Debug.Log($"[GOLIATH intro] t={Time.unscaledTime:F2}: the name slammed and fades OUT as the story begins (brief 80: no card behind the text beats)");
    }

    /// <summary>The intro's column: six of the dead file out of a tear down the nave and halt 2.5 m out, watching.</summary>
    Troop StageColumn()
    {
        Vector3 head = factory.HeadLocal;
        Vector3 fwd = factory.HeadForwardLocal;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        float L = 7f;
        Vector3 origin = new Vector3(head.x + fwd.x * L, factory.FloorY, head.z + fwd.z * L);
        var t = new Troop(origin, -fwd, 6, factory.GhostHeightM, L, 0.55f, 2.5f, factory.FloorY, "") { HoldHalt = true };
        StartCoroutine(RunColumn(t));
        Debug.Log($"[GOLIATH story] t={Time.unscaledTime:F2}: the intro's column: 6 of the dead out of a tear {L:F0} m down the nave, halting 2.5 m out");
        return t;
    }

    IEnumerator RunColumn(Troop t)
    {
        RealityTear tear = RealityTear.Create(factory.UnlitMaterial, GetComponent<TrapCircle>());
        Vector3 at = factory.Horde.TransformPoint(t.OriginLocal);
        tear.Play(at, Vector3.ProjectOnPlane(factory.HeadWorld - at, Vector3.up), Mathf.Max(0.5f, 3.4f * factory.GhostHeightM), 1.5f);
        if (factory.Voices != null) factory.Voices.Play(Sfx.Tear, at, 1f, 0.75f);
        yield return new WaitForSecondsRealtime(1.5f);
        var rnd = new Mulberry32(53);
        WaveManager waves = GetComponent<WaveManager>();
        bool closed = false;
        while (!t.Broken && beat == Beat.Intro)
        {
            bool drum = t.Tick(Time.deltaTime, 1f, out bool off);
            while (t.Attempted < t.Count && t.Attempted / Troop.Files <= t.RankDue)
            {
                int i = t.Attempted++;
                if (!factory.Spawn(t.SlotLocal(i), 1f, waves.PickTrooper(null), false, rnd.Next, Vector3.up, false, false, "story intro")) continue;
                Ghost g = factory.LastSpawned;
                t.Spawned++;
                t.Enlist(g, i);
                if (i < Troop.Files) Troop.Banner(g, factory.UnlitMaterial, i);
            }
            if (t.Attempted >= t.Count && !closed) { closed = true; tear.Close(true); }
            if (drum && factory.Voices != null && !t.Halted) factory.Voices.Play(Sfx.Thump, factory.Horde.TransformPoint(t.SlotLocal(0)), 0.5f, 0.52f);
            yield return null;
        }
        if (tear != null) Destroy(tear.gameObject, 3f);
    }

    void StageSink(Troop t)
    {
        for (int i = 0; i < t.Count; i++)
        {
            Ghost g = t.Member(i);
            if (g == null || !g.Alive) continue;
            g.LeaveRank("the intro ends");
            g.Sink(0.15f * i);
        }
        t.Disband("the intro's column sinks into the floor");
    }

    // ---------------------------------------------------------------- the cathedral: what the story asks the Director for

    /// <summary>ShowRunner, in story mode: the household (the troop), then the Baron.</summary>
    public Scene NextScene(out string why)
    {
        if (beat == Beat.Household || beat == Beat.Intro)
        {
            why = "story: the Baron's household marches first";
            return Scene.Troop;
        }
        director.Forced = Bestiary.Records.Length > 0 ? System.Array.Find(Bestiary.Records, r => r.id == BaronId) : null;
        why = "story: the featured duel, Baron Ossory";
        return Scene.Baron;
    }

    void OnSceneEnded(Scene s)
    {
        if (!Active) return;
        if (s == Scene.Troop && beat == Beat.Household)
        {
            beat = Beat.Baron;
            GameManager.StoryObjective = "ERADICATE THE DEAD \u2014 the Bone Baron";
            Debug.Log($"[GOLIATH story] t={Time.unscaledTime:F2}: the household is cleared: the Bone Baron next");
        }
    }

    void OnSceneGhost(Scene s, Ghost g)
    {
        if (!Active) return;
        if (s == Scene.Troop && beat == Beat.Household && g != null && soak)
            StartCoroutine(SoakShot("troop", 9f));
        if (s != Scene.Baron || g == null) return;
        baron = g;
        baronHeld = baronCracked = false;
        nextTaunt = Time.unscaledTime + 6f;
        Speak(g, "baron_enter");
        Debug.Log($"[GOLIATH story] t={Time.unscaledTime:F2}: THE BONE BARON steps out of his tear ({g.name}, hp 5, smug: the roast is the fight)");
        if (soak) StartCoroutine(SoakBaron(g));
    }

    void Speak(Ghost g, string key)
    {
        AudioClip c = Line(key);
        if (c == null || g == null) return;
        AudioSource src = factory.Voices != null ? factory.Voices.Speech(g, c, 1f) : null;
        if (src == null) narrator.PlayOneShot(c, 0.9f);
        Debug.Log($"[GOLIATH story] t={Time.unscaledTime:F2}: the Baron says {key} ({c.length:F1} s, kokoro bm_george{(src == null ? ", 2D: no 3D voice slot" : ", in 3D from him")})");
    }

    void BaronTick()
    {
        if (baron == null) return;
        float now = Time.unscaledTime;
        if (!baron.Alive)
        {
            Ghost was = baron;
            baron = null;
            beat = Beat.Clear;
            Active = false; // the show-runner directs what comes after (endless, in the cathedral)
            director.Forced = null;
            StartCoroutine(BaronDown(was));
            return;
        }
        if (baron.Held && !baronHeld) { Speak(baron, "baron_hit_" + (1 + hitLine++ % 4)); nextTaunt = now + 10f; }
        baronHeld = baron.Held;
        if (!baron.Smug && !baronCracked) { baronCracked = true; Speak(baron, "baron_hit_4"); nextTaunt = now + 12f; } // the roast lands: the confession
        if (!baron.Held && now >= nextTaunt)
        {
            nextTaunt = now + Random.Range(9f, 13f);
            Speak(baron, "baron_taunt_" + (1 + taunt++ % 3));
        }
    }

    IEnumerator BaronDown(Ghost was)
    {
        AudioClip d = Line("baron_death");
        if (d != null) narrator.PlayOneShot(d, 1f);
        Debug.Log($"[GOLIATH story] t={Time.unscaledTime:F2}: THE BONE BARON FALLS: he bows and falls apart, the hat last");
        Debug.Log($"[GOLIATH b53] SOAK SHOT baron-death t={Time.unscaledTime:F2}");
        yield return new WaitForSecondsRealtime(d != null ? d.length + 0.3f : 2f);
        Say("baron_callout", "Bones, Baron. Just bones.");
        yield return new WaitForSecondsRealtime(3f);
        Say("story_clear", "The cathedral is quiet. The dead rest. For now.");
        GameManager.StoryObjective = "THE CATHEDRAL IS ERADICATED \u2014 endless: the dead keep coming";
        Debug.Log($"[GOLIATH story] t={Time.unscaledTime:F2}: STORY MODE complete: the show-runner takes over (endless, in the cathedral)");
        yield return new WaitForSecondsRealtime(8f);
        GameManager.StoryObjective = null;
    }

    // ---------------------------------------------------------------- the unattended soak (-e goliath_b53 1)

    bool troopShot;

    IEnumerator SoakShot(string what, float after)
    {
        if (troopShot) yield break;
        troopShot = true;
        yield return new WaitForSecondsRealtime(after);
        Debug.Log($"[GOLIATH b53] SOAK SHOT {what} t={Time.unscaledTime:F2} (the column: {(director.Column != null ? director.Column.InRank + " in rank, " + director.Column.Marched.ToString("F1") + " m marched" : "none")})");
        // nobody plays the soak: the household is cleared by the hand of the soak after the shot
        yield return new WaitForSecondsRealtime(12f);
        var list = new System.Collections.Generic.List<Ghost>();
        foreach (Ghost g in factory.Live) if (g != null && g.Alive) list.Add(g);
        game.InstantKills(list, true);
        Debug.Log($"[GOLIATH b53] SOAK the household is cleared by the soak ({list.Count} kills)");
    }

    IEnumerator SoakBaron(Ghost g)
    {
        yield return new WaitForSecondsRealtime(4f);
        Debug.Log($"[GOLIATH b53] SOAK SHOT baron t={Time.unscaledTime:F2}");
        yield return new WaitForSecondsRealtime(22f); // two taunts
        if (g == null || !g.Alive) yield break;
        g.CrackSmug("the soak's roast");
        yield return new WaitForSecondsRealtime(4f);
        if (g != null && g.Alive) game.InstantKills(new System.Collections.Generic.List<Ghost> { g }, true);
    }
}
