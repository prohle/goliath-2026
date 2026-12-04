using System;
using UnityEngine;

/// <summary>
/// Endless waves, a port of web waves.ts WaveDirector: wave n = 6 + 2n ghosts, spawned evenly over
/// n seconds, 4% faster per wave, a 2 s pause once a wave is cleared.
/// Who spawns: the bestiary in order. A cursor walks ids 1..100 and wraps, carried across waves, so
/// wave 1 is about creatures 1-8, wave 2 the next 10, and by wave 8 or 9 every one of the 100 has come
/// (6+2n summed: 8+10+...+20 = 98, less the crawler rolls). The crawler.glb keeps its own 12% roll
/// and does not use up a bestiary slot. Every random draw comes from mulberry32(wave), the web build's
/// seed rule (web combat.ts waveVariants), so a wave is always the same wave.
/// Spawn point: RoomScene.TryPickSpawn, an edge of the real room (floor-wall seam, wall corner,
/// furniture foot or top), 70% within 2 m of the player. No scene model: a floor ring around the head,
/// 70% at 1-2 m and 30% at 2-3 m. Note: the room pick draws from the wave's generator too, so a wave
/// repeats exactly only in the same room.
/// Brief 26: individuals from everywhere. Consecutive spawns never come off the same room edge, and of
/// spreadCandidates draws the one farthest from the previous spawn wins (the ring: the farthest angle),
/// so the horde arrives from all corners, never as a column. riserShare of spawns climb out of an open
/// floor point instead (GhostFactory.TryPickFloor, a vertex-colour creature only). Before the first
/// game, Lure puts lureCount ghosts on the board (they walk up and stand, watching; they never attack)
/// so there is something to grab: the first grab starts the game and Begin adopts them into wave 1.
/// Brief 30: the lures appear where the head looks (lureMinM-lureMaxM ahead, fanned), stop at
/// GhostFactory.LureStandM and wave; every spawn logs its source, position and the floor it stands on.
/// Brief 31: the whole room is the habitat. Per theme (the bestiary's strata): crawlers spawn ON walls
/// (eye level when the player looks sideways) or the ceiling (upside down); The Hanged hang from the
/// ceiling on a rope at head height; The Starved also scale walls; The Anatomised perch on furniture
/// tops like specimens; The Buried Alive rise from the floor; The Drowned stay on the floor; the rest
/// land on a furniture top topShare of the time. One lure of three stands on a top in view.
/// </summary>
[RequireComponent(typeof(GhostFactory))]
public class WaveManager : MonoBehaviour
{
    [Header("Waves (web waves.ts)")]
    [Tooltip("web waveSize: 6 + 2n")]
    [SerializeField] int waveBase = 6;
    [SerializeField] int wavePerN = 2;
    [Tooltip("web waveSpeedMul: 1.04^(n-1)")]
    [SerializeField] float speedGrowth = 1.04f;
    [Tooltip("web spawnTimes: the wave is spread over n * this many seconds")]
    [SerializeField] float spawnSecondsPerWave = 1f;
    [SerializeField] float wavePauseMs = 2000f; // web: waves.ts WAVE_PAUSE_MS

    [Header("Spawn (brief 19: from the real room)")]
    [Tooltip("Share of spawns from an edge within nearM of the player; the rest from anywhere.")]
    [SerializeField] float nearShare = 0.7f;
    [SerializeField] float nearM = 2f;
    [Tooltip("Never spawn closer than this to the player (horizontal metres). Brief 26: 0.5 (twice the 11 cm reach).")]
    [SerializeField] float minSpawnM = 0.5f;
    [Tooltip("Fallback ring (no scene model): near spawns at 0.8-nearM, the rest out to ringMaxM, on the floor. Brief 26: 0.8-2.4 (was 1-3 for 45 cm).")]
    [SerializeField] float ringMinM = 0.8f;
    [SerializeField] float ringMaxM = 2.4f;

    [Header("Individuals (brief 26)")]
    [Tooltip("Spawn points drawn per spawn; the one farthest from the previous spawn wins.")]
    [SerializeField] int spreadCandidates = 4;
    [Tooltip("Share of spawns that rise out of the floor instead of an edge.")]
    [SerializeField] float riserShare = 0.15f;
    [SerializeField] float riserMinM = 0.7f;
    [SerializeField] float riserMaxM = 2.0f;
    [Tooltip("Before the first game: this many ghosts come to stand and watch, so there is one to grab.")]
    [SerializeField] int lureCount = 3;
    [Tooltip("Brief 34: boot-to-play under 5 s: the first lure comes this soon after the scene is up (was 2 s).")]
    [SerializeField] float lureDelayS = 0.25f;
    [SerializeField] float lureEveryS = 0.4f;
    [Tooltip("Brief 30: lures appear where the player is looking, this far ahead (horizontal metres) on the floor.")]
    [SerializeField] float lureMinM = 0.7f;
    [SerializeField] float lureMaxM = 1.2f;
    [Tooltip("Brief 30: the lures fan out across the gaze, this many degrees apart.")]
    [SerializeField] float lureFanDeg = 20f;
    [Tooltip("Ring fallback only: crawlers come from this arc in front of where the head looks.")]
    [SerializeField] float crawlerFrontArcDeg = 60f;

    [Header("Habitats (brief 31: floor, furniture, walls, ceiling)")]
    [Tooltip("Share of ordinary spawns (and one lure in three) that land ON a furniture top.")]
    [SerializeField] float topShare = 0.3f;
    [SerializeField] float anatomisedTopShare = 0.8f;
    [SerializeField] float buriedRiserShare = 0.7f;
    [Tooltip("Crawlers: this share on a wall, then ceilingShare on the ceiling; the rest from the floor edges.")]
    [SerializeField] float crawlerWallShare = 0.45f;
    [SerializeField] float crawlerCeilingShare = 0.3f;
    [SerializeField] float starvedWallShare = 0.35f;
    [SerializeField] float hangedHangShare = 0.7f;
    [Tooltip("Wall walkers stay at their height this long (s, plus up to as much again) before coming down.")]
    [SerializeField] float wallLingerS = 6f;
    [SerializeField] float ceilingLingerS = 10f;
    [SerializeField] float hangMaxS = 14f;

    [Header("Felt difficulty (brief 35: 4% a wave was invisible)")]
    [Tooltip("March speed multipliers for waves 1 and 2 (gentle); from wave 3 each wave adds speedStep, capped.")]
    [SerializeField] float wave1Speed = 0.8f;
    [SerializeField] float wave2Speed = 0.9f;
    [SerializeField] float speedStep = 0.1f;
    [SerializeField] float speedCap = 2f;
    [Tooltip("Climbers (walls, ceiling, ropes) and furniture leapers: x this in waves 1-2, then +climbStep a wave from wave 3, capped.")]
    [SerializeField] float earlyClimbK = 0.5f;
    [SerializeField] float climbStep = 0.2f;
    [SerializeField] float climbCap = 2f;
    [Tooltip("Brief 35: at least this share of spawns rise out of the floor (or a crack) in waves 1-3, so the founder sees it early.")]
    [SerializeField] float earlyRiserShare = 0.32f;
    [SerializeField] int earlyRiserWaves = 3;
    [Tooltip("Of the risers, this share pull themselves out of a crack in a floor-wall seam when the room has walls.")]
    [SerializeField] float crackShare = 0.4f;

    [Header("Brief 34: the far approach, wall emergence, flyers")]
    [Tooltip("Share of spawns that appear at room depth inside the gaze cone and walk the whole room to you.")]
    [SerializeField] float farShare = 0.62f;
    [SerializeField] float farConeDeg = 75f;
    [SerializeField] float farMinM = 1.4f;
    [SerializeField] float farMaxM = 5.5f;
    [Tooltip("Share of spawns that phase out of a wall at any height (when the room has walls).")]
    [SerializeField] float wallShare = 0.12f;
    [Header("Brief 29: the smug rule; brief 32: the witch, the coven, the pumpkins")]
    [SerializeField] float smugShare = 0.33f;
    [SerializeField] float pumpkinShare = 0.05f;
    [SerializeField] float pumpkinClusterShare = 0.35f;
    [Tooltip("Share of furniture-top spawns that perch there (sit and watch) for 8-14 s.")]
    [SerializeField] float perchShare = 0.35f;

    GhostFactory factory;
    RoomScene room;
    GameManager game;
    int nextWitchWave = 2;
    float witchDue = -1f, covenDue = -1f;
    float standoffDue = -1f; // brief 40: the floor stand-off log, 10 s into each wave
    bool covenDone;
    readonly System.Collections.Generic.List<float> spawnDist = new System.Collections.Generic.List<float>();
    int smugSpawned;
    bool loggedSource;
    bool lastFromRoom;
    Mulberry32 rnd = new Mulberry32(1);
    int cursor; // next bestiary index, 0-based
    /// <summary>Brief 64 (Ten Nights): while set, every bestiary pick comes from this theme's block of ten (the night's horde).</summary>
    public string ThemeLock;
    int size;
    int spawned;
    int alive;
    float clock;
    float pause;
    Vector3 lastSpawn;
    bool hasLast;
    int lastEdge = -1;
    float lastAngle;
    int lureLeft;
    float lureClock;
    readonly Mulberry32 lureRnd = new Mulberry32(1000);
    int risers;
    readonly System.Collections.Generic.Dictionary<string, int> mix = new System.Collections.Generic.Dictionary<string, int>();

    /// <summary>Brief 35: the wave's march speed multiplier (gentle, gentle, then a step a wave).</summary>
    public float SpeedFor(int w) => w <= 1 ? wave1Speed : w == 2 ? wave2Speed : Mathf.Min(1f + speedStep * (w - 2), speedCap);
    /// <summary>Brief 35: the wave's multiplier on climbers and furniture perches.</summary>
    public float ClimbFor(int w) => w <= 2 ? earlyClimbK : Mathf.Min(1f + climbStep * (w - 3), climbCap);
    float RiserFor(int w) => w <= earlyRiserWaves ? Mathf.Max(riserShare, earlyRiserShare) : Mathf.Max(riserShare, 0.2f);

