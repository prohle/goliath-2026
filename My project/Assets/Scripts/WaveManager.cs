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
    [SerializeField] float lureDelayS = 2f;
    [SerializeField] float lureEveryS = 0.9f;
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

    GhostFactory factory;
    RoomScene room;
    bool loggedSource;
    bool lastFromRoom;
    Mulberry32 rnd = new Mulberry32(1);
    int cursor; // next bestiary index, 0-based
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

    void Count(string kind)
    {
        mix.TryGetValue(kind, out int n);
        mix[kind] = n + 1;
    }

    public int Wave { get; private set; }
    public bool Running { get; private set; }
    /// <summary>Ghosts of the current wave still alive or unspawned.</summary>
    public int Remaining => size - spawned + alive;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        room = GetComponent<RoomScene>();
    }

    /// <summary>Start wave 1. adopt: ghosts already on the board (the lure, or the one in the hand on a
    /// restart) that count as wave 1's first spawns.</summary>
    public void Begin(int adopt = 0)
    {
        Wave = 0;
        pause = 0f;
        lureLeft = 0;
        Running = true;
        NextWave();
        spawned = Mathf.Min(adopt, size);
        alive = adopt;
    }

    /// <summary>Brief 26, the perf soak (FrameStats): start straight at wave n.</summary>
    public void BeginAt(int n)
    {
        Begin();
        Wave = Mathf.Max(n, 1) - 1;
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
        string last = "";
        foreach (var kv in mix) last += $"{(last.Length > 0 ? ", " : "")}{kv.Key} {kv.Value}";
        if (Wave > 0) Debug.Log($"[GOLIATH wave] wave {Wave} actual mix: {(last.Length > 0 ? last : "nothing spawned")}");
        mix.Clear();
        Wave++;
        size = waveBase + wavePerN * Wave;
        spawned = 0;
        clock = 0f;
        rnd = new Mulberry32((uint)Wave);
        bool walls = room != null && room.Ready && room.WallCount > 0;
        Debug.Log($"[GOLIATH wave] wave {Wave} starts: {size} ghosts over {Wave * spawnSecondsPerWave:F0} s, march x{SpeedFor(Wave):F2}, " +
                  $"climbers/perches x{ClimbFor(Wave):F2} (furniture {Mathf.Min(topShare * ClimbFor(Wave), 0.8f) * 100f:F0}%, crawlers on walls/ceiling " +
                  $"{Mathf.Min((crawlerWallShare + crawlerCeilingShare) * ClimbFor(Wave), 0.95f) * 100f:F0}%), risers {RiserFor(Wave) * 100f:F0}%" +
                  $"{(walls ? $" ({crackShare * 100f:F0}% of them from wall cracks)" : " (no walls: floor only)")}, room {(room != null ? room.Source : "none")}; " +
                  "smug share: brief 29 not landed");
    }

    float SpawnTimeMs(int i) => i * Wave * spawnSecondsPerWave * 1000f / size;

    void Update()
    {
        if (!Running)
        {
            if (lureLeft <= 0) return;
            lureClock += Mathf.Min(Time.deltaTime, 0.05f);
            if (lureClock < 0f) return;
            lureClock -= lureEveryS;
            lureLeft--;
            SpawnLure(lureCount - 1 - lureLeft);
            return;
        }
        float dtMs = Mathf.Min(Time.deltaTime * 1000f, 50f); // web main loop caps dt at 50 ms
        if (pause > 0f)
        {
            pause -= dtMs;
            if (pause <= 0f) NextWave();
            return;
        }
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
        Bestiary.Record rec = null;
        for (int tries = 0; tries < 6 && all.Length > 0; tries++)
        {
            rec = all[cursor % all.Length];
            cursor = (cursor + 1) % all.Length;
            if (rec.archetype != "crawler") break;
        }
        Vector3 head = factory.HeadLocal;
        Vector3 fwd = factory.HeadForwardLocal;
        float side = i == 0 ? 0f : (i % 2 == 1 ? -1f : 1f) * ((i + 1) / 2);
        Vector3 dir = Quaternion.Euler(0f, side * lureFanDeg, 0f) * fwd;
        // Brief 31: the second lure stands on a furniture top in view when there is one, waving from it.
        if (i == 1 && room != null && room.TryPickTop(head, fwd, 35f, 0.4f, 2.2f, lureRnd.Next, out Vector3 top, out Vector3 topUp) &&
            factory.Spawn(top, 1f, rec, false, lureRnd.Next, topUp, false, true, "gaze furniture"))
        {
            factory.LastSpawned.PerchFor(1e5f);
            lastSpawn = top;
            hasLast = true;
            return;
        }
        // Brief 35: the third lure pulls itself out of a crack in a wall in view, when there is one.
        if (i == 2 && room != null && room.WallCount > 0 && factory.CanRise(rec, false))
        {
            for (int k = 0; k < 6; k++)
            {
                if (!room.TryPickSeam(head, lureRnd.Next, 0.8f, 2.6f, out Vector3 seam, out Vector3 wallN)) break;
                Vector3 to = seam - head;
                to.y = 0f;
                if (Vector3.Angle(to, fwd) > 40f) continue;
                if (factory.Spawn(seam, 1f, rec, false, lureRnd.Next, Vector3.up, false, true, "gaze crack", wallN))
                {
                    lastSpawn = seam;
                    hasLast = true;
                    return;
                }
            }
        }
        // Far end of the range, so all three are in view (0.7 m from a standing eye is under the view's bottom
        // edge); they walk in as the player looks down (GhostFactory.LureReachM).
        float d = Mathf.Lerp(Mathf.Lerp(lureMinM, lureMaxM, 0.8f), lureMaxM, lureRnd.Next());
        float floor = factory.FloorY;
        Vector3 p = new Vector3(head.x + dir.x * d, floor, head.z + dir.z * d);
        RoomSurface g = factory.GroundSurface(new Vector3(p.x, floor + 1.5f, p.z));
        if (g.Point.y < head.y - 0.3f) p.y = g.Point.y; // a table top in reach is fine; a ceiling hit is not
        lastSpawn = p;
        hasLast = true;
        // Brief 35: the centre lure climbs out of the floor through its mound, in view, so the founder sees a riser first.
        bool rise = i == 0 && Mathf.Abs(p.y - floor) < 0.03f && g.Normal.y > 0.9f && factory.CanRise(rec, false);
        factory.Spawn(p, 1f, rec, false, lureRnd.Next, g.Normal, rise, true, rise ? "gaze riser" : "gaze");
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
                if (!fixedAt && !room.TryPickWall(head, r, 0.6f, 3f, head.y + 0.25f, out p, out n)) return false;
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
                factory.LastSpawned.PerchFor(linger > 0f ? linger : (specimen ? 4f + 6f * r() : 1.5f + 3f * r()));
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
        bool front = crawl || (rec != null && rec.archetype == "crawler");
        Vector3 head = factory.HeadLocal;
        Vector3 p = default;
        Vector3 up = Vector3.up;
        string theme = rec != null ? rec.theme : "";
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
