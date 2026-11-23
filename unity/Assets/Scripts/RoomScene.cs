using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One place a ghost can crawl out of the room: a segment (Direction is the full segment vector) or a
/// point (Direction zero). Normal is horizontal and points into the room, the way the ghost steps out.
/// World space, which is also Horde space (the Horde root sits at the origin; only the 80 ms shake moves it).
/// </summary>
public struct SpawnEdge
{
    public Vector3 Position;
    public Vector3 Direction;
    public Vector3 Normal;
    public string Kind; // floor-wall | corner | furniture-foot | furniture-top

    public Vector3 At(float t) => Position + Direction * t;
}

/// <summary>
/// The real room, from the Quest's Scene model, through the Meta XR Core SDK's OVRAnchor API (the
/// non-deprecated core path; OVRSceneManager is marked obsolete since v65 and needs prefabs per plane).
///
/// At startup, once the USE_SCENE permission is granted (OVRManager asks on startup), it fetches every
/// scene anchor with a 2D or 3D bound, enables OVRLocatable where needed, and reads each pose once. By
/// geometry, not label:
/// - the lowest horizontal plane is the floor; horizontal planes above ceilingMinM are the ceiling;
/// - vertical planes at least wallMinHeightM tall are walls; their bottom edge is a floor-wall seam;
/// - wall seam ends that meet another wall's within cornerMatchM are wall-wall corners;
/// - every other horizontal plane and every 3D volume (table, couch, bed, storage, ...) is an obstacle:
///   a footprint rectangle with a top height. Its four foot corners and four top corners are spawn points.
/// Ghosts climb obstacles (SurfaceTop / SurfaceBelow) and spawn from the edges (TryPickSpawn).
///
/// Fallback: no permission, no Space Setup, no anchors, or a fetch that fails or times out: Ready stays
/// false and WaveManager uses its floor ring around the player (1-3 m); ghosts walk on the tracking
/// floor (y 0) with nothing to climb. A later grant switches to the room on the next spawn.
/// </summary>
public class RoomScene : MonoBehaviour
{
    [Header("Fetch")]
    [SerializeField] float permissionPollS = 0.5f;
    [SerializeField] float locateTimeoutS = 5f;

    [Header("Geometry (metres)")]
    [SerializeField] float wallMinHeightM = 1.2f;
    [SerializeField] float ceilingMinM = 1.9f;
    [SerializeField] float cornerMatchM = 0.15f;
    [Tooltip("A spawn sits this far off the wall or furniture, into the room. Brief 24: x3 for 45 cm ghosts.")]
    [SerializeField] float spawnOffsetM = 0.27f;
    [Tooltip("Top spawns sit this far inside the furniture's top edge (at most half the top).")]
    [SerializeField] float topInsetM = 0.18f;
    [SerializeField] float minObstacleHeightM = 0.09f;
    [Tooltip("Brief 24: wall colliders are this thick, set behind the wall plane.")]
    [SerializeField] float wallThicknessM = 0.1f;

    /// <summary>Brief 24: the physics layer of the room colliders (an unnamed user layer; the ghosts and
    /// hands have no colliders on it). Ghost raycasts use Mask.</summary>
    public const int Layer = 30;
    public static int Mask => 1 << Layer;

    struct Obstacle
    {
        public Vector2 C;  // footprint centre, world xz
        public Vector2 U;  // footprint axes, unit, world xz
        public Vector2 V;
        public float Hu;   // half extents along U and V
        public float Hv;
        public float Top;  // world y of the top surface

        public bool Contains(float x, float z)
        {
            Vector2 d = new Vector2(x - C.x, z - C.y);
            return Mathf.Abs(Vector2.Dot(d, U)) <= Hu && Mathf.Abs(Vector2.Dot(d, V)) <= Hv;
        }

        public Vector3 Corner(float su, float sv, float y, float inset) =>
            ToWorld(C + U * (su * Mathf.Max(Hu - inset, Hu * 0.5f)) + V * (sv * Mathf.Max(Hv - inset, Hv * 0.5f)), y);
    }

