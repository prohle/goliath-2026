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
    [Tooltip("Never spawn closer than this to the player (horizontal metres).")]
    [SerializeField] float minSpawnM = 0.6f;
    [Tooltip("Fallback ring (no scene model): near spawns at 1-2 m, the rest at 2-3 m, on the floor.")]
    [SerializeField] float ringMinM = 1f;
    [SerializeField] float ringMaxM = 3f;
    [Tooltip("Ring fallback only: crawlers come from this arc in front of where the head looks.")]
    [SerializeField] float crawlerFrontArcDeg = 60f;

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

    public int Wave { get; private set; }
    public bool Running { get; private set; }
    /// <summary>Ghosts of the current wave still alive or unspawned.</summary>
    public int Remaining => size - spawned + alive;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        room = GetComponent<RoomScene>();
    }

    public void Begin()
    {
        Wave = 0;
        cursor = 0;
        alive = 0;
        pause = 0f;
        Running = true;
        NextWave();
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
        Wave++;
        size = waveBase + wavePerN * Wave;
        spawned = 0;
        clock = 0f;
        rnd = new Mulberry32((uint)Wave);
    }

    float SpawnTimeMs(int i) => i * Wave * spawnSecondsPerWave * 1000f / size;

    void Update()
    {
        if (!Running) return;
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
            SpawnOne();
        }
        if (spawned == size && alive <= 0) pause = wavePauseMs;
    }

    void SpawnOne()
    {
        Func<float> r = rnd.Next;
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
        bool fromRoom = room != null && room.TryPickSpawn(head, r, nearShare, nearM, minSpawnM, out p, out _, out up);
        if (!fromRoom)
        {
            Vector3 fwd = factory.HeadForwardLocal;
            float a = front
                ? Mathf.Atan2(fwd.z, fwd.x) + (r() - 0.5f) * crawlerFrontArcDeg * Mathf.Deg2Rad
                : r() * Mathf.PI * 2f;
            float mid = Mathf.Clamp(nearM, ringMinM, ringMaxM);
            float radius = r() < nearShare ? Mathf.Lerp(ringMinM, mid, r()) : Mathf.Lerp(mid, ringMaxM, r());
            p = new Vector3(head.x + Mathf.Cos(a) * radius, factory.FloorY, head.z + Mathf.Sin(a) * radius);
        }
        if (!loggedSource || fromRoom != lastFromRoom)
        {
            loggedSource = true;
            lastFromRoom = fromRoom;
            Debug.Log("WaveManager: spawning from " + (fromRoom
                ? (room.MeshMode ? "the room mesh's boundary edges (mode mesh)" : "the room's scene edges (mode boxes)")
                : "the floor ring (mode ring)") + ".");
        }
        if (!factory.Spawn(p, Mathf.Pow(speedGrowth, Wave - 1), rec, crawl, r, up)) Killed(); // over capacity: never existed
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
