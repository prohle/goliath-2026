using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Scene = CombatDirector.Scene;

/// <summary>
/// Brief 64: TEN NIGHTS — the endless room becomes a campaign (brief 37's design, finally built; the founder,
/// 1 Dec: "the games seems to be lack of excitement or story flow... instill level and fun").
/// One night = one bestiary theme, enforced by WaveManager.ThemeLock: every spawn that night comes from the
/// theme's block of ten. Three of the Director's encounters clear the night; every second night closes with its
/// mini-boss duel (Scene.Baron, the Forced record — hp 5, always smug, the roast is the fight):
///   1 The Drowned · 2 The Hanged + GRAVE GUS · 3 The Plague-Dead · 4 The Dismembered + BANSHEE BILL ·
///   5 The Buried Alive · 6 The Burned + MUMMY MOOSE · 7 The Starved · 8 The Anatomised + GRAVY SHERYL ·
///   9 The Frozen · 10 The Grand Dead + THE BONE BARON -> BLOOD NIGHT (endless, all 100) unlocks for good.
/// Brief 44 stands: no lives, no game over — a night is never failed, only cleared. Progress and the unlock
/// persist (PlayerPrefs goliath_night / goliath_blood_night).
/// THE LLM IS IN THE CAMPAIGN (the founder: "ensure the use of llm within the games including tts and stt"):
/// every night opens with a threat WRITTEN at runtime by the on-device brain (a hand slot, only while nobody
/// holds a ghost and the brain is idle — the ShowRunner's slot is never touched) and SPOKEN by the bundled
/// Kokoro/piper voice (LocalAI.Speak, the narrator's pack); every boss taunt is generated in the boss's own
/// persona and spoken in ITS voice pack from where it stands. No model / brain busy -> the theme's own written
/// line, logged. Story mode overrides everything (StoryMode.Active).
/// Logged as "[GOLIATH nights]".
/// </summary>
public class NightsManager : MonoBehaviour
{
    public static NightsManager Instance { get; private set; }

    [Header("Ten Nights (brief 64)")]
    [SerializeField] int encountersPerNight = 3;
    [SerializeField] float nightCardS = 6f;
    [SerializeField] float breatherS = 8f;
    [SerializeField] Vector2 bossTauntS = new Vector2(9f, 13f);
    [Tooltip("A boss duel that has not formed this long after the ask is called off (the night clears anyway: never a stuck campaign).")]
    [SerializeField] float bossWatchdogS = 60f;

    const string NightKey = "goliath_night";
    const string BloodKey = "goliath_blood_night";

    static readonly string[] ThemeOrder =
    {
        "The Drowned", "The Hanged", "The Plague-Dead", "The Dismembered", "The Buried Alive",
        "The Burned", "The Starved", "The Anatomised", "The Frozen", "The Grand Dead",
    };
    /// <summary>The even nights' duels (bestiary ids; all five mini-bosses live in The Grand Dead). The Bone Baron closes the tenth.</summary>
    static readonly Dictionary<int, int> BossFor = new Dictionary<int, int> { { 2, 91 }, { 4, 93 }, { 6, 94 }, { 8, 95 }, { 10, 92 } };

    /// <summary>No model on this build: the night's own written threat (brief 62's law covers ghost dialogue; a night card is staging).</summary>
    static readonly string[] FallbackThreats =
    {
        "The river kept them. Tonight the river gives them back.",
        "Every rope remembers. They came down to show you.",
        "They bring the old sickness, giant. Hold your breath.",
        "Piece by piece they crawl back to whole.",
        "The floor was never still. It only waited for you.",
        "Cold ash, old embers — the burned still glow inside.",
        "They are so hungry, and you are so very large.",
        "Everything they lost, they mean to take from you.",
        "The cold preserved them perfectly. It preserved their hate too.",
        "The grand dead walk last, and they walk for you.",
    };

    const string NightPersona =
        "<|im_start|>system\nYou are the dread voice of GOLIATH, a horror game: the player is a giant who kills small ghosts " +
        "with bare hands. Announce the night's horde in ONE line under 14 words. Dread and dark wit; no gore, no quotes, " +
        "no name prefix, no second sentence.<|im_end|>\n" +
        "<|im_start|>user\nNIGHT 1: The Drowned. Announce it.<|im_end|>\n" +
        "<|im_start|>assistant\nThe river kept them. Tonight the river gives them back.<|im_end|>\n" +
        "<|im_start|>user\nNIGHT 3: The Plague-Dead. Announce it.<|im_end|>\n" +
        "<|im_start|>assistant\nThey bring the old sickness, giant. Hold your breath.<|im_end|>\n";

    GhostFactory factory;
    WaveManager waves;
    CombatDirector director;
    GameManager game;
    LocalAI ai;
    GhostArgue argue;
    KillJuice juice;

    int night = 1;          // 1..10; 11 = the campaign is done (Blood Night)
    int encounters;         // the Director's encounters cleared this night
    bool running;           // a night is on the board
    float holdUntil = -1f;  // the between-nights breather: no new night before this (Update's start gate)
    // brief 64, the surge (brief 37's blood pipe, adapted to brief 44's law: no lives, no game over — the pipe is
    // POWER, not health): kills pour it up, bites taken drain it; full = the surge shatters every smug ghost on
    // the board (aggression is the strategy; hiding drains you). Head-anchored bottom-left, the pipe's old corner.
    float surge;
    int surgeKills = -1, surgeAttacks = -1;
    bool surgeHalf;
    TextMeshPro surgeText;
    string surgeShown = "";
    /// <summary>Brief 71: the pipe's head-relative anchor (bottom-left of the view) for the smooth follow.</summary>
    static readonly Vector3 SurgeAnchor = new Vector3(-0.24f, -0.19f, 0.95f);
    bool bossWasSmug;       // the crack's edge: the confession fires once per duel
    bool awaitingBoss;      // the night's three encounters are done; the duel is due
    bool bossAsked;         // the duel was requested (once per boss night)
    float bossAskedAt;
    Ghost boss;             // the duelist while it lives
    float nextTaunt;
    int tauntCycle;         // brief 69: the canned taunts rotate through the record's list, never repeating a round
    bool bloodNight;
    AudioSource narrator2d;
    TextMeshPro bossBubble;
    Ghost bossBubbleFor;
    float bossBubbleUntil;
    // brief 67 (the founder, 2 Dec: "does the boss have blood pipe so we know how damage he is"): the duelist's
    // own pipe rides above its head — every flick drains it in view, wearing the night's tint
    TextMeshPro bossPipe;
    int bossPipeShown = int.MinValue;
    readonly Queue<(float[] pcm, Ghost g, int sid)> speakQueue = new Queue<(float[], Ghost, int)>();
    readonly object speakLock = new object();

    void Awake()
    {
        Instance = this;
        factory = GetComponent<GhostFactory>();
        waves = GetComponent<WaveManager>();
        director = GetComponent<CombatDirector>();
        game = GetComponent<GameManager>();
        ai = GetComponent<LocalAI>();
        argue = GetComponent<GhostArgue>();
        juice = GetComponent<KillJuice>();
    }