    // Brief 39, the founder: "i also still only see them if i look down". The room was read (17 anchors, 6 walls,
    // a ceiling) but the shares put nearly everyone on the floor. Every wave now opens with one ghost in each
    // direction the founder looks: up (on the ceiling, near overhead), left and right (on or out of a wall on
    // that side of the gaze), ahead (the far approach). Then the shares as before.
    static readonly string[] Directions = { "up", "left", "right", "ahead" };
    readonly System.Collections.Generic.List<string> dirQuota = new System.Collections.Generic.List<string>();
    readonly int[] dirDone = new int[4];
    int dirMiss;

    void Count(string kind)
    {
        mix.TryGetValue(kind, out int n);
        mix[kind] = n + 1;
    }

    /// <summary>Brief 42: the room is up (anchors or depth) or both reads failed, or 20 s passed since launch.</summary>
    bool RoomSettled => room == null || room.Settled || Time.realtimeSinceStartup > 20f;
    /// <summary>Brief 42: no room at all (no anchors and no depth): the only case a spawn may touch the floor.
    /// Brief 44 (feet on ground): also a room read with no usable plane (no wall, ceiling or top): the floor beats the void.</summary>
    // Brief 48 (the founder: "the ghosts are still coming from the floor"): the floor is never a spawn layer, not even in
    // a room with no walls or furniture read; the Director pauses spawning without a room read instead.
    bool FloorAllowed => false;
    /// <summary>Brief 44: the room is read (anchors or depth), both reads failed, or 20 s passed since launch.</summary>
    public bool RoomIsSettled => RoomSettled;