    struct Wall
    {
        public Vector3 A; // bottom seam ends, at floor height
        public Vector3 B;
        public Vector3 Normal;
        public float Height;
    }

    enum State { WaitingPermission, Fetching, Locating, Ready, Failed }

    readonly List<SpawnEdge> edges = new List<SpawnEdge>();
    readonly List<Obstacle> obstacles = new List<Obstacle>();
    readonly List<OVRAnchor> anchors = new List<OVRAnchor>();
    readonly List<int> nearBuf = new List<int>();
    State state = State.WaitingPermission;
    float nextPoll;
    float locateDeadline;
    int pendingLocates;
    Transform colliderRoot;
    Transform floorBox;

    /// <summary>
    /// Brief 24: the walking floor exists from the first frame (a 40 m box whose top is y 0, the tracking
    /// floor), so the ghosts' ground raycasts always land; Build moves it to the scene floor and adds the
    /// walls and furniture.
    /// </summary>
    void Awake()
    {
        colliderRoot = new GameObject("Room Colliders").transform;
        floorBox = AddBox("Floor", new Vector3(0f, -0.05f, 0f), Quaternion.identity, new Vector3(40f, 0.1f, 40f)).transform;
        Physics.SyncTransforms();
    }

    BoxCollider AddBox(string name, Vector3 centre, Quaternion rot, Vector3 size)
    {
        var go = new GameObject(name) { layer = Layer };
        go.transform.SetParent(colliderRoot, false);
        go.transform.SetPositionAndRotation(centre, rot);
        var box = go.AddComponent<BoxCollider>();
        box.size = size;
        return box;
    }

    /// <summary>True once the room is read and at least one spawn edge exists.</summary>
    public bool Ready => state == State.Ready && edges.Count > 0;
    public float FloorY { get; private set; }
    public int EdgeCount => edges.Count;
    public int ObstacleCount => obstacles.Count;
    /// <summary>"scene" or "ring": for the log and the report.</summary>
    public string Source => Ready ? "scene" : "ring";

    void Update()
    {
        switch (state)
        {
            case State.WaitingPermission:
                if (Time.unscaledTime < nextPoll) return;
                nextPoll = Time.unscaledTime + permissionPollS;
                if (OVRPermissionsRequester.IsPermissionGranted(OVRPermissionsRequester.Permission.Scene)) Fetch();
                return;
            case State.Locating:
                if (pendingLocates <= 0 || Time.unscaledTime > locateDeadline) Build();
                return;
        }
    }

    void Fetch()
    {
        state = State.Fetching;
        try
        {
            var options = new OVRAnchor.FetchOptions
            {
                ComponentTypes = new[] { typeof(OVRBounded2D), typeof(OVRBounded3D) },
            };
            OVRAnchor.FetchAnchorsAsync(anchors, options).ContinueWith(result =>
            {
                if (!result.Success || anchors.Count == 0)
                {
                    Fail("no scene anchors (fetch " + result.Status + ", " + anchors.Count +
                         " anchors): has Space Setup been run in this room?");
                    return;
                }
                Locate();
            });
        }
        catch (Exception e)
        {
            Fail("fetch threw " + e.Message);
        }
    }

    void Locate()
    {
        state = State.Locating;
        pendingLocates = 0;
        locateDeadline = Time.unscaledTime + locateTimeoutS;
        foreach (OVRAnchor a in anchors)
        {
            if (!a.TryGetComponent(out OVRLocatable loc) || loc.IsEnabled) continue;
            pendingLocates++;
            loc.SetEnabledAsync(true).ContinueWith(_ => pendingLocates--);
        }
    }

    void Fail(string why)
    {
        state = State.Failed;
        Debug.Log("RoomScene: " + why + ". Spawning from the floor ring around the player instead.");
    }

    // --- reading the room -------------------------------------------------------------------------

    struct ScenePlane
    {
        public Vector3[] Corners; // world, rect order
        public Vector3 Normal;
        public Vector3 Pos;
        public Quaternion Rot;
        public Rect Rect;
    }

