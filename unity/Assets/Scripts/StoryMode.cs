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
    MeshRenderer bloodQuad;
    Vector3 bloodBase = Vector3.zero;
    Transform stage;
    bool skip;
    float pinchT;
    bool soak;
    Ghost baron;
    float nextTaunt;
    int taunt, hitLine;
    bool baronHeld, baronCracked;
    OVRHand[] hands;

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
            StartCoroutine(BeginLater(soak ? "the b53 soak" : "goliath_story", true));
        }
        else if (BootIntro) StartCoroutine(BeginLater(bootWhy, false));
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
        // passthrough/XR and the head pose first (the eye buffers exist, the head is tracked)
        while ((factory == null || factory.HeadTransform == null || Time.timeSinceLevelLoad < 2.5f) && Time.timeSinceLevelLoad < 20f) yield return null;
        if (factory == null || factory.HeadTransform == null)
        {
            // never a dead boot: no head pose in 20 s, so no opening; the room and the prompt instead
            Opening = false;
            Active = false;
            CombatDirector.Hold = false;
            Debug.LogWarning("[GOLIATH intro] no head pose after 20 s: the opening is dropped, the room plays");
            if (game != null) game.ArmPrompt(0f, "the opening was dropped (no head pose)");
            yield break;
        }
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

    AudioClip Line(string key)
    {
        var c = Resources.Load<AudioClip>("Narration/" + key);
        if (c == null) Debug.LogWarning($"[GOLIATH story] narration {key} missing (run tools/bake_narration.py): captions only");
        return c;
    }

    float Say(string key, string text)
    {
        if (skip && beat == Beat.Intro) return 0f; // brief 56: a skipped intro says nothing more
        AudioClip c = Line(key);
        if (c != null) narrator.PlayOneShot(c, 1f);
        if (caption != null)
        {
            caption.text = text;
            caption.alpha = 0f;
        }
        captionAt = Time.unscaledTime;
        captionFor = c != null ? c.length + 1.2f : 3.5f;
        Debug.Log($"[GOLIATH story] t={Time.unscaledTime:F2}: narrator (kokoro af_heart{(c != null ? $", {c.length:F1} s" : ", NO CLIP")}): \"{text}\"");
        return c != null ? c.length : 3f;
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
        caption = juice.MakeText("Story Caption", stage, new Color(0.93f, 0.9f, 0.82f, 1f), TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        caption.transform.localPosition = new Vector3(0f, -0.32f, 2.2f);
        caption.rectTransform.sizeDelta = new Vector2(1.7f, 0.42f);
        caption.textWrappingMode = TextWrappingModes.Normal;
        caption.enableAutoSizing = true;
        caption.fontSizeMin = 0.1f;
        caption.fontSizeMax = 1.4f; // ~14 cm capitals at 2.2 m
        caption.fontStyle = FontStyles.Normal;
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
        foreach (TextMeshPro t in new[] { caption, title })
            if (t.fontMaterial != null) t.fontMaterial.renderQueue = 3110;
    }

    void Update()
    {
        if (narrator != null) narrator.volume = Mathf.Clamp01(GoliathAudio.Voices / 0.7f); // brief 57: the VOICES slider (0.7 = full)
        if (caption != null)
        {
            float a = Time.unscaledTime - captionAt;
            caption.alpha = a < 0.4f ? a / 0.4f : a > captionFor ? Mathf.Clamp01(1f - (a - captionFor) / 0.6f) : 1f;
        }
        if (beat == Beat.Intro && skippable && Time.unscaledTime > introAt + 1f && Pinching())
        {
            pinchT += Time.unscaledDeltaTime;
            if (pinchT > 0.25f && !skip)
            {
                skip = true;
                if (narrator != null) narrator.Stop(); // brief 56: a skip cuts the narrator (the old skip fired every remaining line at once)
                if (caption != null) caption.text = "";
                if (title != null) title.text = "";
                Debug.Log($"[GOLIATH intro] t={Time.unscaledTime:F2}: the intro is SKIPPED (a pinch, 0.25 s) after {Time.unscaledTime - introAt:F1} s");
            }
        }
        else pinchT = 0f;
        if (beat == Beat.Baron) BaronTick();
    }

    bool Pinching()
    {
        if (hands == null || hands.Length == 0) hands = FindObjectsByType<OVRHand>(FindObjectsSortMode.None);
        foreach (OVRHand h in hands)
            if (h != null && h.IsTracked && h.GetFingerIsPinching(OVRHand.HandFinger.Index)) return true;
        return false;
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
        introAt = Time.unscaledTime;
        if (GoliathAudio.Instance != null) GoliathAudio.Instance.Sting(storyAfter ? "story mode begins" : "the intro begins"); // brief 57
        CombatDirector.Hold = true;
        WorldMode w = WorldMode.Instance;
        if (w != null) w.Select(0, "story: the cathedral");
        yield return null;
        BuildStage();
        GameManager.StoryObjective = "";
        Vector3 altar = new Vector3(0f, 1.2f, 19.7f);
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
            float k = (Time.unscaledTime - t0) / 7f;
            if (w != null) w.Stage(6f, altar, Mathf.Lerp(0.6f, 26f, k * k));
            yield return null;
        }
        // 3 (13-20 s): the fog draws back; the hall comes out of the dark
        t0 = Time.unscaledTime;
        Say("intro_03", "Tonight, they came back. Drowned. Hanged. Burned. Buried. Starved.");
        while (Time.unscaledTime - t0 < 7f && !skip)
        {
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
            if (game != null) game.ArmPrompt(skipped ? 3f : 0f, skipped ? "3 s after the skipped opening" : "the opening is over");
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
        title.alpha = 1f;
        if (factory.Voices != null)
        {
            factory.Voices.Play(Sfx.Thump, title.transform.position, 1f, 0.32f); // the sub-bass slam
            factory.Voices.Play(Sfx.Bang, title.transform.position, 0.6f, 0.5f);
        }
        WorldMode w = WorldMode.Instance;
        if (w != null) w.Stage(1.8f, Vector3.zero, -1f); // every candle gusts
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 0.18f)
        {
            float k = (Time.unscaledTime - t0) / 0.18f;
            title.transform.localScale = Vector3.one * Mathf.Lerp(3f, 1f, k * k);
            yield return null;
        }
        title.transform.localScale = Vector3.one;
        // Brief 62 (the founder, 28 Nov: "make the game name a little texture with drift
        // blood"): the slammed title is replaced by the dripping-blood GOLIATH, the blood
        // drifting slowly downward through the beat.
        if (bloodQuad == null)
        {
            Texture2D tex = Resources.Load<Texture2D>("title-blood");
            TMPro.TMP_Text tm = title != null ? title.GetComponent<TMPro.TMP_Text>() : null;
            if (tex != null && tm != null && factory != null)
            {
                GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(q.GetComponent<Collider>());
                q.name = "Title Blood";
                Bounds tb = tm.bounds;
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
            }
        }
        if (bloodQuad != null)
        {
            float tb0 = Time.unscaledTime;
            while (Time.unscaledTime - tb0 < 1.2f && !skip)
            {
                float k = (Time.unscaledTime - tb0) / 1.2f;
                Color c = Color.white; c.a = k;
                Material m = bloodQuad.sharedMaterial;
                m.SetColor(m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", c);
                bloodQuad.transform.localPosition = bloodBase + Vector3.down * (0.12f * Mathf.SmoothStep(0f, 1f, k));
                yield return null;
            }
        }
        Debug.Log($"[GOLIATH b53] SOAK SHOT intro-title t={Time.unscaledTime:F2}");
        yield return new WaitForSecondsRealtime(0.5f);
        if (w != null) w.Stage(1f, Vector3.zero, -1f);
        yield return Wait(4f);
        t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 0.8f)
        {
            title.alpha = 1f - (Time.unscaledTime - t0) / 0.8f;
            yield return null;
        }
        title.text = "THE CATHEDRAL";
        title.alpha = 0.85f;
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
