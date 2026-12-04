using UnityEngine;

/// <summary>
/// Brief 27: each new system's main-thread cost per frame (Stopwatch ticks, summed by the system,
/// averaged per frame by FrameStats into the "[GOLIATH fps]" line as "cost voice x ms, trap y ms...").
/// </summary>
public static class FrameCost
{
    public const int Voice = 0, Trap = 1, Ward = 2, Grave = 3, Halloween = 4, Arrows = 5, Smug = 6, Scan = 7, Squeeze = 8, Ghosts = 9, Touch = 10;
    public static readonly string[] Names = { "voice", "trap", "ward", "grave", "halloween+bats", "arrows", "smug roast", "scan offer+audit", "squeeze", "ghost updates", "hand touch+palm" };
    public static readonly long[] Ticks = new long[11];
    public static readonly long[] Peak = new long[11];
    static readonly long[] frame = new long[11];
    static int frameNo = -1;

    public static void Add(int id, long ticks)
    {
        if (Time.frameCount != frameNo)
        {
            for (int i = 0; i < frame.Length; i++) frame[i] = 0;
            frameNo = Time.frameCount;
        }
        Ticks[id] += ticks;
        frame[id] += ticks;
        if (frame[id] > Peak[id]) Peak[id] = frame[id];
    }
}

/// <summary>
/// Brief 26, "high frame rate 90 Hz real": every logEveryS a "[GOLIATH fps]" logcat line with the
/// measured frame times over that stretch (from Time.unscaledDeltaTime: mean, worst, frames over the
/// 90 Hz budget + 10%), the runtime's own numbers where it has them (OVRPlugin perf metrics: app CPU
/// and GPU time, GPU utilisation, compositor dropped frames, the app frame rate) and the load (live
/// ghosts). Allocation-free per frame; the log line itself allocates once per logEveryS.
/// </summary>
[RequireComponent(typeof(GhostFactory))]
public class FrameStats : MonoBehaviour
{
    [SerializeField] float logEveryS = 5f;
    [SerializeField] float targetHz = 90f;