    void Build()
    {
        Transform space = TrackingSpace();
        var planes = new List<ScenePlane>();
        var volumes = new List<(Vector3 pos, Quaternion rot, Bounds b)>();
        foreach (OVRAnchor a in anchors)
        {
            try
            {
                if (!a.TryGetComponent(out OVRLocatable loc) || !loc.IsEnabled) continue;
                if (!loc.TryGetSceneAnchorPose(out OVRLocatable.TrackingSpacePose pose)) continue;
                Vector3? p = space != null ? pose.ComputeWorldPosition(space) : pose.Position;
                Quaternion? q = space != null ? pose.ComputeWorldRotation(space) : pose.Rotation;
                if (!p.HasValue || !q.HasValue) continue;
                if (a.TryGetComponent(out OVRBounded3D b3) && b3.IsEnabled)
                    volumes.Add((p.Value, q.Value, b3.BoundingBox));
                else if (a.TryGetComponent(out OVRBounded2D b2) && b2.IsEnabled)
                {
                    Rect r = b2.BoundingBox;
                    Quaternion rot = q.Value;
                    Vector3 pos = p.Value;
                    planes.Add(new ScenePlane
                    {
                        Pos = pos,
                        Rot = rot,
                        Rect = r,
                        Normal = rot * Vector3.forward,
                        Corners = new[]
                        {
                            pos + rot * new Vector3(r.xMin, r.yMin, 0f), pos + rot * new Vector3(r.xMax, r.yMin, 0f),
                            pos + rot * new Vector3(r.xMax, r.yMax, 0f), pos + rot * new Vector3(r.xMin, r.yMax, 0f),
                        },
                    });
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("RoomScene: skipped an anchor: " + e.Message);
            }
        }

        // floor: the lowest horizontal plane facing up
        bool haveFloor = false;
        FloorY = 0f;
        foreach (ScenePlane pl in planes)
        {
            if (pl.Normal.y < 0.9f) continue;
            if (!haveFloor || pl.Pos.y < FloorY) FloorY = pl.Pos.y;
            haveFloor = true;
        }

        var walls = new List<Wall>();
        Vector3 roomCentre = Vector3.zero;
        int centreN = 0;
        foreach (ScenePlane pl in planes)
        {
            foreach (Vector3 c in pl.Corners)
            {
                roomCentre += c;
                centreN++;
            }
        }
        if (centreN > 0) roomCentre /= centreN;

        foreach (ScenePlane pl in planes)
        {
            if (Mathf.Abs(pl.Normal.y) < 0.2f)
            {
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (Vector3 c in pl.Corners)
                {
                    lo = Mathf.Min(lo, c.y);
                    hi = Mathf.Max(hi, c.y);
                }
                if (hi - lo < wallMinHeightM) continue; // a window, a picture, a screen
                // the two lowest corners are the seam
                var sorted = new List<Vector3>(pl.Corners);
                sorted.Sort((x, y) => x.y.CompareTo(y.y));
                Vector3 n = Flat(pl.Normal);
                if (Vector3.Dot(Flat(roomCentre - pl.Pos), n) < 0f) n = -n; // into the room
                walls.Add(new Wall { A = OnFloor(sorted[0]), B = OnFloor(sorted[1]), Normal = n, Height = hi - FloorY });
            }
            else if (pl.Normal.y > 0.9f && pl.Pos.y > FloorY + minObstacleHeightM && pl.Pos.y < ceilingMinM)
            {
                // a horizontal surface that is neither floor nor ceiling: a table top, a seat, a shelf
                AddObstacle(pl.Pos, pl.Rot, new Vector3(pl.Rect.center.x, pl.Rect.center.y, 0f),
                            new Vector3(pl.Rect.width * 0.5f, pl.Rect.height * 0.5f, 0f));
            }
        }
        foreach (var v in volumes) AddObstacle(v.pos, v.rot, v.b.center, v.b.extents);

        // spawn edges: floor-wall seams, wall-wall corners, furniture feet and tops
        edges.Clear();
        foreach (Wall w in walls)
        {
            Vector3 off = w.Normal * spawnOffsetM;
            edges.Add(new SpawnEdge { Position = w.A + off, Direction = w.B - w.A, Normal = w.Normal, Kind = "floor-wall" });
        }
        for (int i = 0; i < walls.Count; i++)
        {
            for (int j = i + 1; j < walls.Count; j++)
            {
                foreach (Vector3 p in new[] { walls[i].A, walls[i].B })
                {
                    foreach (Vector3 q in new[] { walls[j].A, walls[j].B })
                    {
                        if ((p - q).sqrMagnitude > cornerMatchM * cornerMatchM) continue;
                        Vector3 n = (walls[i].Normal + walls[j].Normal).normalized;
                        edges.Add(new SpawnEdge
                        {
                            Position = 0.5f * (p + q) + n * (spawnOffsetM * 1.5f),
                            Direction = Vector3.zero,
                            Normal = n,
                            Kind = "corner",
                        });
                    }
                }
            }
        }
        foreach (Obstacle o in obstacles)
        {
            for (int k = 0; k < 4; k++)
            {
                float su = k == 0 || k == 3 ? -1f : 1f;
                float sv = k < 2 ? -1f : 1f;
                Vector3 foot = o.Corner(su, sv, FloorY, 0f);
                Vector3 n = Flat(foot - ToWorld(o.C, FloorY)).normalized;
                edges.Add(new SpawnEdge { Position = foot + n * spawnOffsetM, Normal = n, Kind = "furniture-foot" });
                edges.Add(new SpawnEdge { Position = o.Corner(su, sv, o.Top, topInsetM), Normal = n, Kind = "furniture-top" });
            }
        }

        state = State.Ready;
        BuildColliders(walls);
        Debug.Log($"RoomScene: {anchors.Count} anchors -> {planes.Count} planes, {volumes.Count} volumes; " +
                  $"floor y {FloorY:F2}{(haveFloor ? "" : " (none found, using 0)")}, {walls.Count} walls, " +
                  $"{obstacles.Count} obstacles, {edges.Count} spawn edges; colliders: floor + {walls.Count} walls + " +
                  $"{obstacles.Count} furniture boxes on layer {Layer}.");
        if (edges.Count == 0) Debug.Log("RoomScene: no walls or furniture in the scene model; spawning from the floor ring.");
    }

    /// <summary>Brief 24: the room as static box colliders: the floor at the scene floor, each wall a
    /// slab behind its plane, each obstacle a box from the floor to its top (a table is solid to climb).</summary>
    void BuildColliders(List<Wall> walls)
    {
        floorBox.position = new Vector3(0f, FloorY - 0.05f, 0f);
        foreach (Wall w in walls)
        {
            Vector3 along = w.B - w.A;
            float len = along.magnitude;
            if (len < 1e-3f) continue;
            float h = Mathf.Max(w.Height, wallMinHeightM);
            Vector3 c = 0.5f * (w.A + w.B) + Vector3.up * (h * 0.5f) - w.Normal * (wallThicknessM * 0.5f);
            AddBox("Wall", c, Quaternion.LookRotation(w.Normal, Vector3.up), new Vector3(len, h, wallThicknessM));
        }
        foreach (Obstacle o in obstacles)
        {
            float h = o.Top - FloorY;
            Vector3 c = ToWorld(o.C, FloorY + h * 0.5f);
            Quaternion rot = Quaternion.LookRotation(new Vector3(o.V.x, 0f, o.V.y), Vector3.up);
            AddBox("Furniture", c, rot, new Vector3(2f * o.Hu, h, 2f * o.Hv));
        }
        Physics.SyncTransforms();
    }

    void AddObstacle(Vector3 pos, Quaternion rot, Vector3 localCentre, Vector3 localExtents)
    {
        Vector3[] ax = { rot * Vector3.right, rot * Vector3.up, rot * Vector3.forward };
        int vi = 0;
        for (int i = 1; i < 3; i++)
            if (Mathf.Abs(ax[i].y) > Mathf.Abs(ax[vi].y)) vi = i;
        if (Mathf.Abs(ax[vi].y) < 0.9f) return; // tilted: not furniture
        int ui = (vi + 1) % 3;
        int wi = (vi + 2) % 3;
        Vector3 c = pos + rot * localCentre;
        float top = c.y + Mathf.Abs(ax[vi].y) * localExtents[vi];
        if (top < FloorY + minObstacleHeightM || top > ceilingMinM) return;
        obstacles.Add(new Obstacle
        {
            C = new Vector2(c.x, c.z),
            U = new Vector2(ax[ui].x, ax[ui].z).normalized,
            V = new Vector2(ax[wi].x, ax[wi].z).normalized,
            Hu = localExtents[ui],
            Hv = localExtents[wi],
            Top = top,
        });
    }

    static Transform TrackingSpace()
    {
        OVRCameraRig rig = FindFirstObjectByType<OVRCameraRig>();
        if (rig != null && rig.trackingSpace != null) return rig.trackingSpace;
        return Camera.main != null ? Camera.main.transform.parent : null;
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;
    static Vector3 ToWorld(Vector2 xz, float y) => new Vector3(xz.x, y, xz.y);
    Vector3 OnFloor(Vector3 p) => new Vector3(p.x, FloorY, p.z);

    // --- queries ----------------------------------------------------------------------------------

    /// <summary>The highest obstacle top whose footprint holds p (any height), else the floor.</summary>
    public float SurfaceTop(Vector3 p)
    {
        float y = FloorY;
        for (int i = 0; i < obstacles.Count; i++)
            if (obstacles[i].Top > y && obstacles[i].Contains(p.x, p.z)) y = obstacles[i].Top;
        return y;
    }

    /// <summary>The highest surface under p no higher than fromY (a falling ghost lands on it), else the floor.</summary>
    public float SurfaceBelow(Vector3 p, float fromY)
    {
        float y = FloorY;
        for (int i = 0; i < obstacles.Count; i++)
        {
            float top = obstacles[i].Top;
            if (top > y && top <= fromY + 0.015f && obstacles[i].Contains(p.x, p.z)) y = top;
        }
        return y;
    }

    /// <summary>
    /// A spawn point on a random edge: with nearShare odds an edge within nearM of the player
    /// (horizontally), else any edge; never closer than minM. False when no edge qualifies.
    /// </summary>
    public bool TryPickSpawn(Vector3 player, Func<float> r, float nearShare, float nearM, float minM,
                             out Vector3 point, out Vector3 normal)
    {
        point = default;
        normal = Vector3.forward;
        if (!Ready) return false;
        bool wantNear = r() < nearShare;
        nearBuf.Clear();
        for (int i = 0; i < edges.Count; i++)
        {
            float d = FlatDist(ClosestOn(edges[i], player), player);
            if (FlatDist(edges[i].At(0f), player) < minM && FlatDist(edges[i].At(1f), player) < minM) continue;
            if (!wantNear || d <= nearM) nearBuf.Add(i);
        }
        if (nearBuf.Count == 0 && wantNear)
            for (int i = 0; i < edges.Count; i++) nearBuf.Add(i);
        if (nearBuf.Count == 0) return false;

        for (int attempt = 0; attempt < 8; attempt++)
        {
            SpawnEdge e = edges[nearBuf[Mathf.Min((int)(r() * nearBuf.Count), nearBuf.Count - 1)]];
            float t = r();
            Vector3 p = e.At(t);
            float d = FlatDist(p, player);
            if (d < minM || (wantNear && d > nearM && attempt < 7)) continue;
            point = p;
            normal = e.Normal;
            return true;
        }
        return false;
    }

    static float FlatDist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static Vector3 ClosestOn(SpawnEdge e, Vector3 p)
    {
        Vector3 d = e.Direction;
        float len2 = d.x * d.x + d.z * d.z;
        if (len2 < 1e-6f) return e.Position;
        float t = Mathf.Clamp01(((p.x - e.Position.x) * d.x + (p.z - e.Position.z) * d.z) / len2);
        return e.At(t);
    }
}
