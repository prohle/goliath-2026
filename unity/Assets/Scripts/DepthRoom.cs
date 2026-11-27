using System;
using System.Collections.Generic;
using Meta.XR.EnvironmentDepth;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Brief 42, the room read that cannot fail: the walls, the ceiling and the furniture tops from the Quest 3's
/// own depth sensors (the Depth API: Meta XR Core's EnvironmentDepthManager over the OpenXR
/// XR_META_environment_depth provider), no Space Setup, no scene model.
///
/// From launch, about three times a second, the left eye's environment depth texture is sampled on the GPU
/// into a 64 x 64 float target (Hidden/Goliath/DepthSample), read back asynchronously, and every texel is
/// unprojected to a world point through the inverse of the frame's own reprojection matrix (the matrix the
/// occlusion shaders use, captured in the same onBeforeRender as the texture). The points land in 8 cm voxels
/// (a voxel counts once it was hit twice). The player's own body is skipped (points within 0.8 m of the eye, and
/// anything under the head within 0.45 m horizontally).
///
/// firstBuildS after the first depth frame the voxels become a room: the ceiling is the densest voxel layer over
/// 1.9 m; voxel columns that are filled over at least 0.7 m of height are wall columns, and RANSAC fits up to
/// eight straight wall segments through them (each at least 0.5 m long, its normal facing the player); columns
/// whose highest filled voxel sits 0.15-1.3 m up with clear space over it are top cells, grouped by height into
/// furniture tops. Both counts are logged ("[GOLIATH room] depth mesh: ..."). When the scene model read nothing,
/// RoomScene.ApplyDepth makes them the room; when the anchors loaded, the depth room is only logged. After
/// runForS (or once the anchors are the room) the depth provider is switched off: it costs nothing in play.
/// </summary>
public class DepthRoom : MonoBehaviour
{
    [SerializeField] float sampleEveryS = 0.3f;
    [SerializeField] int grid = 64;
    [Tooltip("Seconds of depth before the first room build; a second build at runForS if the first found under 2 walls.")]
    [SerializeField] float firstBuildS = 6f;
    [SerializeField] float runForS = 24f;
    [Tooltip("No depth frame this long after start: give up (the HUD's floor-only notice may then show).")]
    [SerializeField] float noFrameGiveUpS = 12f;
    [SerializeField] float voxelM = 0.08f;
    [SerializeField] float maxRangeM = 4.5f;
    [SerializeField] float minRangeM = 0.8f;
    [SerializeField] float bodyClearM = 0.45f;
    [SerializeField] float wallMinSpanM = 0.7f;
    [SerializeField] float wallMinLenM = 0.5f;
    [SerializeField] float wallInlierM = 0.07f;
    [SerializeField] int maxWalls = 8;

    static readonly int DepthTexID = Shader.PropertyToID("_EnvironmentDepthTexture");
    static readonly int ReprojID = Shader.PropertyToID("_EnvironmentDepthReprojectionMatrices");

    RoomScene room;
    EnvironmentDepthManager mgr;
    Material sampler;
    RenderTexture rt;
    bool pending;
    bool hooked;
    float nextSample;
    float startedAt = -1f;
    float firstFrameAt = -1f;
    int frames, points, skippedBody;
    int flipVotes, keepVotes, votesLeft = 6;
    bool flip;
    bool decidedFlip;
    int builds;
    bool applied;
    bool stopped;
    string lastSummary = "";
    readonly Dictionary<int, byte> vox = new Dictionary<int, byte>(1 << 14);

    /// <summary>Brief 42: the last build's numbers, for the soak and the report.</summary>
    public int Walls { get; private set; }
    public int Tops { get; private set; }
    public bool Ceiling { get; private set; }

    void Awake()
    {
        room = GetComponent<RoomScene>();
    }