    void Start()
    {
        bloodNight = PlayerPrefs.GetInt(BloodKey, 0) == 1;
        night = Mathf.Clamp(PlayerPrefs.GetInt(NightKey, 1), 1, 11);
        if (night > 10) bloodNight = true;
#if UNITY_ANDROID && !UNITY_EDITOR
        // the test hook: -e goliath_night N jumps the campaign (1-10, or 11 for Blood Night) — boss duels and the
        // unlock are verifiable without playing ten nights
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
            {
                string nx = intent.Call<string>("getStringExtra", "goliath_night");
                if (!string.IsNullOrEmpty(nx) && int.TryParse(nx, out int nv))
                {
                    night = Mathf.Clamp(nv, 1, 11);
                    bloodNight = night > 10;
                    PlayerPrefs.SetInt(NightKey, night);
                    PlayerPrefs.SetInt(BloodKey, bloodNight ? 1 : 0);
                    PlayerPrefs.Save();
                    Debug.Log($"[GOLIATH nights] -e goliath_night {nv}: the campaign jumps to {(bloodNight ? "BLOOD NIGHT" : $"NIGHT {night} — {Theme(night)}")}");
                }
            }
        }
        catch (System.Exception e) { Debug.LogWarning("[GOLIATH nights] intent extras unreadable: " + e.Message); }
#endif
        director.SceneEnded += OnSceneEnded;
        director.SceneGhost += OnSceneGhost;
        narrator2d = gameObject.AddComponent<AudioSource>();
        narrator2d.playOnAwake = false;
        narrator2d.spatialBlend = 0f;
        // brief 70 (the founder: "the voice is not scary enough, does not sound like ghosts, resonating"): the
        // narrator and the boss taunts that fall back to this 2D source resonate in the cathedral's stone too.
        // Brief 78: GET-OR-ADD — StoryMode's narrator echo lives on this same Game object; a duplicate
        // AddComponent returns null and the NRE kills Start (whichever narrator starts second reuses the filter).
        var narratorEcho = GetComponent<AudioEchoFilter>();
        if (narratorEcho == null) narratorEcho = gameObject.AddComponent<AudioEchoFilter>();
        narratorEcho.delay = 220f;
        narratorEcho.decayRatio = 0.55f;
        narratorEcho.wetMix = 0.38f;
        narratorEcho.dryMix = 1f;
        Debug.Log($"[GOLIATH nights] up: {(bloodNight ? "BLOOD NIGHT unlocked (endless, all 100, no theme lock)" : $"next: NIGHT {night} — {Theme(night)}")}; " +
                  $"the campaign persists ({NightKey}={night}, {BloodKey}={(bloodNight ? 1 : 0)})");
    }

    /// <summary>Brief 65 (the founder, 1 Dec: "how does each level scene change? how do i know which level i am in"):
    /// each night's own colour. The night card, the reality tears the horde crawls from, and the surge pipe all wear it —
    /// the room's doorways tell you which night you're in before a single ghost speaks.</summary>
    static readonly Color[] NightTint =
    {
        new Color(0.15f, 0.55f, 0.55f), // 1 The Drowned: river teal
        new Color(0.55f, 0.55f, 0.20f), // 2 The Hanged: rope-and-bruise sallow
        new Color(0.40f, 0.70f, 0.10f), // 3 The Plague-Dead: bile green
        new Color(0.80f, 0.10f, 0.10f), // 4 The Dismembered: blood red
        new Color(0.50f, 0.35f, 0.15f), // 5 The Buried Alive: grave dirt
        new Color(1.00f, 0.40f, 0.05f), // 6 The Burned: ember orange
        new Color(0.85f, 0.80f, 0.60f), // 7 The Starved: pale bone
        new Color(0.60f, 0.90f, 0.95f), // 8 The Anatomised: surgical ice-white
        new Color(0.30f, 0.60f, 1.00f), // 9 The Frozen: deep ice blue
        new Color(0.60f, 0.30f, 0.90f), // 10 The Grand Dead: royal violet
    };
    static readonly Color BloodRed = new Color(0.85f, 0.05f, 0.05f);

    /// <summary>The night's colour: the Drowned's teal, the Burned's ember… (clamped for night 11+, Blood Night is blood red).</summary>
    static Color Tint(int n) => n > 10 ? BloodRed : NightTint[Mathf.Clamp(n, 1, 10) - 1];

    static string Theme(int n) => ThemeOrder[Mathf.Clamp(n, 1, 10) - 1];

    Bestiary.Record BossRecord(int n)
    {
        if (!BossFor.TryGetValue(n, out int id)) return null;
        foreach (Bestiary.Record r in Bestiary.Records) if (r.id == id) return r;
        return null;
    }

    void Update()
    {
        // the campaign starts when play starts in the room (never over the opening, never in story mode, never mid-breather)
        if (!running && !bloodNight && Time.unscaledTime >= holdUntil && !StoryMode.Active && !StoryMode.Opening && game != null && game.IsPlaying)
            BeginNight(night, "play begins");
        // the duelist's fall clears its night (the watchdog covers a duel that never formed)
        if (bossAsked && boss != null && !boss.Alive)
        {
            Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: {boss.name} FALLS");
            boss = null;
            NightCleared("the boss is down");
        }
        else if (bossAsked && boss == null && Time.unscaledTime - bossAskedAt > bossWatchdogS)
        {
            Debug.LogWarning($"[GOLIATH nights] t={Time.unscaledTime:F2}: the duel never formed in {bossWatchdogS:F0} s: retrying NIGHT {night} champion");
            bossAskedAt = Time.unscaledTime;
            director.Forced = BossRecord(night);
            director.StartScene(Scene.Baron, "retry champion spawn without awarding victory");
            game.Telegraph("The champion is gathering. Prepare for its return.", 5f);
        }
        // the duelist taunts from where it stands (generated in its persona when the brain is idle)
        if (boss != null && boss.Alive && Time.unscaledTime >= nextTaunt) Taunt();
        // the duel's turn: the smugness cracks and the boss CONFESES (its bestiary truth, in its own voice)
        if (boss != null && boss.Alive)
        {
            bool smugNow = boss.Smug;
            if (bossWasSmug && !smugNow) Confess(boss);
            bossWasSmug = smugNow;
        }
        // the surge: kills pour the pipe, bites taken drain it (brief 44: nothing is lost but power)
        if (game != null && game.IsPlaying)
        {
            int k = game.Kills, a = game.Attacks;
            if (surgeKills < 0) { surgeKills = k; surgeAttacks = a; }
            int dk = k - surgeKills, da = a - surgeAttacks;
            surgeKills = k; surgeAttacks = a;
            if (dk > 0 || da > 0)
            {
                surge = Mathf.Clamp01(surge + 0.12f * dk - 0.15f * da);
                if (surge >= 1f) SurgeBurst();
                else if (surge >= 0.5f && !surgeHalf) { surgeHalf = true; game.Telegraph("The blood pipe is half full.", 3f); }
            }
            SurgeHud();
        }
        // TTS callbacks' clips are made and played here, on the main thread
        while (true)
        {
            (float[] pcm, Ghost g, int sid) s;
            lock (speakLock) { if (speakQueue.Count == 0) break; s = speakQueue.Dequeue(); }
            if (s.pcm == null || s.pcm.Length == 0 || ai == null || ai.VoiceRate <= 0) continue;
            var clip = AudioClip.Create("night-voice", s.pcm.Length, 1, ai.VoiceRate, false);
            clip.SetData(s.pcm, 0);
            AudioSource src = s.g != null && s.g.Alive && factory.Voices != null ? factory.Voices.Speech(s.g, clip, 1f) : null;
            if (src == null) narrator2d.PlayOneShot(clip, 1f);
        }
        // brief 67: the duelist's blood pipe rides above it while it lives; it falls with the duel
        if (boss != null && boss.Alive && factory != null && factory.HeadTransform != null) BossPipeHud();
        else if (bossPipe != null && bossPipe.gameObject.activeSelf) bossPipe.gameObject.SetActive(false);
        // the boss's bubble rides above it, facing the eye
        if (bossBubble != null && bossBubble.gameObject.activeSelf)
        {
            if (bossBubbleFor == null || !bossBubbleFor.Alive || Time.unscaledTime > bossBubbleUntil)
                bossBubble.gameObject.SetActive(false);
            else if (factory != null && factory.HeadTransform != null)
            {
                bossBubble.transform.position = bossBubbleFor.Centre + Vector3.up * (factory.GhostHeightM * 1.1f);
                Vector3 head = factory.HeadTransform.position;
                Vector3 look = bossBubble.transform.position - head;
                if (look.sqrMagnitude > 1e-6f) bossBubble.transform.rotation = Quaternion.LookRotation(look);
            }
        }
        // brief 71: the blood pipe rides the view de-jittered — a fast smooth follow on its anchor
        if (surgeText != null && factory != null && factory.HeadTransform != null)
        {
            Transform hh = factory.HeadTransform;
            float k = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            surgeText.transform.position = Vector3.Lerp(surgeText.transform.position, hh.position + hh.rotation * SurgeAnchor, k);
            surgeText.transform.rotation = Quaternion.Slerp(surgeText.transform.rotation, hh.rotation, k);
        }
    }

    // ---------------------------------------------------------------- the nights

    public void RestartCampaign()
    {
        night = 1;
        encounters = 0;
        bloodNight = false;
        running = false;
        awaitingBoss = bossAsked = false;
        boss = null;
        holdUntil = -1f;
        PlayerPrefs.SetInt(NightKey, 1);
        PlayerPrefs.SetInt(BloodKey, 0);
        PlayerPrefs.DeleteKey("goliath_assaults");
        PlayerPrefs.DeleteKey("goliath_assault_night");
        PlayerPrefs.Save();
    }

    // A selected boss checkpoint for filming. Victory still requires the boss to spawn and actually die.
    public void BeginRecordingBossCheckpoint()
    {
        bloodNight = false;
        BeginNight(2, "selected boss checkpoint for recording");
        encounters = encountersPerNight;
        awaitingBoss = true;
        bossAsked = false;
        if (RequestScene(out Scene requested, out string why)) director.StartScene(requested, why);
    }

    void BeginNight(int n, string why)
    {
        running = true;
        encounters = PlayerPrefs.GetInt("goliath_assault_night", 0) == n
            ? Mathf.Clamp(PlayerPrefs.GetInt("goliath_assaults", 0), 0, encountersPerNight) : 0;
        awaitingBoss = encounters >= encountersPerNight && BossFor.ContainsKey(n);
        bossAsked = false;
        boss = null;
        night = n;
        waves.ThemeLock = Theme(n);
        RealityTear.Accent = Tint(n); // brief 65: the horde's doorways run in the night's own colour
        bool bossNight = BossFor.ContainsKey(n);
        Bestiary.Record bossRec = bossNight ? BossRecord(n) : null;
        GameManager.StoryObjective = $"NIGHT {n} / 10 — {Theme(n).ToUpperInvariant()}";
        game.Telegraph($"NIGHT {n} — {Theme(n)}", nightCardS, Tint(n)); // the card wears the night's colour too
        PlayerPrefs.SetInt(NightKey, n);
        PlayerPrefs.Save();
        Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: NIGHT {n} begins ({why}): the theme lock is \"{Theme(n)}\", " +
                  $"{encountersPerNight} encounters{(bossRec != null ? ", then " + bossRec.name + " (hp 5, smug)" : "")}");
        StartCoroutine(Threat(n));
        if (n == 1) StartCoroutine(WardTip()); // brief 65: the founder asked what the garlic and cross are for — so night 1 says it
    }

    /// <summary>Brief 65: once, early in the first night, the rack introduces itself (the founder: "what is the use of
    /// the garlic and cross?"). Garlic repels, the cross knocks them out of the air; neither kills — your hands do that.</summary>
    IEnumerator WardTip()
    {
        yield return new WaitForSeconds(25f);
        if (running && night == 1)
            game.Telegraph("The rack at your hip: GARLIC makes them flee its stink — the CROSS, held high, knocks them from the air.", 7f);
    }

    void NightCleared(string why)
    {
        int cleared = night;
        running = false;
        holdUntil = Time.unscaledTime + breatherS; // the breather holds Update's start gate
        awaitingBoss = false;
        bossAsked = false;
        boss = null;
        director.Forced = null;
        Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: NIGHT {cleared} CLEARED ({why}) after {encounters} encounters");
        if (cleared >= 10) { BloodNight(); return; }
        night = cleared + 1;
        PlayerPrefs.SetInt(NightKey, night);
        PlayerPrefs.Save();
        GameManager.StoryObjective = "A lull. The next night gathers…";
        game.Telegraph($"NIGHT {cleared} CLEARED", breatherS);
        // brief 69 (the founder: "ensure level up cue is clear, faithfully copy or better _local/level-up.html"):
        // the ascension — banner, shockwave rings, choir orbs and the staggered bell fanfare.
        StartCoroutine(Ascension($"NIGHT {cleared} CLEARED", cleared,
            $"◆ NIGHT {cleared + 1} UNSEALED ◆   ◆ {Theme(cleared + 1).ToUpperInvariant()} STIRS ◆"));
        // the breather's end restarts the campaign through Update's gate (no coroutine races the hold)
    }

    void BloodNight()
    {
        bloodNight = true;
        waves.ThemeLock = null;
        RealityTear.Accent = BloodRed; // every doorway runs red from here on
        PlayerPrefs.SetInt(BloodKey, 1);
        PlayerPrefs.SetInt(NightKey, 11);
        PlayerPrefs.Save();
        GameManager.StoryObjective = "BLOOD NIGHT — the dead never stop coming";
        game.Telegraph("ALL TEN NIGHTS CLEARED — BLOOD NIGHT UNLOCKED", 10f);
        Speak("Every ghost ever buried marches tonight. Blood Night, giant. Survive it.", null);
        StartCoroutine(Ascension("BLOOD NIGHT UNLOCKED", 10, "◆ ALL 100 OF THE DEAD ◆   ◆ NO THEME LOCK ◆")); // brief 69: the final ascension
        Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: THE CAMPAIGN IS CLEARED: BLOOD NIGHT unlocked (endless, all 100, the theme lock off)");
    }

    // ---------------------------------------------------------------- the ShowRunner hook (the duel outranks the LLM's pick)

    /// <summary>ShowRunner.Next, after story mode: the night's demanded scene (the boss duel), once per boss night.</summary>
    public bool RequestScene(out Scene s, out string why)
    {
        if (running && awaitingBoss && !bossAsked && !StoryMode.Active)
        {
            Bestiary.Record rec = BossRecord(night);
            if (rec != null)
            {
                director.Forced = rec;
                bossAsked = true;
                bossAskedAt = Time.unscaledTime;
                s = Scene.Baron;
                why = $"nights: NIGHT {night} closes — {rec.name} steps out (hp {rec.hp}, smug: the roast is the fight)";
                GameManager.StoryObjective = $"NIGHT {night} / 10 — {rec.name.ToUpperInvariant()}";
                game.Telegraph($"{rec.name} — crack the smugness, then crush it", nightCardS);
                Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: {why}");
                return true;
            }
        }
        s = Scene.Troop;
        why = "";
        return false;
    }

    public string ProgressText => !running ? "" : awaitingBoss
        ? "DEFEAT THE CHAMPION"
        : $"SEAL THE NIGHT — {encounters}/{encountersPerNight} assaults cleared";

    void OnSceneEnded(Scene s)
    {
        if (!running || StoryMode.Active) return;
        if (s == Scene.Baron) return; // the duel's end is judged by the duelist's death (Update), not the scene
        if (s == Scene.Breather || awaitingBoss) return;
        if (!director.LastSceneEarned) {
            game.Telegraph("The dead regroup. Finish the next assault to seal this night.", 5f);
            return;
        }
        encounters++;
        PlayerPrefs.SetInt("goliath_assault_night", night);
        PlayerPrefs.SetInt("goliath_assaults", encounters);
        PlayerPrefs.Save();
        Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: NIGHT {night}: encounter {encounters}/{encountersPerNight} cleared ({s})");
        if (encounters < encountersPerNight) {
            game.Telegraph($"ASSAULT CLEARED — {encounters}/{encountersPerNight}", 5f);
            StartCoroutine(Ascension("ASSAULT CLEARED", night, $"{encountersPerNight - encounters} ASSAULTS TO SEAL THE NIGHT"));
            return;
        }
        if (BossFor.ContainsKey(night))
        {
            awaitingBoss = true;
            Bestiary.Record rec = BossRecord(night);
            if (rec != null) game.Telegraph($"The horde falls quiet. {rec.name} is coming.", nightCardS);
            Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: NIGHT {night}'s horde is eradicated: the duel is due ({(rec != null ? rec.name : "?")})");
        }
        else NightCleared("the horde is eradicated");
    }

    void OnSceneGhost(Scene s, Ghost g)
    {
        if (!running || StoryMode.Active || g == null) return;
        if (s == Scene.Baron && bossAsked && boss == null)
        {
            boss = g;
            bossWasSmug = g.Smug;
            bossPipeShown = int.MinValue; // brief 67: a new duelist redraws its pipe at full
            tauntCycle = 0; // brief 69: every duelist starts its canned-taunt rotation fresh
            nextTaunt = Time.unscaledTime + 5f;
            string name = g.Record != null ? g.Record.name : g.name;
            Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: {name} steps out of the tear (NIGHT {night}'s duel, hp {(g.Record != null ? g.Record.hp : 5)}, smug)");
            StartCoroutine(BossVoice(g)); // its persona prefix, ready for the taunts
        }
    }

    // ---------------------------------------------------------------- the LLM in the campaign (brain + voice)

    /// <summary>The night's opening threat: written by the on-device brain when it is free, spoken by the narrator's
    /// voice; the theme's own written line otherwise (logged either way).</summary>
    IEnumerator Threat(int n)
    {
        string theme = Theme(n);
        string line = null;
        bool done = false;
        if (ai != null && ai.BrainReady && (argue == null || !argue.Busy) && ai.BrainBacklog == 0)
        {
            // two steps on the main thread: the persona prefix settles (its callback may be off-thread), THEN the reply
            int prefixTok = int.MinValue;
            ai.Prefix(0, NightPersona, (tok, ms) => prefixTok = tok);
            float untilP = Time.unscaledTime + 10f;
            while (prefixTok == int.MinValue && Time.unscaledTime < untilP) yield return null;
            if (prefixTok > 0)
            {
                ai.Reply(0, null, $"<|im_start|>user\nNIGHT {n}: {theme}. Announce it.<|im_end|>\n<|im_start|>assistant\n", 28, 0.9f, _ => { },
                    (text, tokens, first, total, ok) =>
                    {
                        if (ok && !string.IsNullOrWhiteSpace(text)) line = Clean(text);
                        Debug.Log($"[GOLIATH nights] the night's threat by the LLM ({tokens} tokens, first {first:F0} ms, total {total:F0} ms): \"{line ?? "(unusable)"}\"");
                        done = true;
                    });
                float until = Time.unscaledTime + 14f;
                while (!done && Time.unscaledTime < until) yield return null;
            }
        }
        if (line == null)
        {
            line = FallbackThreats[Mathf.Clamp(n, 1, 10) - 1];
            Debug.Log($"[GOLIATH nights] the night's threat is the written line (the brain was {(ai == null || !ai.BrainReady ? "absent" : "busy or slow")}): \"{line}\"");
        }
        game.Telegraph(line, 5f);
        Speak(line, null); // the narrator's pack, everywhere at once
    }

    /// <summary>The duelist's own persona prefix on a hand slot (the hands are never mid-conversation at a duel's open).</summary>
    IEnumerator BossVoice(Ghost g)
    {
        if (ai == null || !ai.BrainReady || g == null || g.Record == null) yield break;
        Bestiary.Record r = g.Record;
        string backstory = r.backstory != null && r.backstory.Length > 0 ? string.Join(" ", r.backstory) : r.excuse ?? "";
        string persona =
            "<|im_start|>system\nYou are " + r.name + ", a ghost mini-boss in the horror game GOLIATH, theme " + r.theme + ". " + backstory +
            " Taunt the giant who hunts you in ONE line under 12 words: vain, wounded, dark wit. No quotes, no prefix, never repeat yourself.<|im_end|>\n" +
            "<|im_start|>user\nTaunt the giant.<|im_end|>\n" +
            "<|im_start|>assistant\n" + (r.taunts != null && r.taunts.Length > 0 ? r.taunts[0] : "You dare?") + "<|im_end|>\n";
        bool ready = false;
        ai.Prefix(0, persona, (tok, ms) => { ready = tok > 0; });
        float until = Time.unscaledTime + 10f;
        while (!ready && Time.unscaledTime < until && boss == g) yield return null;
        if (ready && boss == g) Debug.Log($"[GOLIATH nights] {r.name}'s taunt persona is on brain slot 0");
    }

    void Taunt()
    {
        nextTaunt = Time.unscaledTime + Random.Range(bossTauntS.x, bossTauntS.y);
        if (boss == null || boss.Record == null) return;
        Bestiary.Record r = boss.Record;
        string canned = r.taunts != null && r.taunts.Length > 0 ? r.taunts[tauntCycle++ % r.taunts.Length] : "You dare?"; // brief 69: the canned taunts rotate
        if (ai == null || !ai.BrainReady || (argue != null && argue.Busy) || ai.BrainBacklog > 0)
        {
            Show(boss, canned);
            Speak(canned, boss);
            return;
        }
        Ghost g = boss;
        bool done = false;
        string line = null;
        ai.Reply(0, null, "<|im_start|>user\nTaunt the giant again.<|im_end|>\n<|im_start|>assistant\n", 24, 1.0f, _ => { },
            (text, tokens, first, total, ok) =>
            {
                if (ok && !string.IsNullOrWhiteSpace(text)) line = Clean(text);
                done = true;
            });
        StartCoroutine(TauntWhen(g, () => done, () => line, canned));
    }

    IEnumerator TauntWhen(Ghost g, System.Func<bool> done, System.Func<string> line, string canned)
    {
        float until = Time.unscaledTime + 8f;
        while (!done() && Time.unscaledTime < until && boss == g) yield return null;
        if (boss != g || !g.Alive) yield break;
        string say = line() ?? canned;
        Show(g, say);
        Speak(say, g);
        Debug.Log($"[GOLIATH nights] {(line() != null ? "llm taunt" : "canned taunt (the brain was slow)")} by {g.name}: \"{say}\"");
    }

    static string Clean(string t)
    {
        string s = (t ?? "").Replace("\n", " ").Replace("\"", "").Trim();
        int cut = s.IndexOf(" <|");
        if (cut > 0) s = s.Substring(0, cut).Trim();
        if (s.Length > 120) s = s.Substring(0, 120);
        return s.Length == 0 ? null : s;
    }

    // ---------------------------------------------------------------- the surge (the blood pipe, brief 44-safe) and the confession

    /// <summary>Full pipe: the surge vents — every smug ghost on the board cracks at once (the pipe spends to 40%).</summary>
    void SurgeBurst()
    {
        surge = 0.4f;
        surgeHalf = false;
        int cracked = 0;
        foreach (Ghost g in factory.Live)
            if (g != null && g.Alive && g.Smug) { g.CrackSmug("the surge"); cracked++; }
        game.Telegraph(cracked > 0 ? $"SURGE — {cracked} smug ghost{(cracked > 1 ? "s" : "")} shatter{(cracked > 1 ? "" : "s")}!" : "SURGE — the pipe vents red!", 5f);
        if (factory.Voices != null) factory.Voices.Play(Sfx.Bang, factory.HeadWorld, 1f, 0.5f);
        Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: THE SURGE vents ({cracked} smug cracked; kills pour the pipe, bites drain it)");
    }

    /// <summary>The pipe's readout, head-anchored bottom-left (brief 37's corner). Text set only on change (brief 26's TMP lesson).</summary>
    void SurgeHud()
    {
        if (surgeText == null)
        {
            if (factory == null || factory.HeadTransform == null || juice == null) return;
            surgeText = juice.MakeText("Blood Pipe", null, new Color(0.75f, 0.1f, 0.08f, 1f), TextAlignmentOptions.Left, new Vector2(0f, 0f));
            surgeText.fontStyle = FontStyles.Bold;
            surgeText.outlineWidth = 0.2f;
            surgeText.outlineColor = new Color32(0, 0, 0, 220);
            // brief 71: bigger and steady — it rides the view at SurgeAnchor but chases it with a fast smooth
            // follow in Update, so the view-lock holds without the raw head jitter (was head-parented, font 0.055)
            surgeText.rectTransform.sizeDelta = new Vector2(0.95f, 0.12f);
            surgeText.enableAutoSizing = false;
            surgeText.fontSize = 0.095f;
            Transform hh = factory.HeadTransform;
            surgeText.transform.SetPositionAndRotation(hh.position + hh.rotation * SurgeAnchor, hh.rotation);
        }
        int bars = Mathf.RoundToInt(surge * 10f);
        // brief 65: the night rides the pipe — "how do I know which level I am in" is always answered bottom-left
        string s = (bloodNight ? "BLOOD NIGHT" : $"NIGHT {night}") + " · SURGE " + new string('█', bars) + new string('░', 10 - bars);
        if (s == surgeShown) return;
        surgeShown = s;
        surgeText.text = s;
        Color pipe = bloodNight ? BloodRed : Tint(night); // the pipe wears the night's colour, brightening as it fills
        surgeText.color = Color.Lerp(pipe * 0.6f, pipe, surge);
    }

    /// <summary>Brief 67 (the founder, 2 Dec: "does the boss have blood pipe so we know how damage he is"): the
    /// duelist's hp as a draining bar above its head, wearing the night's tint, darkening as it drains. Text set
    /// only on change (brief 26's TMP lesson); one bar per hp (every boss is hp 5).</summary>
    void BossPipeHud()
    {
        if (juice == null) return;
        if (bossPipe == null)
        {
            bossPipe = juice.MakeText("Boss Pipe", null, new Color(0.85f, 0.05f, 0.05f, 1f), TextAlignmentOptions.Center, new Vector2(0.5f, 0f));
            bossPipe.fontStyle = FontStyles.Bold;
            bossPipe.outlineWidth = 0.25f;
            bossPipe.outlineColor = new Color32(0, 0, 0, 255);
            bossPipe.rectTransform.sizeDelta = new Vector2(1.2f, 0.12f);
            bossPipe.enableAutoSizing = true;
            bossPipe.fontSizeMin = 0.05f;
            bossPipe.fontSizeMax = 0.3f;
        }
        bossPipe.gameObject.SetActive(true);
        bossPipe.transform.position = boss.Centre + Vector3.up * (factory.GhostHeightM * 1.35f);
        Vector3 head = factory.HeadTransform.position;
        Vector3 look = bossPipe.transform.position - head;
        if (look.sqrMagnitude > 1e-6f) bossPipe.transform.rotation = Quaternion.LookRotation(look);
        int hp = Mathf.Max(boss.Hp, 0), max = Mathf.Max(boss.Record != null ? boss.Record.hp : 5, 1);
        if (hp == bossPipeShown) return;
        bossPipeShown = hp;
        string name = boss.Record != null ? boss.Record.name : boss.name;
        bossPipe.text = $"{name} {new string('█', Mathf.Min(hp, max))}{new string('░', Mathf.Max(max - hp, 0))}";
        Color tint = Tint(night);
        bossPipe.color = Color.Lerp(tint * 0.45f, tint, (float)hp / max);
        Debug.Log($"[GOLIATH nights] {name}'s pipe: {hp}/{max} ({bossPipe.text})");
    }

    /// <summary>The duel's turn: the smugness cracks and the boss confesses its bestiary truth — in its own words
    /// when the brain is free (brief 62: generated, not canned), the written confession else.</summary>
    void Confess(Ghost g)
    {
        Bestiary.Record r = g.Record;
        string truth = r != null && !string.IsNullOrEmpty(r.confession) ? r.confession : "I deserved it.";
        Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: {g.name}'s smugness CRACKS: the confession (\"{truth}\")");
        if (ai != null && ai.BrainReady && (argue == null || !argue.Busy) && ai.BrainBacklog == 0)
        {
            bool done = false;
            string line = null;
            ai.Reply(0, null, "<|im_start|>user\nYour smugness just cracked. Confess the truth, broken, one line: " + truth + "<|im_end|>\n<|im_start|>assistant\n", 26, 0.9f, _ => { },
                (text, tokens, first, total, ok) => { if (ok && !string.IsNullOrWhiteSpace(text)) line = Clean(text); done = true; });
            StartCoroutine(ConfessWhen(g, () => done, () => line, truth));
            return;
        }
        Show(g, truth);
        Speak(truth, g);
    }

    IEnumerator ConfessWhen(Ghost g, System.Func<bool> done, System.Func<string> line, string truth)
    {
        float until = Time.unscaledTime + 8f;
        while (!done() && Time.unscaledTime < until && boss == g && g.Alive) yield return null;
        if (!g.Alive) yield break;
        string say = line() ?? truth;
        Show(g, say);
        Speak(say, g);
    }

    // ---------------------------------------------------------------- the boss's bubble and voice

    void Show(Ghost g, string line)
    {
        if (juice == null) return;
        if (bossBubble == null)
        {
            bossBubble = juice.MakeText("Boss Bubble", null, new Color(0.95f, 0.85f, 0.6f, 1f), TextAlignmentOptions.Center, new Vector2(0.5f, 0f));
            bossBubble.fontStyle = FontStyles.Bold | FontStyles.Italic;
            bossBubble.outlineWidth = 0.25f;
            bossBubble.outlineColor = new Color32(0, 0, 0, 255);
            bossBubble.rectTransform.sizeDelta = new Vector2(1.6f, 0.35f);
            bossBubble.enableAutoSizing = true;
            bossBubble.fontSizeMin = 0.05f;
            bossBubble.fontSizeMax = 0.5f;
        }
        bossBubble.text = line;
        bossBubble.gameObject.SetActive(true);
        bossBubbleFor = g;
        bossBubbleUntil = Time.unscaledTime + 4.5f;
    }

    /// <summary>The bundled voice speaks: the narrator (g null, everywhere) or the duelist (its own pack, from where it stands).</summary>
    void Speak(string text, Ghost g)
    {
        if (ai == null || !ai.VoiceReady || string.IsNullOrWhiteSpace(text)) return;
        int sid = g != null && g.Record != null ? ai.SidFor(g.Record, g.Record.id) : ai.NarratorSid;
        ai.Speak(text, sid, 1f, (pcm, ms) => { lock (speakLock) speakQueue.Enqueue((pcm, g, sid)); });
    }

    // ---------------------------------------------------------------- brief 69: the ascension (the level-up cue)
    //
    // Faithful to kiroween-2026/_local/level-up.html's "LEVEL UP: ASCENSION": the banner follows the web's
    // ascensionReveal keyframes (scale 0.84 -> 1.03 -> 1.0 -> 0.95 while it drifts down, then fades) with the
    // eyebrow, the gold gothic title, the rank badge (the web's own RANK_TIERS, one rank per two nights) and
    // two perk pills; three shockwave rings (gold, teal, purple) burst across the floor; a choir of orbs
    // spirals up around the giant; and the tubular-bell fanfare (the web's six notes, staggered 120 ms) rings
    // as the cue's voices. Brief 77 adds the web's two feel cues: phase-1 bullet-time (timeDilation 0.32 over
    // the 0.65 s convergence) and the 0.055 s hit-stop at the detonation. Deliberate VR adaptations: the web's
    // 0.68 camera shake is SKIPPED (camera shake in VR is a nausea machine), and the vertical helix speeds are
    // halved for room scale.

    /// <summary>The web's RANK_TIERS (level-up.html), one rank per two nights cleared.</summary>
    static readonly string[] RankRoman = { "I", "II", "III", "IV", "V", "VI" };
    static readonly string[] RankTitle =
    {
        "SANCTUM ACOLYTE", "VEIL-WALKER", "ARCHON OF THE ABYSS",
        "SERAPHIC INQUISITOR", "SOVEREIGN OF SOULS", "ETHEREAL HIEROPHANT",
    };

    /// <summary>The web's fanfareNotes bell times (s after the detonation).</summary>
    static readonly float[] BellTime = { 0f, 0.12f, 0.24f, 0.36f, 0.50f, 0.65f };
    /// <summary>The web's fanfare notes (220, 329.63, 415.3, 493.88, 659.25, 830.61 Hz) as pitch ratios off the chime.</summary>
    static readonly float[] BellPitch = { 1f, 1.498f, 1.888f, 2.245f, 2.997f, 3.776f };
    /// <summary>The web's FM choir voices (440, 554.37, 659.25, 830.61, 987.77 Hz) as pitch ratios.</summary>
    static readonly float[] ChoirPitch = { 2f, 2.52f, 3f, 3.776f, 4.49f };
    /// <summary>The web's convergence organ swell (110, 164.81, 246.94 Hz) as pitch ratios.</summary>
    static readonly float[] OrganPitch = { 0.5f, 0.749f, 1.123f };

    static readonly Color[] RingTint =
    {
        new Color(0.95f, 0.75f, 0.25f), // gold
        new Color(0.25f, 0.85f, 0.75f), // teal
        new Color(0.65f, 0.35f, 0.85f), // purple
    };
    static readonly Color ChoirGold = new Color(1f, 0.94f, 0.54f);  // 0xfef08a
    static readonly Color ChoirTeal = new Color(0.18f, 0.83f, 0.76f); // 0x2dd4bf

    // the web's own timings (level-up.html section 9 and the main loop's decay constants)
    const float ConvDur = 0.65f;      // phase 1: the whispering convergence
    const float BannerDur = 4.4f;     // the CSS ascensionReveal
    const float SupernovaDur = 1.5f;  // phase 2
    const float RevelationDur = 4.2f; // phase 3
    const float BurstDecay = 0.36f;   // web: burstIntensity -= rawDt * 0.36
    const float PillarHeight = 6.5f;  // the web's 26 m pillar, scaled to a room
    const int ChoirOrbs = 36;         // the web's double-helix count

    TextMeshPro ascBanner;
    Transform[] ascRing;      // the three expanding shockwave ring meshes, flat on the floor
    Material[] ascMats;       // one Arcane tint per ring
    Transform[] ascPillar;    // inner gold, outer teal
    Material[] ascPillarMats;
    Transform[] ascChoir;     // ChoirOrbs, the rising double helix
    Material[] ascChoirMats;  // per orb (each fades its own life)
    float[] choirAngle, choirRadius, choirClimb;
    // brief 79: the web's CENTERPIECE — the containment relic (octahedron core + 3 gyro rings + 6 crystal shards)
    // the ascension orbits. The port skipped it ("no relic in the room"), which is why the cue felt empty.
    Transform ascRelic, ascRelicCore;
    Transform[] ascGyro;      // 3 torus rings (gold, gold, teal)
    Transform[] ascShards;    // 6 crystal shards
    Material ascRelicCoreMat, ascGyroGoldMat, ascGyroTealMat, ascShardMat;
    Light ascLight;           // brief 81: the detonation's real light, bathing the player in gold
    TrapCircle trap;          // brief 81: its Motes = the ascension's glister
    const int Shards = 6;

    /// <summary>Alpha on the Arcane (or fallback) material without touching its tint.</summary>
    static void SetAlpha(Material m, float a)
    {
        string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : m.HasProperty("_Color") ? "_Color" : null;
        if (prop == null) return;
        Color c = m.GetColor(prop);
        c.a = a;
        m.SetColor(prop, c);
    }

    /// <summary>The web's THREE.RingGeometry(0.9, 1.55, 64): a flat ring in the XZ plane (Arcane draws both faces).</summary>
    static Mesh RingMesh(float innerR, float outerR, int seg)
    {
        var m = new Mesh { name = "Asc Ring" };
        var v = new Vector3[seg * 2];
        for (int i = 0; i < seg; i++)
        {
            float a = i / (float)seg * 2f * Mathf.PI;
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            v[i * 2] = new Vector3(c * innerR, 0f, s * innerR);
            v[i * 2 + 1] = new Vector3(c * outerR, 0f, s * outerR);
        }
        var t = new int[seg * 6];
        for (int i = 0; i < seg; i++)
        {
            int n = (i + 1) % seg;
            t[i * 6] = i * 2; t[i * 6 + 1] = n * 2; t[i * 6 + 2] = i * 2 + 1;
            t[i * 6 + 3] = n * 2; t[i * 6 + 4] = n * 2 + 1; t[i * 6 + 5] = i * 2 + 1;
        }
        m.vertices = v;
        m.triangles = t;
        return m;
    }

    /// <summary>The web's open CylinderGeometry(radiusTop, radiusBottom, 26, 32, 1, true): no caps (Arcane draws both faces).</summary>
    static Mesh PillarMesh(float rTop, float rBottom, float h, int seg)
    {
        var m = new Mesh { name = "Asc Pillar" };
        var v = new Vector3[seg * 2];
        for (int i = 0; i < seg; i++)
        {
            float a = i / (float)seg * 2f * Mathf.PI;
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            v[i * 2] = new Vector3(c * rBottom, -h * 0.5f, s * rBottom);
            v[i * 2 + 1] = new Vector3(c * rTop, h * 0.5f, s * rTop);
        }
        var t = new int[seg * 6];
        for (int i = 0; i < seg; i++)
        {
            int n = (i + 1) % seg;
            t[i * 6] = i * 2; t[i * 6 + 1] = n * 2; t[i * 6 + 2] = i * 2 + 1;
            t[i * 6 + 3] = n * 2; t[i * 6 + 4] = n * 2 + 1; t[i * 6 + 5] = i * 2 + 1;
        }
        m.vertices = v;
        m.triangles = t;
        return m;
    }

    /// <summary>The web's OctahedronGeometry(r, detail 0): 6 verts, 8 triangles.</summary>
    static Mesh OctaMesh(float r)
    {
        var m = new Mesh { name = "Asc Octa" };
        var v = new Vector3[]
        {
            new Vector3(0f, r, 0f), new Vector3(0f, -r, 0f),
            new Vector3(r, 0f, 0f), new Vector3(-r, 0f, 0f),
            new Vector3(0f, 0f, r), new Vector3(0f, 0f, -r),
        };
        m.vertices = v;
        m.triangles = new int[]
        {
            0, 2, 4, 0, 4, 3, 0, 3, 5, 0, 5, 2, // the top pyramid
            1, 4, 2, 1, 3, 4, 1, 5, 3, 1, 2, 5, // the bottom pyramid
        };
        return m;
    }

    /// <summary>Brief 79: the web's containment relic (level-up.html's relicGroup): an octahedron core with three
    /// gyro rings and six crystal shards orbiting above the player — the web's scales at 0.35 for the room (rings
    /// 1.42/1.75/2.08 m -> 0.50/0.61/0.73 m; shards orbit 2.38 m -> 0.83 m; the group hangs at 2.25 m).</summary>
    void BuildRelic()
    {
        if (ascRelic != null || factory == null) return;
        Color gold = new Color(0.83f, 0.69f, 0.22f), teal = new Color(0.18f, 0.83f, 0.76f), shardC = new Color(0.37f, 0.92f, 0.83f);
        ascRelicCoreMat = Arcane.Make(factory.UnlitMaterial, gold);
        ascGyroGoldMat = Arcane.Make(factory.UnlitMaterial, gold);
        ascGyroTealMat = Arcane.Make(factory.UnlitMaterial, teal);
        ascShardMat = Arcane.Make(factory.UnlitMaterial, shardC);
        ascRelic = new GameObject("Asc Relic").transform;
        var core = new GameObject("Asc Relic Core");
        core.transform.SetParent(ascRelic, false);
        core.AddComponent<MeshFilter>().sharedMesh = OctaMesh(0.31f);
        core.AddComponent<MeshRenderer>().sharedMaterial = ascRelicCoreMat;
        ascRelicCore = core.transform;
        float[] gyroR = { 0.50f, 0.61f, 0.73f };
        ascGyro = new Transform[3];
        for (int i = 0; i < 3; i++)
        {
            var go = new GameObject("Asc Gyro " + i);
            go.transform.SetParent(ascRelic, false);
            go.AddComponent<MeshFilter>().sharedMesh = RingMesh(gyroR[i] - 0.03f, gyroR[i] + 0.03f, 48);
            go.AddComponent<MeshRenderer>().sharedMaterial = i == 2 ? ascGyroTealMat : ascGyroGoldMat;
            ascGyro[i] = go.transform;
        }
        ascShards = new Transform[Shards];
        Mesh shardMesh = OctaMesh(0.063f);
        for (int i = 0; i < Shards; i++)
        {
            var go = new GameObject("Asc Shard " + i);
            go.transform.SetParent(ascRelic, false);
            go.transform.localScale = new Vector3(0.65f, 2.1f, 0.65f); // the web's shard stretch
            go.AddComponent<MeshFilter>().sharedMesh = shardMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = ascShardMat;
            ascShards[i] = go.transform;
        }
        ascRelic.gameObject.SetActive(false);
    }

    /// <summary>Built once: the head-anchored banner, the two light pillars, the three ring shockwaves and the
    /// 36-orb double-helix choir — brief 71: everything wears GOLIATH/Arcane (transparent, both faces), never the
    /// brief-69 opaque orb paint, so the pillars and rings fade like the web instead of popping.</summary>
    void BuildAscension()
    {
        if (ascBanner != null || juice == null) return;
        BuildRelic(); // brief 79: the relic centerpiece rides with the cue
        if (trap == null) trap = GetComponent<TrapCircle>(); // brief 81: the glister rides on its Motes
        // brief 81 (the founder: "it needs more glowing, glistering, light effect"): a REAL point light at
        // the detonation — the only realtime light in the room, born at the detonation and gone with the
        // burst, so the player's hands and the ghosts truly glow for the six seconds of the cue.
        if (ascLight == null)
        {
            var lo = new GameObject("Asc Light");
            ascLight = lo.AddComponent<Light>();
            ascLight.type = LightType.Point;
            ascLight.range = 5f;
            ascLight.intensity = 0f;
            ascLight.color = new Color(1f, 0.84f, 0.38f);
            ascLight.shadows = LightShadows.None;
            lo.SetActive(false);
        }
        Transform head = factory.HeadTransform;
        ascBanner = juice.MakeText("Ascension Banner", head, new Color(0.98f, 0.82f, 0.35f, 1f), TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        ascBanner.outlineWidth = 0.2f;
        ascBanner.outlineColor = new Color32(0, 0, 0, 220);
        ascBanner.rectTransform.sizeDelta = new Vector2(1.0f, 0.55f);
        ascBanner.enableAutoSizing = false;
        ascBanner.fontSize = 0.075f;
        ascBanner.transform.localPosition = new Vector3(0f, 0.05f, 0.95f);
        ascBanner.transform.localRotation = Quaternion.identity;
        ascBanner.gameObject.SetActive(false);

        ascMats = new Material[RingTint.Length];
        for (int i = 0; i < ascMats.Length; i++) ascMats[i] = Arcane.Make(factory.UnlitMaterial, RingTint[i]);
        Mesh ringMesh = RingMesh(0.9f, 1.55f, 64);
        ascRing = new Transform[RingTint.Length];
        for (int k = 0; k < RingTint.Length; k++)
        {
            var go = new GameObject("Asc Ring " + k);
            go.AddComponent<MeshFilter>().sharedMesh = ringMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = ascMats[k];
            go.SetActive(false);
            ascRing[k] = go.transform;
        }
        ascPillar = new Transform[2];
        ascPillarMats = new Material[2];
        Mesh inner = PillarMesh(0.95f, 1.35f, PillarHeight, 32), outer = PillarMesh(2.1f, 2.75f, PillarHeight, 32);
        ascPillarMats[0] = Arcane.Make(factory.UnlitMaterial, ChoirGold);
        ascPillarMats[1] = Arcane.Make(factory.UnlitMaterial, ChoirTeal);
        for (int i = 0; i < 2; i++)
        {
            var go = new GameObject(i == 0 ? "Asc Pillar Inner" : "Asc Pillar Outer");
            go.AddComponent<MeshFilter>().sharedMesh = i == 0 ? inner : outer;
            go.AddComponent<MeshRenderer>().sharedMaterial = ascPillarMats[i];
            go.SetActive(false);
            ascPillar[i] = go.transform;
        }
        ascChoir = new Transform[ChoirOrbs];
        ascChoirMats = new Material[ChoirOrbs];
        choirAngle = new float[ChoirOrbs];
        choirRadius = new float[ChoirOrbs];
        choirClimb = new float[ChoirOrbs];
        for (int i = 0; i < ChoirOrbs; i++)
        {
            int strand = i % 2;
            ascChoirMats[i] = Arcane.Make(factory.UnlitMaterial, strand == 0 ? ChoirGold : ChoirTeal);
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Asc Choir";
            Object.Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = ascChoirMats[i];
            go.transform.localScale = Vector3.one * (0.32f + UnityEngine.Random.value * 0.24f); // web SphereGeometry radius 0.16-0.28
            go.SetActive(false);
            ascChoir[i] = go.transform;
            choirAngle[i] = i / (float)ChoirOrbs * 4f * Mathf.PI + strand * Mathf.PI; // the web's startAngle
            choirRadius[i] = 1.65f + strand * 0.45f;
            choirClimb[i] = 2.75f + UnityEngine.Random.value * 1.1f; // the web's 5.5-7.7 m/s, halved for room scale
        }
    }

    /// <summary>Brief 71 + 77: the faithful port of _local/level-up.html's three-phase "LEVEL UP: ASCENSION".
    /// Phase 1: 0.65 s convergence — the organ swell plays and the pillars ramp in under the web's bullet-time
    /// (brief 77: Time.timeScale 0.32, its timeDilation; only the relic shrink stays out — no relic in the room).
    /// The detonation: a 0.055 s hit-stop (brief 77), burst = 1, the banner starts on the CSS ascensionReveal
    /// keyframes, all three ring shockwaves fire together at scale 1 + idx*0.45, the 36-orb double-helix choir
    /// spawns, and the six bells ring on the web's own times with the 110 Hz bell at 520 ms and the FM choir
    /// swell at 120 ms. The burst then decays at 0.36/s through the supernova (1.5 s) and the revelation (4.2 s).
    /// The web's 0.68 camera shake is skipped — camera shake in VR is a nausea machine; vertical helix speeds
    /// are halved for room scale. Time.timeScale always restores on the way out (a pause keeps priority).</summary>
    IEnumerator Ascension(string title, int cleared, string perks)
    {
        BuildAscension();
        if (ascBanner == null) yield break;
        int tier = Mathf.Clamp(cleared / 2 + 1, 1, RankTitle.Length);
        ascBanner.text = $"<size=42%>✦ SANCTUM CONDUIT OVERCHARGED ✦</size>\n<size=170%>LEVEL UP: ASCENSION</size>\n" +
                         $"<size=80%>RANK {RankRoman[tier - 1]} — {RankTitle[tier - 1]}</size>\n<size=52%>{perks}</size>\n<size=40%>{title}</size>";
        Vector3 head = factory.HeadWorld;
        float floorY = factory.Room != null ? factory.Room.FloorY : 0f;
        // brief 81 (the founder: "the level up scene has to happen in front of the user not on top of the
        // player"): the relic and the light ride 1.7 m ahead of the gaze at EYE height — the web floats its
        // relic at the camera's target height; the VR port had hung it 2.25 m overhead, where nobody looks.
        // The pillars, rings and choir still encircle the giant (the web's centerpiece choreography), but
        // the centerpiece itself now faces the player.
        Vector3 gaze = factory.HeadForwardWorld;
        gaze.y = 0f;
        gaze = gaze.sqrMagnitude > 1e-6f ? gaze.normalized : Vector3.forward;
        Vector3 front = new Vector3(head.x + gaze.x * 1.7f, head.y - 0.08f, head.z + gaze.z * 1.7f);
        float nextSpark = -1f;
        float t0 = Time.unscaledTime;
        const float dur = ConvDur + SupernovaDur + RevelationDur; // 6.35 s
        int bellsRung = 0;
        bool detonated = false, bigBell = false, choirSwell = false;
        bool ringsOn = false, choirOn = false, pillarsOn = false;
        float burst = 0f;
        var choirY = new float[ChoirOrbs];
        var choirLife = new float[ChoirOrbs];
        var ringScale = new float[RingTint.Length];
        var ringAlpha = new float[RingTint.Length];
        // brief 79: the relic's accumulators (spun at the web's own rates; shard angles offset like the web)
        float coreRx = 0f, coreRy = 0f, g1x = 0f, g1y = 0f, g2y = 0f, g2z = 0f, g3x = 0f, g3z = 0f;
        var shardAngle = new float[Shards];
        for (int i = 0; i < Shards; i++) shardAngle[i] = i / (float)Shards * 2f * Mathf.PI;
        Debug.Log($"[GOLIATH nights] t={t0:F2}: THE ASCENSION — {title} (rank {RankRoman[tier - 1]} {RankTitle[tier - 1]})");
        // brief 77: the web's phase-1 bullet-time (state.timeDilation = 0.32 for the 0.65 s convergence) and the
        // 0.055 s hit-stop at the detonation — the two feel cues the banner alone was missing. A mid-ascension
        // headset-off pause keeps priority: restores never override GameManager's pause.
        float scaleWas = Time.timeScale;
        if (!GameManager.Paused) Time.timeScale = 0.32f;
        float hitStopUntil = -1f;
        // phase 1: the convergence — the organ swells while the pillars ramp in
        for (int i = 0; i < OrganPitch.Length; i++)
            if (factory.Voices != null) factory.Voices.Play(Sfx.Chime, head, 0.35f, OrganPitch[i]);
        while (Time.unscaledTime - t0 < dur)
        {
            float t = Time.unscaledTime - t0;
            float dt = Time.unscaledDeltaTime;
            // the detonation at the end of the convergence
            if (!detonated && t >= ConvDur)
            {
                detonated = true;
                if (!GameManager.Paused) Time.timeScale = 0f; // the web's hit-stop: the world freezes for 0.055 s
                hitStopUntil = t + 0.055f;
                burst = 1f;
                for (int k = 0; k < RingTint.Length; k++)
                {
                    ringScale[k] = 1f + k * 0.45f; // the web's sw.scale.setScalar(1 + idx * 0.45)
                    ringAlpha[k] = 1f;
                    ascRing[k].gameObject.SetActive(true);
                    ringsOn = true;
                }
                for (int i = 0; i < ChoirOrbs; i++)
                {
                    choirY[i] = floorY + 0.7f + i * 0.075f; // web: y = 1.4 + i*0.15, halved for room scale
                    choirLife[i] = 1f;
                    ascChoir[i].gameObject.SetActive(true);
                    choirOn = true;
                }
                ascBanner.gameObject.SetActive(true);
            }
            if (hitStopUntil > 0f && t >= hitStopUntil)
            {
                hitStopUntil = -1f;
                if (!GameManager.Paused) Time.timeScale = 1f; // the hit-stop ends: full speed for the revelation
            }
            // the bells: six notes on the web's own times, plus the 110 Hz bell at 520 ms and the choir swell
            while (bellsRung < BellPitch.Length && detonated && t >= ConvDur + BellTime[bellsRung])
            {
                if (factory.Voices != null) factory.Voices.Play(Sfx.Chime, head, 0.9f, BellPitch[bellsRung]);
                bellsRung++;
            }
            if (!bigBell && detonated && t >= ConvDur + 0.52f)
            {
                bigBell = true;
                if (factory.Voices != null) factory.Voices.Play(Sfx.Chime, head, 1f, 0.5f); // web: 110 Hz, 4.4 s, the loudest
            }
            if (!choirSwell && detonated && t >= ConvDur + 0.12f)
            {
                choirSwell = true;
                for (int i = 0; i < ChoirPitch.Length; i++)
                    if (factory.Voices != null) factory.Voices.Play(Sfx.Chime, head, 0.3f, ChoirPitch[i]); // web: the FM choir swell
            }
            // the banner on the CSS ascensionReveal keyframes: 0%->14% scale 0.84->1.03 fading in, hold to 82%
            // at scale 1.03->1.0, then 82%->100% scale 1.0->0.95 fading out, drifting down
            float bt = t - ConvDur;
            if (bt >= 0f && bt < BannerDur)
            {
                const float k14 = 0.14f * BannerDur; // 0.616 s
                const float k82 = 0.82f * BannerDur; // 3.608 s
                float sc, a;
                if (bt < k14) { float u = bt / k14; float ez = 1f - Mathf.Pow(1f - u, 3f); sc = Mathf.Lerp(0.84f, 1.03f, ez); a = u; }
                else if (bt < k82) { sc = Mathf.Lerp(1.03f, 1f, (bt - k14) / (k82 - k14)); a = 1f; }
                else { float u = (bt - k82) / (BannerDur - k82); sc = Mathf.Lerp(1f, 0.95f, u); a = 1f - u; }
                ascBanner.transform.localScale = Vector3.one * sc;
                ascBanner.transform.localPosition = new Vector3(0f, 0.05f - 0.06f * (bt / BannerDur), 0.95f);
                Color c = ascBanner.color; c.a = a; ascBanner.color = c;
            }
            else if (bt >= BannerDur && ascBanner.gameObject.activeSelf) ascBanner.gameObject.SetActive(false);
            // the burst decay (web: burstIntensity -= rawDt * 0.36)
            burst = Mathf.Max(0f, burst - dt * BurstDecay);
            // the pillars: ramp in through the convergence, ride the burst, fade out over the last 1.2 s
            float env = Mathf.Clamp01(Mathf.Min(t / ConvDur, (dur - t) / 1.2f));
            // Brief 79: the web's containment relic — shrink through the convergence (web: 1.0 - p*0.45), snap back
            // at the detonation; the core and gyro rings spin at the web's own rates (faster under the burst), the
            // group bobs (web: sin(elapsed*2.2)*0.18 + b*0.45, halved for the room) above the player.
            if (ascRelic != null)
            {
                if (!ascRelic.gameObject.activeSelf) ascRelic.gameObject.SetActive(true);
                float cp = Mathf.Clamp01(t / ConvDur);
                float relicScale = !detonated ? 1f - cp * 0.45f : 1f;
                ascRelic.localScale = Vector3.one * relicScale;
                ascRelic.position = front + Vector3.up * (Mathf.Sin(t * 2.2f) * 0.09f + burst * 0.22f); // brief 81: ahead at eye height, no longer overhead
                coreRy += dt * (1.2f + burst * 4.5f) * Mathf.Rad2Deg;
                coreRx += dt * 0.7f * Mathf.Rad2Deg;
                ascRelicCore.localRotation = Quaternion.Euler(coreRx, coreRy, 0f);
                g1x += dt * (1.1f + burst * 4.0f) * Mathf.Rad2Deg; g1y += dt * 0.6f * Mathf.Rad2Deg;
                g2y -= dt * (1.3f + burst * 4.2f) * Mathf.Rad2Deg; g2z += dt * 0.8f * Mathf.Rad2Deg;
                g3x -= dt * 0.9f * Mathf.Rad2Deg; g3z -= dt * (1.5f + burst * 4.5f) * Mathf.Rad2Deg;
                ascGyro[0].localRotation = Quaternion.Euler(g1x, g1y, 0f);
                ascGyro[1].localRotation = Quaternion.Euler(0f, g2y, g2z);
                ascGyro[2].localRotation = Quaternion.Euler(g3x, 0f, g3z);
                for (int i = 0; i < Shards; i++)
                {
                    shardAngle[i] += dt * (1.2f + burst * 2.5f);
                    float sa = shardAngle[i];
                    float yOff = i % 2 == 0 ? 0.12f : -0.12f;
                    ascShards[i].localPosition = new Vector3(Mathf.Cos(sa) * 0.83f, yOff + Mathf.Sin(t * 3.5f + sa) * 0.075f, Mathf.Sin(sa) * 0.83f);
                    ascShards[i].localRotation = Quaternion.Euler(0f, -sa * Mathf.Rad2Deg, 0f);
                }
                SetAlpha(ascRelicCoreMat, env);
                SetAlpha(ascGyroGoldMat, env);
                SetAlpha(ascGyroTealMat, env);
                SetAlpha(ascShardMat, env);
            }
            for (int i = 0; i < 2; i++)
            {
                if (env <= 0.01f && burst <= 0f) { if (ascPillar[i].gameObject.activeSelf) ascPillar[i].gameObject.SetActive(false); continue; }
                if (!ascPillar[i].gameObject.activeSelf) { ascPillar[i].gameObject.SetActive(true); pillarsOn = true; }
                float baseA = i == 0 ? 0.22f : 0.15f;  // the web's resting opacities, brightened (brief 81's glow ask)
                float burstA = i == 0 ? 0.72f : 0.50f; // the web's burst additions, brightened
                float grow = i == 0 ? 1.05f : 1.4f;    // the web's burst scales
                SetAlpha(ascPillarMats[i], (baseA + burst * burstA) * env);
                ascPillar[i].position = new Vector3(head.x, floorY + PillarHeight * 0.5f, head.z);
                float g = 1f + burst * grow;
                ascPillar[i].localScale = new Vector3(g, 1f, g);
            }
            // brief 81: the detonation's real light rides the burst at the relic (ahead, eye height);
            // and the glister — gold/teal sparks thrown off the relic while the burst is hot.
            if (ascLight != null)
            {
                bool on = detonated && burst > 0.02f;
                if (ascLight.gameObject.activeSelf != on) ascLight.gameObject.SetActive(on);
                if (on)
                {
                    ascLight.intensity = burst * 7f;
                    ascLight.transform.position = front + Vector3.up * 0.1f;
                }
            }
            if (detonated && burst > 0.22f && t >= nextSpark)
            {
                nextSpark = t + 0.055f;
                Motes m = trap != null ? trap.Motes : null;
                if (m != null)
                    for (int i = 0; i < 3; i++)
                    {
                        Vector3 dir = UnityEngine.Random.onUnitSphere;
                        m.Emit(front + dir * UnityEngine.Random.Range(0.05f, 0.35f),
                               dir * UnityEngine.Random.Range(0.25f, 0.7f) + Vector3.up * 0.2f,
                               i % 2 == 0 ? ChoirGold : ChoirTeal,
                               UnityEngine.Random.Range(0.005f, 0.012f), UnityEngine.Random.Range(0.5f, 1.1f), -0.05f, 1f);
                    }
            }
            // the ring shockwaves: expand at the web's 12.5 - idx*2 scale/s, fade at 0.58 opacity/s
            for (int k = 0; k < RingTint.Length; k++)
            {
                if (ringAlpha[k] <= 0.01f) { if (ascRing[k].gameObject.activeSelf) ascRing[k].gameObject.SetActive(false); continue; }
                ringScale[k] += dt * (12.5f - k * 2f);
                ringAlpha[k] = Mathf.Max(0f, ringAlpha[k] - dt * 0.58f);
                ascRing[k].position = new Vector3(head.x, floorY + 0.06f, head.z);
                ascRing[k].localScale = Vector3.one * ringScale[k];
                SetAlpha(ascMats[k], ringAlpha[k]);
            }
            // the double-helix choir: the web's update loop — spin 4.6 rad/s, radius +0.65 m/s, life -0.38/s
            for (int i = 0; i < ChoirOrbs; i++)
            {
                if (choirLife[i] <= 0f) { if (ascChoir[i].gameObject.activeSelf) ascChoir[i].gameObject.SetActive(false); continue; }
                choirAngle[i] += dt * 4.6f;
                choirRadius[i] += dt * 0.65f;
                choirY[i] += dt * choirClimb[i];
                choirLife[i] -= dt * 0.38f;
                Transform o = ascChoir[i];
                o.position = new Vector3(head.x + Mathf.Cos(choirAngle[i]) * choirRadius[i], choirY[i], head.z + Mathf.Sin(choirAngle[i]) * choirRadius[i]);
                SetAlpha(ascChoirMats[i], Mathf.Clamp01(choirLife[i]));
            }
            yield return null;
        }
        // brief 77: always hand the clock back on the way out — a skipped or interrupted ascension must never
        // leave the world at 0.32 (a mid-ascension pause already owns the scale; never override it here either)
        if (!GameManager.Paused) Time.timeScale = scaleWas;
        ascBanner.gameObject.SetActive(false);
        for (int i = 0; i < ascRing.Length; i++) ascRing[i].gameObject.SetActive(false);
        for (int i = 0; i < ascChoir.Length; i++) ascChoir[i].gameObject.SetActive(false);
        for (int i = 0; i < ascPillar.Length; i++) ascPillar[i].gameObject.SetActive(false);
        if (ascRelic != null && ascRelic.gameObject.activeSelf) ascRelic.gameObject.SetActive(false); // brief 79
        if (ascLight != null && ascLight.gameObject.activeSelf) ascLight.gameObject.SetActive(false); // brief 81: the light dies with the cue
        if (ringsOn || choirOn || pillarsOn)
            Debug.Log($"[GOLIATH nights] t={Time.unscaledTime:F2}: the ascension fades ({(pillarsOn ? "pillars" : "")}{(pillarsOn && ringsOn ? " + " : "")}{(ringsOn ? "rings" : "")}{((pillarsOn || ringsOn) && choirOn ? " + " : "")}{(choirOn ? "choir" : "")})");
    }
}