    GhostFactory factory;
    float since;
    int frames;
    float sumMs;
    float worstMs;
    int slow;
    int lastDropped = -1;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
    }

    /// <summary>The soak: `adb shell am start -n ... -e goliath_soak 8` plays wave 8 with endless lives.</summary>
    void Start()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
            {
                string v = intent.Call<string>("getStringExtra", "goliath_soak");
                string capture = intent.Call<string>("getStringExtra", "goliath_capture");
                if (capture == "crowd" || capture == "witch" || capture == "bats" || capture == "boss")
                    StartCoroutine(CaptureEncounter(capture));
                if (!string.IsNullOrEmpty(v) && int.TryParse(v, out int wave) && wave > 0)
                {
                    GameManager game = GetComponent<GameManager>();
                    if (game != null) game.Soak(wave);
                }
                // Brief 31: -e goliath_hold 60 (a synthetic hold soak), -e goliath_show 1 (habitat showcase in view)
                string hold = intent.Call<string>("getStringExtra", "goliath_hold");
                if (!string.IsNullOrEmpty(hold) && float.TryParse(hold, out float holdS) && holdS > 0f)
                {
                    GhostGrab grab = GetComponent<GhostGrab>();
                    if (grab != null) grab.SoakHold(holdS);
                }
                // Brief 35: -e goliath_smash 1 (the off-head slap/pat/clap soak), -e goliath_near 0.15 (the synthetic hold this close to the eye)
                string smash = intent.Call<string>("getStringExtra", "goliath_smash");
                if (!string.IsNullOrEmpty(smash))
                {
                    HandSmash hs = GetComponent<HandSmash>();
                    if (hs != null) hs.SoakSmash();
                }
                string sweep = intent.Call<string>("getStringExtra", "goliath_sweep");
                if (!string.IsNullOrEmpty(sweep) && int.TryParse(sweep, out int sweeps) && sweeps > 0)
                {
                    HandSmash hs = GetComponent<HandSmash>();
                    if (hs != null) hs.SoakSweep(sweeps); // brief 36: n palm sweeps through walking ghosts' visual bounds
                }
                // Brief 36: -e goliath_rec 40 records the app's own audio mix (the listener) to a WAV for 40 s
                string rec = intent.Call<string>("getStringExtra", "goliath_rec");
                if (!string.IsNullOrEmpty(rec) && float.TryParse(rec, out float recS) && recS > 0f) EarProbe.RecordFor(recS);
                string near = intent.Call<string>("getStringExtra", "goliath_near");
                if (!string.IsNullOrEmpty(near) && float.TryParse(near, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float nearM))
                    GhostGrab.SoakNearM = nearM;
                string show = intent.Call<string>("getStringExtra", "goliath_show");
                if (!string.IsNullOrEmpty(show)) StartCoroutine(Show());
                // Brief 27: -e goliath_horror 1 runs the off-head ward, trap and grave soaks in turn
                string horror = intent.Call<string>("getStringExtra", "goliath_horror");
                if (!string.IsNullOrEmpty(horror)) StartCoroutine(Horror());
                // Brief 34: -e goliath_b34 1: play starts (endless lives) and every new behaviour is placed in view
                string b34 = intent.Call<string>("getStringExtra", "goliath_b34");
                if (!string.IsNullOrEmpty(b34)) StartCoroutine(B34());
                // Brief 28: -e goliath_argue 1: a scripted utterance through the whole local-AI chain (VAD, whisper, LLM, piper)
                string argue = intent.Call<string>("getStringExtra", "goliath_argue");
                if (!string.IsNullOrEmpty(argue))
                {
                    GhostArgue ga = GetComponent<GhostArgue>();
                    if (ga != null) StartCoroutine(ga.Soak());
                }
                // Brief 58: -e goliath_vad 1: ten recorded phrases at the founder's -58.9 dBFS through the real VAD and whisper
                string vad = intent.Call<string>("getStringExtra", "goliath_vad");
                if (!string.IsNullOrEmpty(vad))
                {
                    GhostArgue ga = GetComponent<GhostArgue>();
                    if (ga != null) StartCoroutine(ga.SoakVad());
                }
                // Brief 40: -e goliath_b40 1: 20 synthetic reaches, the floor-clamp audit, the glass crawl, the pause, the peel
                string b40 = intent.Call<string>("getStringExtra", "goliath_b40");
                if (!string.IsNullOrEmpty(b40))
                {
                    GhostGrab gg = GetComponent<GhostGrab>();
                    if (gg != null) StartCoroutine(gg.Soak40());
                }
                // Brief 42: -e goliath_room depth: the Depth API room replaces the anchors (proves the no-scan path);
                // -e goliath_b42 6: once the room is up, wave 6 with endless lives, the strata census and the floor audit
                string roomSrc = intent.Call<string>("getStringExtra", "goliath_room");
                if (roomSrc == "depth")
                {
                    RoomScene.ForceDepth = true;
                    Debug.Log("[GOLIATH b42] the soak forces the depth room (anchors read and logged, not used)");
                }
                // Brief 48: -e goliath_b48 1: the batch soak (magnet 20, mosquito slaps 20, the bubble's full cycle, both
                // spells, every menu control 20/20, the ghost world and the hands), then the Director plays on for the soak
                // Brief 51: -e goliath_b51 1: the clarity soak (desync, approach census, objective, coaching once each, the ward
                // rack + both effects, the drawn black hole's full cycle, the SFX audit table); -e goliath_coach reset alone
                // forgets which coaching lines were shown.
                string b51 = intent.Call<string>("getStringExtra", "goliath_b51");
                if (!string.IsNullOrEmpty(b51)) StartCoroutine(B51());
                string coach = intent.Call<string>("getStringExtra", "goliath_coach");
                if (coach == "reset") GameManager.ResetCoaching();
                // Brief 55: -e goliath_b55 1: both backgrounds (SOAK SHOT lines for the metacam), the seated-travel drift,
                // the galaxy thrown ten ways, the wards thrown with momentum, then back to the real room
                string b55 = intent.Call<string>("getStringExtra", "goliath_b55");
                if (!string.IsNullOrEmpty(b55)) StartCoroutine(B55());
                // Brief 56: -e goliath_b56 1 (with -e goliath_intro reset: a first launch): the boot's opening in full, the
                // fade into the room, the prompt's lifecycle, the five coaching lines through their real triggers, then the
                // brief 55 sweep (both backgrounds, the drift, the galaxy ten ways, the wards thrown)
                string b56 = intent.Call<string>("getStringExtra", "goliath_b56");
                if (!string.IsNullOrEmpty(b56)) StartCoroutine(B56());
                // Brief 57: -e goliath_b57 1: the music bed in both modes, the flick 10/10, the bubble 20/20, the menu with its
                // VOLUME sliders 20/20, the Director's troop and telegraphs (the boot sting rings at launch: add -e goliath_rec 60)
                string b57 = intent.Call<string>("getStringExtra", "goliath_b57");
                if (!string.IsNullOrEmpty(b57)) StartCoroutine(B57());
                string b48 = intent.Call<string>("getStringExtra", "goliath_b48");
                if (!string.IsNullOrEmpty(b48)) StartCoroutine(B48());
                string b48w = intent.Call<string>("getStringExtra", "goliath_b48world");
                if (!string.IsNullOrEmpty(b48w)) { WorldMode wm = GetComponent<WorldMode>(); if (wm != null) StartCoroutine(wm.SoakWorld()); }
                string spells = intent.Call<string>("getStringExtra", "goliath_spells");
                if (!string.IsNullOrEmpty(spells)) { Spells sp = GetComponent<Spells>(); if (sp != null) StartCoroutine(sp.SoakSpells()); }
                string b42 = intent.Call<string>("getStringExtra", "goliath_b42");
                if (!string.IsNullOrEmpty(b42) && int.TryParse(b42, out int w42) && w42 > 0) StartCoroutine(B42(w42));
                // Brief 43: -e goliath_b43 1: 20 face-height reaches, the scruff hold (screenshots), the real mic from a played
                // recording, the RESTART pinch. The audio bisect: -e goliath_duck off (never pause the audio), -e goliath_master 1.0.
                string duck = intent.Call<string>("getStringExtra", "goliath_duck");
                if (duck == "off")
                {
                    GameManager.DuckOff = true;
                    Debug.Log("[GOLIATH audio] bisect: the pause duck is disabled (-e goliath_duck off)");
                }
                string master = intent.Call<string>("getStringExtra", "goliath_master");
                if (!string.IsNullOrEmpty(master) && float.TryParse(master, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float mk) && factory.Voices != null)
                {
                    factory.Voices.Master = mk;
                    Debug.Log($"[GOLIATH audio] bisect: the voices' master set to {factory.Voices.Master:F2} (-e goliath_master)");
                }
                string b43 = intent.Call<string>("getStringExtra", "goliath_b43");
                if (!string.IsNullOrEmpty(b43)) StartCoroutine(B43());
                // Brief 44: -e goliath_b44 1: a full encounter under the Director (tokens, stalk orbits, the 1 s cooldown, the
                // sectors, the four phases, the entry tears with SHOT lines), the menu pinches, the hand collision, the black hole
                string b44 = intent.Call<string>("getStringExtra", "goliath_b44");
                if (!string.IsNullOrEmpty(b44)) StartCoroutine(B44());
                // Brief 39: -e goliath_b39 1: the glove over a held ghost, a dent, 3 riders on a still palm, a handful thrown
                string b39 = intent.Call<string>("getStringExtra", "goliath_b39");
                if (!string.IsNullOrEmpty(b39))
                {
                    HandTouch touch = GetComponent<HandTouch>();
                    if (touch != null) touch.Soak39();
                }
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[GOLIATH fps] soak extra unreadable: " + e.Message);
        }