    void Start()
    {
        startedAt = Time.realtimeSinceStartup;
        bool supported = false;
        try { supported = EnvironmentDepthManager.IsSupported; }
        catch (Exception e) { Debug.Log("[GOLIATH room] depth: IsSupported threw " + e.Message); }
        Shader sh = Shader.Find("Hidden/Goliath/DepthSample");
        if (!supported || sh == null)
        {
            GiveUp(!supported ? "the Depth API is not supported here (no OpenXR occlusion subsystem, or not a Quest 3)" : "the depth sampling shader is missing from the build");
            return;
        }
        sampler = new Material(sh);
        rt = new RenderTexture(grid, grid, 0, RenderTextureFormat.RFloat) { name = "Goliath depth sample", filterMode = FilterMode.Point };
        rt.Create();
        // An inactive holder: the manager's Awake/OnEnable run only after its settings are in (no occlusion
        // keywords, no soft-occlusion preprocessing: this game samples the depth, it does not occlude with it).
        var holder = new GameObject("Depth (brief 42)");
        holder.SetActive(false);
        holder.transform.SetParent(transform, false);
        mgr = holder.AddComponent<EnvironmentDepthManager>();
        mgr.OcclusionShadersMode = OcclusionShadersMode.None;
        holder.SetActive(true);
        Application.onBeforeRender += Sample; // after the manager's own handler: the texture and matrices are this frame's
        hooked = true;
        Debug.Log($"[GOLIATH room] depth: Depth API started at t={startedAt:F1} s (EnvironmentDepthManager, provider {(supported ? "supported" : "-")}), " +
                  $"sampling {grid}x{grid} every {sampleEveryS:F1} s, first build {firstBuildS:F0} s after the first frame");
    }

    void OnDestroy()
    {
        if (hooked) Application.onBeforeRender -= Sample;
        if (rt != null) rt.Release();
        if (sampler != null) Destroy(sampler);
    }

    void GiveUp(string why)
    {
        Debug.Log($"[GOLIATH room] depth mesh: 0 surfaces - {why}");
        if (room != null) room.DepthGaveUp = true;
        Stop();
    }

    void Stop()
    {
        if (stopped) return;
        stopped = true;
        if (hooked)
        {
            Application.onBeforeRender -= Sample;
            hooked = false;
        }
        if (mgr != null) mgr.enabled = false; // the provider off: no depth cost in play
    }

    void Update()
    {
        if (stopped || startedAt < 0f) return;
        float now = Time.realtimeSinceStartup;
        if (firstFrameAt < 0f)
        {
            if (now - startedAt > noFrameGiveUpS)
                GiveUp($"no depth frame in {noFrameGiveUpS:F0} s (available {(mgr != null && mgr.IsDepthAvailable)}, " +
                       $"permission {(Permission(OVRPermissionsRequester.ScenePermission) ? "granted" : "NOT granted")})");
            return;
        }
        float since = now - firstFrameAt;
        if (builds == 0 && since >= firstBuildS) Build();
        else if (builds == 1 && since >= runForS)
        {
            if (applied && Walls < 2) Build();
            else if (!applied && !(room != null && room.RealReady)) Build(); // nothing usable yet: one more look
            Stop();
            Debug.Log($"[GOLIATH room] depth: provider off after {since:F0} s ({frames} frames, {points} points, {vox.Count} voxels)");
        }
        // the anchors are the room and the depth room is logged: no reason to keep the sensors' depth on
        if (builds >= 1 && !applied && room != null && room.RealReady && !room.DepthMode && !RoomScene.ForceDepth) Stop(); // brief 48: the ghost world never counts as the anchors
    }

