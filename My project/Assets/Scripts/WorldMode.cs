using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Brief 48 (brief 45's scope), the ghost world: a full-VR mode beside the passthrough room. A haunted cathedral
/// is built once, procedurally, from primitives (no assets, no textures): floor flags with a worn carpet runner,
/// block-course walls, columbarium niches with urns, skulls and candles, an arcade of pointed arches on octagonal
/// pillars, pews, an altar on three steps, plinths with candelabra, three chandeliers, a beamed ceiling, pointed
/// windows with fog shafts, drifting motes. Authored terrain only: the same shapes become the room RoomScene
/// hands the ghosts (walls, a ceiling, pews / steps / altar / plinths / pillar bases as climbable furniture), so
/// they spawn on the pews and ledges and walk and climb exactly as in a scanned room. No scan, ever.
///
/// Cost: four draw calls (stone, flames, shafts, motes), about 25k vertices, no realtime light or shadow, no
/// post-processing, no texture. All the lighting is baked into vertex colours at build time (ambient, cold window
/// pools, every candle); the share of that light that came from candles rides in the vertex alpha so ONE global
/// flicker value (GOLIATH/World, _Flicker) makes every candle-lit surface breathe. Fog is per-vertex distance and
/// height fog in the same shader. Rim contrast: the hall is dark near, the fog and the far window glow pale, so
/// the ghosts that come down the nave read as black silhouettes against the light.
///
/// ON: the passthrough layer is hidden and the camera clears to the fog colour (the world is opaque), the hall is
/// placed so the nave runs the way the head faces, the room becomes the hall, live ghosts sink away (logged), the
/// hands go REAL (RealHands). OFF: passthrough returns, the hall hides, the scanned (or depth) room is rebuilt.
/// Add to the Goliath root next to RoomScene and GhostFactory.
/// </summary>
public partial class WorldMode : MonoBehaviour
{
    public static WorldMode Instance;
    /// <summary>True while the ghost world is the room.</summary>
    public static bool On;
    /// <summary>Raised after every change (true = WORLD on).</summary>
    public static event Action<bool> Changed;

    [Tooltip("The hall is built this long after launch, so the one-off build hitch lands before play, not in it.")]
    [SerializeField] float prebuildAtS = 2.5f;

    // The hall in local metres: x across, z down the nave (the player stands at the origin, the altar is far
    // ahead, the entrance behind), y up.
    // Brief 49: per setting (WorldSettings.cs); these are the cathedral's (setting 0). WallH: the perimeter the ghosts
    // climb (an outdoor arena's fence or bulwark is lower than its sky); Ceiling false: open sky.
    float HalfW = 5f, ZBack = -5f, ZFar = 21f, Hgt = 4.2f, WallH = 4.2f;
    bool Ceiling = true;
    Color Fog = new Color(0.13f, 0.15f, 0.2f, 1f);
    Vector4 fogP = new Vector4(0.085f, 0.6f, 0f, 0.93f);
    Color ambC = new Color(0.07f, 0.08f, 0.115f), moonC = new Color(0.08f, 0.1f, 0.17f);
    Vector3 moonDir = new Vector3(0.25f, 0.7f, 0.65f).normalized;
    Vector4 drift = new Vector4(0f, 4f, 0.011f, 0f); // the motes: x fall m/s, y wrap height, z size, w base y
    Color moteC = new Color(150f / 255f, 140f / 255f, 110f / 255f);
    int moteN = 150;

    /// <summary>Brief 49: one built arena (0 the cathedral, 1-10 the story settings), cached once built.</summary>
    sealed class Arena
    {
        public int Index;
        public string Name;
        public Transform Root;
        public Material Stone, Flame, Shaft, Mote, Water, Sky;
        public List<LocalBox> Boxes;
        public float HalfW, ZBack, ZFar, Hgt, WallH;
        public bool Ceiling;
        public Color Fog;
        public Vector4 FogP;
        public int Verts, Tris, Draws, Flames, Lamps;
        public float Ms;
    }
    readonly Dictionary<int, Arena> arenas = new Dictionary<int, Arena>();
    Arena arena;
    /// <summary>Brief 49: the arena shown when the world is ON (0 the cathedral, 1-10 the story settings).</summary>
    public int Current { get; private set; }
    /// <summary>Brief 49: the arena's display name.</summary>
    public string CurrentName => arena != null ? arena.Name : "the cathedral";

    struct Lamp
    {
        public Vector3 P;
        public Color C;
        public float Range;
        public bool Candle;
    }

    struct LocalBox
    {
        public Vector2 C, Half;
        public float Top;
        public SurfaceLabel Label;
    }

    struct Niche
    {
        public Vector3 P; // on the wall plane
        public Vector3 N; // into the hall
        public Vector3 Along;
        public int Kind;  // 0 empty, 1 urn, 2 skull, 3 candle
    }

    sealed class Geo
    {
        public readonly List<Vector3> V = new List<Vector3>(8192);
        public readonly List<Color32> C = new List<Color32>(8192);
        public readonly List<Vector2> UV = new List<Vector2>(8192);
        public readonly List<int> T = new List<int>(16384);

        public int Add(Vector3 p, Color32 c, Vector2 uv)
        {
            V.Add(p);
            C.Add(c);
            UV.Add(uv);
            return V.Count - 1;
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(V);
            m.SetColors(C);
            m.SetUVs(0, UV);
            m.SetTriangles(T, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    RoomScene room;
    GhostFactory factory;
    Transform root;
    /// <summary>Brief 78: the next PlaceRoot faces the player's own gaze (the opening), then clears. Gameplay keeps the play frame.</summary>
    public static bool FacePlayerOnce;
    Material stoneMat, flameMat, shaftMat, moteMat;
    bool built;
    bool buildQueued;
    int stoneVerts, stoneTris, drawCalls;
    float buildMs;
    OVRPassthroughLayer passthrough;
    bool passthroughWasHidden;
    Color eyeBackground;
    CameraClearFlags eyeClear;
    bool eyeSaved;

    readonly List<Lamp> lamps = new List<Lamp>();
    List<LocalBox> boxes = new List<LocalBox>();
    readonly List<Vector4> flames = new List<Vector4>();   // xyz base, w scale
    readonly List<Vector4> waxes = new List<Vector4>();    // xyz base, w height
    readonly List<Niche> niches = new List<Niche>();
    System.Random rnd;

    float Rf() => (float)rnd.NextDouble();

    void Awake()
    {
        Instance = this;
        On = false;
        room = GetComponent<RoomScene>();
        factory = GetComponent<GhostFactory>();
    }

    void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            On = false;
        }
    }

    void Update()
    {
        if (!built && !buildQueued && Time.realtimeSinceStartup > prebuildAtS) buildQueued = true;
        if (buildQueued && !built)
        {
            Build();
            return;
        }
        if (!directorHooked && factory != null && factory.Director != null)
        {
            directorHooked = true;
            factory.Director.SceneEnded += OnSceneEnded;
        }
        if (!On && Time.unscaledTime >= nextBgCheck) GuardPassthrough();
        if (!On || stoneMat == null) return;
        float t = Time.time;
        float f = 1f + 0.18f * (2f * Mathf.PerlinNoise(t * 5f, 1.7f) - 1f) + 0.05f * Mathf.Sin(t * 31f);
        if (Mathf.PerlinNoise(t * 0.7f, 9.1f) > 0.82f) f -= 0.12f; // a gust: every candle ducks together
        stoneMat.SetFloat("_Flicker", f);
        flameMat.SetFloat("_Flicker", f);
        Flicker = f;
        if (stageFog != lastStageFog)
        {
            lastStageFog = stageFog;
            Vector4 fp = fogBase;
            fp.x *= stageFog;
            fp.w = stageFog > 1f ? Mathf.Lerp(fogBase.w, 1f, Mathf.Clamp01((stageFog - 1f) / 4f)) : fogBase.w;
            foreach (Material m in new[] { stoneMat, flameMat, arena != null ? arena.Water : null })
                if (m != null) m.SetVector("_FogParams", fp);
        }
    }
    float lastStageFog = 1f;
    /// <summary>Brief 53: the candles' shared flicker this frame (Cinematic carries it onto the ghosts).</summary>
    public float Flicker { get; private set; } = 1f;
    Vector4 igniteW = new Vector4(0f, 0f, 0f, -1f);

    // ------------------------------------------------------------------------------------------------
    // the switch
    // ------------------------------------------------------------------------------------------------

    /// <summary>Switch the ghost world on or off. Logs "[GOLIATH world] ..." every time.</summary>
    public void SetOn(bool on, string why)
    {
        if (room == null) room = GetComponent<RoomScene>();
        if (factory == null) factory = GetComponent<GhostFactory>();
        if (on == On && (!on || (room != null && room.WorldRoom)))
        {
            Debug.Log($"[GOLIATH world] {(on ? "ON" : "OFF")} requested again ({why}): no change");
            return;
        }
        float t0 = Time.realtimeSinceStartup;
        if (on)
        {
            if (room == null)
            {
                Debug.LogError("[GOLIATH world] no RoomScene on this object: the ghost world cannot become the room");
                return;
            }
            if (!built) Build();
            Use(Current);
            PlaceRoot();
            int alive = DismissGhosts();
            On = true;
            LocalToWorld(out List<RoomScene.DepthWall> walls, out List<RoomScene.WorldBox> wb, out float floorY);
            bool ok = room.ApplyWorld(floorY, walls, Ceiling, floorY + Hgt, wb, $"{CurrentName} {HalfW * 2f:F0} x {ZFar - ZBack:F0} m, {boxes.Count} furniture boxes");
            if (!ok)
            {
                On = false;
                root.gameObject.SetActive(false);
                SetPassthrough(true); // brief 55: a refused switch (or a SELECT from an arena) must never leave the eyes on black
                Debug.LogError("[GOLIATH world] ApplyWorld refused the authored room: world stays OFF, passthrough restored");
                return;
            }
            root.gameObject.SetActive(true);
            SetPassthrough(false);
            RealHands rh = RealHands.Instance;
            if (rh != null) rh.OnWorldChanged(true);
            Debug.Log($"[GOLIATH world] ON ({why}): {CurrentName} (arena {Current}) at {root.position:F2} yaw {root.eulerAngles.y:F0}, passthrough hidden, " +
                      $"{alive} live ghosts dismissed, room rebuilt as world ({room.WallCount} walls, {room.ObstacleCount} furniture, {room.EdgeCount} spawn edges), " +
                      $"hands {RealHands.Look}, switched in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms");
            Changed?.Invoke(true);
        }
        else
        {
            int alive = DismissGhosts();
            On = false;
            if (root != null) root.gameObject.SetActive(false);
            SetPassthrough(true);
            if (room != null) room.ClearWorld(why);
            RealHands rh = RealHands.Instance;
            if (rh != null) rh.OnWorldChanged(false);
            Debug.Log($"[GOLIATH world] OFF ({why}): passthrough back, hall hidden, {alive} live ghosts dismissed, " +
                      $"room {(room != null ? room.Source : "?")} (RoomRead {(room != null && room.RoomRead)}), hands {RealHands.Look}, " +
                      $"switched in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms");
            Changed?.Invoke(false);
        }
    }

    int DismissGhosts()
    {
        int n = 0;
        if (factory == null) return 0;
        foreach (Ghost g in factory.Live)
            if (g != null && g.Alive) n++;
        factory.Dismiss(null);
        return n;
    }

    void SetPassthrough(bool shown)
    {
        if (passthrough == null) passthrough = FindAnyObjectByType<OVRPassthroughLayer>();
        Camera eye = Camera.main;
        if (!shown)
        {
            if (passthrough != null)
            {
                if (!passthroughSaved) passthroughWasHidden = passthrough.hidden; // brief 49: a second arena must not save "hidden"
                passthroughSaved = true;
                passthrough.hidden = true;
            }
            if (eye != null)
            {
                if (!eyeSaved)
                {
                    eyeBackground = eye.backgroundColor;
                    eyeClear = eye.clearFlags;
                    eyeSaved = true;
                }
                eye.clearFlags = CameraClearFlags.SolidColor;
                eye.backgroundColor = new Color(Fog.r * 0.5f, Fog.g * 0.5f, Fog.b * 0.5f, 1f); // alpha 1: no passthrough mask
            }
        }
        else
        {
            if (passthrough != null) passthrough.hidden = passthroughWasHidden;
            passthroughSaved = false;
            if (eye != null && eyeSaved)
            {
                eye.clearFlags = eyeClear;
                eye.backgroundColor = eyeBackground;
            }
        }
    }

    static float TrackingFloor()
    {
        OVRCameraRig rig = FindFirstObjectByType<OVRCameraRig>();
        return rig != null && rig.trackingSpace != null ? rig.trackingSpace.position.y : 0f;
    }

    /// <summary>The hall's origin goes under the head, its nave along the way the head faces.</summary>
    void PlaceRoot()
    {
        Camera eye = Camera.main;
        Vector3 p = eye != null ? eye.transform.position : Vector3.zero;
        // Brief 78 (the founder, 3 Dec: "the user does not seat in the middle so point of view is off"): the opening
        // belongs to where the player actually IS and LOOKS — a one-shot flag from StoryMode makes the nave run
        // along the player's own gaze instead of the room's derived middle. Gameplay keeps brief 58's frame pinning.
        Vector3 f = FacePlayerOnce && eye != null ? eye.transform.forward
                  : PlayFrame.Valid ? PlayFrame.Forward : eye != null ? eye.transform.forward : Vector3.forward; // brief 58: the nave runs along the play frame
        FacePlayerOnce = false;
        f.y = 0f;
        if (f.sqrMagnitude < 0.05f && eye != null)
        {
            f = eye.transform.up;
            f.y = 0f;
        }
        if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
        float fy = TrackingFloor();
        root.SetPositionAndRotation(new Vector3(p.x, fy, p.z), Quaternion.LookRotation(f.normalized, Vector3.up));
        rootAt = root.position;
        dollyM = 0f;
        travelM = 0f;
        stageFog = 1f;
        lastStageFog = -1f;
        foreach (Material m in new[] { stoneMat, flameMat })
            if (m != null) m.SetVector("_Ignite", new Vector4(0f, 0f, 0f, -1f));
        Vector4 fp = new Vector4(fogP.x, fogP.y, fy, fogP.w);
        foreach (Material m in new[] { stoneMat, flameMat, arena != null ? arena.Water : null })
        {
            if (m == null) continue;
            m.SetVector("_FogParams", fp);
            m.SetColor("_FogColor", Fog);
        }
        fogBase = fp;
    }

    void LocalToWorld(out List<RoomScene.DepthWall> walls, out List<RoomScene.WorldBox> wb, out float floorY)
    {
        floorY = root.position.y;
        walls = new List<RoomScene.DepthWall>(4);
        (Vector3 a, Vector3 b, Vector3 n)[] w =
        {
            (new Vector3(-HalfW, 0f, ZBack), new Vector3(-HalfW, 0f, ZFar), Vector3.right),
            (new Vector3(HalfW, 0f, ZFar), new Vector3(HalfW, 0f, ZBack), Vector3.left),
            (new Vector3(HalfW, 0f, ZBack), new Vector3(-HalfW, 0f, ZBack), Vector3.forward),
            (new Vector3(-HalfW, 0f, ZFar), new Vector3(HalfW, 0f, ZFar), Vector3.back),
        };
        foreach (var s in w)
            walls.Add(new RoomScene.DepthWall { A = root.TransformPoint(s.a), B = root.TransformPoint(s.b), Normal = root.TransformDirection(s.n), Height = WallH });
        Vector3 right = root.right;
        float yaw = Mathf.Atan2(right.z, right.x);
        wb = new List<RoomScene.WorldBox>(boxes.Count);
        foreach (LocalBox b in boxes)
        {
            Vector3 c = root.TransformPoint(new Vector3(b.C.x, 0f, b.C.y));
            wb.Add(new RoomScene.WorldBox { C = new Vector2(c.x, c.z), Yaw = yaw, Half = b.Half, Top = floorY + b.Top, Label = b.Label });
        }
    }

    // ------------------------------------------------------------------------------------------------
    // the soak
    // ------------------------------------------------------------------------------------------------

    /// <summary>Brief 48 soak: the world on, three in-app screenshots (REAL, GHOST and OFF hands), the room census,
    /// an off/on cycle proving the room rebuilds, and the world left ON.</summary>
    public IEnumerator SoakWorld()
    {
        Debug.Log("[GOLIATH world] SOAK start: world on, 3 photos, hand looks, surface census, off/on cycle, world left ON");
        SetOn(true, "soak");
        yield return new WaitForSeconds(2f);
        LogSurfaces("soak, world on");
        RealHands rh = RealHands.Instance;
        HandLook[] looks = { HandLook.Real, HandLook.Ghost, HandLook.Off };
        for (int i = 1; i <= 3; i++)
        {
            if (rh != null) rh.SetLook(looks[i - 1], "soak photo " + i);
            else Debug.Log("[GOLIATH hands] soak: RealHands is not on the Goliath root; look " + looks[i - 1] + " skipped");
            yield return new WaitForSeconds(1.2f);
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(Application.persistentDataPath, $"b48-world-{i}.png");
            try
            {
                ScreenCapture.CaptureScreenshot(path);
                Debug.Log($"[GOLIATH world] photo {i}/3: {path} (hands {RealHands.Look}, {(room != null ? room.Source : "?")} room, {(factory != null ? factory.Live.Count : 0)} ghosts live)");
            }
            catch (Exception e)
            {
                Debug.Log($"[GOLIATH world] photo {i}/3 failed: {e.Message}");
            }
            yield return new WaitForSeconds(0.8f);
        }
        SetOn(false, "soak cycle");
        yield return new WaitForSeconds(1.5f);
        LogSurfaces("soak, world off");
        SetOn(true, "soak cycle");
        yield return new WaitForSeconds(1.5f);
        if (rh != null) rh.SetLook(HandLook.Real, "soak end");
        LogSurfaces("soak, world on again");
        Debug.Log($"[GOLIATH world] SOAK done: world {(On ? "ON" : "OFF")} for the rest of the soak ({stoneVerts} stone vertices, {stoneTris} triangles, {drawCalls} draw calls, built in {buildMs:F0} ms)");
    }

    void LogSurfaces(string when)
    {
        if (room == null) return;
        Debug.Log($"[GOLIATH world] surfaces ({when}): room source {room.Source}, {room.WallCount} walls, {room.ObstacleCount} furniture, " +
                  $"{room.EdgeCount} spawn edges, ceiling {(room.HasCeiling ? "yes" : "no")}, RoomRead {room.RoomRead} ({room.RoomReadWhy})");
    }

    // ------------------------------------------------------------------------------------------------
    // the build
    // ------------------------------------------------------------------------------------------------

    void Build()
    {
        if (built) return;
        BuildArena(0);
        built = true;
        Use(Current);
    }

    /// <summary>Brief 49: build arena s once (0 the cathedral, 1-10 the story settings) and cache it, hidden.</summary>
    Arena BuildArena(int s)
    {
        if (arenas.TryGetValue(s, out Arena have)) return have;
        float t0 = Time.realtimeSinceStartup;
        rnd = new System.Random(4800 + 97 * s);
        lamps.Clear();
        boxes = new List<LocalBox>();
        flames.Clear();
        waxes.Clear();
        niches.Clear();
        shafts.Clear();
        Defaults();
        if (s > 0) Configure(s);

        var go = new GameObject(s == 0 ? "Ghost World (brief 48)" : "Ghost World: " + SettingName(s) + " (brief 49)");
        go.transform.SetParent(transform, false);
        root = go.transform;
        var a = new Arena { Index = s, Name = s == 0 ? "the cathedral" : SettingName(s), Root = root, Boxes = boxes };

        var stone = new Geo();
        Geo water = null, sky = null;
        if (s > 0)
        {
            water = new Geo();
            sky = new Geo();
            BuildSetting(s, stone, water, sky);
        }
        else BuildCathedral(stone);
        Wax(stone);
        stoneVerts = stone.V.Count;
        stoneTris = stone.T.Count / 3;

        Shader sh = Shader.Find("GOLIATH/World");
        if (sh == null)
        {
            Debug.LogError("[GOLIATH world] shader GOLIATH/World (Assets/Resources/GoliathWorld.shader) is missing: falling back to URP Unlit (no vertex colour)");
            sh = Shader.Find("Universal Render Pipeline/Unlit");
        }
        a.Stone = stoneMat = Mat(sh, 0, false);
        a.Flame = flameMat = Mat(sh, 1, false);
        flameMat.SetFloat("_Cull", 0f);
        a.Shaft = shaftMat = Mat(sh, 2, true);
        a.Mote = moteMat = Mat(sh, 3, true);
        moteMat.renderQueue = 3001;
        moteMat.SetVector("_Drift", drift);

        Part("Stone", stone.ToMesh("World Stone"), stoneMat);
        Part("Flames", FlameMesh(), flameMat);
        Part("Fog Shafts", ShaftMesh(), shaftMat);
        Part("Motes", MoteMesh(), moteMat);
        drawCalls = 4;
        if (water != null && water.V.Count > 0)
        {
            a.Water = Mat(sh, 5, false);
            Part("Water", water.ToMesh("World Water"), a.Water);
            drawCalls++;
            stoneVerts += water.V.Count;
        }
        if (sky != null && sky.V.Count > 0)
        {
            a.Sky = Mat(sh, 6, false);
            a.Sky.SetFloat("_Cull", 0f);
            Part("Sky", sky.ToMesh("World Sky"), a.Sky);
            drawCalls++;
            stoneVerts += sky.V.Count;
        }
        root.gameObject.SetActive(false);
        buildMs = (Time.realtimeSinceStartup - t0) * 1000f;
        a.HalfW = HalfW; a.ZBack = ZBack; a.ZFar = ZFar; a.Hgt = Hgt; a.WallH = WallH; a.Ceiling = Ceiling; a.Fog = Fog; a.FogP = fogP;
        a.Verts = stoneVerts; a.Tris = stoneTris; a.Draws = drawCalls; a.Flames = flames.Count; a.Lamps = lamps.Count; a.Ms = buildMs;
        arenas[s] = a;
        Debug.Log($"[GOLIATH world] {a.Name} (arena {s}) built in {buildMs:F0} ms: {stoneVerts} vertices / {stoneTris} stone triangles, {flames.Count} flames, " +
                  $"{lamps.Count} baked lights, {boxes.Count} furniture boxes, {niches.Count} niches, {drawCalls} draw calls, no realtime light, no shadow, no texture");
        return a;
    }

    /// <summary>Brief 49: make arena s the live one (its root, materials, boxes, size and fog). Hides the others.</summary>
    void Use(int s)
    {
        Arena a = BuildArena(s);
        foreach (KeyValuePair<int, Arena> kv in arenas)
            if (kv.Value != a && kv.Value.Root != null && kv.Value.Root.gameObject.activeSelf) kv.Value.Root.gameObject.SetActive(false);
        arena = a;
        Current = s;
        root = a.Root;
        stoneMat = a.Stone; flameMat = a.Flame; shaftMat = a.Shaft; moteMat = a.Mote;
        boxes = a.Boxes;
        HalfW = a.HalfW; ZBack = a.ZBack; ZFar = a.ZFar; Hgt = a.Hgt; WallH = a.WallH; Ceiling = a.Ceiling; Fog = a.Fog; fogP = a.FogP;
        stoneVerts = a.Verts; stoneTris = a.Tris; drawCalls = a.Draws; buildMs = a.Ms;
    }

    /// <summary>Brief 49: the world becomes arena s (0 the cathedral, 1-10 the story settings), switching the world ON.
    /// The ghosts on the board sink away; the arena becomes the room. Logged.</summary>
    public void Select(int s, string why)
    {
        s = Mathf.Clamp(s, 0, SettingCount);
        if (!built) Build();
        float t0 = Time.realtimeSinceStartup;
        bool had = arenas.ContainsKey(s);
        if (On && s == Current && room != null && room.WorldRoom)
        {
            Debug.Log($"[GOLIATH world] SELECT {CurrentName} again ({why}): no change");
            return;
        }
        if (On)
        {
            DismissGhosts();
            if (root != null) root.gameObject.SetActive(false);
            On = false; // SetOn(true) below re-applies the room
        }
        Use(s);
        SetOn(true, why);
        Debug.Log($"[GOLIATH world] SELECT arena {s} {CurrentName} ({why}): {(had ? "cached" : "built")} + switched in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms; " +
                  $"{stoneVerts} vertices, {drawCalls} draw calls, ceiling {(Ceiling ? "yes" : "open sky")}, fog {fogP.x:F3}");
    }

    /// <summary>Brief 49, the intro's staging: the fog's density (1 = the arena's own, more = thicker) and the candles
    /// lit within radius of a point in arena-local metres (radius below 0 = every candle lit, 0 = all out).</summary>
    public void Stage(float fogK, Vector3 igniteLocal, float radius)
    {
        stageFog = fogK;
        Vector3 w = root != null ? root.TransformPoint(igniteLocal) : igniteLocal;
        Vector4 ig = new Vector4(w.x, w.y, w.z, radius);
        igniteW = ig;
        if (stoneMat != null) stoneMat.SetVector("_Ignite", ig);
        if (flameMat != null) flameMat.SetVector("_Ignite", ig);
    }

    /// <summary>Brief 49, the intro's dolly: the hall slides this far toward the player along its nave (metres;
    /// the head never moves, the world does, slowly).</summary>
    public void Dolly(float metres)
    {
        if (root == null || !On) return;
        dollyM = metres;
        root.position = rootAt - root.forward * (dollyM + travelM);
    }

    /// <summary>Brief 49: the room the ghosts walk is re-read from the arena where it now stands (after a dolly).</summary>
    public void Reapply(string why)
    {
        if (!On || room == null) return;
        LocalToWorld(out List<RoomScene.DepthWall> walls, out List<RoomScene.WorldBox> wb, out float floorY);
        room.ApplyWorld(floorY, walls, Ceiling, floorY + Hgt, wb, $"{CurrentName} re-read ({why})");
    }

    /// <summary>Brief 56, the opening's last beat: the hall sinks into its own fog for the first half (every candle still
    /// lit, the fog thickening to a wall), the world switches off, then the real room fades up from black over the second
    /// half (the passthrough layer's opacity, eased; the brief 55 guard waits until it is done). Logged.</summary>
    public IEnumerator FadeToRoom(float seconds, string why)
    {
        float half = Mathf.Max(0.1f, seconds * 0.5f);
        float t0 = Time.unscaledTime;
        Debug.Log($"[GOLIATH world] t={t0:F2}: FADE to the real room over {seconds:F1} s ({why}): the hall into its fog, then passthrough up");
        while (On && Time.unscaledTime - t0 < half)
        {
            float k = (Time.unscaledTime - t0) / half;
            Stage(Mathf.Lerp(1f, 14f, k * k), Vector3.zero, -1f);
            yield return null;
        }
        if (passthrough == null) passthrough = FindAnyObjectByType<OVRPassthroughLayer>();
        nextBgCheck = Time.unscaledTime + half + 2f; // the fade's own opacity ramp is not a regression
        if (passthrough != null) passthrough.textureOpacity = 0f;
        if (On) SetOn(false, why);
        Stage(1f, Vector3.zero, -1f);
        float t1 = Time.unscaledTime;
        while (passthrough != null && Time.unscaledTime - t1 < half)
        {
            passthrough.textureOpacity = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - t1) / half);
            yield return null;
        }
        if (passthrough != null) passthrough.textureOpacity = 1f;
        Debug.Log($"[GOLIATH world] t={Time.unscaledTime:F2}: FADE done after {Time.unscaledTime - t0:F1} s: the real room, passthrough opacity " +
                  $"{(passthrough != null ? passthrough.textureOpacity.ToString("F2") : "n/a (no layer)")}");
    }

    /// <summary>Brief 49: arena-local metres to the world (the story's staging and the giant's tear).</summary>
    public Vector3 ToWorld(Vector3 local) => root != null ? root.TransformPoint(local) : local;
    /// <summary>Brief 49: the arena's nave direction in the world.</summary>
    public Vector3 Forward => root != null ? root.forward : Vector3.forward;
    /// <summary>Brief 49: the far end of the arena, local z.</summary>
    public float FarZ => ZFar;

    float stageFog = 1f;
    Vector3 rootAt;
    float dollyM, travelM;
    bool directorHooked;
    float nextBgCheck;
    bool bgLogged;

    // ------------------------------------------------------------------------------------------------
    // brief 55: the backgrounds
    // ------------------------------------------------------------------------------------------------

    /// <summary>Brief 55, the real room: while the world is off, passthrough must be up and the eye must clear to
    /// transparent black. Checked every 2 s; anything that regressed (a hidden layer, a zero opacity, an opaque clear)
    /// is put back and logged as "[GOLIATH bg] REPAIRED". The first check logs the state once.</summary>
    void GuardPassthrough()
    {
        nextBgCheck = Time.unscaledTime + 2f;
        if (passthrough == null) passthrough = FindAnyObjectByType<OVRPassthroughLayer>();
        Camera eye = Camera.main;
        OVRManager mgr = OVRManager.instance;
        var fixes = new System.Text.StringBuilder();
        if (mgr != null && !mgr.isInsightPassthroughEnabled) { mgr.isInsightPassthroughEnabled = true; fixes.Append(" insight passthrough re-enabled;"); }
        if (passthrough != null)
        {
            if (passthrough.hidden) { passthrough.hidden = false; fixes.Append(" layer un-hidden;"); }
            if (passthrough.textureOpacity < 0.99f) { passthrough.textureOpacity = 1f; fixes.Append(" opacity back to 1;"); }
            if (!passthrough.enabled) { passthrough.enabled = true; fixes.Append(" layer re-enabled;"); }
        }
        if (eye != null && (eye.clearFlags != CameraClearFlags.SolidColor || eye.backgroundColor.a > 0.001f))
        {
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = new Color(0f, 0f, 0f, 0f);
            fixes.Append(" eye clears to transparent again;");
        }
        string state = $"passthrough layer {(passthrough != null ? $"hidden {passthrough.hidden}, opacity {passthrough.textureOpacity:F2}, enabled {passthrough.enabled}" : "MISSING")}, " +
                       $"insight {(mgr != null && mgr.isInsightPassthroughEnabled)}, eye clear {(eye != null ? eye.clearFlags + " alpha " + eye.backgroundColor.a.ToString("F2") : "no camera")}";
        if (fixes.Length > 0) Debug.LogWarning($"[GOLIATH bg] REAL ROOM REPAIRED:{fixes} now {state}");
        else if (!bgLogged) Debug.Log($"[GOLIATH bg] REAL ROOM: {state}");
        bgLogged = true;
    }

    /// <summary>Brief 55: one line on the background now (the soak's screenshots are taken at these).</summary>
    public string BackgroundState()
    {
        if (On) return $"GHOST WORLD: {CurrentName} root {(root != null && root.gameObject.activeInHierarchy ? "ACTIVE" : "INACTIVE")}, {stoneVerts} vertices, " +
                       $"{drawCalls} draw calls, ambient {ambC.r:F3}/{ambC.g:F3}/{ambC.b:F3}, fog {fogP.x:F3}, travelled {travelM:F1} m";
        bgLogged = false;
        GuardPassthrough();
        return "REAL ROOM: see the [GOLIATH bg] line";
    }

    /// <summary>Brief 55, the seated traveller: true while the hall drifts past the player.</summary>
    public static bool Travelling { get; private set; }
    /// <summary>Brief 55: drifts done this session (the soak counts them).</summary>
    public int Drifts { get; private set; }
    const float MaxTravelM = 8f; // the nave ahead stays long enough for the 5-9 m front-arc tears

    /// <summary>The Director marks a scene's end: the story moved, so the hall may carry the player on. Never random, never
    /// mid-combat: only the story's transition into the Baron's duel (3 m) and the scene changes (1.5 m).</summary>
    void OnSceneEnded(CombatDirector.Scene s)
    {
        if (s == CombatDirector.Scene.Baron || s == CombatDirector.Scene.Breather) return;
        if (StoryMode.Active && s == CombatDirector.Scene.Troop) Travel(3f, 7f, "story: the household is cleared, on to the Baron's duel");
        else Travel(1.5f, 5f, $"scene evolution: the {s} is over");
    }

    /// <summary>Brief 55, the seated-travel illusion: the hall (its arches, candles, pews and motes) slides metres toward
    /// the player along the nave over seconds, then settles and the room is re-read there. Comfort: pure horizontal
    /// translation along the way the player faces (horizon fixed, no yaw, no bob), smootherstep easing (zero speed AND
    /// zero acceleration at both ends: no jerk), peak speed under 1 m/s. Refused (logged) when the world is off, a drift
    /// runs, the nave is used up, or any ghost is engaged (held, trapped, entombed, or holding the attack token).</summary>
    public bool Travel(float metres, float seconds, string why)
    {
        string no = !On || root == null ? "the world is off (the real room never moves)"
                  : Travelling ? "a drift is already running"
                  : dollyM + travelM + 0.5f > MaxTravelM ? $"the nave is walked ({dollyM + travelM:F1} m of {MaxTravelM:F0})"
                  : Engaged(out string who) ? "a ghost is engaged (" + who + "): never mid-combat" : null;
        if (no != null)
        {
            Debug.Log($"[GOLIATH travel] t={Time.unscaledTime:F2}: no drift ({why}): {no}");
            return false;
        }
        metres = Mathf.Min(metres, MaxTravelM - dollyM - travelM);
        StartCoroutine(TravelRoutine(metres, Mathf.Max(seconds, 2f), why));
        return true;
    }

    bool Engaged(out string who)
    {
        who = "";
        if (factory == null) return false;
        CombatDirector dir = factory.Director;
        foreach (Ghost g in factory.Live)
        {
            if (g == null || !g.Alive) continue;
            if (g.Held || g.Trapped || g.Entombed || (dir != null && dir.Holds(g)))
            {
                who = g.name + (g.Held ? " held" : g.Trapped ? " trapped" : g.Entombed ? " entombed" : " attacking");
                return true;
            }
        }
        return false;
    }

    IEnumerator TravelRoutine(float metres, float seconds, string why)
    {
        Travelling = true;
        Drifts++;
        float from = travelM, to = travelM + metres;
        float peak = 1.875f * metres / seconds, accel = 5.7735f * metres / (seconds * seconds);
        Debug.Log($"[GOLIATH travel] t={Time.unscaledTime:F2}: DRIFT {Drifts} begins ({why}): the hall slides {metres:F1} m along the nave over {seconds:F1} s; " +
                  $"comfort: horizontal only, horizon fixed, no yaw, smootherstep ease (0 speed, 0 accel at both ends), peak {peak:F2} m/s, peak accel {accel:F2} m/s2");
        float t0 = Time.unscaledTime;
        bool midShot = false;
        Vector3 last = root.position;
        while (true)
        {
            float e = Time.unscaledTime - t0;
            float k = Mathf.Clamp01(e / seconds);
            float sk = k * k * k * (k * (k * 6f - 15f) + 10f); // smootherstep
            travelM = Mathf.Lerp(from, to, sk);
            root.position = rootAt - root.forward * (dollyM + travelM);
            // the free ghosts are part of the scene: they ride along with it (none is engaged, or there is no drift)
            Vector3 delta = root.position - last;
            last = root.position;
            if (factory != null && delta.sqrMagnitude > 0f)
                foreach (Ghost g in factory.Live)
                    if (g != null && g.Alive && !g.Held) g.transform.position += delta;
            if (!midShot && k >= 0.5f)
            {
                midShot = true;
                Debug.Log($"[GOLIATH travel] SOAK SHOT drift-mid now: {travelM - from:F2} of {metres:F1} m, at full glide");
            }
            if (k >= 1f || !On) break;
            yield return null;
        }
        Travelling = false;
        Reapply("the drift settled");
        Debug.Log($"[GOLIATH travel] t={Time.unscaledTime:F2}: DRIFT {Drifts} SETTLED after {Time.unscaledTime - t0:F1} s: {travelM:F1} m down the nave in all " +
                  $"({MaxTravelM - dollyM - travelM:F1} m left), the room re-read where the hall now stands");
    }
    Vector4 fogBase;
    bool passthroughSaved;

    /// <summary>The cathedral's own parts (brief 48), unchanged.</summary>
    void BuildCathedral(Geo stone)
    {
        LayoutLights();
        Floor(stone);
        Walls(stone);
        NicheGeometry(stone);
        Windows(stone);
        Pillars(stone);
        Pews(stone);
        Altar(stone);
        Plinths(stone);
        Chandeliers(stone);
        CathedralCeiling(stone);
        CathedralShafts();
    }

    static Material Mat(Shader sh, int mode, bool additive)
    {
        var m = new Material(sh) { name = "GOLIATH World " + mode };
        m.SetFloat("_Mode", mode);
        if (additive)
        {
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", 0f);
            m.renderQueue = 3000;
        }
        return m;
    }

    void Part(string name, Mesh mesh, Material mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.lightProbeUsage = LightProbeUsage.Off;
        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        r.allowOcclusionWhenDynamic = false;
    }

    // --- baked light --------------------------------------------------------------------------------

    static readonly Color Warm = new Color(1f, 0.55f, 0.24f);
    static readonly Color Cool = new Color(0.34f, 0.48f, 0.82f);

    /// <summary>Brief 53: candle pools are brighter at the heart and fall off cubically (was quadratic, 1x).</summary>
    const float CandleK = 1.6f;
    float[] poolBest = new float[4];

    /// <summary>Brief 53: the n candle pools nearest a world point (for the ghosts' lighting: GoliathPools). Returns the count.</summary>
    public int NearestPools(Vector3 world, Vector4[] pos, Vector4[] col, float flicker)
    {
        int n = 0;
        if (root == null || !On) return 0;
        Vector3 local = root.InverseTransformPoint(world);
        float s = root.lossyScale.x;
        for (int k = 0; k < pos.Length; k++) { pos[k] = Vector4.zero; col[k] = Vector4.zero; }
        if (poolBest.Length != pos.Length) poolBest = new float[pos.Length];
        float[] best = poolBest; // no allocation per frame
        for (int k = 0; k < best.Length; k++) best[k] = float.MaxValue;
        for (int i = 0; i < lamps.Count; i++)
        {
            Lamp l = lamps[i];
            if (!l.Candle) continue;
            if (igniteW.w >= 0f && (root.TransformPoint(l.P) - (Vector3)igniteW).magnitude > igniteW.w) continue; // brief 49's intro: still unlit
            float d = (l.P - local).sqrMagnitude;
            for (int k = 0; k < best.Length; k++)
            {
                if (d >= best[k]) continue;
                for (int j = best.Length - 1; j > k; j--) { best[j] = best[j - 1]; pos[j] = pos[j - 1]; col[j] = col[j - 1]; }
                best[k] = d;
                Vector3 w = root.TransformPoint(l.P);
                pos[k] = new Vector4(w.x, w.y, w.z, l.Range * s * 1.1f);
                Color c = l.C * (0.55f * flicker);
                col[k] = new Vector4(c.r, c.g, c.b, 1f);
                break;
            }
        }
        for (int k = 0; k < pos.Length; k++) if (pos[k].w > 0f) n++;
        return n;
    }

    void Lamp1(Vector3 p, Color c, float intensity, float range, bool candle)
    {
        lamps.Add(new Lamp { P = p, C = c * intensity, Range = range, Candle = candle });
    }

    void Candle(Vector3 baseP, float h, bool light, float intensity = 0.9f, float range = 2.4f)
    {
        waxes.Add(new Vector4(baseP.x, baseP.y, baseP.z, h));
        flames.Add(new Vector4(baseP.x, baseP.y + h, baseP.z, 0.8f + 0.5f * Rf()));
        if (light) Lamp1(baseP + Vector3.up * (h + 0.12f), Warm, intensity, range, true);
    }

    /// <summary>Every light first (the geometry bakes them): candles, chandeliers, the cold window pools.</summary>
    void LayoutLights()
    {
        // plinth candelabra along both walls
        for (int s = -1; s <= 1; s += 2)
            foreach (float z in new[] { 4f, 8f, 12f, 16f })
            {
                float x = 4.55f * s;
                Candle(new Vector3(x, 0.9f, z - 0.12f), 0.16f, false);
                Candle(new Vector3(x, 0.9f, z), 0.26f, true, 1.15f, 3.6f);
                Candle(new Vector3(x, 0.9f, z + 0.12f), 0.19f, false);
            }
        // the altar
        for (int i = 0; i < 4; i++) Candle(new Vector3(-0.6f + 0.4f * i, 1.1f, 19.7f), 0.14f + 0.07f * Rf(), i == 1, 1.5f, 5f);
        foreach (float x in new[] { -1.5f, 1.5f })
        {
            Candle(new Vector3(x - 0.1f, 1.3f, 19.6f), 0.2f, false);
            Candle(new Vector3(x, 1.3f, 19.6f), 0.32f, true, 1.3f, 4.4f);
            Candle(new Vector3(x + 0.1f, 1.3f, 19.6f), 0.22f, false);
        }
        // the three chandeliers
        foreach (float z in new[] { 5f, 10f, 15f })
        {
            for (int k = 0; k < 8; k++)
            {
                float a = k * Mathf.PI * 0.25f;
                Candle(new Vector3(Mathf.Cos(a) * 0.5f, 3.34f, z + Mathf.Sin(a) * 0.5f), 0.1f, false);
            }
            Lamp1(new Vector3(0f, 3.1f, z), Warm, 1.7f, 6.5f, true);
        }
        // the entrance stands behind the player
        foreach (float x in new[] { -1.4f, 1.4f })
        {
            Candle(new Vector3(x, 1.0f, -4.5f), 0.24f, true, 1f, 3.2f);
            Candle(new Vector3(x + 0.1f, 1.0f, -4.5f), 0.16f, false);
        }
        // floor clusters along the aisle
        foreach (float z in new[] { 6.5f, 11f, 15.5f })
            for (int s = -1; s <= 1; s += 2)
            {
                float x = 1.2f * s;
                Candle(new Vector3(x, 0f, z), 0.2f, true, 0.8f, 2.4f);
                Candle(new Vector3(x + 0.08f, 0f, z + 0.06f), 0.12f, false);
                Candle(new Vector3(x - 0.07f, 0f, z + 0.1f), 0.28f, false);
            }
        // the cold window pools and the far window's backlight
        foreach (float z in new[] { 8f, 16f })
            for (int s = -1; s <= 1; s += 2)
                Lamp1(new Vector3(2.6f * s, 0.35f, z + 0.8f), Cool, 1.0f, 4.6f, false);
        Lamp1(new Vector3(0f, 0.5f, 17.3f), Cool, 1.3f, 6.5f, false);
        Lamp1(new Vector3(0f, 2.8f, 19.5f), Cool, 0.6f, 5f, false);

        // the niches: grid on both long walls; a tenth hold a candle
        for (int s = -1; s <= 1; s += 2)
            for (float z = -3.5f; z <= 19.6f; z += 1f)
            {
                foreach (float y in new[] { 0.45f, 1.1f, 1.75f })
                {
                    if (y > 1.5f && (Mathf.Abs(z - 4f) < 1.05f || Mathf.Abs(z - 8f) < 1.05f || Mathf.Abs(z - 12f) < 1.05f || Mathf.Abs(z - 16f) < 1.05f)) continue; // under a window
                    var n = new Niche
                    {
                        P = new Vector3(HalfW * s, y, z),
                        N = new Vector3(-s, 0f, 0f),
                        Along = Vector3.forward,
                    };
                    float r = Rf();
                    n.Kind = r < 0.1f ? 3 : r < 0.4f ? 1 : r < 0.62f ? 2 : 0;
                    niches.Add(n);
                    if (n.Kind == 3)
                    {
                        Vector3 cp = n.P + n.N * 0.12f + Vector3.up * 0.05f;
                        Candle(cp, 0.12f, true, 0.7f, 1.7f);
                    }
                }
            }
    }

    static float Lum(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;

    Color32 Bake(Vector3 p, Vector3 n, Color alb, float emit)
    {
        Color amb = ambC * (0.7f + 0.3f * n.y);
        Color moon = moonC * (0.5f * Mathf.Clamp01(Vector3.Dot(n, moonDir)) + 0.1f);
        Color candle = Color.black, cold = Color.black;
        for (int i = 0; i < lamps.Count; i++)
        {
            Lamp l = lamps[i];
            Vector3 d = l.P - p;
            float dist = d.magnitude;
            if (dist >= l.Range || dist < 1e-4f) continue;
            float t = 1f - dist / l.Range;
            float att = l.Candle ? t * t * t * CandleK : t * t; // brief 53: deep falloff, brighter hearts: motivated pools
            float lam = Mathf.Clamp01(Vector3.Dot(n, d / dist) * 0.75f + 0.25f);
            Color c = l.C * (att * lam);
            if (l.Candle) candle += c;
            else cold += c;
        }
        // crease and ceiling darkening: walls fall to black at the foot and under the beams
        float ao = Mathf.Abs(n.y) < 0.5f ? Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(p.y / 1.3f)) * Mathf.Lerp(1f, 0.55f, Mathf.Clamp01((p.y - (Hgt - 0.9f)) / 0.9f)) : 1f;
        Color lit = new Color(alb.r * (amb.r + moon.r + cold.r + candle.r), alb.g * (amb.g + moon.g + cold.g + candle.g), alb.b * (amb.b + moon.b + cold.b + candle.b)) * ao;
        float cs = Lum(new Color(alb.r * candle.r, alb.g * candle.g, alb.b * candle.b)) * ao;
        float total = Lum(lit) + 1e-4f;
        lit.r += emit * alb.r;
        lit.g += emit * alb.g;
        lit.b += emit * alb.b;
        float share = Mathf.Clamp01(cs / total);
        return new Color32(B(lit.r), B(lit.g), B(lit.b), B(share));
    }

    static byte B(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);

    // --- primitives ---------------------------------------------------------------------------------

    /// <summary>A lit quad; the winding is fixed to match n (Unity: front face when cross(b-a, c-a) points at the viewer).</summary>
    void Quad(Geo g, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color alb, float emit = 0f)
    {
        if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f)
        {
            Vector3 tmp = b;
            b = d;
            d = tmp;
        }
        int i = g.Add(a, Bake(a, n, alb, emit), Vector2.zero);
        g.Add(b, Bake(b, n, alb, emit), Vector2.zero);
        g.Add(c, Bake(c, n, alb, emit), Vector2.zero);
        g.Add(d, Bake(d, n, alb, emit), Vector2.zero);
        g.T.Add(i); g.T.Add(i + 1); g.T.Add(i + 2);
        g.T.Add(i); g.T.Add(i + 2); g.T.Add(i + 3);
    }

    void Quad2(Geo g, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color alb, float emit = 0f)
    {
        Quad(g, a, b, c, d, n, alb, emit);
        Quad(g, a, b, c, d, -n, alb, emit);
    }

    void Box(Geo g, Vector3 lo, Vector3 hi, Color alb, bool bottom = false, float emit = 0f)
    {
        Vector3 a = Vector3.Min(lo, hi), b = Vector3.Max(lo, hi); // always lo <= hi: the face normals below assume it
        Quad(g, new Vector3(a.x, b.y, a.z), new Vector3(a.x, b.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, b.y, a.z), Vector3.up, alb, emit);
        Quad(g, new Vector3(a.x, a.y, a.z), new Vector3(a.x, b.y, a.z), new Vector3(a.x, b.y, b.z), new Vector3(a.x, a.y, b.z), Vector3.left, alb, emit);
        Quad(g, new Vector3(b.x, a.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, a.y, b.z), Vector3.right, alb, emit);
        Quad(g, new Vector3(a.x, a.y, a.z), new Vector3(a.x, b.y, a.z), new Vector3(b.x, b.y, a.z), new Vector3(b.x, a.y, a.z), Vector3.back, alb, emit);
        Quad(g, new Vector3(a.x, a.y, b.z), new Vector3(a.x, b.y, b.z), new Vector3(b.x, b.y, b.z), new Vector3(b.x, a.y, b.z), Vector3.forward, alb, emit);
        if (bottom) Quad(g, new Vector3(a.x, a.y, a.z), new Vector3(a.x, a.y, b.z), new Vector3(b.x, a.y, b.z), new Vector3(b.x, a.y, a.z), Vector3.down, alb, emit);
    }

    void Prism(Geo g, float cx, float cz, float r, float y0, float y1, int sides, Color alb)
    {
        for (int k = 0; k < sides; k++)
        {
            float a0 = (k + 0.5f) * Mathf.PI * 2f / sides, a1 = (k + 1.5f) * Mathf.PI * 2f / sides;
            Vector3 p0 = new Vector3(cx + Mathf.Cos(a0) * r, 0f, cz + Mathf.Sin(a0) * r);
            Vector3 p1 = new Vector3(cx + Mathf.Cos(a1) * r, 0f, cz + Mathf.Sin(a1) * r);
            float am = 0.5f * (a0 + a1);
            Quad(g, new Vector3(p0.x, y0, p0.z), new Vector3(p1.x, y0, p1.z), new Vector3(p1.x, y1, p1.z), new Vector3(p0.x, y1, p0.z),
                 new Vector3(Mathf.Cos(am), 0f, Mathf.Sin(am)), alb);
        }
    }

    /// <summary>A pointed arch ribbon. origin = the left springing point (centre of the ribbon's thickness), u = along the span,
    /// d = the extrusion (depth) direction, span w, rise (apex over the springing line, at least w/2), thickness t, depth.</summary>
    void ArchRibbon(Geo g, Vector3 origin, Vector3 u, Vector3 d, float w, float rise, float t, float depth, Color alb)
    {
        float R = (w * w * 0.25f + rise * rise) / w;
        float phiA = Mathf.Acos(Mathf.Clamp(1f - w / (2f * R), -1f, 1f));
        const int N = 7;
        for (int half = 0; half < 2; half++)
            for (int i = 0; i < N; i++)
            {
                float f0 = phiA * i / N, f1 = phiA * (i + 1) / N;
                Vector3 oa = ArchPt(origin, u, w, R, f0, R + t * 0.5f, half == 1), ob = ArchPt(origin, u, w, R, f1, R + t * 0.5f, half == 1);
                Vector3 ia = ArchPt(origin, u, w, R, f0, R - t * 0.5f, half == 1), ib = ArchPt(origin, u, w, R, f1, R - t * 0.5f, half == 1);
                Vector3 h = d * (depth * 0.5f);
                Quad(g, oa + h, ob + h, ib + h, ia + h, d, alb);
                Quad(g, oa - h, ob - h, ib - h, ia - h, -d, alb);
                Vector3 mid = 0.5f * (ia + ib);
                Vector3 toC = ArchPt(origin, u, w, R, 0f, 0f, half == 1) - mid;
                Vector3 sn = toC;
                sn -= d * Vector3.Dot(sn, d);
                sn = sn.sqrMagnitude > 1e-6f ? sn.normalized : Vector3.down;
                Quad(g, ia + h, ib + h, ib - h, ia - h, sn, alb);
            }
    }

    /// <summary>The point on an arch circle: centre (R, 0) in span space (mirrored for the right half), radius r, angle phi.</summary>
    static Vector3 ArchPt(Vector3 origin, Vector3 u, float w, float R, float phi, float r, bool right)
    {
        float x = R - r * Mathf.Cos(phi);
        float y = r * Mathf.Sin(phi);
        if (right) x = w - x;
        return origin + u * x + Vector3.up * y;
    }

    /// <summary>A pointed-arch window or door filled with one colour, in the plane through c facing n; u along the wall.</summary>
    void ArchFill(Geo g, Vector3 c, Vector3 u, Vector3 n, float w, float rise, float spring, float sill, Color alb, float emit, int slices = 12)
    {
        float R = (w * w * 0.25f + rise * rise) / w;
        float prevY = sill, prevHw = w * 0.5f;
        float apex = spring + rise;
        for (int k = 1; k <= slices; k++)
        {
            float y = Mathf.Lerp(sill, apex, k / (float)slices);
            float hw = w * 0.5f;
            if (y > spring)
            {
                float dy = Mathf.Min(y - spring, R * 0.999f);
                float xl = R - Mathf.Sqrt(Mathf.Max(R * R - dy * dy, 0f));
                hw = Mathf.Max(w * 0.5f - xl, 0.001f);
            }
            Vector3 p0 = c + Vector3.up * prevY, p1 = c + Vector3.up * y;
            Quad(g, p0 - u * prevHw, p0 + u * prevHw, p1 + u * hw, p1 - u * hw, n, alb, emit);
            prevY = y;
            prevHw = hw;
        }
    }

    // --- the parts ----------------------------------------------------------------------------------

    static readonly Color StoneC = new Color(0.30f, 0.29f, 0.30f);
    static readonly Color StoneLight = new Color(0.42f, 0.40f, 0.38f);
    static readonly Color Mortar = new Color(0.05f, 0.05f, 0.06f);
    static readonly Color Wood = new Color(0.17f, 0.10f, 0.065f);
    static readonly Color Bone = new Color(0.75f, 0.70f, 0.58f);

    Color Jitter(Color c, float amount) => c * (1f - amount + 2f * amount * Rf());

    void Floor(Geo g)
    {
        Quad(g, new Vector3(-HalfW, -0.003f, ZBack), new Vector3(-HalfW, -0.003f, ZFar), new Vector3(HalfW, -0.003f, ZFar), new Vector3(HalfW, -0.003f, ZBack), Vector3.up, Mortar);
        for (float x = -HalfW; x < HalfW - 0.01f; x += 0.5f)
            for (float z = ZBack; z < ZFar - 0.01f; z += 0.5f)
            {
                bool runner = Mathf.Abs(x + 0.25f) < 1f && z < 17.5f;
                Color c = runner ? Jitter(new Color(0.22f, 0.05f, 0.05f), 0.15f) : Jitter(StoneC * 0.8f, 0.25f);
                if (!runner && Rf() < 0.06f) c *= 0.6f; // a cracked flag
                Quad(g, new Vector3(x + 0.012f, 0.003f, z + 0.012f), new Vector3(x + 0.012f, 0.003f, z + 0.488f), new Vector3(x + 0.488f, 0.003f, z + 0.488f), new Vector3(x + 0.488f, 0.003f, z + 0.012f), Vector3.up, c);
            }
    }

    void WallBlocks(Geo g, Vector3 p0, Vector3 dir, float len, Vector3 n)
    {
        Quad(g, p0, p0 + dir * len, p0 + dir * len + Vector3.up * Hgt, p0 + Vector3.up * Hgt, n, Mortar);
        int course = 0;
        for (float y = 0f; y < Hgt - 0.01f; y += 0.5f, course++)
        {
            float h = Mathf.Min(0.5f, Hgt - y);
            float off = (course % 2) * 0.5f;
            for (float s = -off; s < len - 0.01f; s += 1f)
            {
                float s0 = Mathf.Max(s, 0f) + 0.015f, s1 = Mathf.Min(s + 1f, len) - 0.015f;
                if (s1 - s0 < 0.05f) continue;
                Color c = Jitter(StoneC, 0.22f);
                Vector3 a = p0 + dir * s0 + Vector3.up * (y + 0.012f) + n * 0.012f;
                Vector3 b = p0 + dir * s1 + Vector3.up * (y + 0.012f) + n * 0.012f;
                Quad(g, a, b, b + Vector3.up * (h - 0.024f), a + Vector3.up * (h - 0.024f), n, c);
            }
        }
    }

    void Walls(Geo g)
    {
        float len = ZFar - ZBack;
        WallBlocks(g, new Vector3(-HalfW, 0f, ZBack), Vector3.forward, len, Vector3.right);
        WallBlocks(g, new Vector3(HalfW, 0f, ZBack), Vector3.forward, len, Vector3.left);
        WallBlocks(g, new Vector3(-HalfW, 0f, ZBack), Vector3.right, HalfW * 2f, Vector3.forward);
        WallBlocks(g, new Vector3(-HalfW, 0f, ZFar), Vector3.right, HalfW * 2f, Vector3.back);
    }

    void NicheGeometry(Geo g)
    {
        foreach (Niche n in niches)
        {
            Vector3 up = Vector3.up, a = n.Along, nn = n.N;
            Vector3 c = n.P + nn * 0.016f;
            Quad(g, c - a * 0.34f - up * 0.28f, c + a * 0.34f - up * 0.28f, c + a * 0.34f + up * 0.28f, c - a * 0.34f + up * 0.28f, nn, StoneLight * 0.8f);
            Vector3 c2 = n.P + nn * 0.024f;
            Quad(g, c2 - a * 0.27f - up * 0.22f, c2 + a * 0.27f - up * 0.22f, c2 + a * 0.27f + up * 0.22f, c2 - a * 0.27f + up * 0.22f, nn, new Color(0.012f, 0.012f, 0.016f));
            // the ledge
            Vector3 lo = c2 - a * 0.3f - up * 0.24f, hi = c2 + a * 0.3f - up * 0.2f + nn * 0.13f;
            Box(g, new Vector3(Mathf.Min(lo.x, hi.x), Mathf.Min(lo.y, hi.y), Mathf.Min(lo.z, hi.z)), new Vector3(Mathf.Max(lo.x, hi.x), Mathf.Max(lo.y, hi.y), Mathf.Max(lo.z, hi.z)), StoneLight * 0.85f);
            Vector3 top = c2 - up * 0.2f + nn * 0.07f;
            if (n.Kind == 1)
            {
                float hh = 0.17f + 0.07f * Rf();
                Box(g, top - a * 0.06f - nn * 0.05f, top + a * 0.06f + nn * 0.05f + up * hh, Jitter(new Color(0.42f, 0.30f, 0.20f), 0.2f));
            }
            else if (n.Kind == 2)
            {
                Box(g, top - a * 0.08f - nn * 0.07f, top + a * 0.08f + nn * 0.06f + up * 0.17f, Bone);
                Vector3 face = top + nn * 0.062f + up * 0.1f;
                Quad(g, face - a * 0.055f - up * 0.02f, face - a * 0.02f - up * 0.02f, face - a * 0.02f + up * 0.025f, face - a * 0.055f + up * 0.025f, nn, new Color(0.01f, 0.01f, 0.01f));
                Quad(g, face + a * 0.02f - up * 0.02f, face + a * 0.055f - up * 0.02f, face + a * 0.055f + up * 0.025f, face + a * 0.02f + up * 0.025f, nn, new Color(0.01f, 0.01f, 0.01f));
            }
        }
    }

    void Windows(Geo g)
    {
        Color glow = new Color(0.5f, 0.62f, 0.95f);
        foreach (float z in new[] { 4f, 8f, 12f, 16f })
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 n = new Vector3(-s, 0f, 0f);
                Vector3 c = new Vector3(HalfW * s + n.x * 0.03f, 0f, z);
                ArchFill(g, c, Vector3.forward, n, 1f, 0.9f, 2.3f, 1.5f, glow * 0.7f, 0.9f);
                Quad(g, c + Vector3.up * 1.5f - Vector3.forward * 0.02f + n * 0.01f, c + Vector3.up * 1.5f + Vector3.forward * 0.02f + n * 0.01f, c + Vector3.up * 3.15f + Vector3.forward * 0.02f + n * 0.01f, c + Vector3.up * 3.15f - Vector3.forward * 0.02f + n * 0.01f, n, Mortar);
                ArchRibbon(g, new Vector3(HalfW * s + n.x * 0.05f, 2.3f, z - 0.5f), Vector3.forward, n, 1f, 0.9f, 0.16f, 0.12f, StoneLight);
                Box(g, new Vector3(Mathf.Min(HalfW * s, HalfW * s + n.x * 0.14f), 1.45f, z - 0.62f), new Vector3(Mathf.Max(HalfW * s, HalfW * s + n.x * 0.14f), 1.5f, z + 0.62f), StoneLight);
            }
        // the great window behind the altar
        Vector3 fc = new Vector3(0f, 0f, ZFar - 0.03f);
        ArchFill(g, fc, Vector3.right, Vector3.back, 2.6f, 2.1f, 1.9f, 0.95f, glow, 1.5f, 16);
        foreach (float x in new[] { -0.45f, 0.45f })
            Quad(g, fc + new Vector3(x - 0.025f, 0.95f, -0.01f), fc + new Vector3(x + 0.025f, 0.95f, -0.01f), fc + new Vector3(x + 0.025f, 3.7f, -0.01f), fc + new Vector3(x - 0.025f, 3.7f, -0.01f), Vector3.back, Mortar);
        Quad(g, fc + new Vector3(-1.3f, 2.85f, -0.012f), fc + new Vector3(1.3f, 2.85f, -0.012f), fc + new Vector3(1.3f, 2.9f, -0.012f), fc + new Vector3(-1.3f, 2.9f, -0.012f), Vector3.back, Mortar);
        ArchRibbon(g, new Vector3(-1.3f, 1.9f, ZFar - 0.05f), Vector3.right, Vector3.back, 2.6f, 2.1f, 0.22f, 0.16f, StoneLight);
        // the door behind the player
        Vector3 dc = new Vector3(0f, 0f, ZBack + 0.03f);
        ArchFill(g, dc, Vector3.right, Vector3.forward, 2.2f, 1.5f, 1.6f, 0f, new Color(0.08f, 0.05f, 0.035f), 0f, 10);
        ArchRibbon(g, new Vector3(-1.1f, 1.6f, ZBack + 0.05f), Vector3.right, Vector3.forward, 2.2f, 1.5f, 0.2f, 0.14f, StoneLight);
        Quad(g, dc + new Vector3(-0.015f, 0f, 0.01f), dc + new Vector3(0.015f, 0f, 0.01f), dc + new Vector3(0.015f, 3.0f, 0.01f), dc + new Vector3(-0.015f, 3.0f, 0.01f), Vector3.forward, Mortar);
    }

    void Pillars(Geo g)
    {
        foreach (float z in new[] { 2f, 6f, 10f, 14f, 18f })
            for (int s = -1; s <= 1; s += 2)
            {
                float x = 3.9f * s;
                Box(g, new Vector3(x - 0.6f, 0f, z - 0.6f), new Vector3(x + 0.6f, 0.7f, z + 0.6f), StoneLight * 0.9f);
                Prism(g, x, z, 0.27f, 0.7f, 3.65f, 8, StoneC * 1.15f);
                Box(g, new Vector3(x - 0.4f, 3.65f, z - 0.4f), new Vector3(x + 0.4f, Hgt, z + 0.4f), StoneLight * 0.8f, true);
                Quad(g, new Vector3(x - 0.3f, 0.7f, z - 0.3f), new Vector3(x - 0.3f, 0.7f, z + 0.3f), new Vector3(x + 0.3f, 0.7f, z + 0.3f), new Vector3(x + 0.3f, 0.7f, z - 0.3f), Vector3.up, StoneLight);
                boxes.Add(new LocalBox { C = new Vector2(x, z), Half = new Vector2(0.6f, 0.6f), Top = 0.7f, Label = SurfaceLabel.Storage });
            }
        // the arcade: pointed arches between neighbouring pillars (span 3.4 m between the capitals' faces)
        for (int s = -1; s <= 1; s += 2)
            for (int i = 0; i < 4; i++)
            {
                float z0 = 2f + 4f * i + 0.4f;
                ArchRibbon(g, new Vector3(3.9f * s, 2.1f, z0), Vector3.forward, new Vector3(-s, 0f, 0f), 3.2f, 1.95f, 0.26f, 0.34f, StoneLight * 0.9f);
            }
    }

    void Pews(Geo g)
    {
        for (int s = -1; s <= 1; s += 2)
            for (int i = 0; i < 8; i++)
            {
                float z = 4.2f + 1.3f * i;
                float x0 = s < 0 ? -3.1f : 1.2f, x1 = s < 0 ? -1.2f : 3.1f;
                Box(g, new Vector3(x0, 0.2f, z), new Vector3(x1, 0.48f, z + 0.5f), Jitter(Wood, 0.12f));
                Box(g, new Vector3(x0, 0.0f, z + 0.04f), new Vector3(x0 + 0.07f, 0.74f, z + 0.46f), Wood * 0.85f);
                Box(g, new Vector3(x1 - 0.07f, 0.0f, z + 0.04f), new Vector3(x1, 0.74f, z + 0.46f), Wood * 0.85f);
                Box(g, new Vector3(x0, 0.2f, z), new Vector3(x1, 1.0f, z + 0.1f), Jitter(Wood * 0.9f, 0.1f));
                boxes.Add(new LocalBox { C = new Vector2(0.5f * (x0 + x1), z + 0.25f), Half = new Vector2(0.5f * (x1 - x0), 0.25f), Top = 0.48f, Label = SurfaceLabel.Couch });
                boxes.Add(new LocalBox { C = new Vector2(0.5f * (x0 + x1), z + 0.05f), Half = new Vector2(0.5f * (x1 - x0), 0.05f), Top = 1.0f, Label = SurfaceLabel.Couch });
            }
    }

    void Altar(Geo g)
    {
        (float hx, float z0, float top)[] steps = { (3.4f, 16f, 0.18f), (2.6f, 17f, 0.36f), (1.8f, 18f, 0.54f) };
        foreach (var st in steps)
        {
            Box(g, new Vector3(-st.hx, 0f, st.z0), new Vector3(st.hx, st.top, ZFar), StoneLight * 0.95f);
            boxes.Add(new LocalBox { C = new Vector2(0f, 0.5f * (st.z0 + ZFar)), Half = new Vector2(st.hx, 0.5f * (ZFar - st.z0)), Top = st.top, Label = SurfaceLabel.Other });
        }
        Box(g, new Vector3(-0.85f, 0.54f, 19.2f), new Vector3(0.85f, 1.1f, 20.2f), StoneLight * 1.05f);
        Box(g, new Vector3(-0.95f, 1.1f, 19.1f), new Vector3(0.95f, 1.13f, 20.3f), new Color(0.3f, 0.04f, 0.045f));
        Quad(g, new Vector3(-0.6f, 0.56f, 19.19f), new Vector3(0.6f, 0.56f, 19.19f), new Vector3(0.6f, 1.1f, 19.19f), new Vector3(-0.6f, 1.1f, 19.19f), Vector3.back, new Color(0.24f, 0.03f, 0.04f));
        boxes.Add(new LocalBox { C = new Vector2(0f, 19.7f), Half = new Vector2(0.85f, 0.5f), Top = 1.1f, Label = SurfaceLabel.Table });
        // two floor candelabra beside the altar
        foreach (float x in new[] { -1.5f, 1.5f })
            Box(g, new Vector3(x - 0.04f, 0.54f, 19.56f), new Vector3(x + 0.04f, 1.3f, 19.64f), new Color(0.1f, 0.09f, 0.09f));
    }

    void Plinths(Geo g)
    {
        for (int s = -1; s <= 1; s += 2)
            foreach (float z in new[] { 4f, 8f, 12f, 16f })
            {
                float x = 4.55f * s;
                Box(g, new Vector3(x - 0.3f, 0f, z - 0.3f), new Vector3(x + 0.3f, 0.9f, z + 0.3f), StoneLight * 0.95f);
                Box(g, new Vector3(x - 0.34f, 0.86f, z - 0.34f), new Vector3(x + 0.34f, 0.9f, z + 0.34f), StoneLight);
                boxes.Add(new LocalBox { C = new Vector2(x, z), Half = new Vector2(0.3f, 0.3f), Top = 0.9f, Label = SurfaceLabel.Storage });
            }
        foreach (float x in new[] { -1.4f, 1.4f })
            Box(g, new Vector3(x - 0.04f, 0f, -4.54f), new Vector3(x + 0.04f, 1.0f, -4.46f), new Color(0.1f, 0.09f, 0.09f));
    }

    void Chandeliers(Geo g)
    {
        foreach (float z in new[] { 5f, 10f, 15f })
        {
            Box(g, new Vector3(-0.012f, 3.3f, z - 0.012f), new Vector3(0.012f, Hgt, z + 0.012f), new Color(0.07f, 0.065f, 0.06f));
            for (int k = 0; k < 8; k++)
            {
                float a0 = k * Mathf.PI * 0.25f, a1 = (k + 1) * Mathf.PI * 0.25f;
                Vector3 p0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, z + Mathf.Sin(a0) * 0.5f), p1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, z + Mathf.Sin(a1) * 0.5f);
                Vector3 nrm = new Vector3(Mathf.Cos(0.5f * (a0 + a1)), 0f, Mathf.Sin(0.5f * (a0 + a1)));
                Quad2(g, p0 + Vector3.up * 3.26f, p1 + Vector3.up * 3.26f, p1 + Vector3.up * 3.34f, p0 + Vector3.up * 3.34f, nrm, new Color(0.09f, 0.08f, 0.075f));
            }
        }
    }

    void CathedralCeiling(Geo g)
    {
        for (float x = -HalfW; x < HalfW - 0.01f; x += 1f)
            for (float z = ZBack; z < ZFar - 0.01f; z += 1f)
                Quad(g, new Vector3(x, Hgt, z), new Vector3(x, Hgt, z + 1f), new Vector3(x + 1f, Hgt, z + 1f), new Vector3(x + 1f, Hgt, z), Vector3.down, Jitter(StoneC * 0.7f, 0.1f));
        for (float z = ZBack + 1f; z < ZFar - 0.5f; z += 3f)
            Box(g, new Vector3(-HalfW, Hgt - 0.38f, z - 0.17f), new Vector3(HalfW, Hgt, z + 0.17f), Wood * 0.9f, true);
        Box(g, new Vector3(-0.2f, Hgt - 0.3f, ZBack), new Vector3(0.2f, Hgt, ZFar), Wood * 0.85f, true);
    }

    void Wax(Geo g)
    {
        foreach (Vector4 w in waxes)
        {
            Vector3 b = new Vector3(w.x, w.y, w.z);
            Box(g, b - new Vector3(0.018f, 0f, 0.018f), b + new Vector3(0.018f, w.w, 0.018f), new Color(0.82f, 0.76f, 0.6f), false, 0.3f);
        }
    }

    // --- flames, shafts, motes ----------------------------------------------------------------------

    Mesh FlameMesh()
    {
        var g = new Geo();
        var orange = new Color32(255, 140, 38, 0);
        foreach (Vector4 f in flames)
        {
            Vector3 p = new Vector3(f.x, f.y, f.z);
            float s = f.w;
            int b = g.Add(p - Vector3.up * 0.012f * s, new Color32(255, 110, 25, 0), Vector2.zero);
            int r0 = g.Add(p + new Vector3(0.014f * s, 0.016f * s, 0f), new Color32(255, 150, 40, 70), Vector2.zero);
            int r1 = g.Add(p + new Vector3(0f, 0.016f * s, 0.014f * s), new Color32(255, 150, 40, 70), Vector2.zero);
            int r2 = g.Add(p + new Vector3(-0.014f * s, 0.016f * s, 0f), new Color32(255, 150, 40, 70), Vector2.zero);
            int r3 = g.Add(p + new Vector3(0f, 0.016f * s, -0.014f * s), new Color32(255, 150, 40, 70), Vector2.zero);
            int t = g.Add(p + Vector3.up * 0.065f * s, new Color32(255, 235, 150, 255), Vector2.zero);
            int[] ring = { r0, r1, r2, r3 };
            for (int k = 0; k < 4; k++)
            {
                int a = ring[k], c = ring[(k + 1) % 4];
                g.T.Add(b); g.T.Add(a); g.T.Add(c);
                g.T.Add(a); g.T.Add(t); g.T.Add(c);
            }
        }
        if (g.V.Count == 0) g.Add(Vector3.zero, orange, Vector2.zero);
        return g.ToMesh("World Flames");
    }

    struct ShaftSpec
    {
        public Vector3 Top, Bottom;
        public float WTop, WBot;
        public Color Tint;
    }
    readonly List<ShaftSpec> shafts = new List<ShaftSpec>();

    void AddShaft(Vector3 top, Vector3 bottom, float wTop, float wBot, Color tint) =>
        shafts.Add(new ShaftSpec { Top = top, Bottom = bottom, WTop = wTop, WBot = wBot, Tint = tint });

    void CathedralShafts()
    {
        foreach (float z in new[] { 8f, 16f })
            for (int s = -1; s <= 1; s += 2)
                AddShaft(new Vector3(HalfW * s - 0.15f * s, 3.3f, z), new Vector3(2.5f * s, 0f, z + 1.4f), 0.45f, 1.1f, Cool * 0.55f);
        AddShaft(new Vector3(0f, 3.4f, ZFar - 0.3f), new Vector3(0f, 0f, 16.6f), 0.9f, 1.8f, Cool * 0.6f);
    }

    Mesh ShaftMesh()
    {
        var g = new Geo();
        foreach (ShaftSpec sp in shafts) Shaft(g, sp.Top, sp.Bottom, sp.WTop, sp.WBot, sp.Tint);
        if (g.V.Count == 0) g.Add(Vector3.zero, new Color32(0, 0, 0, 255), Vector2.zero);
        return g.ToMesh("World Fog Shafts");
    }

    void Shaft(Geo g, Vector3 top, Vector3 bottom, float wTop, float wBot, Color tint)
    {
        Vector3 d = (bottom - top).normalized;
        Vector3 e1 = Vector3.Cross(d, Vector3.up);
        if (e1.sqrMagnitude < 1e-4f) e1 = Vector3.right;
        e1.Normalize();
        Vector3 e2 = Vector3.Cross(d, e1).normalized;
        Color32 edge = new Color32(0, 0, 0, 255);
        Color32 cTop = new Color32(B(tint.r * 0.9f), B(tint.g * 0.9f), B(tint.b * 0.9f), 255);
        Color32 cBot = new Color32(B(tint.r * 0.28f), B(tint.g * 0.28f), B(tint.b * 0.28f), 255);
        for (int k = 0; k < 3; k++)
        {
            float a = k * Mathf.PI / 3f;
            Vector3 e = e1 * Mathf.Cos(a) + e2 * Mathf.Sin(a);
            int tl = g.Add(top - e * wTop, edge, Vector2.zero);
            int tc = g.Add(top, cTop, Vector2.zero);
            int tr = g.Add(top + e * wTop, edge, Vector2.zero);
            int bl = g.Add(bottom - e * wBot, edge, Vector2.zero);
            int bc = g.Add(bottom, cBot, Vector2.zero);
            int br = g.Add(bottom + e * wBot, edge, Vector2.zero);
            g.T.Add(tl); g.T.Add(tc); g.T.Add(bc); g.T.Add(tl); g.T.Add(bc); g.T.Add(bl);
            g.T.Add(tc); g.T.Add(tr); g.T.Add(br); g.T.Add(tc); g.T.Add(br); g.T.Add(bc);
        }
    }

    Mesh MoteMesh()
    {
        var g = new Geo();
        Color32 mc = moteC;
        for (int i = 0; i < moteN; i++)
        {
            Vector3 p = new Vector3(Mathf.Lerp(-HalfW + 0.4f, HalfW - 0.4f, Rf()), Mathf.Lerp(0.2f, Hgt - 0.3f, Rf()), Mathf.Lerp(ZBack + 1f, ZFar - 1f, Rf()));
            byte ph = (byte)rnd.Next(0, 255);
            var c = new Color32(mc.r, mc.g, mc.b, ph);
            int a = g.Add(p, c, new Vector2(-1f, -1f));
            g.Add(p, c, new Vector2(1f, -1f));
            g.Add(p, c, new Vector2(1f, 1f));
            g.Add(p, c, new Vector2(-1f, 1f));
            g.T.Add(a); g.T.Add(a + 1); g.T.Add(a + 2); g.T.Add(a); g.T.Add(a + 2); g.T.Add(a + 3);
        }
        Mesh m = g.ToMesh("World Motes");
        m.bounds = new Bounds(new Vector3(0f, Hgt * 0.5f, 0.5f * (ZBack + ZFar)), new Vector3(HalfW * 2f + 4f, Hgt + 4f, ZFar - ZBack + 4f)); // the shader drifts them
        return m;
    }
}