#endif
    }

    // Explicit recording launch only. Stages existing encounters; never supplies hand input or awards a kill.
    System.Collections.IEnumerator CaptureEncounter(string shot)
    {
        while (factory == null || factory.Fx == null || factory.Director == null || factory.HeadTransform == null
            || !PlayFrame.Valid || GameManager.Paused || StoryMode.Opening) yield return null;
        yield return new WaitForSeconds(2f);
        factory.SetTargetHeight(0.22f);
        GoliathSettings.SetCrowdIntensity(2f);
        var game = GetComponent<GameManager>();
        if (game == null) yield break;
        game.Soak(1);
        yield return null;
        CombatDirector.Hold = true;
        factory.Dismiss(null);
        yield return new WaitForSeconds(2f);
        var director = factory.Director;
        CombatDirector.Hold = false;
        if (shot == "boss")
        {
            var nights = GetComponent<NightsManager>();
            if (nights != null) nights.BeginRecordingBossCheckpoint();
        }
        else if (shot == "crowd") director.StartScene(CombatDirector.Scene.Swarm, "selected crowd encounter for recording");
        else
        {
            director.StartScene(CombatDirector.Scene.Breather, "isolated creature recording");
            CombatDirector.Hold = true;
            if (shot == "witch") GetComponent<WaveManager>().ShowRecordingWitch();
            else factory.Fx.ShowRecordingBats();
        }
        Debug.Log($"[GOLIATH capture] {shot}: existing gameplay, real tracked hands; ghost size 22 cm, crowd 2x");
    }

    System.Collections.IEnumerator Show()
    {
        yield return new WaitForSeconds(4f); // the room is read and the head is tracked
        WaveManager w = GetComponent<WaveManager>();
        if (w != null) w.Showcase();
    }

    /// <summary>Brief 42, the empty-floor soak: wait for the room (anchors or depth), play wave n with endless lives
    /// for soakS, the census every 10 s (GhostFactory), then the verdict line.</summary>
    System.Collections.IEnumerator B42(int wave)
    {
        RoomScene room = GetComponent<RoomScene>();
        float t0 = Time.realtimeSinceStartup;
        while (room != null && !room.Settled && Time.realtimeSinceStartup - t0 < 25f) yield return null;
        if (RoomScene.ForceDepth)
            while (room != null && !room.DepthMode && !room.DepthGaveUp && Time.realtimeSinceStartup - t0 < 40f) yield return null;
        Debug.Log($"[GOLIATH b42] SOAK start at t={Time.realtimeSinceStartup:F1} s: room {(room != null ? room.Source : "none")}, " +
                  $"walls {(room != null ? room.WallCount : 0)}, ceiling {(room != null && room.HasCeiling)}, tops {(room != null ? room.ObstacleCount : 0)}");
        GameManager game = GetComponent<GameManager>();
        if (game != null) game.Soak(wave);
        const float soakS = 150f;
        yield return new WaitForSeconds(soakS);
        factory.CensusNow("SOAK END");
        Debug.Log("[GOLIATH b42] SOAK done");
    }

    /// <summary>Brief 43, the off-head proof, in turn: the face reaches, the scruff hold, the real-mic loop, the RESTART pinch.</summary>
    System.Collections.IEnumerator B43()
    {
        EarProbe.Verbose = true;
        yield return new WaitForSecondsRealtime(5f); // the room is read and the head is tracked
        GameManager game = GetComponent<GameManager>();
        if (game != null) game.Soak(3);
        yield return new WaitForSecondsRealtime(8f);
        GhostGrab gg = GetComponent<GhostGrab>();
        GhostArgue ga = GetComponent<GhostArgue>();
        if (gg != null) yield return gg.Soak43Reaches();
        yield return new WaitForSecondsRealtime(1f);
        if (gg != null) yield return gg.Soak43Hold();
        yield return new WaitForSecondsRealtime(1f);
        if (ga != null) yield return ga.SoakMic();
        yield return new WaitForSecondsRealtime(1f);
        Debug.Log($"[GOLIATH b43] SOAK done: {GhostGrab.Misses} misses, {GhostGrab.LenientTakes} lenient takes");
        EarProbe.Verbose = false;
    }

    /// <summary>Brief 44, the off-head proof. The room settles, play starts (the Director's Tease), and a full encounter
    /// runs with nobody in the headset: the Tease's ghost is banished at 4 s, then one free ghost dies every 10 s so its
    /// replacement tears in (a SHOT line 1 s into each tear). Then the menu pinches, the hand's collision, the black hole,
    /// and the verdict lines.</summary>
    System.Collections.IEnumerator B44()
    {
        RoomScene room = GetComponent<RoomScene>();
        float w0 = Time.realtimeSinceStartup;
        while (room != null && !room.Settled && Time.realtimeSinceStartup - w0 < 25f) yield return null;
        yield return new WaitForSecondsRealtime(2f);
        GameManager game = GetComponent<GameManager>();
        CombatDirector dir = factory.Director;
        Debug.Log($"[GOLIATH b44] SOAK start at t={Time.realtimeSinceStartup:F1} s: room {(room != null ? room.Source : "none")}, " +
                  $"walls {(room != null ? room.WallCount : 0)}, ceiling {(room != null && room.HasCeiling)}, tops {(room != null ? room.ObstacleCount : 0)}");
        if (game != null) game.Soak(1);
        float t0 = Time.realtimeSinceStartup;
        var kill = new System.Collections.Generic.List<Ghost>(1);
        float[] at = { 4f, 14f, 24f, 34f, 44f, 54f };
        int k = 0;
        int tearShots = 0;
        while (Time.realtimeSinceStartup - t0 < 64f)
        {
            float t = Time.realtimeSinceStartup - t0;
            if (k < at.Length && t >= at[k])
            {
                k++;
                Ghost victim = null;
                foreach (Ghost g in factory.Live)
                    if (g.Alive && !g.Held && !g.Smug && !g.Trapped && !g.Entombed && (victim == null || (k == 1 && g.HasToken))) victim = g;
                if (victim != null && game != null)
                {
                    kill.Clear();
                    kill.Add(victim);
                    Debug.Log($"[GOLIATH b44] SOAK kill at {t:F0} s: {victim.name} ({victim.Where}) dies so a replacement tears in (phase {dir?.Now})");
                    game.InstantKills(kill, false);
                    StartCoroutine(TearShot(++tearShots));
                }
            }
            yield return null;
        }
        Debug.Log($"[GOLIATH b44] SOAK encounter done: {(dir != null ? dir.Summary() : "no director")}");
        GhostGear gear = GetComponent<GhostGear>();
        if (gear != null) yield return gear.Soak44();
        yield return new WaitForSecondsRealtime(1f);
        HandTouch touch = GetComponent<HandTouch>();
        Ghost target = null;
        foreach (Ghost g in factory.Live)
            if (g.Alive && !g.Held && !g.Trapped && !g.Entombed && !g.Latched && (g.Airborne || g.OnGround)) { target = g; break; }
        if (touch != null && target != null) yield return touch.Soak44Block(target);
        else Debug.Log("[GOLIATH b44] SOAK hand collision: no free ground or air ghost to push");
        yield return new WaitForSecondsRealtime(1f);
        Grave grave = GetComponent<Grave>();
        if (grave != null) yield return grave.Soak();
        yield return new WaitForSecondsRealtime(1f);
        int sum = dir != null ? dir.SectorTally[0] + dir.SectorTally[1] + dir.SectorTally[2] + dir.SectorTally[3] : 0;
        if (dir != null && sum > 0)
            Debug.Log($"[GOLIATH b44] SOAK sectors: {sum} spawns: front {dir.SectorTally[0]} ({dir.SectorTally[0] * 100 / sum}%), left {dir.SectorTally[1]}, " +
                      $"right {dir.SectorTally[2]} (flanks {(dir.SectorTally[1] + dir.SectorTally[2]) * 100 / sum}%), behind {dir.SectorTally[3]} (OFF)");
        Debug.Log($"[GOLIATH b44] SOAK population: max alive {(dir != null ? dir.MaxAliveSeen : -1)} (cap {(dir != null ? dir.Cap : -1)}) " +
                  $"{(dir != null && dir.MaxAliveSeen <= dir.Cap ? "PASSED" : "FAILED")}");
        Debug.Log($"[GOLIATH b44] SOAK air violations: {CombatDirector.AirViolations} {(CombatDirector.AirViolations == 0 ? "PASSED" : "FAILED (each one logged as [GOLIATH floor] AIR VIOLATION and corrected)")}");
        Debug.Log($"[GOLIATH b44] SOAK done: {(dir != null ? dir.Summary() : "")}");
    }

    /// <summary>Brief 48, the batch soak: every acceptance of the brief in one run, each step logging PASSED/FAILED,
    /// "SOAK SHOT x now" lines for the photos. Play goes on afterwards (the stability soak is the rest of the run).</summary>
    System.Collections.IEnumerator B48()
    {
        yield return new WaitForSecondsRealtime(8f);
        GameManager game = GetComponent<GameManager>();
        GhostFactory factory = GetComponent<GhostFactory>();
        RoomScene room = GetComponent<RoomScene>();
        WorldMode world = GetComponent<WorldMode>();
        if (game != null && !game.IsPlaying) game.Soak(1);
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 30f && Alive(factory) < 3) yield return new WaitForSecondsRealtime(0.5f);
        Debug.Log($"[GOLIATH b48] SOAK room: {(room != null ? $"RoomRead {room.RoomRead} ({room.RoomReadWhy}), source {room.Source}, {room.EdgeCount} edges, {room.WallCount} walls, {room.ObstacleCount} obstacles" : "none")}; {Alive(factory)} alive");
        if (Alive(factory) < 2 && world != null && !WorldMode.On)
        {
            Debug.Log("[GOLIATH b48] SOAK: too few ghosts in MR (no room read here): the ghost world carries the soak");
            world.SetOn(true, "soak: no room read in MR");
            t0 = Time.unscaledTime;
            while (Time.unscaledTime - t0 < 30f && Alive(factory) < 3) yield return new WaitForSecondsRealtime(0.5f);
        }
        Debug.Log("[GOLIATH b48] SOAK SHOT tears now: the front-arc entries");
        GoliathSettings.SoakIsolate = true; // the synthetic hands run alone (tracked hands in view stole the first run)
        GhostGrab grab = GetComponent<GhostGrab>();
        if (grab != null) yield return grab.Soak48Magnet();
        yield return new WaitForSecondsRealtime(1f);
        HandSmash hs = GetComponent<HandSmash>();
        if (hs != null)
        {
            HandSmash.SweepNoWait = true;
            yield return hs.SweepRoutine(20);
        }
        yield return new WaitForSecondsRealtime(1f);
        TrapCircle trap = GetComponent<TrapCircle>();
        if (trap != null) yield return trap.Soak();
        yield return new WaitForSecondsRealtime(1f);
        Spells spells = GetComponent<Spells>();
        if (spells != null) yield return spells.SoakSpells();
        yield return new WaitForSecondsRealtime(1f);
        GhostGear gear = GetComponent<GhostGear>();
        if (gear != null) yield return gear.SoakMenu();
        yield return new WaitForSecondsRealtime(1f);
        Grave grave = GetComponent<Grave>();
        Debug.Log("[GOLIATH b48] SOAK SHOT blackhole now: the swirl");
        if (grave != null) yield return grave.Soak();
        yield return new WaitForSecondsRealtime(1f);
        if (world != null) yield return world.SoakWorld();
        GoliathSettings.SoakIsolate = false;
        Debug.Log($"[GOLIATH b48] SOAK batch done: unfilled fair pinches {GhostGrab.Misses}, magnet takes {GhostGrab.MagnetTakes}, " +
                  $"mosquito slaps {HandSmash.SlapKills}, world {WorldMode.On}, hands {RealHands.Look}; the Director plays on");
    }

    /// <summary>Brief 51, the clarity soak. Every check logs PASSED or FAILED under "[GOLIATH b51]"; SHOT lines mark the photos.</summary>
    System.Collections.IEnumerator B51()
    {
        GameManager.ResetCoaching();
        yield return new WaitForSecondsRealtime(6f);
        GameManager game = GetComponent<GameManager>();
        GhostFactory f = GetComponent<GhostFactory>();
        RoomScene room = GetComponent<RoomScene>();
        WorldMode world = GetComponent<WorldMode>();
        GoliathSettings.SoakIsolate = true;
        if (game != null && !game.IsPlaying) game.Soak(1);
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 30f && Alive(f) < 4) yield return new WaitForSecondsRealtime(0.5f);
        if (Alive(f) < 3 && world != null && !WorldMode.On)
        {
            Debug.Log("[GOLIATH b51] SOAK: too few ghosts in MR (no room read here): the ghost world carries the soak");
            world.SetOn(true, "soak b51: no room read in MR");
            t0 = Time.unscaledTime;
            while (Time.unscaledTime - t0 < 30f && Alive(f) < 4) yield return new WaitForSecondsRealtime(0.5f);
        }
        Debug.Log($"[GOLIATH b51] SOAK start: {Alive(f)} alive; room {(room != null ? room.Source : "none")}; objective \"{(game != null ? game.Objective : "")}\"");

        // 1+2. the approach census and the desync, every 5 s for 40 s
        int insideBest = 0, freeAtBest = 0;
        for (int k = 0; k < 8; k++)
        {
            yield return new WaitForSecondsRealtime(5f);
            int free = 0, inside = 0, came = 0;
            var b = new System.Text.StringBuilder();
            var tempos = new System.Collections.Generic.List<float>();
            var phases = new System.Collections.Generic.List<float>();
            foreach (Ghost g in f.Live)
            {
                if (!g.Alive || g.Held || g.Flying || g.Entombed || g.Trapped || g.Burrowing) continue;
                free++;
                Vector3 d = g.Centre - f.HeadWorld;
                float flat = Mathf.Sqrt(d.x * d.x + d.z * d.z);
                if (flat <= f.ArmReachM) inside++;
                if (g.CameToYou) came++;
                tempos.Add(g.Tempo);
                phases.Add(g.GaitPhase);
                b.Append($" {g.name} {g.Stratum} {flat:F2} m (tempo {g.Tempo:F2}, gait {g.GaitPhase:F2});");
            }
            if (free > 0 && inside * freeAtBest >= insideBest * free) { insideBest = inside; freeAtBest = free; }
            Debug.Log($"[GOLIATH b51] approach census {k + 1}/8 at {5 * (k + 1)} s: {inside}/{free} free ghosts inside the {f.ArmReachM:F2} m arm reach, {came} came off their surface:{b}");
            if (k == 3)
            {
                float minDt = 9f, minDp = 9f;
                for (int i = 0; i < tempos.Count; i++)
                    for (int j = i + 1; j < tempos.Count; j++)
                    {
                        minDt = Mathf.Min(minDt, Mathf.Abs(tempos[i] - tempos[j]));
                        float dp = Mathf.Abs(phases[i] - phases[j]);
                        minDp = Mathf.Min(minDp, Mathf.Min(dp, 1f - dp));
                    }
                Debug.Log("[GOLIATH b51] SOAK SHOT desync now: the ghosts mid-move");
                Debug.Log(tempos.Count >= 2 && minDt > 0.005f
                    ? $"[GOLIATH b51] desync PASSED: {tempos.Count} ghosts, the closest two tempos differ by {minDt:F3}, the closest gait phases by {minDp:F2} (no shared beat)"
                    : $"[GOLIATH b51] desync FAILED: {tempos.Count} ghosts, min tempo gap {minDt:F3}");
            }
        }
        Debug.Log(freeAtBest > 0 && insideBest == freeAtBest
            ? $"[GOLIATH b51] approach PASSED: at best {insideBest}/{freeAtBest} free ghosts inside arm reach"
            : $"[GOLIATH b51] approach FAILED: at best {insideBest}/{freeAtBest} free ghosts inside arm reach");
        Debug.Log($"[GOLIATH b51] SOAK SHOT objective now: \"{(game != null ? game.Objective : "")}\" (coaching: \"{(game != null ? game.CoachNow : "")}\")");

        // 4. the ward rack and the two effects
        Wards wards = GetComponent<Wards>();
        if (wards != null) yield return wards.Soak();
        yield return new WaitForSecondsRealtime(1f);

        // 5. the drawn black hole
        Grave grave = GetComponent<Grave>();
        TrapCircle trap = GetComponent<TrapCircle>();
        if (grave != null) yield return grave.SoakDrawn(trap);

        // 3. the gear never moved by itself
        GhostGear gear = GetComponent<GhostGear>();
        if (gear != null) Debug.Log($"[GOLIATH b51] gear anchored {gear.Anchored} at {gear.CogAt.ToString("F2")} (it never moves by itself: no recall code left)");

        // 7. the coaching lines (each once) and 6. the SFX audit
        yield return new WaitForSecondsRealtime(20f);
        if (game != null) Debug.Log($"[GOLIATH b51] coaching: {game.CoachFired}/{GameManager.CoachLines.Length} lines shown once this session; objective \"{game.Objective}\", {game.Kills} kills");
        if (f.Voices != null) Debug.Log($"[GOLIATH sfx] audit: {f.Voices.AuditLine()} | kill thuds {(game != null ? game.Kills : 0)}");
        Debug.Log("[GOLIATH b51] SOAK done; the Director plays on");
    }

    /// <summary>Brief 55, the off-head proof: the real room's passthrough (a SOAK SHOT), the ghost world with ghosts in it
    /// (a SOAK SHOT), a scene-evolution drift marked as the Director marks one (SHOT mid-glide), the galaxy thrown ten
    /// ways, the garlic and the cross thrown three ways each, then the world off and passthrough back (a SOAK SHOT).</summary>
    System.Collections.IEnumerator B55()
    {
        yield return new WaitForSecondsRealtime(8f); // the room is read, the gear and the rack are placed
        WorldMode world = GetComponent<WorldMode>();
        GameManager game = GetComponent<GameManager>();
        Debug.Log($"[GOLIATH b55] SOAK start: {(world != null ? world.BackgroundState() : "no WorldMode")}");
        yield return new WaitForSecondsRealtime(0.5f);
        Debug.Log("[GOLIATH b55] SOAK SHOT mr now: the real room, passthrough up");
        yield return new WaitForSecondsRealtime(3f);
        if (world == null) { Debug.Log("[GOLIATH b55] SOAK FAILED: no WorldMode"); yield break; }
        world.Select(0, "soak b55: the ghost world");
        if (game != null && !game.IsPlaying) game.Soak(1);
        yield return new WaitForSecondsRealtime(9f); // the first ghosts tear in
        Debug.Log($"[GOLIATH b55] {world.BackgroundState()}; {Alive(factory)} ghosts alive");
        Debug.Log("[GOLIATH b55] SOAK SHOT world now: the cathedral behind and around the ghosts");
        yield return new WaitForSecondsRealtime(3f);
        GoliathSettings.SoakIsolate = true;
        // the drift, through the Director's own scene-end mark (a held ghost or a token would refuse it: logged)
        CombatDirector dir = factory.Director;
        int drifts0 = world.Drifts;
        // as at a real scene's end: the scene's ghosts are dead and the beat is quiet (no spawns), then the mark
        CombatDirector.Hold = true;
        var dead = new System.Collections.Generic.List<Ghost>();
        foreach (Ghost g in factory.Live) if (g != null && g.Alive && !g.Held) dead.Add(g);
        if (game != null && dead.Count > 0) game.InstantKills(dead, false);
        yield return new WaitForSecondsRealtime(1.5f);
        if (!world.Travel(1.5f, 5f, "soak b55: a scene-evolution drift"))
        {
            if (dir != null) foreach (Ghost g in factory.Live) if (g != null && g.Alive && dir.Holds(g)) dir.Return(g, "soak b55: the scene is over");
            yield return new WaitForSecondsRealtime(0.2f);
            world.Travel(1.5f, 5f, "soak b55: a scene-evolution drift (tokens returned)");
        }
        float t0 = Time.realtimeSinceStartup;
        while ((WorldMode.Travelling || world.Drifts == drifts0) && Time.realtimeSinceStartup - t0 < 8f) yield return null;
        CombatDirector.Hold = false;
        Debug.Log(world.Drifts > drifts0 ? "[GOLIATH b55] drift PASSED: slow, eased, settled (see the [GOLIATH travel] lines)" : "[GOLIATH b55] drift FAILED: it never ran");
        yield return new WaitForSecondsRealtime(1f);
        Spells spells = GetComponent<Spells>();
        if (spells != null) yield return spells.SoakGalaxy10();
        yield return new WaitForSecondsRealtime(1f);
        Wards wards = GetComponent<Wards>();
        if (wards != null) yield return wards.SoakThrows();
        GoliathSettings.SoakIsolate = false;
        yield return new WaitForSecondsRealtime(1f);
        world.SetOn(false, "soak b55: back to the real room");
        yield return new WaitForSecondsRealtime(2.5f);
        Debug.Log($"[GOLIATH b55] {world.BackgroundState()}");
        Debug.Log("[GOLIATH b55] SOAK SHOT mr-after now: the real room again, passthrough back");
        yield return new WaitForSecondsRealtime(2f);
        Debug.Log("[GOLIATH b55] SOAK done; play goes on");
    }

    /// <summary>Brief 56, the beginning, off-head: the opening plays (its SOAK SHOT lines), fades into the room, the prompt
    /// appears; the lure comes into reach (coaching line 1), the first grab is a synthetic hold 30 cm from the eye (the
    /// prompt dies, line 5), a circle is drawn on the floor (line 3), then the brief 55 sweep (the galaxy's palm: line 2;
    /// the rack in view: line 4). The verdict is the census: each line shown exactly once.</summary>
    System.Collections.IEnumerator B56()
    {
        GameManager game = GetComponent<GameManager>();
        WorldMode world = GetComponent<WorldMode>();
        yield return null;
        float t0 = Time.realtimeSinceStartup;
        Debug.Log($"[GOLIATH b56] SOAK start: boot intro {StoryMode.BootIntro}, opening {StoryMode.Opening}");
        while (StoryMode.Opening && Time.realtimeSinceStartup - t0 < 150f) yield return null;
        Debug.Log($"[GOLIATH b56] the opening is over at t={Time.unscaledTime:F2} ({Time.realtimeSinceStartup - t0:F1} s after the soak began); " +
                  $"{(world != null ? world.BackgroundState() : "no WorldMode")}");
        yield return new WaitForSecondsRealtime(1.5f);
        Debug.Log("[GOLIATH b56] SOAK SHOT room now: the real room after the opening, \"Grab one.\" up");
        // line 1: the lure comes into arm's reach
        float t1 = Time.realtimeSinceStartup;
        while (game != null && game.CoachFired < 1 && Time.realtimeSinceStartup - t1 < 40f) yield return null;
        yield return new WaitForSecondsRealtime(0.5f);
        Debug.Log($"[GOLIATH b56] SOAK SHOT coach-grab now: \"{(game != null ? game.CoachNow : "")}\" ({Time.realtimeSinceStartup - t1:F1} s for a ghost to reach arm's length)");
        yield return new WaitForSecondsRealtime(5f);
        // the first grab: a synthetic hold 30 cm from the eye (the prompt dies; line 5 comes due)
        GhostGrab gg = GetComponent<GhostGrab>();
        if (gg != null)
        {
            GhostGrab.SoakNearM = 0.3f;
            GhostGrab.SoakHoldOnly = true;
            gg.SoakHold(8f); // it takes the ghost 6 s from now
            yield return new WaitForSecondsRealtime(8.5f);
            Debug.Log($"[GOLIATH b56] SOAK SHOT held now: the first grab, held 30 cm from the eye; coaching \"{(game != null ? game.CoachNow : "")}\"");
            yield return new WaitForSecondsRealtime(7f);
            GhostGrab.SoakNearM = 0f;
            GhostGrab.SoakHoldOnly = false;
        }
        // line 3: a circle drawn on the floor opens a black hole
        Grave grave = GetComponent<Grave>();
        TrapCircle tc = GetComponent<TrapCircle>();
        if (grave != null && tc != null) yield return grave.SoakDrawn(tc);
        yield return new WaitForSecondsRealtime(6f);
        // the brief 55 sweep: both backgrounds, the drift, the galaxy thrown ten ways (line 2), the wards thrown
        yield return B55();
        yield return new WaitForSecondsRealtime(8f);
        if (game != null)
        {
            Debug.Log($"[GOLIATH b56] coaching census: {game.CoachCensus()}");
            Debug.Log($"[GOLIATH b56] coaching {(game.CoachFired == GameManager.CoachLines.Length ? "PASSED" : "INCOMPLETE")}: {game.CoachFired}/{GameManager.CoachLines.Length} lines fired, each at most once; objective \"{game.Objective}\"");
        }
        if (factory.Voices != null) Debug.Log($"[GOLIATH sfx] audit: {factory.Voices.AuditLine()}");
        Debug.Log("[GOLIATH b56] SOAK done; play goes on");
    }

    /// <summary>Brief 57, the freeze pass, off-head.</summary>
    System.Collections.IEnumerator B57()
    {
        GameManager game = GetComponent<GameManager>();
        WorldMode world = GetComponent<WorldMode>();
        CombatDirector dir = factory.Director;
        yield return null;
        float t0 = Time.realtimeSinceStartup;
        while (StoryMode.Opening && Time.realtimeSinceStartup - t0 < 150f) yield return null;
        RoomScene room = GetComponent<RoomScene>();
        while (room != null && !room.Settled && Time.realtimeSinceStartup - t0 < 25f) yield return null;
        yield return new WaitForSecondsRealtime(3f);
        Debug.Log($"[GOLIATH b57] SOAK start t={Time.unscaledTime:F2}: mode {(WorldMode.On ? "WORLD" : "MR")} (setting {(GoliathSettings.ModeWorld ? "WORLD" : "MR")}), " +
                  $"volumes {GoliathAudio.Master:F2}/{GoliathAudio.Music:F2}/{GoliathAudio.Voices:F2}");
        if (game != null && !game.IsPlaying) game.Soak(1);
        // 1: the music bed in both modes (the soak switches explicitly; it restores the mode it found)
        bool world0 = WorldMode.On;
        Debug.Log($"[GOLIATH b57] SOAK SHOT music-{(world0 ? "cathedral" : "room")} now: the bed in {(world0 ? "the ghost world" : "the room")}");
        yield return new WaitForSecondsRealtime(8f);
        if (world != null)
        {
            if (world0) world.SetOn(false, "soak b57: the room's music bed");
            else world.Select(0, "soak b57: the cathedral's music bed");
            yield return new WaitForSecondsRealtime(8f);
            Debug.Log($"[GOLIATH b57] SOAK SHOT music-{(!world0 ? "cathedral" : "room")} now: the bed after the switch");
            yield return new WaitForSecondsRealtime(4f);
            if (world0) world.Select(0, "soak b57: back to the ghost world");
            else world.SetOn(false, "soak b57: back to the room");
            yield return new WaitForSecondsRealtime(3f);
        }
        // 2: the flick, 10 times
        HandTouch touch = GetComponent<HandTouch>();
        if (touch != null) yield return touch.SoakFlick(10);
        yield return new WaitForSecondsRealtime(2f);
        // 3: the bubble, 20 circles (and 20 fast jabs that must not draw)
        TrapCircle tc = GetComponent<TrapCircle>();
        if (tc != null) yield return tc.SoakCircles(20);
        yield return new WaitForSecondsRealtime(2f);
        // 4: the menu: every control 20/20, the three VOLUME sliders included (the SHOT is b48-menu.png)
        GhostGear gear = GetComponent<GhostGear>();
        if (gear != null) yield return gear.SoakMenu();
        yield return new WaitForSecondsRealtime(2f);
        // 5: the Director: a troop must march (the founder's session had none); the telegraph precedes it
        if (dir != null)
        {
            int before = dir.TroopsMarched;
            float w0 = Time.realtimeSinceStartup;
            while (dir.TroopsMarched == before && Time.realtimeSinceStartup - w0 < 60f) yield return null;
            if (dir.TroopsMarched == before)
            {
                Debug.Log("[GOLIATH b57] no troop in 60 s of the Director's own picks: forcing one to prove the column fits this room");
                dir.StartScene(CombatDirector.Scene.Troop, "soak b57: the troop must fit");
            }
            yield return new WaitForSecondsRealtime(CombatDirector.TelegraphS + 6f);
            int marching = dir.Column != null ? dir.Column.Alive : 0;
            Debug.Log($"[GOLIATH b57] SOAK SHOT troop now: {marching} troopers alive in the column, objective \"{game?.Objective}\"");
            Debug.Log($"[GOLIATH b57] troop {(dir.TroopsMarched > before && marching > 0 ? "PASSED" : "FAILED")}: {dir.TroopsMarched} troop scene(s) this session, " +
                      $"{marching} marching now; remaining {game?.Remaining()}");
        }
        if (factory.Voices != null) Debug.Log($"[GOLIATH sfx] audit: {factory.Voices.AuditLine()}");
        Debug.Log($"[GOLIATH b57] SOAK done t={Time.unscaledTime:F2}; play goes on");
    }

    static int Alive(GhostFactory f)
    {
        if (f == null) return 0;
        int n = 0;
        foreach (Ghost g in f.Live) if (g.Alive) n++;
        return n;
    }

    System.Collections.IEnumerator TearShot(int n)
    {
        yield return new WaitForSecondsRealtime(0.7f + 1.0f); // the respawn gap, then a second into the 1.5 s tear
        Debug.Log($"[GOLIATH b44] SOAK SHOT tear{n} now: a replacement mid-tear");
    }

    System.Collections.IEnumerator B34()
    {
        yield return new WaitForSeconds(5f); // the room is read and the head is tracked
        GameManager game = GetComponent<GameManager>();
        if (game != null) game.Soak(1);
        yield return new WaitForSeconds(1f);
        WaveManager w = GetComponent<WaveManager>();
        if (w != null) yield return w.Showcase34(GetComponent<GhostGrab>());
    }

    /// <summary>Brief 27, off-head: the ward pushes, the trap seals, rises and pops, the grave swallows and
    /// closes. Each system's soak drives its real code path with a synthetic hand and logs PASSED/FAILED.</summary>
    System.Collections.IEnumerator Horror()
    {
        yield return new WaitForSeconds(9f); // the room, the head, a wave alive, the voice bank built
        Wards wards = GetComponent<Wards>();
        if (wards != null) yield return wards.Soak();
        yield return new WaitForSeconds(2f);
        TrapCircle trap = GetComponent<TrapCircle>();
        if (trap != null) yield return trap.Soak();
        yield return new WaitForSeconds(2f);
        Grave grave = GetComponent<Grave>();
        if (grave != null) yield return grave.Soak();
        Debug.Log("[GOLIATH fps] horror soak done");
    }

    void Update()
    {
        float ms = Time.unscaledDeltaTime * 1000f;
        frames++;
        sumMs += ms;
        if (ms > worstMs) worstMs = ms;
        if (ms > 1100f / targetHz) slow++;
        since += Time.unscaledDeltaTime;
        if (since < logEveryS) return;
        Log();
        since = 0f;
        frames = 0;
        sumMs = 0f;
        worstMs = 0f;
        slow = 0;
    }

    void Log()
    {
        float mean = frames > 0 ? sumMs / frames : 0f;
        string ovr = "";
#if UNITY_ANDROID && !UNITY_EDITOR
        float? cpu = OVRPlugin.GetPerfMetricsFloat(OVRPlugin.PerfMetrics.App_CpuTime_Float);
        float? gpu = OVRPlugin.GetPerfMetricsFloat(OVRPlugin.PerfMetrics.App_GpuTime_Float);
        float? util = OVRPlugin.GetPerfMetricsFloat(OVRPlugin.PerfMetrics.System_GpuUtilPercentage_Float);
        int? dropped = OVRPlugin.GetPerfMetricsInt(OVRPlugin.PerfMetrics.Compositor_DroppedFrameCount_Int);
        int droppedNow = dropped.HasValue && lastDropped >= 0 ? dropped.Value - lastDropped : -1;
        if (dropped.HasValue) lastDropped = dropped.Value;
        float appHz = OVRPlugin.GetAppFramerate();
        float displayHz = OVRManager.display != null ? OVRManager.display.displayFrequency : 0f;
        ovr = $", ovr app cpu {Ms(cpu)} gpu {Ms(gpu)} gpu util {(util.HasValue ? util.Value.ToString("F0") + "%" : "n/a")}, " +
              $"compositor dropped {(droppedNow >= 0 ? droppedNow.ToString() : "n/a")}, app {appHz:F1} fps, display {displayHz:F0} Hz, " +
              $"eye scale {UnityEngine.XR.XRSettings.eyeTextureResolutionScale:F2} " +
              $"({UnityEngine.XR.XRSettings.eyeTextureWidth}x{UnityEngine.XR.XRSettings.eyeTextureHeight})";
#endif
        var cost = new System.Text.StringBuilder(96);
        double tickMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        for (int i = 0; i < FrameCost.Ticks.Length; i++)
        {
            cost.Append(i == 0 ? "" : ", ").Append(FrameCost.Names[i]).Append(' ')
                .Append((FrameCost.Ticks[i] * tickMs / Mathf.Max(frames, 1)).ToString("F3")).Append(" ms (peak ")
                .Append((FrameCost.Peak[i] * tickMs).ToString("F2")).Append(')');
            FrameCost.Ticks[i] = 0;
            FrameCost.Peak[i] = 0;
        }
        Debug.Log($"[GOLIATH fps] {frames / Mathf.Max(since, 1e-3f):F1} fps over {since:F1} s: mean {mean:F2} ms, worst {worstMs:F2} ms, " +
                  $"{slow}/{frames} over {1100f / targetHz:F1} ms, live {factory.Live.Count}, cost {cost}{ovr}");
    }

    /// <summary>OVR reports seconds on some runtimes and ms on others; show ms either way.</summary>
    static string Ms(float? v)
    {
        if (!v.HasValue) return "n/a";
        float x = v.Value;
        if (x > 0f && x < 1f) x *= 1000f;
        return x.ToString("F2") + " ms";
    }
}