    static bool Permission(string p)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try { return UnityEngine.Android.Permission.HasUserAuthorizedPermission(p); }
        catch (Exception) { return false; }
#else
        return false;
#endif
    }

    // --- sampling ---------------------------------------------------------------------------------

    void Sample()
    {
        if (stopped || pending || mgr == null || !mgr.IsDepthAvailable) return;
        float now = Time.realtimeSinceStartup;
        if (now < nextSample) return;
        nextSample = now + sampleEveryS;
        Texture tex = Shader.GetGlobalTexture(DepthTexID);
        if (tex == null) return;
        Matrix4x4[] m = Shader.GetGlobalMatrixArray(ReprojID);
        if (m == null || m.Length == 0) return;
        Matrix4x4 inv = m[0].inverse;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 head = cam.transform.position;
        float floor = FloorWorldY();
        if (firstFrameAt < 0f)
        {
            firstFrameAt = now;
            Debug.Log($"[GOLIATH room] depth: first frame at t={now:F1} s ({tex.width}x{tex.height}, {tex.dimension}, {tex.graphicsFormat})");
        }
        Graphics.Blit(null, rt, sampler);
        pending = true;
        AsyncGPUReadback.Request(rt, 0, TextureFormat.RFloat, req => Read(req, inv, head, floor));
    }

    float FloorWorldY()
    {
        if (room != null && room.RealReady && !room.DepthMode) return room.FloorY;
        if (rig == null) rig = FindFirstObjectByType<OVRCameraRig>();
        Transform ts = rig != null && rig.trackingSpace != null ? rig.trackingSpace : Camera.main != null ? Camera.main.transform.parent : null;
        return ts != null ? ts.position.y : 0f;
    }

    OVRCameraRig rig;

    void Read(AsyncGPUReadbackRequest req, Matrix4x4 inv, Vector3 head, float floor)
    {
        pending = false;
        if (stopped || req.hasError) return;
        var data = req.GetData<float>();
        if (data.Length < grid * grid) return;
        frames++;
        if (!decidedFlip)
        {
            // the readback's row order against the depth texture's v: the true one puts a dense plane on the floor
            int keep = 0, flipped = 0;
            for (int y = 0; y < grid; y += 2)
                for (int x = 0; x < grid; x += 2)
                {
                    float d = data[y * grid + x];
                    if (!Unproject(inv, x, y, d, false, out Vector3 a) || !Unproject(inv, x, y, d, true, out Vector3 b)) continue;
                    if (Mathf.Abs(a.y - floor) < 0.05f) keep++;
                    if (Mathf.Abs(b.y - floor) < 0.05f) flipped++;
                }
            keepVotes += keep;
            flipVotes += flipped;
            if (--votesLeft <= 0)
            {
                decidedFlip = true;
                flip = flipVotes > keepVotes * 2;
                Debug.Log($"[GOLIATH room] depth: row order {(flip ? "FLIPPED" : "as read")} (floor-plane support {keepVotes} as read vs {flipVotes} flipped)");
                vox.Clear(); // the voting frames are re-read with the decided order from now on
                points = 0;
            }
            else return;
        }
        for (int y = 0; y < grid; y++)
        {
            for (int x = 0; x < grid; x++)
            {
                if (!Unproject(inv, x, y, data[y * grid + x], flip, out Vector3 p)) continue;
                Vector3 to = p - head;
                float r = to.magnitude;
                if (r > maxRangeM || r < minRangeM) continue;
                if (p.y < head.y - 0.1f && to.x * to.x + to.z * to.z < bodyClearM * bodyClearM)
                {
                    skippedBody++;
                    continue; // the player's legs and feet
                }
                if (p.y < floor - 0.3f || p.y > floor + 4f) continue;
                int key = Key(p);
                vox.TryGetValue(key, out byte c);
                if (c < 255) vox[key] = (byte)(c + 1);
                points++;
            }
        }
    }

    bool Unproject(Matrix4x4 inv, int x, int y, float d, bool flipRows, out Vector3 p)
    {
        p = default;
        if (!(d > 0f) || d >= 0.9999f) return false;
        float u = (x + 0.5f) / grid;
        float v = (y + 0.5f) / grid;
        if (flipRows) v = 1f - v;
        Vector4 w = inv * new Vector4(u * 2f - 1f, v * 2f - 1f, d * 2f - 1f, 1f);
        if (Mathf.Abs(w.w) < 1e-6f) return false;
        p = new Vector3(w.x / w.w, w.y / w.w, w.z / w.w);
        return !float.IsNaN(p.x) && !float.IsInfinity(p.x);
    }

    int Key(Vector3 p) => Pack(Mathf.FloorToInt(p.x / voxelM), Mathf.FloorToInt(p.y / voxelM), Mathf.FloorToInt(p.z / voxelM));
    static int Pack(int ix, int iy, int iz) => ((ix + 512) & 1023) << 20 | ((iy + 512) & 1023) << 10 | ((iz + 512) & 1023);
    static void Unpack(int k, out int ix, out int iy, out int iz)
    {
        ix = ((k >> 20) & 1023) - 512;
        iy = ((k >> 10) & 1023) - 512;
        iz = (k & 1023) - 512;
    }

    // --- the room out of the voxels -----------------------------------------------------------------

    void Build()
    {
        builds++;
        float t0 = Time.realtimeSinceStartup;
        float floor = FloorWorldY();
        Camera cam = Camera.main;
        Vector3 head = cam != null ? cam.transform.position : new Vector3(0f, floor + 1.6f, 0f);
        int floorIy = Mathf.FloorToInt(floor / voxelM);

        // levels per column (bit L = a solid voxel L voxels over the floor's), and the ceiling's layer census
        var cols = new Dictionary<int, ulong>(vox.Count / 4 + 16);
        var layer = new Dictionary<int, int>();
        int solid = 0;
        foreach (var kv in vox)
        {
            if (kv.Value < 2) continue; // seen once: noise
            solid++;
            Unpack(kv.Key, out int ix, out int iy, out int iz);
            int lv = iy - floorIy;
            if (lv < 1 || lv > 63) continue; // the floor itself, or under it
            int ck = Pack(ix, 0, iz);
            cols.TryGetValue(ck, out ulong bits);
            cols[ck] = bits | (1UL << lv);
            if (lv * voxelM > 1.9f)
            {
                layer.TryGetValue(lv, out int n);
                layer[lv] = n + 1;
            }
        }
        bool ceiling = false;
        float ceilY = 0f;
        int ceilLv = 64, best = 0;
        foreach (var kv in layer)
        {
            if (kv.Value > best)
            {
                best = kv.Value;
                ceilLv = kv.Key;
            }
        }
        if (best >= 25)
        {
            ceiling = true;
            ceilY = floor + (ceilLv + 0.5f) * voxelM;
        }
        int wallTopLv = ceiling ? ceilLv - 2 : Mathf.RoundToInt(2.3f / voxelM);
        int wallLoLv = Mathf.RoundToInt(0.3f / voxelM);
        int needLv = Mathf.CeilToInt(wallMinSpanM / voxelM);

        var wallPts = new List<Vector2>();
        var wallTop = new List<int>();
        var topCells = new Dictionary<int, int>(); // column key -> top level
        int topLo = Mathf.RoundToInt(0.15f / voxelM), topHi = Mathf.RoundToInt(1.3f / voxelM);
        foreach (var kv in cols)
        {
            Unpack(kv.Key, out int ix, out _, out int iz);
            ulong bits = kv.Value;
            int span = 0, hiLv = 0;
            for (int lv = wallLoLv; lv <= Mathf.Min(wallTopLv, 63); lv++)
                if ((bits & (1UL << lv)) != 0)
                {
                    span++;
                    hiLv = lv;
                }
            Vector2 c = new Vector2((ix + 0.5f) * voxelM, (iz + 0.5f) * voxelM);
            if (span >= needLv)
            {
                wallPts.Add(c);
                wallTop.Add(hiLv);
                continue;
            }
            // a top: the highest solid level in 0.15-1.3 m with 0.4 m clear over it (under the ceiling layer)
            int top = -1;
            for (int lv = topHi; lv >= topLo; lv--)
                if ((bits & (1UL << lv)) != 0)
                {
                    top = lv;
                    break;
                }
            if (top < 0) continue;
            bool clear = true;
            int clearTo = Mathf.Min(top + Mathf.RoundToInt(0.4f / voxelM), wallTopLv);
            for (int lv = top + 1; lv <= clearTo; lv++)
                if ((bits & (1UL << lv)) != 0)
                {
                    clear = false;
                    break;
                }
            if (clear) topCells[kv.Key] = top;
        }

        // walls: RANSAC lines through the wall columns
        var walls = new List<RoomScene.DepthWall>();
        var rnd = new System.Random(42 + builds);
        var alive = new List<int>(wallPts.Count);
        for (int i = 0; i < wallPts.Count; i++) alive.Add(i);
        var lens = new List<string>();
        for (int round = 0; round < maxWalls * 3 && walls.Count < maxWalls && alive.Count >= 10; round++)
        {
            int bestN = 0;
            Vector2 bo = default, bd = default;
            for (int it = 0; it < 220; it++)
            {
                Vector2 a = wallPts[alive[rnd.Next(alive.Count)]];
                Vector2 b = wallPts[alive[rnd.Next(alive.Count)]];
                Vector2 d = b - a;
                float len = d.magnitude;
                if (len < 0.3f || len > 5f) continue;
                d /= len;
                Vector2 n = new Vector2(-d.y, d.x);
                int cnt = 0;
                foreach (int i in alive)
                    if (Mathf.Abs(Vector2.Dot(wallPts[i] - a, n)) < wallInlierM) cnt++;
                if (cnt <= bestN) continue;
                bestN = cnt;
                bo = a;
                bd = d;
            }
            if (bestN < 10) break;
            Vector2 bn = new Vector2(-bd.y, bd.x);
            var inl = new List<(float t, int i)>();
            foreach (int i in alive)
                if (Mathf.Abs(Vector2.Dot(wallPts[i] - bo, bn)) < wallInlierM) inl.Add((Vector2.Dot(wallPts[i] - bo, bd), i));
            inl.Sort((x, y) => x.t.CompareTo(y.t));
            // the longest run without a gap over 0.35 m
            int rs = 0, bs = 0, be = 0;
            for (int k = 1; k <= inl.Count; k++)
            {
                if (k < inl.Count && inl[k].t - inl[k - 1].t <= 0.35f) continue;
                if (inl[k - 1].t - inl[rs].t > inl[be].t - inl[bs].t)
                {
                    bs = rs;
                    be = k - 1;
                }
                rs = k;
            }
            var remove = new HashSet<int>();
            foreach (var x in inl) remove.Add(x.i);
            alive.RemoveAll(remove.Contains);
            float runLen = inl[be].t - inl[bs].t;
            if (runLen < wallMinLenM || be - bs + 1 < 8) continue;
            // refit through the run (least squares direction from its spread)
            Vector2 mean = Vector2.zero;
            for (int k = bs; k <= be; k++) mean += wallPts[inl[k].i];
            mean /= be - bs + 1;
            float sxx = 0f, sxz = 0f, szz = 0f;
            int topSum = 0;
            for (int k = bs; k <= be; k++)
            {
                Vector2 q = wallPts[inl[k].i] - mean;
                sxx += q.x * q.x;
                sxz += q.x * q.y;
                szz += q.y * q.y;
                topSum += wallTop[inl[k].i];
            }
            float ang = 0.5f * Mathf.Atan2(2f * sxz, sxx - szz);
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            float tmin = float.MaxValue, tmax = float.MinValue;
            for (int k = bs; k <= be; k++)
            {
                float t = Vector2.Dot(wallPts[inl[k].i] - mean, dir);
                tmin = Mathf.Min(tmin, t);
                tmax = Mathf.Max(tmax, t);
            }
            Vector2 A2 = mean + dir * (tmin - voxelM * 0.5f), B2 = mean + dir * (tmax + voxelM * 0.5f);
            Vector3 nrm = new Vector3(-dir.y, 0f, dir.x);
            Vector3 mid = new Vector3(mean.x, floor, mean.y);
            if (Vector3.Dot(new Vector3(head.x - mid.x, 0f, head.z - mid.z), nrm) < 0f) nrm = -nrm; // into the room
            float height = ceiling ? ceilY - floor : (topSum / (float)(be - bs + 1) + 1f) * voxelM;
            walls.Add(new RoomScene.DepthWall
            {
                A = new Vector3(A2.x, floor, A2.y),
                B = new Vector3(B2.x, floor, B2.y),
                Normal = nrm,
                Height = Mathf.Max(height, 1.2f),
            });
            lens.Add((tmax - tmin + voxelM).ToString("F1"));
        }

        // tops: connected top cells of one height (+-1 level), at least 6 cells, away from the walls
        var tops = new List<RoomScene.DepthTop>();
        var seen = new HashSet<int>();
        var stack = new Stack<int>();
        foreach (var kv in topCells)
        {
            if (seen.Contains(kv.Key)) continue;
            Unpack(kv.Key, out int sx, out _, out int sz);
            if (NearWall(walls, new Vector2((sx + 0.5f) * voxelM, (sz + 0.5f) * voxelM), 0.15f)) continue;
            int n = 0, lvSum = 0;
            int minX = sx, maxX = sx, minZ = sz, maxZ = sz;
            stack.Clear();
            stack.Push(kv.Key);
            seen.Add(kv.Key);
            int baseLv = kv.Value;
            while (stack.Count > 0)
            {
                int k = stack.Pop();
                Unpack(k, out int cx, out _, out int cz);
                n++;
                lvSum += topCells[k];
                minX = Mathf.Min(minX, cx);
                maxX = Mathf.Max(maxX, cx);
                minZ = Mathf.Min(minZ, cz);
                maxZ = Mathf.Max(maxZ, cz);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nk = Pack(cx + dx, 0, cz + dz);
                        if (seen.Contains(nk) || !topCells.TryGetValue(nk, out int nl) || Mathf.Abs(nl - baseLv) > 1) continue;
                        if (NearWall(walls, new Vector2((cx + dx + 0.5f) * voxelM, (cz + dz + 0.5f) * voxelM), 0.15f)) continue;
                        seen.Add(nk);
                        stack.Push(nk);
                    }
            }
            if (n < 6) continue;
            float topY = floor + (lvSum / (float)n + 1f) * voxelM; // the surface sits at the top of its level
            tops.Add(new RoomScene.DepthTop
            {
                Min = new Vector2(minX * voxelM, minZ * voxelM),
                Max = new Vector2((maxX + 1) * voxelM, (maxZ + 1) * voxelM),
                Top = topY,
            });
        }
        tops.Sort((a, b) => ((b.Max - b.Min).x * (b.Max - b.Min).y).CompareTo((a.Max - a.Min).x * (a.Max - a.Min).y));
        if (tops.Count > 10) tops.RemoveRange(10, tops.Count - 10);

        Walls = walls.Count;
        Tops = tops.Count;
        Ceiling = ceiling;
        int surfaces = walls.Count + tops.Count + (ceiling ? 1 : 0);
        lastSummary = $"{walls.Count} walls{(lens.Count > 0 ? " (" + string.Join(", ", lens) + " m)" : "")}, ceiling {(ceiling ? (ceilY - floor).ToString("F2") + " m up" : "none seen")}, " +
                      $"{tops.Count} furniture tops, from {points} points in {frames} depth frames ({solid} solid voxels of {vox.Count}, {wallPts.Count} wall columns, " +
                      $"{topCells.Count} top cells, {skippedBody} body points skipped), floor {floor:F2}, built in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms";
        Debug.Log($"[GOLIATH room] depth mesh build {builds}: {surfaces} surfaces - {lastSummary}");
        if (surfaces == 0)
        {
            if (builds >= 2 || runForS <= firstBuildS) GiveUp("the depth saw no wall, ceiling or top");
            return;
        }
        bool anchorsWin = room != null && room.RealReady && !room.DepthMode && !RoomScene.ForceDepth;
        if (anchorsWin)
        {
            Debug.Log($"[GOLIATH room] depth mesh: {surfaces} surfaces (logged; the scene model's anchors are the room)");
            return;
        }
        if (walls.Count == 0 && tops.Count == 0)
        {
            if (builds >= 2) GiveUp("the depth saw a ceiling but no wall or top to stand on");
            return;
        }
        if (room != null && room.ApplyDepth(floor, walls, ceiling, ceilY, tops, "depth mesh: " + lastSummary))
        {
            applied = true;
            Debug.Log($"[GOLIATH room] depth mesh APPLIED: the ghosts live on {walls.Count} walls, {(ceiling ? "the ceiling, " : "")}{tops.Count} tops" +
                      $"{(RoomScene.ForceDepth ? " (forced by the soak)" : " (the scene model read nothing)")}");
        }
    }

    static bool NearWall(List<RoomScene.DepthWall> walls, Vector2 p, float m)
    {
        foreach (RoomScene.DepthWall w in walls)
        {
            Vector2 a = new Vector2(w.A.x, w.A.z), b = new Vector2(w.B.x, w.B.z);
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
            if ((a + ab * t - p).sqrMagnitude < m * m) return true;
        }
        return false;
    }
}
