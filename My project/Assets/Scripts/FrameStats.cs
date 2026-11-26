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