    CombatDirector director;
    int waveN;
    /// <summary>The HUD's wave: brief 44, the Director's encounter number.</summary>
    public int Wave => director != null ? Mathf.Max(director.Encounter, 1) : waveN;
    public bool Running { get; private set; }
    /// <summary>Ghosts of the current wave still alive or unspawned.</summary>
    public int Remaining => size - spawned + alive;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        room = GetComponent<RoomScene>();
        game = GetComponent<GameManager>();
        director = GetComponent<CombatDirector>();
    }

    /// <summary>Brief 29: a smug split: the pair replaces the one in the wave's count.</summary>
    public void Adopt(int n)
    {
        alive += n;
    }

    /// <summary>Start wave 1. adopt: ghosts already on the board (the lure, or the one in the hand on a
    /// restart) that count as wave 1's first spawns.</summary>
    public void Begin(int adopt = 0)
    {
        waveN = 0;
        pause = 0f;
        lureLeft = 0;
        Running = true;
        nextWitchWave = 2;
        covenDone = false;
        NextWave();
        spawned = Mathf.Min(adopt, size);
        alive = adopt;
    }

    /// <summary>Brief 26, the perf soak (FrameStats): start straight at wave n.</summary>
    public void BeginAt(int n)
    {
        Begin();
        waveN = Mathf.Max(n, 1) - 1;
        NextWave();
    }

    /// <summary>Brief 26: before the first game, lureCount ghosts walk up and stand there.</summary>
    public void Lure()
    {
        lureLeft = lureCount;
        lureClock = -lureDelayS;
    }

    public void Stop()
    {
        Running = false;
    }

    /// <summary>Call when ghosts of the current wave die (killed or reached the player).</summary>
    public void Killed(int n = 1)
    {
        alive -= n;
    }

    void NextWave()
    {
        if (director == null) director = GetComponent<CombatDirector>();
        if (director != null) return; // brief 44: the Director's encounters are the waves
        string last = "";
        foreach (var kv in mix) last += $"{(last.Length > 0 ? ", " : "")}{kv.Key} {kv.Value}";
        if (Wave > 0) Debug.Log($"[GOLIATH wave] wave {Wave} actual mix: {(last.Length > 0 ? last : "nothing spawned")}, {smugSpawned} smug");
        if (Wave > 0 && spawnDist.Count > 0)
        {
            spawnDist.Sort();
            int near = 0, mid = 0, far = 0;
            foreach (float d in spawnDist) { if (d < 1.5f) near++; else if (d < 2.5f) mid++; else far++; }
            Debug.Log($"[GOLIATH wave] wave {Wave} spawn distance from the eye: min {spawnDist[0]:F1} m, median {spawnDist[spawnDist.Count / 2]:F1} m, " +
                      $"max {spawnDist[spawnDist.Count - 1]:F1} m; under 1.5 m {near}, 1.5-2.5 m {mid}, over 2.5 m {far}");
        }
        spawnDist.Clear();
        smugSpawned = 0;
        mix.Clear();
        waveN++;
        size = waveBase + wavePerN * Wave;
        spawned = 0;
        clock = 0f;
        rnd = new Mulberry32((uint)Wave);
        DirectionsFor(Wave);
        bool walls = room != null && room.Ready && room.WallCount > 0;
        Debug.Log($"[GOLIATH wave] wave {Wave} starts: {size} ghosts over {Wave * spawnSecondsPerWave:F0} s, march x{SpeedFor(Wave):F2}, " +
                  $"climbers/perches x{ClimbFor(Wave):F2} (furniture {Mathf.Min(topShare * ClimbFor(Wave), 0.8f) * 100f:F0}%, crawlers on walls/ceiling " +
                  $"{Mathf.Min((crawlerWallShare + crawlerCeilingShare) * ClimbFor(Wave), 0.95f) * 100f:F0}%), risers {RiserFor(Wave) * 100f:F0}%" +
                  $"{(walls ? $" ({crackShare * 100f:F0}% of them from wall cracks)" : " (no walls: floor only)")}, room {(room != null ? room.Source : "none")}; " +
                  $"far approach {farShare * 100f:F0}%, wall emergence {(walls ? wallShare * 100f : 0f):F0}%, smug {smugShare * 100f:F0}% (+ the five mini-bosses), " +
                  $"pumpkins {pumpkinShare * 100f:F0}%{(Wave >= nextWitchWave ? ", a witch" : "")}" +
                  (room != null && room.Ready
                      ? $"; BRIEF 42 strata only ({room.Source}: walls {room.WallCount}, ceiling {(room.HasCeiling ? "yes" : "no")}, tops {room.ObstacleCount}): no floor spawns"
                      : "; NO ROOM READ (anchors and depth both empty): floor spawns allowed, the HUD says so"));
        factory.LogStandoff($"wave {Wave} start");
        standoffDue = 10f;
        if (Wave >= 2 && Wave >= nextWitchWave)
        {
            nextWitchWave = Wave + 2 + (rnd.Next() < 0.5f ? 1 : 0); // roughly one witch every 2-3 waves
            witchDue = 1.5f;
        }
        if (!covenDone && Wave >= 3 && rnd.Next() < 0.4f)
        {
            covenDone = true; // the coven fly-by: about once a game
            covenDue = 6f;
        }
    }

    float SpawnTimeMs(int i) => i * Wave * spawnSecondsPerWave * 1000f / size;

    void Update()
    {
        if (GhostArgue.ConversationActive) return;
        // Brief 44: the CombatDirector owns every spawn (four at a time, by sector, through the entry tear). The old wave
        // timers, the lures, the witch's and the coven's schedules are off while it runs (the coven alone would break the cap).
        if (director == null) director = GetComponent<CombatDirector>();
        if (director != null) return;
        if (!Running)
        {
            if (lureLeft <= 0) return;
            // brief 42: the first lure is a flyer at face height (no room needed); the others wait for the room
            if (lureLeft < lureCount && !RoomSettled) return;
            lureClock += Mathf.Min(Time.deltaTime, 0.05f);
            if (lureClock < 0f) return;
            lureClock -= lureEveryS;
            lureLeft--;
            SpawnLure(lureCount - 1 - lureLeft);
            return;
        }
        float dtMs = Mathf.Min(Time.deltaTime * 1000f, 50f); // web main loop caps dt at 50 ms
        if (witchDue > 0f && (witchDue -= dtMs / 1000f) <= 0f) SpawnWitch(rnd.Next, false);
        if (covenDue > 0f && (covenDue -= dtMs / 1000f) <= 0f) SpawnCoven();
        if (standoffDue > 0f && (standoffDue -= dtMs / 1000f) <= 0f) factory.LogStandoff($"wave {Wave}, 10 s in");
        if (pause > 0f)
        {
            pause -= dtMs;
            if (pause <= 0f) NextWave();
            return;
        }
        if (!RoomSettled) return; // brief 42: never a floor spawn while the room is still being read
        clock += dtMs;
        while (spawned < size && SpawnTimeMs(spawned) <= clock)
        {
            spawned++;
            alive++;
            if (!SpawnOne(rnd.Next, SpeedFor(Wave))) Killed(); // over capacity: never existed (brief 35: the felt ramp, not 4%)
        }
        if (spawned == size && alive <= 0) pause = wavePauseMs;
    }

    /// <summary>
    /// Brief 30: lure i of lureCount (the founder found none in 10 minutes: they came from anywhere in the
    /// ring and stood at his feet). It appears lureMinM-lureMaxM ahead of where the head looks, the three
    /// fanned across the gaze (centre, left, right), on the floor (or whatever the room has there), walks up
    /// to GhostFactory.LureStandM and waves. An upright creature: crawlers cannot wave, so they are skipped.
    /// </summary>
    void SpawnLure(int i)
    {
        Bestiary.Record[] all = Bestiary.Records;
        Vector3 head = factory.HeadLocal;
        Vector3 fwd = factory.HeadForwardLocal;
        // Brief 42, the floor is lava: the lures float at face height, perch on a top in view, or cling to a wall in
        // view. The first is a flyer straight ahead (no room needed, so play is still a grab away within a second).
        bool roomUp = room != null && room.Ready;
        if (i == 0 || !roomUp)
        {
            Bestiary.Record fl = NextWhere(x => x.flies && string.IsNullOrEmpty(x.locomotion));
            float side = i == 0 ? 0f : (i % 2 == 1 ? -1f : 1f);
            Vector3 dir = Quaternion.Euler(0f, side * 28f, 0f) * fwd;
            float alt = Mathf.Clamp(head.y - factory.FloorY - 0.12f, 0.9f, 1.9f);
            Vector3 p = new Vector3(head.x + dir.x * 1.0f, factory.FloorY + alt, head.z + dir.z * 1.0f);
            if (fl != null && factory.Spawn(p, 1f, fl, false, lureRnd.Next, Vector3.up, false, true, "gaze flyer"))
            {
                factory.LastSpawned.HoverAt(alt);
                lastSpawn = p;
                hasLast = true;
                return;
            }
        }
        if (!roomUp) return;
        Bestiary.Record rec = NextWhere(x => !x.flies && string.IsNullOrEmpty(x.locomotion));
        // the second lure on a furniture top in view, waving from it
        if (i == 1 && room.TryPickTop(head, fwd, 40f, 0.4f, 2.4f, lureRnd.Next, out Vector3 top, out Vector3 topUp) &&
            factory.Spawn(top, 1f, rec, false, lureRnd.Next, topUp, false, true, "gaze furniture"))
        {
            factory.LastSpawned.PerchFor(1e5f);
            lastSpawn = top;
            hasLast = true;
            return;
        }
        // else (and the third): out of a crack in the wall the gaze meets, or onto it, at chest height
        if (room.GazeOnWall(factory.HeadWorld, factory.HeadForwardWorld, out Vector3 wp, out Vector3 wn, out Vector3 along) ||
            room.TryPickWall(head, lureRnd.Next, 0.7f, 2.8f, head.y, out wp, out wn, fwd, i % 2 == 1 ? -1f : 1f))
        {
            wp = room.ClampOnWall(wp, wn, new Vector3(wp.x, Mathf.Clamp(head.y - 0.5f, factory.FloorY + 0.6f, factory.FloorY + 1.4f), wp.z));
            wp += wn * 0.005f;
            if (factory.CanRise(rec, false) && factory.Spawn(wp, 1f, rec, false, lureRnd.Next, Vector3.up, false, true, "gaze wall crack", wn))
            {
                lastSpawn = wp;
                hasLast = true;
                return;
            }
            if (factory.Spawn(wp, 1f, rec, false, lureRnd.Next, wn, false, true, "gaze wall"))
            {
                factory.LastSpawned.OnWall(wn, 4f);
                lastSpawn = wp;
                hasLast = true;
            }
        }
    }

    /// <summary>The next bestiary record (the cursor walks on) that passes ok, within 12 steps; else the next one.
    /// Brief 64: while ThemeLock is set the night's block is tried first (12 steps on-theme), then any theme that passes.</summary>
    Bestiary.Record NextWhere(Func<Bestiary.Record, bool> ok)
    {
        Bestiary.Record[] all = Bestiary.Records;
        if (all.Length == 0) return null;
        bool themed = !string.IsNullOrEmpty(ThemeLock);
        for (int tries = 0; tries < (themed ? 24 : 12); tries++)
        {
            Bestiary.Record rec = all[cursor % all.Length];
            cursor = (cursor + 1) % all.Length;
            if (themed && tries < 12 && rec.theme != ThemeLock) continue;
            if (ok(rec)) return rec;
        }
        return all[cursor % all.Length];
    }

    /// <summary>
    /// Brief 42, the world above the floor: the theme's strata read vertically. Each ghost draws an order of
    /// habitats by its body and theme, tries each in turn, then the rest:
    /// crawlers on walls, the ceiling, out of cracks; The Hanged on ropes and the ceiling; The Anatomised on tops;
    /// The Drowned LOW on the walls (0.2-0.5 m) and out of low cracks; The Buried Alive out of cracks IN the wall;
    /// The Starved up the walls and over the ceiling; archers on tops (they shoot from there); everyone else
    /// walls 35%, cracks 25%, tops 20%, the ceiling 20%. False when no habitat could take it.
    /// </summary>
    bool Strata(bool crawlerBody, string theme, Bestiary.Record rec, bool crawl, Func<float> r, float speedMul, Vector3 head)
    {
        float u = r();
        string[] order;
        if (rec != null && rec.archer && !crawlerBody) order = new[] { "top", "wall", "emerge" };
        else if (crawlerBody) order = u < 0.45f ? new[] { "wall", "ceiling", "emerge" } : u < 0.85f ? new[] { "ceiling", "wall" } : new[] { "emerge", "wall" };
        else switch (theme)
        {
            case "The Hanged": order = u < 0.6f ? new[] { "hang", "ceiling" } : u < 0.85f ? new[] { "ceiling", "hang" } : new[] { "wall", "hang" }; break;
            case "The Anatomised": order = u < 0.75f ? new[] { "top", "wall" } : new[] { "wall", "top" }; break;
            case "The Drowned": order = u < 0.55f ? new[] { "lowwall", "lowemerge" } : u < 0.8f ? new[] { "lowemerge", "lowwall" } : new[] { "top", "lowwall" }; break;
            case "The Buried Alive": order = u < 0.7f ? new[] { "emerge", "lowemerge", "wall" } : new[] { "wall", "emerge" }; break;
            case "The Starved": order = u < 0.55f ? new[] { "wall", "ceiling" } : u < 0.8f ? new[] { "ceiling", "wall" } : new[] { "top", "wall" }; break;
            default: order = u < 0.35f ? new[] { "wall" } : u < 0.6f ? new[] { "emerge" } : u < 0.8f ? new[] { "top" } : new[] { "ceiling" }; break;
        }
        foreach (string k in order)
            if (TryStratum(k, rec, crawl, r, speedMul, head)) return true;
        foreach (string k in new[] { "wall", "emerge", "top", "ceiling" })
            if (Array.IndexOf(order, k) < 0 && TryStratum(k, rec, crawl, r, speedMul, head)) return true;
        return false;
    }

    bool TryStratum(string kind, Bestiary.Record rec, bool crawl, Func<float> r, float speedMul, Vector3 head)
    {
        switch (kind)
        {
            case "emerge": return SpawnWall(rec, crawl, r, speedMul, head, 0f);
            case "lowemerge": return SpawnWall(rec, crawl, r, speedMul, head, Mathf.Lerp(0.25f, 0.5f, r()));
            case "lowwall":
                if (!room.TryPickWall(head, r, 0.6f, 3f, factory.FloorY + 0.7f, out Vector3 p, out Vector3 n)) return false;
                p.y = factory.FloorY + Mathf.Lerp(0.2f, 0.5f, r());
                if (!factory.Spawn(p, speedMul, rec, crawl, r, n, false, false, "wall, low")) return false;
                factory.LastSpawned.OnWall(n, wallLingerS * (1f + r()), p.y);
                lastSpawn = p;
                hasLast = true;
                lastAngle = Mathf.Atan2(p.z - head.z, p.x - head.x);
                Count("wall, low");
                return true;
            default: return SpawnIn(kind, rec, crawl, r, speedMul, head, Vector3.zero, 0f);
        }
    }

    /// <summary>
    /// Brief 31: the theme's habitat, when the room has one: a wall, the ceiling, a rope, a furniture top.
    /// False: the ordinary floor spawn (edge, riser or ring) follows.
    /// </summary>
    bool Habitat(bool crawlerBody, string theme, Bestiary.Record rec, bool crawl, Func<float> r, float speedMul)
    {
        if (room == null || !room.Ready) return false;
        Vector3 head = factory.HeadLocal;
        float u = r();
        string kind = "";
        float c = ClimbFor(Wave); // brief 35: fewer climbers early, more every wave
        float cw = Mathf.Min(crawlerWallShare * c, 0.6f), cc = Mathf.Min(crawlerCeilingShare * c, 0.35f);
        float top = Mathf.Min(topShare * c, 0.6f);
        if (crawlerBody) kind = u < cw ? "wall" : u < cw + cc ? "ceiling" : "";
        else if (theme == "The Hanged") kind = u < Mathf.Min(hangedHangShare * c, 0.9f) ? "hang" : u < hangedHangShare + top * 0.5f ? "top" : "";
        else if (theme == "The Starved") kind = u < Mathf.Min(starvedWallShare * c, 0.6f) ? "wall" : u < starvedWallShare + top ? "top" : "";
        else if (theme == "The Anatomised") kind = u < anatomisedTopShare ? "top" : "";
        else if (theme == "The Drowned" || theme == "The Buried Alive") kind = ""; // low and wet; out of the floor
        else kind = u < top ? "top" : "";
        return kind.Length > 0 && SpawnIn(kind, rec, crawl, r, speedMul, head, Vector3.zero, 0f);
    }

    void DirectionsFor(int wave)
    {
        if (wave > 1)
            Debug.Log($"[GOLIATH room] wave {wave - 1} directions: up {dirDone[0]}, left {dirDone[1]}, right {dirDone[2]}, ahead {dirDone[3]}" +
                      $"{(dirQuota.Count > 0 ? " (never placed: " + string.Join(", ", dirQuota) + ")" : "")}");
        dirQuota.Clear();
        for (int i = 0; i < dirDone.Length; i++) dirDone[i] = 0;
        dirMiss = 0;
        bool walls = room != null && room.Ready && room.WallCount > 0;
        if (room == null || !room.Ready)
        {
            Debug.Log($"[GOLIATH room] wave {wave}: no room read ({(room != null ? room.Source : "none")}): floor ring only, no up/left/right");
            return;
        }
        // the order is the wave's own, so the first ghost is not always overhead
        var order = new System.Collections.Generic.List<string>(Directions);
        for (int i = order.Count - 1; i > 0; i--)
        {
            int j = Mathf.Min((int)(rnd.Next() * (i + 1)), i);
            (order[i], order[j]) = (order[j], order[i]);
        }
        foreach (string d in order)
            if (d == "up" ? room.HasCeiling : d == "ahead" || walls) dirQuota.Add(d);
        Debug.Log($"[GOLIATH room] wave {wave} opens with one ghost each way: {string.Join(", ", dirQuota)} " +
                  $"(walls {room.WallCount}, ceiling {(room.HasCeiling ? "yes" : "no")})");
    }

    /// <summary>Brief 39: the next direction the wave owes, placed with this ghost. False: not placeable now.</summary>
    bool SpawnDirection(string dir, Bestiary.Record rec, bool crawl, Func<float> r, float speedMul, Vector3 head)
    {
        Vector3 fwd = factory.HeadForwardLocal;
        bool ok = false;
        switch (dir)
        {
            case "up":
                ok = SpawnIn("ceiling", rec, crawl, r, speedMul, head, Vector3.zero, 0f);
                break;
            case "left":
            case "right":
                float side = dir == "left" ? -1f : 1f;
                // one side climbs out of the wall (emergence), the other walks on it (a climber), alternating by wave
                bool emerge = (Wave % 2 == 0) == (dir == "left");
                if (emerge) ok = SpawnWall(rec, crawl, r, speedMul, head, 0f, fwd, side);
                if (!ok && room.TryPickWall(head, r, 0.6f, 3.2f, head.y + 0.25f, out Vector3 p, out Vector3 n, fwd, side) &&
                    factory.Spawn(p, speedMul, rec, crawl, r, n, false, false, "wall " + dir))
                {
                    factory.LastSpawned.OnWall(n, wallLingerS * (1f + r()));
                    lastSpawn = p;
                    hasLast = true;
                    Count("wall");
                    ok = true;
                }
                break;
            case "ahead":
                ok = SpawnAhead(rec, crawl, r, speedMul, head, fwd);
                break;
        }
        if (!ok) return false;
        dirDone[Array.IndexOf(Directions, dir)]++;
        Ghost g = factory.LastSpawned;
        if (g != null)
        {
            Vector3 to = g.transform.position - factory.HeadWorld;
            float pitch = Mathf.Atan2(to.y, Flat(to)) * Mathf.Rad2Deg;
            float yaw = Vector3.SignedAngle(factory.HeadForwardWorld.x * Vector3.right + factory.HeadForwardWorld.z * Vector3.forward,
                                            new Vector3(to.x, 0f, to.z), Vector3.up);
            Debug.Log($"[GOLIATH room] wave {Wave} {dir.ToUpperInvariant()}: {g.name} {g.Where}, {to.magnitude:F1} m from the eye, " +
                      $"{yaw:F0} deg {(yaw < 0f ? "left" : "right")} of the gaze, {pitch:F0} deg {(pitch < 0f ? "down" : "up")}");
        }
        return true;
    }

    /// <summary>Brief 31: one ghost in a habitat. at: a fixed point (the showcase), else picked. linger: 0 = the default.</summary>
    bool SpawnIn(string kind, Bestiary.Record rec, bool crawl, Func<float> r, float speedMul, Vector3 head, Vector3 at, float linger,
                 Vector3 wallNormal = default)
    {
        Vector3 p = at, n = wallNormal, up = Vector3.up;
        bool fixedAt = at != Vector3.zero;
        float y;
        switch (kind)
        {
            case "wall":
                if (!fixedAt)
                {
                    float bestGap = -1f;
                    for (int c = 0; c < 3; c++)
                    {
                        if (!room.TryPickWall(head, r, 0.6f, 3f, head.y + 0.25f, out Vector3 cp, out Vector3 cn)) continue;
                        float gap = hasLast ? Flat(cp - lastSpawn) + Mathf.Abs(cp.y - lastSpawn.y) : 1f;
                        if (gap <= bestGap) continue;
                        bestGap = gap;
                        p = cp;
                        n = cn;
                    }
                    if (bestGap < 0f) return false;
                }
                if (!factory.Spawn(p, speedMul, rec, crawl, r, n, false, false, "wall")) return false;
                factory.LastSpawned.OnWall(n, linger > 0f ? linger : wallLingerS * (1f + r()));
                break;
            case "ceiling":
                if (!fixedAt) p = Around(head, r, 0.8f, 2f);
                if (!room.CeilingAt(p, out y)) return false;
                p.y = y;
                if (!factory.Spawn(p, speedMul, rec, crawl, r, Vector3.down, false, false, "ceiling")) return false;
                factory.LastSpawned.OnCeiling(linger > 0f ? linger : ceilingLingerS * (1f + 0.8f * r()));
                break;
            case "hang":
                if (!fixedAt) p = Around(head, r, 0.75f, 1.6f);
                if (!room.CeilingAt(p, out y)) return false;
                // upside down by the feet: the body hangs from feet to crown around the eye's height
                float feet = Mathf.Min(head.y + 0.5f * factory.GhostHeightM * (rec != null && rec.size > 0f ? rec.size : 1f), y - 0.1f);
                Vector3 anchor = new Vector3(p.x, y, p.z);
                p.y = feet;
                if (!factory.Spawn(p, speedMul, rec, crawl, r, Vector3.up, false, false, "rope")) return false;
                factory.LastSpawned.HangFrom(anchor, y - feet, linger > 0f ? linger : hangMaxS * (1f + 0.6f * r()));
                break;
            case "top":
                if (!fixedAt && !room.TryPickTop(head, Vector3.zero, 180f, minSpawnM, 2.6f, r, out p, out up)) return false;
                if (!factory.Spawn(p, speedMul, rec, crawl, r, up, false, false, "furniture")) return false;
                bool specimen = rec != null && rec.theme == "The Anatomised";
                bool perch = r() < perchShare; // brief 29: it sits on the edge and watches you a while
                factory.LastSpawned.PerchFor(linger > 0f ? linger : perch ? 8f + 6f * r() : (specimen ? 4f + 6f * r() : 1.5f + 3f * r()));
                break;
            default:
                return false;
        }
        lastSpawn = p;
        hasLast = true;
        lastAngle = Mathf.Atan2(p.z - head.z, p.x - head.x);
        Count(kind == "top" ? "furniture" : kind == "hang" ? "rope" : kind);
        return true;
    }

    static Vector3 Around(Vector3 head, Func<float> r, float minM, float maxM)
    {
        float a = r() * Mathf.PI * 2f;
        float d = Mathf.Lerp(minM, maxM, r());
        return new Vector3(head.x + Mathf.Cos(a) * d, head.y, head.z + Mathf.Sin(a) * d);
    }

    /// <summary>Brief 42, the far approach off the floor: the wall the gaze meets across the room (within the gaze
    /// cone, at its own height: out of a crack in it, or onto it), else a furniture top in view.</summary>
    bool SpawnAhead(Bestiary.Record rec, bool crawl, Func<float> r, float speedMul, Vector3 head, Vector3 fwd)
    {
        for (int c = 0; c < 3; c++)
        {
            Vector3 dir = Quaternion.Euler((r() - 0.5f) * 20f, (r() - 0.5f) * farConeDeg, 0f) * factory.HeadForwardWorld;
            if (!room.GazeOnWall(factory.HeadWorld, dir, out Vector3 wp, out Vector3 wn, out _)) continue;
            if (Flat(wp - head) < 1f) continue;
            float y = factory.FloorY + Mathf.Lerp(0.4f, Mathf.Min(1.7f, head.y - factory.FloorY), r());
            wp = room.ClampOnWall(wp, wn, new Vector3(wp.x, y, wp.z)) + wn * 0.005f;
            bool crack = r() < 0.5f && rec != null && factory.CanRise(rec, crawl);
            if (!factory.Spawn(wp, speedMul, rec, crawl, r, crack ? Vector3.up : wn, false, false, crack ? "far wall crack" : "far wall", crack ? wn : default))
                continue;
            if (!crack) factory.LastSpawned.OnWall(wn, wallLingerS * (1f + r()));
            lastSpawn = wp;
            hasLast = true;
            lastAngle = Mathf.Atan2(wp.z - head.z, wp.x - head.x);
            Count(crack ? "far wall crack" : "far wall");
            return true;
        }
        if (room.TryPickTop(head, fwd, farConeDeg * 0.5f, 0.8f, farMaxM, r, out Vector3 tp, out Vector3 up) &&
            factory.Spawn(tp, speedMul, rec, crawl, r, up, false, false, "far furniture"))
        {
            factory.LastSpawned.PerchFor(2f + 4f * r());
            lastSpawn = tp;
            hasLast = true;
            Count("far furniture");
            return true;
        }
        return false;
    }

    /// <summary>Brief 34, the far approach: room depth inside the gaze cone (the wall the gaze meets, less a
    /// step; no room: 2.6-3.4 m), the farthest from the last spawn of three draws. It walks the whole room.</summary>
    bool SpawnFar(Bestiary.Record rec, bool crawl, Func<float> r, float speedMul, Vector3 head)
    {
        if (!FarPoint(head, r, out Vector3 p, out float d)) return false;
        if (!factory.Spawn(p, speedMul, rec, crawl, r, Vector3.up, false, false, $"far approach {d:F1} m")) return false;
        lastSpawn = p;
        hasLast = true;
        lastAngle = Mathf.Atan2(p.z - head.z, p.x - head.x);
        Count("far approach");
        return true;
    }

    bool FarPoint(Vector3 head, Func<float> r, out Vector3 point, out float dist)
    {
        point = default;
        dist = 0f;
        Vector3 fwd = factory.HeadForwardLocal;
        float floor = factory.FloorY;
        float bestScore = -1f;
        for (int c = 0; c < 3; c++)
        {
            Vector3 dir = Quaternion.Euler(0f, (r() - 0.5f) * farConeDeg, 0f) * fwd;
            float d = Mathf.Lerp(2.6f, 3.4f, r());
            if (room != null && room.Ready)
            {
                // over the furniture, at chest height: the wall across the room
                Vector3 o = new Vector3(head.x, Mathf.Max(head.y - 0.25f, floor + 1.1f), head.z);
                d = Physics.Raycast(o, dir, out RaycastHit hit, farMaxM + 1f, RoomScene.Mask, QueryTriggerInteraction.Ignore)
                    ? hit.distance - 0.3f : Mathf.Lerp(3f, farMaxM, r());
            }
            d = Mathf.Min(d, farMaxM);
            if (d < farMinM) continue;
            Vector3 p = new Vector3(head.x + dir.x * d, floor, head.z + dir.z * d);
            RoomSurface g = factory.GroundSurface(new Vector3(p.x, head.y - 0.3f, p.z));
            if (g.Point.y > head.y - 0.5f || g.Normal.y < 0.7f) continue;
            p.y = g.Point.y;
            float score = hasLast ? Flat(p - lastSpawn) : 1f;
            if (score <= bestScore) continue;
            bestScore = score;
            point = p;
            dist = d;
        }
        return bestScore >= 0f;
    }

    /// <summary>Brief 34, wall emergence: a seam blooms on the wall face at any height and the ghost pushes
    /// through, shoulders first, peels off and drops (a flyer drifts away). y: the height, 0 = any.</summary>
    bool SpawnWall(Bestiary.Record rec, bool crawl, Func<float> r, float speedMul, Vector3 head, float y,
                   Vector3 fwd = default, float side = 0f)
    {
        if (room == null || !room.Ready || room.WallCount == 0 || rec == null || !factory.CanRise(rec, crawl)) return false;
        float top = room.CeilingAt(head, out float cy) ? cy - 0.25f : factory.FloorY + 2.2f;
        if (!room.TryPickWall(head, r, 0.9f, 4f, y > 0f ? factory.FloorY + Mathf.Max(y + 0.05f, 0.5f) : top, out Vector3 p, out Vector3 n, fwd, side)) return false;
        if (y > 0f) p.y = factory.FloorY + y;
        if (!factory.Spawn(p, speedMul, rec, crawl, r, Vector3.up, false, false, "wall emerge", n)) return false;
        Debug.Log($"[GOLIATH wall] {factory.LastSpawned.name} phases out of a wall {p.y - factory.FloorY:F2} m up, {Flat(p - head):F1} m away " +
                  $"(wall facing {n.ToString("F1")})");
        lastSpawn = p;
        hasLast = true;
        lastAngle = Mathf.Atan2(p.z - head.z, p.x - head.x);
        Count("wall emerge");
        return true;
    }

    /// <summary>Brief 34, Casper: out of a wall at its own height, or materialising in mid-air at room depth.</summary>
    bool SpawnFlyer(Bestiary.Record rec, Func<float> r, float speedMul, Vector3 head)
    {
        // brief 42: flyers at face height (a hand's width under the eyes, give or take)
        float alt = Mathf.Clamp(head.y - factory.FloorY - Mathf.Lerp(0f, 0.35f, r()), 0.9f, 1.9f);
        bool wall = r() < 0.5f && SpawnWall(rec, false, r, speedMul, head, alt);
        if (!wall)
        {
            if (!FarPoint(head, r, out Vector3 p, out float d)) return false;
            p.y = factory.FloorY + alt;
            if (!factory.Spawn(p, speedMul, rec, false, r, Vector3.up, false, false, "air")) return false;
            lastSpawn = p;
            hasLast = true;
        }
        factory.LastSpawned.HoverAt(alt);
        Count(wall ? "flyer out of a wall" : "flyer in the air");
        return true;
    }

    /// <summary>Brief 32: the witch: out of a wall at broom height (or out of the air at room depth), then the arcs.</summary>
    public void ShowRecordingWitch() => SpawnWitch(() => UnityEngine.Random.value, false);

    void SpawnWitch(Func<float> r, bool smugOk)
    {
        Bestiary.Record w = Bestiary.Special("broom");
        if (w == null) return;
        Vector3 head = factory.HeadLocal;
        float alt = Mathf.Lerp(1.4f, 1.8f, r());
        bool ok = SpawnWall(w, false, r, 1f, head, alt);
        if (!ok && FarPoint(head, r, out Vector3 p, out _))
        {
            p.y = factory.FloorY + alt;
            ok = factory.Spawn(p, 1f, w, false, r, Vector3.up, false, false, "air (witch)");
        }
        if (!ok) return;
        Ghost g = factory.LastSpawned;
        g.Extra = true;
        g.Ride(alt, Mathf.Lerp(1.2f, 1.9f, r()), r() < 0.5f);
        if (r() < 0.5f)
        {
            g.MakeSmug(); // brief 32: she is often smug
            smugSpawned++;
        }
        Debug.Log($"[GOLIATH witch] {g.name} rides in at {alt:F2} m{(g.Smug ? " (SMUG: \"" + w.excuse + "\")" : "")}");
    }

    /// <summary>Brief 32, the coven fly-by: three witches in formation straight across the room, cackling.</summary>
    void SpawnCoven()
    {
        Bestiary.Record w = Bestiary.Special("broom");
        if (w == null) return;
        Vector3 head = factory.HeadLocal;
        Vector3 fwd = factory.HeadForwardLocal;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        float y = factory.FloorY + 1.7f;
        Vector3 a = new Vector3(head.x, y, head.z) + fwd * 1.8f + right * 3f;
        Vector3 b = new Vector3(head.x, y, head.z) + fwd * 1.6f - right * 3f;
        Vector3 along = (b - a).normalized;
        Vector3[] off = { Vector3.zero, -along * 0.35f + Vector3.up * 0.12f + fwd * 0.3f, -along * 0.35f + Vector3.up * 0.08f - fwd * 0.3f };
        for (int i = 0; i < 3; i++)
        {
            if (!factory.Spawn(a + off[i], 1f, w, false, () => UnityEngine.Random.value, Vector3.up, false, false, "coven")) continue;
            Ghost g = factory.LastSpawned;
            g.Extra = true;
            g.CovenFly(a + off[i], b + off[i], 4.5f);
        }
        if (factory.Voices != null) factory.Voices.Play(Sfx.Cackle, a, 1f, 1f);
        Debug.Log($"[GOLIATH witch] THE COVEN: three witches cross the room in formation from {a.ToString("F1")} to {b.ToString("F1")}, cackling");
    }

    /// <summary>Brief 32: a jack-o'-lantern on a furniture top (or the floor at depth), sometimes with one or two more.</summary>
    bool SpawnPumpkins(Bestiary.Record pk, Func<float> r, float speedMul)
    {
        Vector3 head = factory.HeadLocal;
        Vector3 p, up = Vector3.up;
        string src = "furniture";
        // brief 42: on furniture only (no top in the room: no pumpkins)
        if (!(room != null && room.Ready && room.TryPickTop(head, Vector3.zero, 180f, 0.6f, 3f, r, out p, out up))) return false;
        if (!factory.Spawn(p, speedMul, pk, false, r, up, false, false, "pumpkin " + src)) return false;
        Ghost first = factory.LastSpawned;
        int n = 1;
        if (r() < pumpkinClusterShare)
        {
            int extra = r() < 0.5f ? 1 : 2;
            for (int i = 0; i < extra; i++)
            {
                float a = r() * Mathf.PI * 2f;
                Vector3 q = p + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Mathf.Lerp(0.12f, 0.25f, r());
                RoomSurface g = factory.GroundSurface(q + Vector3.up * 0.3f);
                q.y = g.Point.y;
                if (q.y < p.y - 0.05f) continue; // brief 42: off the top's edge would be the floor
                if (!factory.Spawn(q, speedMul, pk, false, r, g.Normal, false, false, "pumpkin cluster")) continue;
                factory.LastSpawned.Extra = true;
                n++;
            }
        }
        lastSpawn = p;
        hasLast = true;
        spawnDist.Add(Flat(first.transform.position - factory.HeadWorld));
        Count("pumpkin");
        Debug.Log($"[GOLIATH pumpkin] {n} jack-o'-lantern(s) on {(src == "furniture" ? "a furniture top " + (p.y - factory.FloorY).ToString("F2") + " m up" : "the floor at depth")}, " +
                  $"{Flat(p - head):F1} m away");
        return true;
    }

    /// <summary>
    /// Brief 34, the off-head proof of every new behaviour (FrameStats, adb extra goliath_b34): play starts (the
    /// soak's endless lives), then in view: a smug ghost 0.9 m ahead (the grab-whiff soak runs on it), a witch
    /// circling, a jack-o'-lantern on a furniture top in view, a percher on a top, a flyer hovering, an archer at
    /// 2 m, and a ghost phasing out of the wall the gaze meets.
    /// </summary>
    public System.Collections.IEnumerator Showcase34(GhostGrab grab)
    {
        var sr = new Mulberry32(34);
        Func<float> r = sr.Next;
        Vector3 head = factory.HeadLocal;
        Vector3 fwd = factory.HeadForwardLocal;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        float floor = factory.FloorY;
        string got = "";
        Bestiary.Record[] all = Bestiary.Records;
        Bestiary.Record Pick(Func<Bestiary.Record, bool> ok)
        {
            foreach (Bestiary.Record x in all) if (ok(x)) return x;
            return all.Length > 0 ? all[0] : null;
        }
        Ghost smug = null;
        if (factory.Spawn(new Vector3(head.x, floor, head.z) + fwd * 0.9f, 0.01f, Pick(x => x.id == 1), false, r, Vector3.up, false, false, "showcase smug"))
        {
            smug = factory.LastSpawned;
            smug.MakeSmug();
            smug.PerchFor(1e5f);
            got += " smug";
        }
        Bestiary.Record w = Bestiary.Special("broom");
        if (w != null && factory.Spawn(new Vector3(head.x, floor + 1.45f, head.z) + fwd * 1.5f, 1f, w, false, r, Vector3.up, false, false, "showcase witch"))
        {
            factory.LastSpawned.Extra = true;
            factory.LastSpawned.Ride(1.45f, 1.1f, true);
            got += " witch";
        }
        Bestiary.Record pk = Bestiary.Special("hop");
        if (pk != null)
        {
            Vector3 pp = default, pu = Vector3.up;
            bool top = room != null && room.Ready && room.TryPickTop(head, fwd, 55f, 0.4f, 2.6f, r, out pp, out pu);
            if (!top) pp = new Vector3(head.x, floor, head.z) + fwd * 1.1f + right * 0.3f;
            if (factory.Spawn(pp, 0.01f, pk, false, r, pu, false, false, top ? "showcase pumpkin on a top" : "showcase pumpkin (no top in view)"))
            {
                factory.LastSpawned.Extra = true;
                factory.LastSpawned.PerchFor(1e5f);
                got += top ? " pumpkin-on-top" : " pumpkin-on-floor";
            }
        }
        if (room != null && room.Ready && room.TryPickTop(head, fwd, 70f, 0.4f, 2.8f, r, out Vector3 tp, out _) &&
            SpawnIn("top", Pick(x => x.theme == "The Anatomised" && !x.flies), false, r, 1f, head, tp, 60f))
            got += " percher";
        Bestiary.Record fl = Pick(x => x.flies);
        if (factory.Spawn(new Vector3(head.x, floor + 1.15f, head.z) + fwd * 1.3f - right * 0.4f, 0.01f, fl, false, r, Vector3.up, false, false, "showcase flyer"))
        {
            factory.LastSpawned.HoverAt(1.15f);
            factory.LastSpawned.Extra = true;
            got += " flyer";
        }
        Bestiary.Record ar = Pick(x => x.archer && !x.flies);
        if (factory.Spawn(new Vector3(head.x, floor, head.z) + fwd * 2.0f + right * 0.5f, 1f, ar, false, r, Vector3.up, false, false, "showcase archer"))
        {
            factory.LastSpawned.Extra = true;
            got += " archer";
        }
        if (room != null && room.Ready && room.GazeOnWall(factory.HeadWorld, factory.HeadForwardWorld, out Vector3 wp, out Vector3 wn, out _))
        {
            Bestiary.Record wr = Pick(x => x.theme == "The Starved" && !x.flies);
            if (factory.Spawn(new Vector3(wp.x, Mathf.Max(wp.y, floor + 1f), wp.z), 1f, wr, false, r, Vector3.up, false, false, "showcase wall emerge", wn))
            {
                factory.LastSpawned.Extra = true;
                got += " wall-emerge";
            }
        }
        Debug.Log($"[GOLIATH show] brief 34 placed:{(got.Length > 0 ? got : " nothing")} (room {(room != null ? room.Source : "none")})");
        yield return new WaitForSeconds(5f);
        if (smug != null && grab != null) yield return grab.SoakSmug(smug);
    }

    /// <summary>
    /// Brief 31, the off-head proof (FrameStats, adb extra goliath_show): where the headset looks, one
    /// specimen on a furniture top, two on the wall the gaze meets, one of The Hanged on its rope 0.9 m
    /// ahead and a crawler on the ceiling over the gaze point, each staying put for a minute.
    /// </summary>
    public void Showcase()
    {
        if (room == null || !room.Ready)
        {
            Debug.Log("[GOLIATH show] no room scan: nothing to show on furniture, walls or the ceiling");
            return;
        }
        var sr = new Mulberry32(31);
        Func<float> r = sr.Next;
        Vector3 head = factory.HeadLocal;
        Vector3 fwd = factory.HeadForwardLocal;
        Vector3 look = factory.HeadForwardWorld;
        string got = "";
        if (room.TryPickTop(head, fwd, 40f, 0.3f, 2.5f, r, out Vector3 top, out _) && SpawnIn("top", Theme("The Anatomised"), false, r, 1f, head, top, 60f))
            got += " furniture";
        if (room.GazeOnWall(factory.HeadWorld, look, out Vector3 wp, out Vector3 wn, out Vector3 along))
        {
            if (SpawnIn("wall", Theme("The Starved"), false, r, 1f, head, wp + along * 0.15f, 60f, wn)) got += " wall";
            if (SpawnIn("wall", Crawler(), Crawler() == null, r, 1f, head, wp - along * 0.15f + Vector3.up * 0.1f, 60f, wn)) got += " wall";
        }
        if (SpawnIn("hang", Theme("The Hanged"), false, r, 1f, head, head + fwd * 0.9f, 60f)) got += " rope";
        if (SpawnIn("ceiling", Crawler(), Crawler() == null, r, 1f, head, head + fwd * 1.0f, 60f)) got += " ceiling";
        Debug.Log($"[GOLIATH show] placed:{(got.Length > 0 ? got : " nothing")} (walls {room.WallCount}, ceiling {room.HasCeiling})");
    }

    static Bestiary.Record Theme(string theme)
    {
        foreach (Bestiary.Record rec in Bestiary.Records)
            if (rec.theme == theme && rec.archetype != "crawler") return rec;
        return null;
    }

    static Bestiary.Record Crawler()
    {
        foreach (Bestiary.Record rec in Bestiary.Records)
            if (rec.archetype == "crawler") return rec;
        return null;
    }

    /// <summary>One ghost from the next bestiary record: a riser (riserShare) out of an open floor point,
    /// else off a room edge (never the last one, the farthest of spreadCandidates from the last spawn),
    /// else the ring (the farthest angle). False when over capacity.</summary>
    bool SpawnOne(Func<float> r, float speedMul)
    {
        bool crawl = factory.HasCrawler && r() < factory.CrawlerShare;
        Bestiary.Record rec = null;
        Bestiary.Record[] all = Bestiary.Records;
        if (!crawl && all.Length > 0)
        {
            rec = all[cursor % all.Length];
            cursor = (cursor + 1) % all.Length;
        }
        // brief 32: the jack-o'-lantern takes ~5% of the spawns, sometimes in a cluster of 2-3 near furniture
        if (!crawl && r() < pumpkinShare && Bestiary.Special("hop") is Bestiary.Record pk && SpawnPumpkins(pk, r, speedMul)) return true;
        int before = factory.Live.Count;
        bool ok = SpawnBody(rec, crawl, r, speedMul);
        if (ok && factory.LastSpawned != null && factory.Live.Count > before)
        {
            Ghost g = factory.LastSpawned;
            spawnDist.Add(Flat(g.transform.position - factory.HeadWorld));
            // brief 29: about one in three spawns smug; the five mini-bosses always
            if (rec != null && !crawl && (rec.MiniBoss || r() < smugShare))
            {
                g.MakeSmug();
                smugSpawned++;
                Debug.Log($"[GOLIATH smug] {g.name} spawns SMUG{(rec.MiniBoss ? " (a mini-boss: always)" : "")}: \"{rec.excuse}\"");
            }
        }
        return ok;
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    bool SpawnBody(Bestiary.Record rec, bool crawl, Func<float> r, float speedMul)
    {
        bool front = crawl || (rec != null && rec.archetype == "crawler");
        Vector3 head = factory.HeadLocal;
        Vector3 p = default;
        Vector3 up = Vector3.up;
        string theme = rec != null ? rec.theme : "";
        // Brief 34: flyers come by air (mid-air or out of a wall); then the far approach is the primary mode,
        // wall emergence a first-class second; edges, cracks, risers and perches stay the secondary rest.
        if (rec != null && rec.flies && !crawl && SpawnFlyer(rec, r, speedMul, head)) return true;
        if (dirQuota.Count > 0 && !(rec != null && rec.flies && !crawl) && room != null && room.Ready)
        {
            if (SpawnDirection(dirQuota[0], rec, crawl, r, speedMul, head))
            {
                dirQuota.RemoveAt(0);
                dirMiss = 0;
                return true;
            }
            if (++dirMiss >= 3)
            {
                Debug.Log($"[GOLIATH room] wave {Wave}: {dirQuota[0].ToUpperInvariant()} could not be placed 3 times running (no surface there in reach): skipped");
                dirQuota.RemoveAt(0);
                dirMiss = 0;
            }
        }
        // Brief 42, the floor is lava: with a room (anchors or depth) every ghost lives above the floor.
        if (room != null && room.Ready)
        {
            if (Strata(front, theme, rec, crawl, r, speedMul, head)) return true;
            Count("no stratum in reach (skipped)");
            return false;
        }
        // No room at all (no anchors, no depth: the HUD says "floor only"): the old floor spawns, the only ones left.
        float u = r();
        if (!front && u < farShare && SpawnFar(rec, crawl, r, speedMul, head)) return true;
        if (!front && u >= farShare && u < farShare + wallShare && SpawnWall(rec, crawl, r, speedMul, head, 0f)) return true;
        if (Habitat(front, theme, rec, crawl, r, speedMul)) return true;
        float riseShare = theme == "The Buried Alive" ? Mathf.Max(buriedRiserShare, RiserFor(Wave)) : RiserFor(Wave);
        bool wantRise = r() < riseShare && factory.CanRise(rec, crawl);
        // brief 35: some risers pull themselves out of a crack in a floor-wall seam instead
        if (wantRise && room != null && room.WallCount > 0 && r() < crackShare &&
            room.TryPickSeam(head, r, riserMinM, riserMaxM + 0.5f, out Vector3 seam, out Vector3 wallN) &&
            factory.Spawn(seam, speedMul, rec, crawl, r, Vector3.up, false, false, "crack", wallN))
        {
            lastSpawn = seam;
            hasLast = true;
            lastAngle = Mathf.Atan2(seam.z - head.z, seam.x - head.x);
            risers++;
            Count("crack");
            return true;
        }
        bool rise = wantRise && factory.TryPickFloor(head, r, riserMinM, riserMaxM, lastSpawn, hasLast, out p);
        if (wantRise && !rise) Count("riser refused (no open floor)");
        bool fromRoom = false;
        if (!rise)
        {
            int edge = -1;
            fromRoom = room != null && room.TryPickSpawn(head, r, nearShare, nearM, minSpawnM, spreadCandidates,
                                                          lastSpawn, hasLast, lastEdge, out p, out _, out up, out edge);
            if (fromRoom) lastEdge = edge;
        }
        if (!rise && !fromRoom)
        {
            Vector3 fwd = factory.HeadForwardLocal;
            float a = 0f;
            float bestGap = -1f;
            for (int c = 0; c < Mathf.Max(spreadCandidates, 1); c++)
            {
                float ca = front
                    ? Mathf.Atan2(fwd.z, fwd.x) + (r() - 0.5f) * crawlerFrontArcDeg * Mathf.Deg2Rad
                    : r() * Mathf.PI * 2f;
                float gap = hasLast ? Mathf.Abs(Mathf.DeltaAngle(ca * Mathf.Rad2Deg, lastAngle * Mathf.Rad2Deg)) : 0f;
                if (gap <= bestGap) continue;
                bestGap = gap;
                a = ca;
            }
            lastAngle = a;
            float mid = Mathf.Clamp(nearM, ringMinM, ringMaxM);
            float radius = r() < nearShare ? Mathf.Lerp(ringMinM, mid, r()) : Mathf.Lerp(mid, ringMaxM, r());
            p = new Vector3(head.x + Mathf.Cos(a) * radius, factory.FloorY, head.z + Mathf.Sin(a) * radius);
        }
        else
        {
            lastAngle = Mathf.Atan2(p.z - head.z, p.x - head.x);
        }
        lastSpawn = p;
        hasLast = true;
        if (rise) risers++;
        if (!loggedSource || fromRoom != lastFromRoom)
        {
            loggedSource = true;
            lastFromRoom = fromRoom;
            Debug.Log("WaveManager: spawning from " + (fromRoom
                ? (room.MeshMode ? "the room mesh's boundary edges (mode mesh)" : "the room's scene edges (mode boxes)")
                : "the floor ring (mode ring)") + $"; risers so far {risers}.");
        }
        Count(rise ? "riser" : fromRoom ? "floor edge" : "ring");
        return factory.Spawn(p, speedMul, rec, crawl, r, up, rise, false,
                             fromRoom ? (room.MeshMode ? "mesh edge" : "box edge") : "ring");
    }

    // ---------------------------------------------------------------- brief 44: the Director's spawns

    /// <summary>Brief 44: one directed spawn, planned (where, on what, which bearing) before its entry tear plays,
    /// executed when the tear is open.</summary>
    public class Plan
    {
        public string Kind = "";   // air, floor, wall, wall crack, top, ceiling, hang
        public Vector3 P, N = Vector3.forward, Up = Vector3.up, Anchor, TearAt;
        public float Alt, Rope, Linger, Yaw, Dist, Wanted, RoomM, SizeK = 1f;
        public Bestiary.Record Rec;
        public bool Crawl, Lure, Witch;
        public string Sector = "", Role = "", Who = "";
    }

    int crawlerCursor;
    int casterN;

    /// <summary>Brief 44: [GOLIATH room] the surface budget, once per launch when the room settles: what the ghosts may
    /// stand on (brief 42's strata) and whether the floor is the base walking layer (no usable plane: the floor beats the void).</summary>
    public void LogSurfaceBudget()
    {
        bool up = room != null && room.Ready;
        Debug.Log($"[GOLIATH room] surface budget: source {(room != null ? room.Source : "none")}{(up && room.DepthMode ? " (depth-mesh fallback)" : "")}; " +
                  $"walls {(up ? room.WallCount : 0)}, ceiling {(up && room.HasCeiling ? "yes" : "no")}, furniture tops {(up ? room.ObstacleCount : 0)}, " +
                  $"floor {(FloorAllowed ? "ON as the base walking layer (" + (up ? "the room has no usable wall, ceiling or top" : "no room read") + ")" : "lava (the strata carry everyone)")}, " +
                  $"the player's capsule always; walking needs a surface under the feet (Ghost.FeetProbe: an AIR VIOLATION is logged and corrected)");
    }

    /// <summary>Brief 44: the Director's role picks the creature. Tease: an easy one (hp 1; a flyer when there is no room
    /// yet); Crawler: a crawler body (the crawler glb or a crawler record); Rusher: a fast walker; Caster: an archer, or
    /// the witch one time in three; else the next of the 100 in order (every individual keeps coming).</summary>
    public Bestiary.Record PickRecord(CombatDirector.Role role, bool lure, out bool crawl)
    {
        crawl = false;
        Bestiary.Record[] all = Bestiary.Records;
        if (all.Length == 0) return null;
        // the lure must come into arm's reach so the first grab can start play: always a flyer (brief 42: no room needed)
        if (lure) return NextWhere(x => x.flies && string.IsNullOrEmpty(x.locomotion));
        switch (role)
        {
            case CombatDirector.Role.Tease:
                if (room == null || !room.Ready) return NextWhere(x => x.flies && string.IsNullOrEmpty(x.locomotion));
                return NextWhere(x => x.hp <= 1 && string.IsNullOrEmpty(x.locomotion));
            case CombatDirector.Role.Crawler:
                var crawlers = new System.Collections.Generic.List<Bestiary.Record>();
                foreach (Bestiary.Record x in all) if (x.archetype == "crawler") crawlers.Add(x);
                crawlerCursor++;
                if (factory.HasCrawler && (crawlers.Count == 0 || crawlerCursor % (crawlers.Count + 1) == 0))
                {
                    crawl = true;
                    return null;
                }
                for (int c = 0; c < crawlers.Count; c++)
                {
                    Bestiary.Record cr = crawlers[(crawlerCursor + c) % crawlers.Count];
                    if (!AliveNow(cr)) return cr;
                }
                if (factory.HasCrawler) { crawl = true; return null; }
                return NextWhere(x => !x.flies && !AliveNow(x));
            case CombatDirector.Role.Rusher:
                return NextWhere(x => !x.flies && string.IsNullOrEmpty(x.locomotion) && x.speed >= 1.1f);
            case CombatDirector.Role.Caster:
                if (++casterN % 3 == 0 && Bestiary.Special("broom") is Bestiary.Record w) return w;
                return NextWhere(x => x.archer && !x.flies);
            default:
                return NextWhere(x => !AliveNow(x)); // never the same creature twice on the board
        }
    }

    /// <summary>Brief 53: a trooper for the marching column: a walker with legs (no flyer, no broom, no hopper, no crawler),
    /// of the troop's theme where one is free (a troop of the drowned, of the hanged...), else any walker not on the board.</summary>
    public Bestiary.Record PickTrooper(string theme)
    {
        bool Walker(Bestiary.Record x) => !x.flies && string.IsNullOrEmpty(x.locomotion) && x.archetype != "crawler" && !x.MiniBoss;
        if (!string.IsNullOrEmpty(theme))
        {
            Bestiary.Record t = NextWhere(x => Walker(x) && x.theme == theme && !AliveNow(x));
            if (t != null && Walker(t) && t.theme == theme) return t;
        }
        return NextWhere(x => Walker(x) && !AliveNow(x));
    }

    /// <summary>Brief 53: the smug duel's creature: a tough one (hp 3+), a mini-boss when free, never one already on the board.</summary>
    public Bestiary.Record PickDuelist() => NextWhere(x => x.hp >= 3 && string.IsNullOrEmpty(x.locomotion) && !AliveNow(x) && x.id != 92);

    bool AliveNow(Bestiary.Record rec)
    {
        foreach (Ghost g in factory.Live) if (g.Alive && g.Record == rec) return true;
        return false;
    }

    /// <summary>The habitat order for a creature (brief 42's strata, by body and theme).</summary>
    string[] StrataOrder(bool crawlerBody, Bestiary.Record rec, float u)
    {
        string theme = rec != null ? rec.theme : "";
        if (rec != null && rec.archer && !crawlerBody) return new[] { "top", "wall", "emerge" };
        if (crawlerBody) return u < 0.45f ? new[] { "wall", "ceiling", "emerge", "top" } : u < 0.85f ? new[] { "ceiling", "wall", "top" } : new[] { "emerge", "wall", "top" };
        switch (theme)
        {
            case "The Hanged": return u < 0.6f ? new[] { "hang", "ceiling", "wall" } : new[] { "ceiling", "hang", "wall" };
            case "The Anatomised": return u < 0.75f ? new[] { "top", "wall", "emerge" } : new[] { "wall", "top", "emerge" };
            case "The Drowned": return u < 0.55f ? new[] { "lowwall", "lowemerge", "top" } : new[] { "lowemerge", "lowwall", "top" };
            case "The Buried Alive": return u < 0.7f ? new[] { "emerge", "lowemerge", "wall", "top" } : new[] { "wall", "emerge", "top" };
            case "The Starved": return u < 0.55f ? new[] { "wall", "ceiling", "top" } : new[] { "ceiling", "wall", "top" };
            default: return u < 0.35f ? new[] { "wall", "emerge", "top", "ceiling" } : u < 0.6f ? new[] { "emerge", "wall", "top", "ceiling" }
                                     : u < 0.8f ? new[] { "top", "wall", "emerge", "ceiling" } : new[] { "ceiling", "wall", "top", "emerge" };
        }
    }

    /// <summary>
    /// Brief 44: a spawn point for rec inside the bearing range lo..hi (degrees from the headset's flat gaze, right
    /// positive), wanted wantMin-wantMax m out, clamped to the room's depth along that bearing (a chest-height ray onto
    /// the room), never under minM. Anchored to brief 42's strata (walls, cracks, tops, the ceiling, ropes; flyers in
    /// the air; the floor only when FloorAllowed). Up to 10 bearings are tried (none within 15 deg of the last spawn).
    /// </summary>
    public bool PlanDirected(Bestiary.Record rec, bool crawl, CombatDirector.Role role, float lo, float hi, float minM,
                             float wantMin, float wantMax, float noRoomDepth, float lastYaw, Func<float> r, out Plan plan)
    {
        plan = null;
        Vector3 head = factory.HeadLocal;
        Vector3 fwd = factory.FrameForwardLocal; // brief 58: the front arc is the play frame's, never the raw gaze
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        bool roomUp = room != null && room.Ready;
        bool witch = rec != null && rec.locomotion == "broom";
        bool flies = witch || (rec != null && rec.flies && !crawl);
        bool hop = rec != null && rec.locomotion == "hop";
        bool front = crawl || (rec != null && rec.archetype == "crawler");
        // Brief 48, the floor rule enforced: the batch soak's installed build still floor-spawned 5 of 50 Director spawns
        // through brief 44's "floor beats void" fallback (a depth room with tops but no wall or ceiling) and the hoppers'
        // { top, floor } order. Both are gone: no layer list ever contains the floor; a sector with no top/wall/air point
        // simply has no spawn point and the Director tries the next lane.
        string[] order = flies ? new[] { "air" } : hop ? new[] { "top" } : StrataOrder(front, rec, r());
        if (Array.IndexOf(order, "floor") >= 0) order = Array.FindAll(order, k => k != "floor");
        float floor = factory.FloorY;
        float chest = Mathf.Max(head.y - 0.3f, floor + 1.0f);
        for (int attempt = 0; attempt < 10; attempt++)
        {
            float yaw = Mathf.Lerp(lo, hi, r());
            if (yaw > 180f) yaw -= 360f;
            if (attempt < 6 && lastYaw < 900f && Mathf.Abs(Mathf.DeltaAngle(yaw, lastYaw)) < 15f) continue;
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * fwd;
            float roomM = noRoomDepth;
            if (roomUp)
            {
                Vector3 o = horde().TransformPoint(new Vector3(head.x, chest, head.z));
                roomM = Physics.Raycast(o, horde().TransformDirection(dir), out RaycastHit hit, wantMax + 0.5f, RoomScene.Mask, QueryTriggerInteraction.Ignore)
                    ? hit.distance : wantMax + 0.5f;
            }
            float wanted = Mathf.Lerp(wantMin, wantMax, r());
            foreach (string k in order)
            {
                Plan p = TryKind(k, rec, crawl, witch, head, dir, yaw, lo, hi, minM, wanted, wantMax, roomM, floor, chest, r);
                if (p == null) continue;
                p.Rec = rec;
                p.Crawl = crawl;
                p.Witch = witch;
                p.Yaw = yaw;
                p.Wanted = wanted;
                p.RoomM = roomM;
                p.Dist = Flat(p.P - head);
                p.SizeK = rec != null && rec.size > 0f ? rec.size : 1f;
                p.Who = rec != null ? $"Ghost {rec.id:000} {rec.name}" : crawl ? "Ghost crawler" : "Ghost";
                p.Linger = wallLingerS * (1f + r());
                plan = p;
                return true;
            }
        }
        return false;
    }

    Transform horde() => factory.Horde;

    /// <summary>Brief 75 (the founder, 2 Dec: "there is no ghost right now, nothing is going on, where is the intro"):
    /// the first lure can NEVER fail to appear — a dead-ahead air point 2.2 m out at eye height, no room query at
    /// all. The lane planner can refuse every lane in an odd room; the game's "Grab one." moment must still happen.</summary>
    public Plan PlanLureDeadAhead(Bestiary.Record rec, bool crawl, Func<float> r)
    {
        Vector3 head = factory.HeadLocal;
        Vector3 fwd = factory.FrameForwardLocal; fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        float floor = factory.FloorY;
        const float d = 2.2f;
        float alt = Mathf.Clamp(head.y - floor - 0.3f, 0.9f, 1.7f);
        Vector3 p = new Vector3(head.x + fwd.x * d, floor + alt, head.z + fwd.z * d);
        Plan plan = new Plan { Kind = "air", P = p, TearAt = p - Vector3.up * 0.1f, Alt = alt };
        plan.Rec = rec;
        plan.Crawl = crawl;
        plan.Witch = false;
        plan.Yaw = 0f;
        plan.Wanted = d;
        plan.RoomM = d;
        plan.Dist = d;
        plan.SizeK = rec != null && rec.size > 0f ? rec.size : 1f;
        plan.Who = rec != null ? $"Ghost {rec.id:000} {rec.name}" : "Ghost";
        plan.Linger = wallLingerS * (1f + r());
        return plan;
    }

    Plan TryKind(string kind, Bestiary.Record rec, bool crawl, bool witch, Vector3 head, Vector3 dir, float yaw, float lo, float hi,
                 float minM, float wanted, float wantMax, float roomM, float floor, float chest, Func<float> r)
    {
        switch (kind)
        {
            case "air":
            {
                float d = Mathf.Min(wanted, roomM - 0.4f);
                if (d < minM) return null;
                float alt = witch ? Mathf.Lerp(1.4f, 1.8f, r()) : Mathf.Clamp(head.y - floor - Mathf.Lerp(0.15f, 0.45f, r()), 0.8f, 1.9f);
                Vector3 p = new Vector3(head.x + dir.x * d, floor + alt, head.z + dir.z * d);
                return new Plan { Kind = "air", P = p, TearAt = p - Vector3.up * 0.1f, Alt = alt };
            }
            case "floor":
            {
                float d = Mathf.Min(wanted, roomM - 0.35f);
                if (d < minM) return null;
                Vector3 p = new Vector3(head.x + dir.x * d, floor, head.z + dir.z * d);
                RoomSurface g = factory.GroundSurface(new Vector3(p.x, floor + 0.5f, p.z));
                if (g.Normal.y < 0.9f || Mathf.Abs(g.Point.y - floor) > 0.05f) return null; // furniture there: not the floor
                p.y = g.Point.y;
                return new Plan { Kind = "floor", P = p, TearAt = p, Up = Vector3.up };
            }
            case "top":
            {
                float half = Mathf.Max(12f, (hi - lo) * 0.5f);
                if (!room.TryPickTop(head, dir, half, minM, Mathf.Min(wantMax, roomM + 0.3f), r, out Vector3 p, out Vector3 up)) return null;
                float py = Vector3.SignedAngle(factory.HeadForwardLocal.x * Vector3.right + factory.HeadForwardLocal.z * Vector3.forward,
                                               new Vector3(p.x - head.x, 0f, p.z - head.z), Vector3.up);
                if (!InRange(py, lo - 5f, hi + 5f)) return null;
                return new Plan { Kind = "top", P = p, TearAt = p, Up = up };
            }
            case "ceiling":
            case "hang":
            {
                float d = Mathf.Min(wanted, roomM - 0.5f);
                if (d < minM) return null;
                Vector3 p = new Vector3(head.x + dir.x * d, head.y, head.z + dir.z * d);
                if (!room.CeilingAt(p, out float y)) return null;
                if (kind == "ceiling")
                {
                    p.y = y;
                    return new Plan { Kind = "ceiling", P = p, TearAt = p - Vector3.up * 0.3f, Up = Vector3.down };
                }
                float feet = Mathf.Min(head.y + 0.5f * factory.GhostHeightM * (rec != null && rec.size > 0f ? rec.size : 1f), y - 0.1f);
                Vector3 anchor = new Vector3(p.x, y, p.z);
                p.y = feet;
                return new Plan { Kind = "hang", P = p, TearAt = p, Anchor = anchor, Rope = y - feet };
            }
            default: // wall, emerge, lowwall, lowemerge
            {
                if (room.WallCount == 0) return null;
                Vector3 eye = horde().TransformPoint(new Vector3(head.x, chest, head.z));
                if (!room.GazeOnWall(eye, horde().TransformDirection(dir), out Vector3 wp, out Vector3 wn, out _, wantMax + 0.5f)) return null;
                wp = horde().InverseTransformPoint(wp);
                wn = horde().InverseTransformDirection(wn);
                if (Flat(wp - head) < minM) return null;
                bool low = kind.StartsWith("low");
                float y = low ? floor + Mathf.Lerp(0.2f, 0.5f, r()) : floor + Mathf.Lerp(0.5f, Mathf.Max(0.6f, Mathf.Min(1.7f, head.y - floor - 0.1f)), r());
                Vector3 p = room.ClampOnWall(wp, wn, new Vector3(wp.x, y, wp.z)) + wn * 0.005f;
                if (room.ArtAhead(p, 0.04f, out _)) return null;
                bool crack = kind.EndsWith("emerge") && factory.CanRise(rec, crawl) && r() < 0.6f;
                return new Plan { Kind = crack ? "wall crack" : "wall", P = p, N = wn, TearAt = p + wn * 0.02f };
            }
        }
    }

    static bool InRange(float yaw, float lo, float hi)
    {
        if (hi > 180f) return yaw >= lo || yaw <= hi - 360f; // the behind sector wraps
        return yaw >= lo && yaw <= hi;
    }

    /// <summary>Brief 44: the tear is open: the ghost steps out of it (factory.Spawn, which still enforces the cap).</summary>
    public Ghost ExecutePlan(Plan plan)
    {
        if (plan == null) return null;
        Func<float> r = rnd.Next;
        float speedMul = SpeedFor(Wave) * (plan.Role == "Tease" ? 0.75f : 1f);
        Bestiary.Record rec = plan.Rec;
        string src = "director " + plan.Kind + " " + plan.Sector.ToLowerInvariant();
        bool ok;
        switch (plan.Kind)
        {
            case "air": ok = factory.Spawn(plan.P, speedMul, rec, false, r, Vector3.up, false, plan.Lure, src); break;
            case "floor": ok = factory.Spawn(plan.P, speedMul, rec, plan.Crawl, r, Vector3.up, false, plan.Lure, src); break;
            case "wall": ok = factory.Spawn(plan.P, speedMul, rec, plan.Crawl, r, plan.N, false, plan.Lure, src); break;
            case "wall crack": ok = factory.Spawn(plan.P, speedMul, rec, plan.Crawl, r, Vector3.up, false, plan.Lure, src, plan.N); break;
            case "top": ok = factory.Spawn(plan.P, speedMul, rec, plan.Crawl, r, plan.Up, false, plan.Lure, src); break;
            case "ceiling": ok = factory.Spawn(plan.P, speedMul, rec, plan.Crawl, r, Vector3.down, false, plan.Lure, src); break;
            case "hang": ok = factory.Spawn(plan.P, speedMul, rec, plan.Crawl, r, Vector3.up, false, plan.Lure, src); break;
            default: ok = false; break;
        }
        if (!ok) return null;
        Ghost g = factory.LastSpawned;
        switch (plan.Kind)
        {
            case "air":
                if (plan.Witch) g.Ride(plan.Alt, Mathf.Max(1.4f, plan.Dist * 0.6f), r() < 0.5f);
                else g.HoverAt(plan.Alt);
                break;
            case "wall": g.OnWall(plan.N, plan.Linger); break;
            case "top": g.PerchFor(2f + 3f * r()); break;
            case "ceiling": g.OnCeiling(plan.Linger); break;
            case "hang": g.HangFrom(plan.Anchor, plan.Rope, hangMaxS * (1f + 0.6f * r())); break;
        }
        Count(plan.Kind);
        spawnDist.Add(Flat(g.transform.position - factory.HeadWorld));
        lastSpawn = plan.P;
        hasLast = true;
        lastAngle = Mathf.Atan2(plan.P.z - factory.HeadLocal.z, plan.P.x - factory.HeadLocal.x);
        // brief 29: about one in three is smug, the five mini-bosses always (never the lure, never the Tease's easy one)
        if (rec != null && !plan.Crawl && !plan.Lure && plan.Role != "Tease" && (rec.MiniBoss || r() < smugShare))
        {
            g.MakeSmug();
            smugSpawned++;
            Debug.Log($"[GOLIATH smug] {g.name} spawns SMUG{(rec.MiniBoss ? " (a mini-boss: always)" : "")}: \"{rec.excuse}\"");
        }
        return g;
    }
}

/// <summary>web combat.ts mulberry32, bit for bit: a 32-bit state, floats in [0, 1).</summary>
public class Mulberry32
{
    uint a;

    public Mulberry32(uint seed)
    {
        a = seed;
    }

    public float Next()
    {
        unchecked
        {
            a += 0x6d2b79f5u;
            uint t = a;
            t = (t ^ (t >> 15)) * (t | 1u);
            t ^= t + (t ^ (t >> 7)) * (t | 61u);
            return Math.Min((float)((t ^ (t >> 14)) / 4294967296.0), 0.99999994f);
        }
    }
}
