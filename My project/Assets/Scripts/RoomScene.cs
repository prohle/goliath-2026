using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// One place a ghost can crawl out of the room: a segment (Direction is the full segment vector) or a
/// point (Direction zero). Normal is horizontal and points into the room, the way the ghost steps out.
/// Up is the surface normal the ghost materialises on (brief 25: the walkable triangle's normal; boxes: up).
/// World space, which is also Horde space (the Horde root sits at the origin; only the 80 ms shake moves it).
/// </summary>
public struct SpawnEdge
{
    public Vector3 Position;
    public Vector3 Direction;
    public Vector3 Normal;
    public Vector3 Up;
    public string Kind; // floor-wall | corner | furniture-foot | furniture-top | top-back

    public Vector3 At(float t) => Position + Direction * t;
}

/// <summary>Brief 25: what a ghost may do on a room triangle (walker thresholds; crawlers read the normal).</summary>
public enum SurfaceKind : byte { Walkable, Climbable, Obstacle }

/// <summary>Brief 25: the Quest scene model's label for the furniture a surface belongs to.</summary>
public enum SurfaceLabel : byte { None, Floor, Wall, Table, Couch, Bed, Storage, Other }

/// <summary>One raycast hit on the room, classified.</summary>
public struct RoomSurface
{
    public SurfaceKind Kind;
    public SurfaceLabel Label;
    public Vector3 Normal;
    public Vector3 Point;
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
/// Brief 25, mode "mesh": when the scene model carries the reconstructed room mesh (the SceneMesh
/// anchor's OVRTriangleMesh), that mesh is the terrain: one static MeshCollider on MeshLayer, no wall or
/// furniture boxes. Every triangle is classified once, by its normal and height (Walkable dot(n, up) >
/// 0.7; Climbable -0.3 < dot <= 0.7 and its top under climbMaxHeightM above the floor; else Obstacle),
/// and labelled by the scene model volume or plane it sits in (couch, table, bed, ...). Spawn edges are the
/// mesh's boundary edges, where a walkable triangle meets a non-walkable one. A safety floor box sits
/// meshFloorDropM under the scene floor, for holes in the mesh.
/// Mode "boxes": no room mesh (or it gave no usable spawn edge): the brief 24 box colliders and edges.
/// No room (no permission, no Space Setup, no anchors, or a fetch that fails or times out): Ready stays false
/// and RoomRead is false. Brief 48: there is NO floor-ring fallback any more; ghosts do not spawn until a room is
/// read (a later grant switches to it) or the authored ghost world is switched on (WorldMode, mode "world").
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

    [Header("Room mesh (brief 25)")]
    [Tooltip("A non-walkable triangle is climbable only when its top is under this height above the floor.")]
    [SerializeField] float climbMaxHeightM = 1.2f;
    [Tooltip("Vertices within this distance are one vertex when finding the mesh's boundary edges.")]
    [SerializeField] float weldM = 0.005f;
    [Tooltip("Boundary edges shorter than this are noise, not spawn edges.")]
    [SerializeField] float minEdgeM = 0.03f;
    [Tooltip("The other triangle must rise or drop this far from the edge (else it is floor noise).")]
    [SerializeField] float edgeReliefM = 0.04f;
    [SerializeField] int maxMeshEdges = 3000;
    [Tooltip("The safety floor box sits this far under the scene floor in mesh mode (holes in the mesh).")]
    [SerializeField] float meshFloorDropM = 0.03f;

    /// <summary>Brief 24: the physics layer of the room box colliders (an unnamed user layer; the ghosts and
    /// hands have no colliders on it). Ghost raycasts use Mask.</summary>
    public const int Layer = 30;
    /// <summary>Brief 25: the RoomMesh layer, the scene mesh's MeshCollider (unnamed user layer 29).</summary>
    public const int MeshLayer = 29;
    public static int Mask => (1 << Layer) | (1 << MeshLayer);
    /// <summary>Walkers walk on dot(n, up) above this (45 degrees); crawlers above CrawlDot (60 degrees).</summary>
    public const float WalkDot = 0.7f;
    public const float CrawlDot = 0.5f;
    const float ClimbDotMin = -0.3f;

    sealed class Terrain
    {
        public byte[] Kind;
        public byte[] Label;
    }

    struct Obstacle
    {
        public Vector2 C;  // footprint centre, world xz
        public Vector2 U;  // footprint axes, unit, world xz
        public Vector2 V;
        public float Hu;   // half extents along U and V
        public float Hv;
        public float Top;  // world y of the top surface
        public SurfaceLabel Label;

        public bool Contains(float x, float z, float pad = 0f)
        {
            Vector2 d = new Vector2(x - C.x, z - C.y);
            return Mathf.Abs(Vector2.Dot(d, U)) <= Hu + pad && Mathf.Abs(Vector2.Dot(d, V)) <= Hv + pad;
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
    // brief 31: the whole room is habitat (walls, frames on them, the ceiling); the permission is asked at runtime
    readonly List<Wall> wallList = new List<Wall>();
    readonly List<ScenePlane> art = new List<ScenePlane>();
    bool haveCeiling;
    float ceilingY;
    bool asked;
    bool denied;
    bool setupAsked;
    float askAt = -1f;
    float locateDeadline;
    int pendingLocates;
    Transform colliderRoot;
    Transform floorBox;
    readonly Dictionary<Collider, Terrain> terrain = new Dictionary<Collider, Terrain>();
    readonly Dictionary<Collider, SurfaceLabel> boxLabels = new Dictionary<Collider, SurfaceLabel>();
    readonly List<OVRSemanticLabels.Classification> classBuf = new List<OVRSemanticLabels.Classification>();
    bool meshMode;
    bool depthMode;
    bool worldRoom;
    DepthSnap lastDepth; // brief 48: the depth room as last given, replayed when the ghost world is switched off
    string meshWhy = "no scene model";

    /// <summary>
    /// Brief 24: the walking floor exists from the first frame (a 40 m box whose top is y 0, the tracking
    /// floor), so the ghosts' ground raycasts always land; Build moves it to the scene floor and adds the
    /// walls and furniture.
    /// </summary>
    void Awake()
    {
        colliderRoot = new GameObject("Room Colliders").transform;
        floorBox = AddBox("Floor", new Vector3(0f, -0.05f, 0f), Quaternion.identity, new Vector3(40f, 0.1f, 40f)).transform;
        boxLabels[floorBox.GetComponent<Collider>()] = SurfaceLabel.Floor;
        Physics.SyncTransforms();
        if (GetComponent<DepthRoom>() == null) gameObject.AddComponent<DepthRoom>(); // brief 42: the sensor-truth fallback
        // Brief 46: never ask the runtime to hide the boundary. OVRManager re-sends xrRequestBoundaryVisibilityMETA
        // every frame until it succeeds; after an XR_ERROR_RUNTIME_FAILURE that never ends. A stale scene that still
        // carries brief 39's flag is overridden here, before OVRManager's first Update.
        OVRManager m = OVRManager.instance != null ? OVRManager.instance : FindAnyObjectByType<OVRManager>();
        if (m != null) m.shouldBoundaryVisibilityBeSuppressed = false;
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
    public bool Ready => (state == State.Ready || depthMode || worldRoom) && edges.Count > 0;
    /// <summary>Brief 48, the floor rule: the room's surfaces were READ (the scene model gave walls or furniture, the
    /// depth mesh gave surfaces, or the authored ghost world is on). False means ghosts must NOT spawn: there is no
    /// floor fallback any more (the integrator gates the spawner and the HUD says "no room read - switch to WORLD").</summary>
    public bool RoomRead => Ready || WorldMode.On;
    /// <summary>Brief 48: one line saying why RoomRead is what it is (for the HUD log and the soak).</summary>
    public string RoomReadWhy
    {
        get
        {
            if (worldRoom) return $"ghost world: authored terrain, {wallList.Count} walls, {obstacles.Count} furniture, ceiling {(haveCeiling ? "yes" : "no")}";
            if (Ready)
                return $"{(meshMode ? "scene mesh" : depthMode ? "depth mesh" : "anchors")}: {wallList.Count} walls, {obstacles.Count} furniture, " +
                       $"{edges.Count} spawn edges";
            return $"no room read: 0 surfaces ({anchors.Count} anchors, state {state}, depth {(DepthGaveUp ? "gave up" : "reading")}, " +
                   $"permission {(denied ? "denied" : asked ? "asked" : "pending")}); no floor spawn, switch to WORLD";
        }
    }
    /// <summary>Brief 48: the authored ghost world (WorldMode) is the room.</summary>
    public bool WorldRoom => worldRoom;
    /// <summary>Brief 48: the real room (anchors, scene mesh or depth) is the room: Ready and not the ghost world.</summary>
    public bool RealReady => Ready && !worldRoom;
    public float FloorY { get; private set; }
    public int EdgeCount => edges.Count;
    public int ObstacleCount => obstacles.Count;
    /// <summary>"mesh", "boxes", "depth" (brief 42), "world" (brief 48) or "none": for the log and the report.</summary>
    public string Source => Ready ? (worldRoom ? "world" : meshMode ? "mesh" : depthMode ? "depth" : "boxes") : "none";
    public bool MeshMode => Ready && meshMode;
    /// <summary>Brief 42: the room came from the Depth API's live reconstruction, not the scene model.</summary>
    public bool DepthMode => Ready && depthMode;
    /// <summary>Brief 42: the depth room (DepthRoom) has given up (unsupported, no frames, or nothing found).</summary>
    public bool DepthGaveUp { get; set; }
    /// <summary>Brief 42, the soak (-e goliath_room depth): the depth room replaces the anchors even when they load.</summary>
    public static bool ForceDepth;
    /// <summary>Brief 31: the HUD's "no room scan - floor only". Brief 42: only when BOTH the scene model (refused,
    /// or nothing read after every retry) AND the depth room yield nothing: the only time a ghost may touch the floor.</summary>
    public bool NoScan => !Ready && (denied || state == State.Failed) && DepthGaveUp;
    /// <summary>Brief 42: the room question is answered (a room is up, or both paths failed).</summary>
    public bool Settled => Ready || NoScan;
    public string NoScanWhy { get; private set; } = "";
    public int WallCount => wallList.Count;
    public bool HasCeiling => haveCeiling;

    float orbLogAt = 8f;

    /// <summary>Brief 39, the purple orb (a system marker in view, looking down): what we hold open with the
    /// system. Logged 8 s after launch and 3 s after every Space Setup return: a pending setup request, the
    /// boundary visuals (suppressed by OVRManager in this passthrough app), the scene permission.</summary>
    void OrbLine(string when)
    {
        OVRManager m = OVRManager.instance;
        bool supp = m != null && m.isBoundaryVisibilitySuppressed;
        bool want = m != null && m.shouldBoundaryVisibilityBeSuppressed;
        OVRPlugin.BoundaryVisibility vis = OVRPlugin.BoundaryVisibility.NotSuppressed;
        OVRPlugin.Result res = OVRPlugin.Result.Failure;
        try { res = OVRPlugin.GetBoundaryVisibility(out vis); } catch (Exception) { }
        bool clear = !scanning && (supp || vis == OVRPlugin.BoundaryVisibility.Suppressed);
        Debug.Log($"[GOLIATH orb] {when}: Space Setup request {(scanning ? "PENDING" : "none open")}" +
                  $"{(setupAsked ? " (asked this launch)" : " (never asked this launch)")}, boundary visuals " +
                  $"{(res == OVRPlugin.Result.Success ? vis.ToString() : "unreadable (" + res + ")")} (wanted suppressed {want}, OVRManager says {supp}), " +
                  $"scene permission {(OVRPermissionsRequester.IsPermissionGranted(OVRPermissionsRequester.Permission.Scene) ? "granted" : "NOT granted")}: " +
                  $"{(clear ? "no system marker held open by us" : "a system marker may be in view")}");
    }

    void Update()
    {
        if (orbLogAt > 0f && Time.realtimeSinceStartup > orbLogAt)
        {
            orbLogAt = -1f;
            OrbLine($"t={Time.realtimeSinceStartup:F1} s");
        }
        if (!roomLogged && Time.realtimeSinceStartup > 20f)
            RoomLine("none", $"still {state} after 20 s (permission {(denied ? "denied" : asked ? "asked" : "not asked")}, " +
                             $"{anchors.Count} anchors fetched, {pendingLocates} locates pending): no room read, no spawns until it resolves");
        switch (state)
        {
            case State.WaitingPermission:
                if (Time.unscaledTime < nextPoll) return;
                nextPoll = Time.unscaledTime + permissionPollS;
                if (OVRPermissionsRequester.IsPermissionGranted(OVRPermissionsRequester.Permission.Scene))
                {
                    if (denied) Debug.Log("RoomScene: spatial data permission granted after all; reading the room.");
                    denied = false;
                    Fetch();
                    return;
                }
                if (askAt < 0f) askAt = Time.unscaledTime + 1.5f; // OVRManager's own startup request goes first
                if (!asked && Time.unscaledTime >= askAt) Ask();
                return;
            case State.Locating:
                if (pendingLocates <= 0 || Time.unscaledTime > locateDeadline) Build();
                return;
        }
    }

    /// <summary>Brief 31: every clean install resets the spatial-data permission. Ask for it at runtime
    /// (once per launch); a refusal is logged and shown on the HUD instead of a silent ring fallback.</summary>
    void Ask()
    {
        asked = true;
        Debug.Log("RoomScene: spatial data (USE_SCENE) not granted; requesting it at runtime.");
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            var cb = new UnityEngine.Android.PermissionCallbacks();
            cb.PermissionGranted += id => Debug.Log("RoomScene: " + id + " granted.");
            cb.PermissionDenied += id => Refused(id + " denied");
            cb.PermissionRequestDismissed += id => Refused(id + " request dismissed");
            UnityEngine.Android.Permission.RequestUserPermission(OVRPermissionsRequester.ScenePermission, cb);
        }
        catch (Exception e)
        {
            Refused("request threw " + e.Message);
        }
#else
        Refused("not on a headset");
#endif
    }

    void Refused(string why)
    {
        denied = true;
        NoScanWhy = why;
        Debug.Log("RoomScene: " + why + ". No room read (no floor spawning; the HUD offers WORLD). A later grant reads the room.");
        RoomLine("none", "spatial data permission: " + why);
    }

    // Brief 42, the root cause to the metal: every fetch logs the permission state at the call, the exact call, its
    // status and count, and an unfiltered fetch (every anchor this app may see) as the app-side truth. The system's own
    // store is logcat's "[CT] SP:AP:AnchorLocalStorage: listAllAnchors listed N anchors" for com.oculus.guardian.
    // A zero result is retried (a fetch issued while the headset is off the head or before input focus returns
    // nothing), and again whenever the headset is put on or focus comes back.
    [Tooltip("Brief 42: an empty fetch is retried this many times, this far apart.")]
    [SerializeField] int fetchRetries = 6;
    [SerializeField] float fetchRetryS = 2f;
    int fetchN;
    int retriesUsed;
    float fetchAt;

    static bool Granted(string perm)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try { return UnityEngine.Android.Permission.HasUserAuthorizedPermission(perm); }
        catch (Exception) { return false; }
#else
        return false;
#endif
    }

    static string PermState()
    {
        OVRManager m = OVRManager.instance;
        bool present = false;
        try { present = m != null && m.isUserPresent; } catch (Exception) { }
        bool focus = false;
        try { focus = OVRManager.hasInputFocus; } catch (Exception) { }
        return $"permission {OVRPermissionsRequester.ScenePermission} {(Granted(OVRPermissionsRequester.ScenePermission) ? "GRANTED" : "not granted")}, " +
               $"horizonos.permission.USE_SCENE {(Granted("horizonos.permission.USE_SCENE") ? "GRANTED" : "not granted")}, " +
               $"user present {present}, input focus {focus}, tracked {(OVRManager.tracker != null && OVRManager.tracker.isPresent)}";
    }

    void OnEnable()
    {
        OVRManager.HMDMounted += Refetch;
        OVRManager.InputFocusAcquired += Refetch;
    }

    void OnDisable()
    {
        OVRManager.HMDMounted -= Refetch;
        OVRManager.InputFocusAcquired -= Refetch;
    }

    /// <summary>Brief 42: the headset went on (or focus came back) with no anchors read: fetch again.</summary>
    void Refetch()
    {
        if (anchors.Count > 0 && state == State.Ready || scanning || state == State.Fetching || state == State.Locating) return;
        Debug.Log($"[GOLIATH room] headset on / focus back at t={Time.realtimeSinceStartup:F1} s with {anchors.Count} anchors: fetching again ({PermState()})");
        retriesUsed = Mathf.Max(0, fetchRetries - 2);
        state = State.WaitingPermission;
        nextPoll = 0f;
    }

    // Brief 48, the room-read root cause. The old call put three component types in ONE FetchOptions.ComponentTypes
    // (Bounded2D, Bounded3D, TriangleMesh). The SDK doc says the types are OR'd, but OVRAnchor.FetchOptions.DiscoverSpaces
    // turns each into its own SpaceDiscoveryFilterType.Component filter and the runtime (xrDiscoverSpacesMETA) applies
    // the filters together: an anchor must carry ALL three components, and no scene anchor does (a wall is 2D, a couch
    // is 3D, only the scene mesh has a triangle mesh). Every Meta sample queries ONE component per call
    // (SingleComponentType) instead. So the permission, the Space Setup data (17 anchors) and the pose reads were fine;
    // the query was an AND of three. Fix: one single-type fetch per component, merged by UUID.
    static readonly Type[] FetchTypes = { typeof(OVRBounded2D), typeof(OVRBounded3D), typeof(OVRTriangleMesh) };
    readonly HashSet<Guid> fetchSeen = new HashSet<Guid>();
    string fetchParts = "";

    void Fetch()
    {
        state = State.Fetching;
        int k = ++fetchN;
        fetchAt = Time.realtimeSinceStartup;
        string perm = PermState();
        Debug.Log($"[GOLIATH room] fetch #{k} at t={fetchAt:F1} s: {perm}; call OVRAnchor.FetchAnchorsAsync(list, FetchOptions " +
                  "{ SingleComponentType = OVRBounded2D, then OVRBounded3D, then OVRTriangleMesh }) merged by uuid " +
                  "(brief 48: one component per query, never several in one: the runtime ANDs the filters)");
        anchors.Clear();
        fetchSeen.Clear();
        fetchParts = "";
        FetchStep(k, 0);
    }

    void FetchStep(int k, int i)
    {
        if (i >= FetchTypes.Length)
        {
            FetchDone(k);
            return;
        }
        try
        {
            var part = new List<OVRAnchor>();
            Type t = FetchTypes[i];
            OVRAnchor.FetchAnchorsAsync(part, new OVRAnchor.FetchOptions { SingleComponentType = t }).ContinueWith(result =>
            {
                int added = 0;
                foreach (OVRAnchor a in part)
                    if (fetchSeen.Add(a.Uuid))
                    {
                        anchors.Add(a);
                        added++;
                    }
                fetchParts += $"{t.Name} {part.Count} ({result.Status}{(added < part.Count ? ", " + (part.Count - added) + " duplicate" : "")}) ";
                FetchStep(k, i + 1);
            });
        }
        catch (Exception e)
        {
            Fail("fetch threw " + e.Message);
        }
    }

    /// <summary>Brief 48: the fetch result with counts per semantic label, then the old retry/locate flow.</summary>
    void FetchDone(int k)
    {
        Debug.Log($"[GOLIATH room] fetch #{k} returned after {(Time.realtimeSinceStartup - fetchAt) * 1000f:F0} ms: " +
                  $"{anchors.Count} anchors [{fetchParts.TrimEnd()}]; at return: {PermState()}");
        LabelCounts(k);
        Unfiltered(k);
        // Brief 34: never open Space Setup by itself. The scan offer (ScanOffer) asks; the player pinches
        // the cog to choose it. Until then the game plays on the depth room (brief 42) or the ghost world.
        if (anchors.Count == 0)
        {
            if (retriesUsed < fetchRetries)
            {
                retriesUsed++;
                Debug.Log($"[GOLIATH room] fetch #{k}: nothing read; retry {retriesUsed}/{fetchRetries} in {fetchRetryS:F0} s " +
                          "(the depth room builds meanwhile)");
                state = State.WaitingPermission;
                nextPoll = Time.unscaledTime + fetchRetryS;
                return;
            }
            Fail("no scene anchors (" + fetchParts.TrimEnd() + " after " + fetchN +
                 " fetches): the depth room or the scan offer; no floor spawning if both fail (WORLD is the fallback)");
            return;
        }
        Locate();
    }

    /// <summary>Brief 48: how many fetched anchors carry each semantic label (floor, wall face, couch, table, ...),
    /// read before they are located, so a zero or a surprise is visible in the log.</summary>
    void LabelCounts(int k)
    {
        var counts = new Dictionary<string, int>();
        int unlabelled = 0;
        foreach (OVRAnchor a in anchors)
        {
            try
            {
                if (!a.TryGetComponent(out OVRSemanticLabels sl) || !sl.IsEnabled)
                {
                    unlabelled++;
                    continue;
                }
                sl.GetClassifications(classBuf);
                if (classBuf.Count == 0) unlabelled++;
                foreach (OVRSemanticLabels.Classification c in classBuf)
                {
                    string n = c.ToString();
                    counts.TryGetValue(n, out int v);
                    counts[n] = v + 1;
                }
            }
            catch (Exception)
            {
                unlabelled++;
            }
        }
        var sb = new System.Text.StringBuilder($"[GOLIATH room] fetch #{k} labels:");
        foreach (var kv in counts) sb.Append($" {kv.Key} {kv.Value},");
        sb.Append($" unlabelled {unlabelled} (of {anchors.Count})");
        Debug.Log(sb.ToString());
    }

    /// <summary>Brief 42: the same query with no filter at all, logged next to the filtered one: if this finds
    /// anchors the filter is the divergence; if it finds none the system gave this app nothing at that moment.</summary>
    void Unfiltered(int k)
    {
        try
        {
            var all = new List<OVRAnchor>();
            float at = Time.realtimeSinceStartup;
            OVRAnchor.FetchAnchorsAsync(all, new OVRAnchor.FetchOptions()).ContinueWith(r =>
            {
                int rooms = 0, located = 0;
                foreach (OVRAnchor a in all)
                {
                    try
                    {
                        if (a.TryGetComponent(out OVRRoomLayout _)) rooms++;
                        if (a.TryGetComponent(out OVRLocatable l) && l.IsEnabled) located++;
                    }
                    catch (Exception) { }
                }
                Debug.Log($"[GOLIATH room] fetch #{k} unfiltered (FetchOptions with no filter): status {r.Status}, {all.Count} anchors " +
                          $"({rooms} rooms, {located} already locatable) in {(Time.realtimeSinceStartup - at) * 1000f:F0} ms");
            });
        }
        catch (Exception e)
        {
            Debug.Log($"[GOLIATH room] fetch #{k} unfiltered threw {e.Message}");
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

    /// <summary>Brief 31: the founder's room returned no scene anchors at all (permission granted, fetch
    /// fine, Space Setup never run or cleared), so every session fell back to the floor ring. Ask the
    /// system for Space Setup once per launch; when it returns (done or cancelled) the room is fetched again.</summary>
    /// <summary>Brief 34: the player chose the scan (ScanOffer, the cog). One system Space Setup; on return,
    /// done or stopped early, whatever anchors exist are read in the background and play carries on.</summary>
    public void RequestScan(string why)
    {
        if (scanning) return;
        scanning = true;
        scanAsked = Time.realtimeSinceStartup;
        Debug.Log($"[GOLIATH scan] t={Time.unscaledTime:F2}: Space Setup requested ({why}); {anchors.Count} anchors before");
        RequestSetup();
    }

    bool scanning;
    float scanAsked;
    /// <summary>Brief 34: the system scan flow is open.</summary>
    public bool Scanning => scanning;
    public int AnchorCount => anchors.Count;
    /// <summary>Brief 34: a scene model exists for this room (it may be partial: any anchors count).</summary>
    public bool HasScan => anchors.Count > 0 && state == State.Ready;
    /// <summary>Brief 34: the play spot moved since the scan (the head stands outside the scanned walls, or the
    /// guardian's play area changed since the last session).</summary>
    public bool Moved { get; private set; }
    public string MovedWhy { get; private set; } = "";
    public bool TryEquipmentRoomReference(out string id, out Pose reference)
    {
        id = null; reference = default;
        Transform space = TrackingSpace();
        foreach (var anchor in anchors) {
            try {
                if (LabelOf(anchor, out _) != SurfaceLabel.Floor) continue;
                if (!anchor.TryGetComponent(out OVRLocatable loc) || !loc.IsEnabled) continue;
                if (!loc.TryGetSceneAnchorPose(out OVRLocatable.TrackingSpacePose pose)) continue;
                Vector3? p = space != null ? pose.ComputeWorldPosition(space) : pose.Position;
                Quaternion? q = space != null ? pose.ComputeWorldRotation(space) : pose.Rotation;
                if (!p.HasValue || !q.HasValue) continue;
                id = anchor.Uuid.ToString();
                reference = new Pose(p.Value, q.Value);
                return true;
            } catch (Exception e) { Debug.LogWarning("[GOLIATH layout] room reference unavailable: " + e.Message); }
        }
        return false;
    }

    public bool Resolved => state == State.Ready || state == State.Failed || denied;

    void RequestSetup()
    {
        setupAsked = true;
        Debug.Log("RoomScene: requesting Space Setup (the player chose to scan).");
        try
        {
            OVRScene.RequestSpaceSetup().ContinueWith(ok =>
            {
                Debug.Log($"RoomScene: Space Setup returned ({(ok ? "completed or cancelled" : "failed to start")}); fetching the room again.");
                Debug.Log($"[GOLIATH scan] Space Setup returned after {Time.realtimeSinceStartup - scanAsked:F0} s ({(ok ? "done or stopped early" : "failed to start")}): " +
                          "reading whatever anchors exist (partial scans are fine)");
                scanning = false;
                orbLogAt = Time.realtimeSinceStartup + 3f; // brief 39: confirm nothing stays open
                anchors.Clear();
                state = State.WaitingPermission;
                nextPoll = 0f;
            });
        }
        catch (Exception e)
        {
            Fail("Space Setup request threw " + e.Message);
        }
    }

    void Fail(string why)
    {
        state = State.Failed;
        NoScanWhy = why;
        Debug.Log("RoomScene: " + why + (depthMode ? ". The depth room stays." : ". The depth room, else no room read (no floor spawn)."));
        RoomLine(depthMode ? "depth" : "none", why);
    }

    // --- reading the room -------------------------------------------------------------------------

    struct ScenePlane
    {
        public Vector3[] Corners; // world, rect order
        public Vector3 Normal;
        public Vector3 Pos;
        public Quaternion Rot;
        public Rect Rect;
        public SurfaceLabel Label;
    }

    struct MeshAnchor
    {
        public OVRTriangleMesh Mesh;
        public Vector3 Pos;
        public Quaternion Rot;
    }

    /// <summary>The anchor's furniture label (most specific first); sceneMesh when it is the room mesh.</summary>
    SurfaceLabel LabelOf(OVRAnchor a, out bool sceneMesh)
    {
        sceneMesh = false;
        if (!a.TryGetComponent(out OVRSemanticLabels sl) || !sl.IsEnabled) return SurfaceLabel.None;
        try
        {
            sl.GetClassifications(classBuf);
        }
        catch (Exception)
        {
            return SurfaceLabel.None;
        }
        SurfaceLabel best = SurfaceLabel.None;
        foreach (OVRSemanticLabels.Classification c in classBuf)
        {
            SurfaceLabel l;
            switch (c)
            {
                case OVRSemanticLabels.Classification.SceneMesh: sceneMesh = true; continue;
                case OVRSemanticLabels.Classification.Couch: l = SurfaceLabel.Couch; break;
                case OVRSemanticLabels.Classification.Bed: l = SurfaceLabel.Bed; break;
                case OVRSemanticLabels.Classification.Table: l = SurfaceLabel.Table; break;
                case OVRSemanticLabels.Classification.Storage: l = SurfaceLabel.Storage; break;
                case OVRSemanticLabels.Classification.Floor: l = SurfaceLabel.Floor; break;
                case OVRSemanticLabels.Classification.WallFace:
                case OVRSemanticLabels.Classification.InvisibleWallFace:
                case OVRSemanticLabels.Classification.InnerWallFace: l = SurfaceLabel.Wall; break;
                default: l = SurfaceLabel.Other; break;
            }
            if (best == SurfaceLabel.None || Rank(l) < Rank(best)) best = l;
        }
        return best;
    }

    static int Rank(SurfaceLabel l) => l switch
    {
        SurfaceLabel.Couch => 0, SurfaceLabel.Bed => 1, SurfaceLabel.Table => 2, SurfaceLabel.Storage => 3,
        SurfaceLabel.Floor => 4, SurfaceLabel.Wall => 5, _ => 6,
    };

    /// <summary>Brief 34: a re-scan replaces the room: the old furniture, walls and mesh colliders go.</summary>
    void ClearRoom()
    {
        obstacles.Clear();
        edges.Clear();
        art.Clear();
        foreach (Transform c in colliderRoot)
        {
            if (c == floorBox) continue;
            var mc = c.GetComponent<MeshCollider>();
            if (mc != null && mc.sharedMesh != null) Destroy(mc.sharedMesh);
            Destroy(c.gameObject);
        }
        terrain.Clear();
        Collider fc = floorBox.GetComponent<Collider>();
        boxLabels.Clear();
        boxLabels[fc] = SurfaceLabel.Floor;
    }

    void Build()
    {
        if (worldRoom)
        {
            // the ghost world is the room: keep the fetched anchors; ClearWorld builds them when WORLD goes off
            state = State.Ready;
            Debug.Log($"[GOLIATH world] {anchors.Count} anchors read while the ghost world is on: kept for the way back");
            return;
        }
        if (roomLogged) ClearRoom();
        Transform space = TrackingSpace();
        var planes = new List<ScenePlane>();
        var volumes = new List<(Vector3 pos, Quaternion rot, Bounds b, SurfaceLabel label)>();
        var meshes = new List<MeshAnchor>();
        foreach (OVRAnchor a in anchors)
        {
            try
            {
                if (!a.TryGetComponent(out OVRLocatable loc) || !loc.IsEnabled) continue;
                if (!loc.TryGetSceneAnchorPose(out OVRLocatable.TrackingSpacePose pose)) continue;
                Vector3? p = space != null ? pose.ComputeWorldPosition(space) : pose.Position;
                Quaternion? q = space != null ? pose.ComputeWorldRotation(space) : pose.Rotation;
                if (!p.HasValue || !q.HasValue) continue;
                SurfaceLabel label = LabelOf(a, out bool isSceneMesh);
                bool has3 = a.TryGetComponent(out OVRBounded3D b3) && b3.IsEnabled;
                bool has2 = a.TryGetComponent(out OVRBounded2D b2) && b2.IsEnabled;
                if (a.TryGetComponent(out OVRTriangleMesh tm) && tm.IsEnabled && (isSceneMesh || (!has3 && !has2)))
                {
                    meshes.Add(new MeshAnchor { Mesh = tm, Pos = p.Value, Rot = q.Value });
                    continue; // the room mesh is terrain, never an obstacle box
                }
                if (has3)
                    volumes.Add((p.Value, q.Value, b3.BoundingBox, label));
                else if (has2)
                {
                    Rect r = b2.BoundingBox;
                    Quaternion rot = q.Value;
                    Vector3 pos = p.Value;
                    planes.Add(new ScenePlane
                    {
                        Pos = pos,
                        Rot = rot,
                        Rect = r,
                        Label = label,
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

        // brief 31: the ceiling, the lowest down-facing horizontal plane over head height
        haveCeiling = false;
        foreach (ScenePlane pl in planes)
        {
            if (pl.Normal.y > -0.9f || pl.Pos.y < FloorY + ceilingMinM) continue;
            if (!haveCeiling || pl.Pos.y < ceilingY) ceilingY = pl.Pos.y;
            haveCeiling = true;
        }

        var walls = new List<Wall>();
        art.Clear();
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
                if (hi - lo < wallMinHeightM)
                {
                    art.Add(pl); // a window, a picture, a screen: wall walkers go round it (brief 31)
                    continue;
                }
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
                            new Vector3(pl.Rect.width * 0.5f, pl.Rect.height * 0.5f, 0f), pl.Label);
            }
        }
        foreach (var v in volumes) AddObstacle(v.pos, v.rot, v.b.center, v.b.extents, v.label);

        wallList.Clear();
        wallList.AddRange(walls);
        MakeEdges(walls);

        state = State.Ready;
        depthMode = false;
        int boxEdges = edges.Count;
        meshMode = false;
        if (meshes.Count == 0) meshWhy = "the scene model has no room mesh (no SceneMesh anchor)";
        else meshMode = BuildTerrain(meshes);
        if (!meshMode) BuildColliders(walls);
        Debug.Log($"RoomScene: {anchors.Count} anchors -> {planes.Count} planes, {volumes.Count} volumes, " +
                  $"{meshes.Count} room meshes; floor y {FloorY:F2}{(haveFloor ? "" : " (none found, using 0)")}, " +
                  $"{walls.Count} walls, {art.Count} frames/art, {obstacles.Count} labelled obstacles, " +
                  $"ceiling {(haveCeiling ? ceilingY.ToString("F2") : "none in the scene model")}.");
        Debug.Log(meshMode
            ? $"RoomScene: MODE mesh. Terrain = the scene mesh's MeshCollider on layer {MeshLayer}, no boxes; " +
              $"{edges.Count} spawn edges from the mesh's walkable boundaries (the box model had {boxEdges})."
            : $"RoomScene: MODE boxes ({meshWhy}). Colliders: floor + {walls.Count} walls + {obstacles.Count} " +
              $"furniture boxes on layer {Layer}; {edges.Count} spawn edges.");
        if (edges.Count == 0) Debug.Log("RoomScene: no walls or furniture in the scene model: RoomRead stays false, no floor spawning (brief 48).");
        RoomLine(meshMode ? "mesh" : edges.Count > 0 ? "boxes" : "none",
                 $"{planes.Count} planes, {volumes.Count} volumes, {meshes.Count} room meshes, ceiling {(haveCeiling ? ceilingY.ToString("F2") : "none")}");
        Debug.Log($"[GOLIATH scan] room read: {anchors.Count} anchors, floor {(haveFloor ? "yes" : "no")}, {walls.Count} walls, " +
                  $"{obstacles.Count} furniture, ceiling {(haveCeiling ? "yes" : "no")}: playing with what made it in");
        CheckMoved(walls);
    }

    /// <summary>Spawn edges: floor-wall seams, wall-wall corners, furniture feet and tops (brief 42: the depth room too).</summary>
    void MakeEdges(List<Wall> walls)
    {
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

    }

    /// <summary>Brief 42: one wall found in the live depth (DepthRoom): the floor seam A-B, into the room, tall.</summary>
    public struct DepthWall
    {
        public Vector3 A, B, Normal;
        public float Height;
    }

    /// <summary>Brief 42: one horizontal top found in the live depth: an axis-aligned footprint and its height.</summary>
    public struct DepthTop
    {
        public Vector2 Min, Max;
        public float Top;
    }

    /// <summary>
    /// Brief 42, the fallback that cannot fail: the room from the Quest's own depth sensors (DepthRoom), used when
    /// the scene model read nothing (or the soak forces it). Real walls, the ceiling and furniture tops become the
    /// same walls, obstacles, colliders and spawn edges the scene model makes, so every habitat works on them.
    /// False when the anchors already gave a room (they win) or the depth found no wall.
    /// </summary>
    public bool ApplyDepth(float floorY, List<DepthWall> walls, bool ceiling, float ceilY, List<DepthTop> tops, string detail)
    {
        if (walls.Count == 0 && tops.Count == 0) return false;
        // brief 48: remembered either way, replayed by ClearWorld when the ghost world is switched off
        lastDepth = new DepthSnap { FloorY = floorY, Walls = new List<DepthWall>(walls), Ceiling = ceiling, CeilY = ceilY, Tops = new List<DepthTop>(tops), Detail = detail };
        if (worldRoom)
        {
            Debug.Log($"[GOLIATH world] depth room kept for the way back ({detail})");
            return true;
        }
        if (state == State.Ready && anchors.Count > 0 && !ForceDepth)
        {
            Debug.Log($"[GOLIATH room] depth room not applied: the scene model's {anchors.Count} anchors are the room ({detail})");
            return false;
        }
        var boxes = new List<WorldBox>(tops.Count);
        foreach (DepthTop t in tops)
            boxes.Add(new WorldBox { C = 0.5f * (t.Min + t.Max), Yaw = 0f, Half = 0.5f * (t.Max - t.Min), Top = t.Top, Label = SurfaceLabel.Other });
        SetRoom(floorY, walls, ceiling, ceilY, boxes);
        depthMode = true;
        RoomLine("depth", detail);
        return true;
    }

    /// <summary>Brief 48: one authored box of the ghost world (a pew, a step, an altar, a plinth): a footprint rotated
    /// by Yaw (radians, about +y, in world xz) with half extents, and the height of its top.</summary>
    public struct WorldBox
    {
        public Vector2 C;
        public float Yaw;
        public Vector2 Half;
        public float Top;
        public SurfaceLabel Label;
    }

    struct DepthSnap
    {
        public float FloorY, CeilY;
        public bool Ceiling;
        public List<DepthWall> Walls;
        public List<DepthTop> Tops;
        public string Detail;
    }

    /// <summary>Shared by the depth room and the ghost world: replaces the room with these walls, ceiling and boxes
    /// (obstacles, colliders, spawn edges). Mesh, depth and world flags are the caller's.</summary>
    void SetRoom(float floorY, List<DepthWall> walls, bool ceiling, float ceilY, List<WorldBox> boxes)
    {
        ClearRoom();
        obstacles.Clear();
        art.Clear();
        FloorY = floorY;
        haveCeiling = ceiling;
        ceilingY = ceilY;
        var list = new List<Wall>(walls.Count);
        foreach (DepthWall w in walls) list.Add(new Wall { A = w.A, B = w.B, Normal = w.Normal, Height = w.Height });
        foreach (WorldBox t in boxes)
        {
            var u = new Vector2(Mathf.Cos(t.Yaw), Mathf.Sin(t.Yaw));
            obstacles.Add(new Obstacle
            {
                C = t.C,
                U = u,
                V = new Vector2(-u.y, u.x), // BuildColliders: LookRotation(V) has its local x along U
                Hu = Mathf.Max(t.Half.x, 0.04f),
                Hv = Mathf.Max(t.Half.y, 0.04f),
                Top = t.Top,
                Label = t.Label,
            });
        }
        wallList.Clear();
        wallList.AddRange(list);
        MakeEdges(list);
        meshMode = false;
        depthMode = false;
        BuildColliders(list);
    }

    /// <summary>
    /// Brief 48, the ghost world: WorldMode's authored cathedral becomes the room (walls, ceiling, pews, steps, altar,
    /// plinths as obstacles; the same colliders and spawn edges the scene model makes), whatever was read before is
    /// kept for ClearWorld. False when it has no wall to spawn at.
    /// </summary>
    public bool ApplyWorld(float floorY, List<DepthWall> walls, bool ceiling, float ceilY, List<WorldBox> boxes, string detail)
    {
        if (walls.Count == 0 && boxes.Count == 0) return false;
        SetRoom(floorY, walls, ceiling, ceilY, boxes);
        worldRoom = true;
        string census = $"{walls.Count} walls, {(ceiling ? "ceiling " + (ceilY - floorY).ToString("F1") + " m, " : "")}{boxes.Count} boxes (furniture), {edges.Count} spawn edges";
        Debug.Log($"[GOLIATH room] world: authored surface set - {census} - {detail}");
        RoomLine("world", detail + "; " + census);
        return true;
    }

    /// <summary>Brief 48: the ghost world went off: the real room comes back (anchors rebuilt from the kept fetch, else
    /// the last depth room replayed, else nothing: RoomRead false and the spawner paused).</summary>
    public void ClearWorld(string why)
    {
        if (!worldRoom) return;
        worldRoom = false;
        ClearRoom();
        obstacles.Clear();
        wallList.Clear();
        edges.Clear();
        haveCeiling = false;
        meshMode = false;
        depthMode = false;
        if (anchors.Count > 0 && state == State.Ready)
        {
            Build();
            Debug.Log($"[GOLIATH room] world off ({why}): the scene model rebuilt, {wallList.Count} walls, {obstacles.Count} furniture, ready {Ready}");
        }
        else if (lastDepth.Walls != null && ApplyDepth(lastDepth.FloorY, lastDepth.Walls, lastDepth.Ceiling, lastDepth.CeilY, lastDepth.Tops, lastDepth.Detail))
        {
            Debug.Log($"[GOLIATH room] world off ({why}): the depth room replayed, {wallList.Count} walls, {obstacles.Count} tops");
        }
        else
        {
            FloorY = TrackingFloorY;
            Debug.Log($"[GOLIATH room] world off ({why}): no real room to restore; RoomRead false (no floor spawning)");
        }
    }

    /// <summary>Brief 42, the floor is lava: the nearest point ON a wall (on its plane, at floor height, 5 mm off it)
    /// to p, horizontally; normal into the room; dist from p. False when the room has no wall.</summary>
    public bool NearestWall(Vector3 p, out Vector3 point, out Vector3 normal, out float dist)
    {
        point = default;
        normal = Vector3.forward;
        dist = float.PositiveInfinity;
        if (!Ready) return false;
        foreach (Wall w in wallList)
        {
            Vector3 ab = w.B - w.A;
            ab.y = 0f;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-4f) continue;
            float t = Mathf.Clamp(Vector3.Dot(new Vector3(p.x - w.A.x, 0f, p.z - w.A.z), ab) / len2, 0.04f, 0.96f);
            Vector3 q = new Vector3(w.A.x + ab.x * t, FloorY, w.A.z + ab.z * t);
            float d = FlatDist(q, p);
            if (d >= dist) continue;
            dist = d;
            point = q + w.Normal * 0.005f;
            normal = w.Normal;
        }
        return dist < float.PositiveInfinity;
    }

    /// <summary>Brief 42: target kept on the wall whose face holds onWall (its plane within 15 cm, inside its span):
    /// between its ends (5 cm in) and from 3 cm over the floor to 5 cm under its top. No such wall: target as is.</summary>
    public Vector3 ClampOnWall(Vector3 onWall, Vector3 n, Vector3 target)
    {
        foreach (Wall w in wallList)
        {
            if (Vector3.Dot(w.Normal, n) < 0.9f) continue;
            if (Mathf.Abs(Vector3.Dot(onWall - w.A, w.Normal)) > 0.15f) continue;
            Vector3 ab = w.B - w.A;
            ab.y = 0f;
            float len = ab.magnitude;
            if (len < 0.1f) continue;
            Vector3 u = ab / len;
            float s = Vector3.Dot(new Vector3(onWall.x - w.A.x, 0f, onWall.z - w.A.z), u);
            if (s < -0.2f || s > len + 0.2f) continue;
            float t = Mathf.Clamp(Vector3.Dot(new Vector3(target.x - w.A.x, 0f, target.z - w.A.z), u), Mathf.Min(0.05f, len * 0.5f), Mathf.Max(len - 0.05f, len * 0.5f));
            float y = Mathf.Clamp(target.y, FloorY + 0.03f, FloorY + Mathf.Max(w.Height - 0.05f, 0.1f));
            Vector3 q = w.A + u * t;
            float off = Vector3.Dot(target - w.A, w.Normal);
            return new Vector3(q.x, y, q.z) + w.Normal * off;
        }
        return target;
    }

    /// <summary>Brief 34, "detect changed play spots": the head outside the scanned walls (behind any wall plane
    /// by 30 cm), or the guardian play area's size changed since the last session.</summary>
    void CheckMoved(List<Wall> walls)
    {
        Moved = false;
        MovedWhy = "";
        Camera eye = Camera.main;
        if (eye != null)
        {
            Vector3 h = eye.transform.position;
            foreach (Wall w in walls)
            {
                float side = Vector3.Dot(new Vector3(h.x - w.A.x, 0f, h.z - w.A.z), w.Normal);
                if (side < -0.3f)
                {
                    Moved = true;
                    MovedWhy = $"the head is {-side:F1} m behind a scanned wall";
                    break;
                }
            }
        }
        string area = "";
        try
        {
            if (OVRManager.boundary != null && OVRManager.boundary.GetConfigured())
            {
                Vector3 dim = OVRManager.boundary.GetDimensions(OVRBoundary.BoundaryType.PlayArea);
                area = dim.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "x" + dim.z.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                string last = PlayerPrefs.GetString("goliath.playarea", "");
                if (!Moved && last.Length > 0 && last != area)
                {
                    string[] a = last.Split('x');
                    if (a.Length == 2 && float.TryParse(a[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float lx) &&
                        float.TryParse(a[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float lz) &&
                        (Mathf.Abs(lx - dim.x) > 0.3f || Mathf.Abs(lz - dim.z) > 0.3f))
                    {
                        Moved = true;
                        MovedWhy = $"the guardian play area changed ({last} -> {area} m)";
                    }
                }
                PlayerPrefs.SetString("goliath.playarea", area);
                PlayerPrefs.Save();
            }
        }
        catch (Exception e)
        {
            area = "unreadable (" + e.Message + ")";
        }
        Debug.Log($"[GOLIATH scan] play spot: {(Moved ? "MOVED - " + MovedWhy : "same as the scan")}; guardian play area {(area.Length > 0 ? area + " m" : "not configured")}");
    }

    bool roomLogged;

    /// <summary>Brief 35: the loud room line, once per launch when the room is read or given up on (and
    /// again if a later grant or Space Setup reads it after all).</summary>
    void RoomLine(string source, string detail)
    {
        Transform ts = TrackingSpace();
        TrackingFloorY = ts != null ? ts.position.y : 0f;
        Debug.Log($"[GOLIATH anchor] floor: scene FloorY {FloorY:F3} vs tracking floor {TrackingFloorY:F3} (delta {(FloorY - TrackingFloorY) * 100f:F1} cm); " +
                  $"{(Ready && source != "ring" ? "the scene floor plane wins (the surface the tables and walls were measured on)" : "the tracking floor wins (no scene floor)")}" +
                  $"{(Ready && Mathf.Abs(FloorY - TrackingFloorY) > 0.05f ? " - WARNING: over 5 cm apart, re-run Space Setup or the boundary floor" : "")}");
        Debug.Log($"[GOLIATH room] anchors {anchors.Count}, floor {FloorY:F2}, walls {wallList.Count}, furniture {obstacles.Count}, " +
                  $"source {source}{(roomLogged ? " (re-read)" : "")} - {detail}");
        roomLogged = true;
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
            boxLabels[AddBox("Wall", c, Quaternion.LookRotation(w.Normal, Vector3.up), new Vector3(len, h, wallThicknessM))] = SurfaceLabel.Wall;
        }
        foreach (Obstacle o in obstacles)
        {
            float h = o.Top - FloorY;
            Vector3 c = ToWorld(o.C, FloorY + h * 0.5f);
            Quaternion rot = Quaternion.LookRotation(new Vector3(o.V.x, 0f, o.V.y), Vector3.up);
            BoxCollider box = AddBox("Furniture", c, rot, new Vector3(2f * o.Hu, h, 2f * o.Hv));
            boxLabels[box] = o.Label == SurfaceLabel.None ? SurfaceLabel.Other : o.Label;
        }
        Physics.SyncTransforms();
    }

    // --- brief 25: the room mesh ---------------------------------------------------------------------

    /// <summary>
    /// The room mesh as terrain: read each mesh, drop degenerate triangles (the collider is cooked without
    /// mesh cleaning, so hit.triangleIndex indexes our arrays), make floor triangles face up (raycasts skip
    /// back faces), classify and label every triangle, cook one MeshCollider per mesh, then replace the box
    /// spawn edges with the mesh's boundary edges. False (and nothing left behind) when no mesh is usable or
    /// fewer than 8 boundary edges survive: the caller falls back to boxes.
    /// </summary>
    bool BuildTerrain(List<MeshAnchor> meshes)
    {
        float t0 = Time.realtimeSinceStartup;
        var cands = new List<SpawnEdge>();
        var made = new List<MeshCollider>();
        int[] kindN = new int[3];
        float[] kindA = new float[3];
        int[] labelN = new int[Enum.GetValues(typeof(SurfaceLabel)).Length];
        int triN = 0, flipped = 0;
        foreach (MeshAnchor m in meshes)
        {
            if (!ReadMesh(m.Mesh, out Vector3[] local, out int[] idx)) continue;
            int vc = local.Length;
            var world = new Vector3[vc];
            for (int i = 0; i < vc; i++) world[i] = m.Pos + m.Rot * local[i];

            var tris = new List<int>(idx.Length);
            for (int i = 0; i + 2 < idx.Length; i += 3)
            {
                int a = idx[i], b = idx[i + 1], c = idx[i + 2];
                if ((uint)a >= (uint)vc || (uint)b >= (uint)vc || (uint)c >= (uint)vc) continue;
                if (Vector3.Cross(world[b] - world[a], world[c] - world[a]).sqrMagnitude < 1e-10f) continue;
                tris.Add(a);
                tris.Add(b);
                tris.Add(c);
            }
            int tc = tris.Count / 3;
            if (tc == 0) continue;

            float upVote = 0f;
            for (int t = 0; t < tc; t++)
            {
                Vector3 a = world[tris[3 * t]], b = world[tris[3 * t + 1]], c = world[tris[3 * t + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                float len = n.magnitude;
                if (Mathf.Abs(n.y) > 0.7f * len && (a.y + b.y + c.y) / 3f < FloorY + 0.15f) upVote += n.y;
            }
            if (upVote < 0f)
            {
                flipped++;
                for (int t = 0; t < tc; t++) (tris[3 * t + 1], tris[3 * t + 2]) = (tris[3 * t + 2], tris[3 * t + 1]);
            }

            var kind = new byte[tc];
            var label = new byte[tc];
            var normal = new Vector3[tc];
            var minY = new float[tc];
            var maxY = new float[tc];
            var cen = new Vector3[tc];
            for (int t = 0; t < tc; t++)
            {
                Vector3 a = world[tris[3 * t]], b = world[tris[3 * t + 1]], c = world[tris[3 * t + 2]];
                Vector3 cross = Vector3.Cross(b - a, c - a);
                Vector3 n = cross.normalized;
                normal[t] = n;
                minY[t] = Mathf.Min(a.y, Mathf.Min(b.y, c.y));
                maxY[t] = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
                cen[t] = (a + b + c) / 3f;
                SurfaceKind k = n.y > WalkDot ? SurfaceKind.Walkable
                    : n.y > ClimbDotMin && maxY[t] < FloorY + climbMaxHeightM ? SurfaceKind.Climbable
                    : SurfaceKind.Obstacle;
                SurfaceLabel l = LabelAt(cen[t], n);
                kind[t] = (byte)k;
                label[t] = (byte)l;
                kindN[(int)k]++;
                kindA[(int)k] += 0.5f * cross.magnitude;
                labelN[(int)l]++;
            }
            triN += tc;

            var go = new GameObject("Room Mesh") { layer = MeshLayer };
            go.transform.SetParent(colliderRoot, false);
            go.transform.SetPositionAndRotation(m.Pos, m.Rot);
            var mesh = new Mesh { name = "Room Mesh", indexFormat = vc > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(local);
            mesh.SetTriangles(tris, 0, true);
            var mc = go.AddComponent<MeshCollider>();
            mc.cookingOptions = MeshColliderCookingOptions.CookForFasterSimulation | MeshColliderCookingOptions.UseFastMidphase;
            mc.sharedMesh = mesh;
            terrain[mc] = new Terrain { Kind = kind, Label = label };
            made.Add(mc);

            BoundaryEdges(world, tris, kind, label, normal, minY, maxY, cen, cands);
        }
        if (made.Count == 0)
        {
            meshWhy = "the room mesh could not be read";
            return false;
        }
        floorBox.position = new Vector3(0f, FloorY - meshFloorDropM - 0.05f, 0f);
        Physics.SyncTransforms();

        // Every candidate must stand on a walkable mesh triangle at the edge's height; else half the offset.
        var kept = new List<SpawnEdge>();
        var kindCount = new Dictionary<string, int>();
        int stride = Mathf.Max(1, Mathf.CeilToInt(cands.Count / (float)Mathf.Max(1, maxMeshEdges)));
        for (int i = 0; i < cands.Count; i += stride)
        {
            SpawnEdge e = cands[i];
            float off = e.Kind == "furniture-top" || e.Kind == "top-back" ? topInsetM : spawnOffsetM;
            for (int tryN = 0; tryN < 2; tryN++)
            {
                Vector3 p = e.At(0.5f) - e.Normal * (off * 0.5f * tryN);
                if (!Physics.Raycast(p + Vector3.up * 0.25f, Vector3.down, out RaycastHit hit, 0.5f, 1 << MeshLayer,
                                     QueryTriggerInteraction.Ignore)) continue;
                if (Classify(hit).Kind != SurfaceKind.Walkable || Mathf.Abs(hit.point.y - p.y) > 0.08f) continue;
                e.Position += hit.point - p - e.Normal * (off * 0.5f * tryN);
                kept.Add(e);
                kindCount.TryGetValue(e.Kind, out int kc);
                kindCount[e.Kind] = kc + 1;
                break;
            }
        }
        if (kept.Count < 8)
        {
            meshWhy = $"the room mesh gave {kept.Count} usable spawn edges of {cands.Count}";
            foreach (MeshCollider mc in made)
            {
                terrain.Remove(mc);
                Destroy(mc.sharedMesh);
                Destroy(mc.gameObject);
            }
            Physics.SyncTransforms();
            return false;
        }
        edges.Clear();
        edges.AddRange(kept);

        var sb = new System.Text.StringBuilder();
        sb.Append($"RoomScene: room mesh {triN} triangles in {(Time.realtimeSinceStartup - t0) * 1000f:F0} ms");
        if (flipped > 0) sb.Append($" ({flipped} mesh winding flipped so the floor faces up)");
        sb.Append(". Classes:");
        for (int k = 0; k < 3; k++)
            sb.Append($" {(SurfaceKind)k} {kindN[k]} ({100f * kindN[k] / Mathf.Max(1, triN):F0}%, {kindA[k]:F1} m2)");
        sb.Append(". Labels:");
        for (int l = 0; l < labelN.Length; l++)
            if (labelN[l] > 0) sb.Append($" {(SurfaceLabel)l} {labelN[l]}");
        sb.Append($". Spawn edges: {kept.Count} kept of {cands.Count} boundary edges (stride {stride}):");
        foreach (var kv in kindCount) sb.Append($" {kv.Key} {kv.Value}");
        Debug.Log(sb.ToString());
        return true;
    }

    static bool ReadMesh(OVRTriangleMesh tm, out Vector3[] verts, out int[] idx)
    {
        verts = null;
        idx = null;
        try
        {
            if (!tm.TryGetCounts(out int vc, out int tc) || vc < 3 || tc < 1) return false;
            var p = new NativeArray<Vector3>(vc, Allocator.Persistent);
            var i = new NativeArray<int>(tc * 3, Allocator.Persistent);
            try
            {
                if (!tm.TryGetMesh(p, i)) return false;
                verts = p.ToArray();
                idx = i.ToArray();
                return true;
            }
            finally
            {
                p.Dispose();
                i.Dispose();
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("RoomScene: reading the room mesh threw " + e.Message);
            return false;
        }
    }

    /// <summary>The label of the smallest labelled scene volume or plane footprint holding c (5 cm slack),
    /// else Floor for an up-facing triangle at floor height, else None.</summary>
    SurfaceLabel LabelAt(Vector3 c, Vector3 n)
    {
        SurfaceLabel best = SurfaceLabel.None;
        float bestArea = float.MaxValue;
        foreach (Obstacle o in obstacles)
        {
            // furniture labels start above the floor: the floor around a couch's foot stays floor
            if (o.Label == SurfaceLabel.None || c.y > o.Top + 0.06f || c.y < FloorY + 0.04f) continue;
            if (!o.Contains(c.x, c.z, 0.05f)) continue;
            float area = o.Hu * o.Hv;
            if (area < bestArea)
            {
                bestArea = area;
                best = o.Label;
            }
        }
        if (best != SurfaceLabel.None) return best;
        return n.y > WalkDot && c.y < FloorY + 0.08f ? SurfaceLabel.Floor : SurfaceLabel.None;
    }

    static bool IsFurniture(SurfaceLabel l) =>
        l == SurfaceLabel.Table || l == SurfaceLabel.Couch || l == SurfaceLabel.Bed || l == SurfaceLabel.Storage || l == SurfaceLabel.Other;

    /// <summary>
    /// Edges shared by two triangles (vertices welded at weldM) where exactly one is walkable, and the
    /// other rises (floor-wall, furniture-foot, top-back: a seat meeting its backrest) or drops
    /// (furniture-top: the lip of a top) by edgeReliefM. The candidate sits off the edge into the walkable
    /// triangle by the spawn offset (tops: topInsetM); Up is the walkable triangle's normal.
    /// </summary>
    void BoundaryEdges(Vector3[] world, List<int> tris, byte[] kind, byte[] label, Vector3[] normal,
                       float[] minY, float[] maxY, Vector3[] cen, List<SpawnEdge> outEdges)
    {
        var weld = new Dictionary<Vector3Int, int>(world.Length);
        var wid = new int[world.Length];
        float inv = 1f / Mathf.Max(weldM, 1e-4f);
        for (int i = 0; i < world.Length; i++)
        {
            Vector3 v = world[i];
            var key = new Vector3Int(Mathf.RoundToInt(v.x * inv), Mathf.RoundToInt(v.y * inv), Mathf.RoundToInt(v.z * inv));
            if (!weld.TryGetValue(key, out int id))
            {
                id = weld.Count;
                weld[key] = id;
            }
            wid[i] = id;
        }
        int tc = kind.Length;
        var open = new Dictionary<long, int>(tc * 2);
        for (int t = 0; t < tc; t++)
        {
            for (int e = 0; e < 3; e++)
            {
                int va = tris[3 * t + e], vb = tris[3 * t + (e + 1) % 3];
                int a = wid[va], b = wid[vb];
                if (a == b) continue;
                long key = ((long)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);
                if (!open.TryGetValue(key, out int other))
                {
                    open[key] = t;
                    continue;
                }
                open.Remove(key);
                bool w1 = kind[other] == (byte)SurfaceKind.Walkable, w2 = kind[t] == (byte)SurfaceKind.Walkable;
                if (w1 == w2) continue;
                int w = w1 ? other : t, o = w1 ? t : other;
                Vector3 A = world[va], B = world[vb];
                Vector3 d = B - A;
                float len = d.magnitude;
                if (len < minEdgeM) continue;
                float ey = 0.5f * (A.y + B.y);
                bool nearFloor = ey < FloorY + 0.1f;
                string k;
                if (maxY[o] > ey + edgeReliefM)
                    k = nearFloor ? (IsFurniture((SurfaceLabel)label[o]) ? "furniture-foot" : "floor-wall") : "top-back";
                else if (minY[o] < ey - edgeReliefM && !nearFloor) k = "furniture-top";
                else continue;
                Vector3 ed = d / len;
                Vector3 toC = cen[w] - 0.5f * (A + B);
                Vector3 inward = toC - ed * Vector3.Dot(toC, ed);
                inward.y = 0f;
                if (inward.sqrMagnitude < 1e-10f) continue;
                inward.Normalize();
                float off = k == "furniture-top" || k == "top-back" ? topInsetM : spawnOffsetM;
                outEdges.Add(new SpawnEdge { Position = A + inward * off, Direction = d, Normal = inward, Up = normal[w], Kind = k });
            }
        }
    }

    void AddObstacle(Vector3 pos, Quaternion rot, Vector3 localCentre, Vector3 localExtents, SurfaceLabel label)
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
            Label = label,
        });
    }

    static Transform TrackingSpace()
    {
        OVRCameraRig rig = FindFirstObjectByType<OVRCameraRig>();
        if (rig != null && rig.trackingSpace != null) return rig.trackingSpace;
        return Camera.main != null ? Camera.main.transform.parent : null;
    }

    /// <summary>Brief 36 (33's FloorY reconciliation): the tracking-space floor (Floor Level origin, y 0 of the
    /// tracking space) in world, as of the last room read.</summary>
    public float TrackingFloorY { get; private set; }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).normalized;
    static Vector3 ToWorld(Vector2 xz, float y) => new Vector3(xz.x, y, xz.y);
    Vector3 OnFloor(Vector3 p) => new Vector3(p.x, FloorY, p.z);

    // --- queries ----------------------------------------------------------------------------------

    /// <summary>
    /// Brief 25: a raycast hit on the room, classified. Mesh triangles: the class and label stored at build.
    /// Boxes: a top (normal up) is walkable, a furniture side climbable, a wall side an obstacle; the label is
    /// the box's scene label (the floor box is Floor).
    /// </summary>
    public RoomSurface Classify(in RaycastHit hit)
    {
        var s = new RoomSurface { Normal = hit.normal, Point = hit.point, Label = SurfaceLabel.None };
        Collider c = hit.collider;
        if (c != null && terrain.TryGetValue(c, out Terrain t))
        {
            int i = hit.triangleIndex;
            if (i >= 0 && i < t.Kind.Length)
            {
                s.Kind = (SurfaceKind)t.Kind[i];
                s.Label = (SurfaceLabel)t.Label[i];
                return s;
            }
        }
        SurfaceLabel l = c != null && boxLabels.TryGetValue(c, out SurfaceLabel bl) ? bl : SurfaceLabel.None;
        bool top = hit.normal.y > WalkDot;
        s.Kind = top ? SurfaceKind.Walkable
            : l == SurfaceLabel.Wall || l == SurfaceLabel.Floor ? SurfaceKind.Obstacle
            : SurfaceKind.Climbable;
        s.Label = top || l != SurfaceLabel.Floor ? l : SurfaceLabel.None;
        return s;
    }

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
    /// Brief 26: never the edge of the previous spawn (lastEdge) when another qualifies, and of `candidates`
    /// valid draws the one farthest from the previous spawn point wins, so consecutive ghosts come from
    /// different corners of the room.
    /// </summary>
    public bool TryPickSpawn(Vector3 player, Func<float> r, float nearShare, float nearM, float minM, int candidates,
                             Vector3 last, bool hasLast, int lastEdge,
                             out Vector3 point, out Vector3 normal, out Vector3 up, out int edgeIndex)
    {
        point = default;
        normal = Vector3.forward;
        up = Vector3.up;
        edgeIndex = -1;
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
        if (nearBuf.Count > 1) nearBuf.Remove(lastEdge);
        if (nearBuf.Count == 0) return false;

        float best = -1f;
        int found = 0;
        int want = Mathf.Max(candidates, 1);
        for (int attempt = 0; attempt < 8 + 2 * want && found < want; attempt++)
        {
            int ei = nearBuf[Mathf.Min((int)(r() * nearBuf.Count), nearBuf.Count - 1)];
            SpawnEdge e = edges[ei];
            float t = r();
            Vector3 p = e.At(t);
            float d = FlatDist(p, player);
            if (d < minM || (wantNear && d > nearM && attempt < 7)) continue;
            found++;
            float score = hasLast ? FlatDist(p, last) : 1f;
            if (score <= best) continue;
            best = score;
            point = p;
            normal = e.Normal;
            up = e.Up.sqrMagnitude > 1e-6f ? e.Up : Vector3.up;
            edgeIndex = ei;
        }
        return found > 0;
    }

    // --- brief 31: the whole room as habitat ------------------------------------------------------------

    /// <summary>The ceiling over p: a raycast up onto the room (a down-facing hit), else the scene model's
    /// ceiling plane. False when neither (no ceiling to hang from or crawl on).</summary>
    public bool CeilingAt(Vector3 p, out float y)
    {
        y = 0f;
        if (!Ready) return false;
        Vector3 from = new Vector3(p.x, FloorY + 1.2f, p.z);
        if (Physics.Raycast(from, Vector3.up, out RaycastHit hit, 3.5f, Mask, QueryTriggerInteraction.Ignore) &&
            hit.normal.y < -0.5f && hit.point.y > FloorY + ceilingMinM)
        {
            y = hit.point.y;
            return true;
        }
        if (!haveCeiling) return false;
        y = ceilingY;
        return true;
    }

    /// <summary>A point ON a wall (on its plane, feet against it) between minM and maxM from the player
    /// (horizontally), at a height from 0.45 m up to maxY, never on a frame. normal: into the room.</summary>
    /// Brief 39: side -1 / +1 keeps it on the left / right of fwd (at least 20 deg off the gaze line).
    public bool TryPickWall(Vector3 player, Func<float> r, float minM, float maxM, float maxY,
                            out Vector3 point, out Vector3 normal, Vector3 fwd = default, float side = 0f)
    {
        point = default;
        normal = Vector3.forward;
        if (!Ready || wallList.Count == 0) return false;
        Vector3 right = Vector3.Cross(Vector3.up, new Vector3(fwd.x, 0f, fwd.z).normalized);
        bool sided = side != 0f && right.sqrMagnitude > 0.5f;
        for (int attempt = 0; attempt < (sided ? 32 : 12); attempt++)
        {
            Wall w = wallList[Mathf.Min((int)(r() * wallList.Count), wallList.Count - 1)];
            Vector3 seam = Vector3.Lerp(w.A, w.B, Mathf.Lerp(0.1f, 0.9f, r()));
            float d = FlatDist(seam, player);
            if (d < minM || d > maxM) continue;
            float top = Mathf.Min(FloorY + w.Height - 0.15f, maxY);
            if (top < FloorY + 0.45f) continue;
            Vector3 p = new Vector3(seam.x, Mathf.Lerp(FloorY + 0.45f, top, r()), seam.z) + w.Normal * 0.005f;
            if (sided && Vector3.Dot(new Vector3(p.x - player.x, 0f, p.z - player.z).normalized, right) * side < 0.34f) continue;
            if (ArtAhead(p, 0.04f, out _)) continue;
            point = p;
            normal = w.Normal;
            return true;
        }
        return false;
    }

    /// <summary>Brief 28, the ghost knows whose room it is: every labelled piece of furniture in the scan, as
    /// counted words ("couch", "2 tables", "bed", "shelf"), for the arguing ghost's persona.</summary>
    public void FurnitureLabels(List<string> into)
    {
        into.Clear();
        var n = new int[8];
        foreach (Obstacle o in obstacles)
            if (o.Label != SurfaceLabel.None && o.Label != SurfaceLabel.Other && o.Label != SurfaceLabel.Floor && o.Label != SurfaceLabel.Wall) n[(int)o.Label]++;
        for (int i = 0; i < n.Length; i++)
        {
            if (n[i] == 0) continue;
            string w = (SurfaceLabel)i == SurfaceLabel.Storage ? "shelf" : ((SurfaceLabel)i).ToString().ToLowerInvariant();
            into.Add(n[i] == 1 ? w : n[i] + " " + (w == "couch" ? "couches" : w == "shelf" ? "shelves" : w + "s"));
        }
    }

    /// <summary>Brief 35, the HUD: the label of the nearest labelled furniture whose footprint is within
    /// maxM of p ("couch", "table", "bed", "shelf"), "" when none.</summary>
    public string NearestFurniture(Vector3 p, float maxM)
    {
        string best = "";
        float bestD = maxM;
        foreach (Obstacle o in obstacles)
        {
            if (o.Label == SurfaceLabel.None || o.Label == SurfaceLabel.Other || o.Label == SurfaceLabel.Floor || o.Label == SurfaceLabel.Wall) continue;
            float d = Mathf.Max(0f, Vector2.Distance(new Vector2(p.x, p.z), o.C) - Mathf.Max(o.Hu, o.Hv));
            if (d >= bestD) continue;
            bestD = d;
            best = o.Label == SurfaceLabel.Storage ? "shelf" : o.Label.ToString().ToLowerInvariant();
        }
        return best;
    }

    /// <summary>Brief 35, the cracks: a point on a floor-wall seam (on the wall plane, at floor height)
    /// between minM and maxM from the player whose floor just in front of the wall is the bare floor (no
    /// furniture against it), never under a frame. normal: into the room.</summary>
    public bool TryPickSeam(Vector3 player, Func<float> r, float minM, float maxM, out Vector3 point, out Vector3 normal)
    {
        point = default;
        normal = Vector3.forward;
        if (!Ready || wallList.Count == 0) return false;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Wall w = wallList[Mathf.Min((int)(r() * wallList.Count), wallList.Count - 1)];
            if (w.Height < 0.6f) continue;
            Vector3 seam = Vector3.Lerp(w.A, w.B, Mathf.Lerp(0.15f, 0.85f, r()));
            float d = FlatDist(seam, player);
            if (d < minM || d > maxM) continue;
            Vector3 front = seam + w.Normal * 0.12f;
            if (!Physics.Raycast(new Vector3(front.x, FloorY + 0.6f, front.z), Vector3.down, out RaycastHit hit, 0.8f, Mask,
                                 QueryTriggerInteraction.Ignore)) continue;
            if (Mathf.Abs(hit.point.y - FloorY) > 0.04f || hit.normal.y < 0.9f) continue;
            if (ArtAhead(new Vector3(seam.x, FloorY + 0.2f, seam.z), 0.04f, out _)) continue;
            point = new Vector3(seam.x, FloorY, seam.z) + w.Normal * 0.005f;
            normal = w.Normal;
            return true;
        }
        return false;
    }

    /// <summary>Where the gaze ray from eye along fwd meets a wall plane (inside its seam's span and height),
    /// for the showcase. False when it meets none within 4 m.</summary>
    public bool GazeOnWall(Vector3 eye, Vector3 fwd, out Vector3 point, out Vector3 normal, out Vector3 along, float maxM = 4f)
    {
        point = default;
        normal = Vector3.forward;
        along = Vector3.right;
        float best = maxM; // brief 44: the Director looks across the room, up to 9.5 m
        bool found = false;
        foreach (Wall w in wallList)
        {
            float den = Vector3.Dot(fwd, -w.Normal);
            if (den < 0.2f) continue;
            float t = Vector3.Dot(w.A - eye, -w.Normal) / den;
            if (t <= 0.2f || t >= best) continue;
            Vector3 p = eye + fwd * t;
            Vector3 ab = w.B - w.A;
            float u = Vector3.Dot(new Vector3(p.x - w.A.x, 0f, p.z - w.A.z), ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f);
            if (u < 0.02f || u > 0.98f || p.y < FloorY + 0.2f || p.y > FloorY + w.Height - 0.1f) continue;
            best = t;
            point = p + w.Normal * 0.005f;
            normal = w.Normal;
            along = ab.normalized;
            found = true;
        }
        return found;
    }

    /// <summary>A point ON a furniture top (the mesh's top lips and seats, or the boxes' top corners),
    /// between minM and maxM from the player and, when fwd is set, within maxAngleDeg of it.</summary>
    public bool TryPickTop(Vector3 player, Vector3 fwd, float maxAngleDeg, float minM, float maxM, Func<float> r,
                           out Vector3 point, out Vector3 up)
    {
        point = default;
        up = Vector3.up;
        if (!Ready) return false;
        nearBuf.Clear();
        float cosMax = Mathf.Cos(maxAngleDeg * Mathf.Deg2Rad);
        for (int i = 0; i < edges.Count; i++)
        {
            SpawnEdge e = edges[i];
            if (e.Kind != "furniture-top" && e.Kind != "top-back") continue;
            Vector3 p = e.At(0.5f);
            float d = FlatDist(p, player);
            if (d < minM || d > maxM) continue;
            if (fwd.sqrMagnitude > 0f)
            {
                Vector3 to = new Vector3(p.x - player.x, 0f, p.z - player.z) / Mathf.Max(d, 1e-4f);
                if (Vector3.Dot(to, fwd) < cosMax) continue;
            }
            nearBuf.Add(i);
        }
        if (nearBuf.Count == 0) return false;
        SpawnEdge pick = edges[nearBuf[Mathf.Min((int)(r() * nearBuf.Count), nearBuf.Count - 1)]];
        point = pick.At(Mathf.Lerp(0.2f, 0.8f, r()));
        up = pick.Up.sqrMagnitude > 1e-6f ? pick.Up : Vector3.up;
        return true;
    }

    /// <summary>True when p lies on (within 12 cm of the plane of) a frame, window or picture, padded; c is its centre.</summary>
    public bool ArtAhead(Vector3 p, float pad, out Vector3 c)
    {
        c = default;
        for (int i = 0; i < art.Count; i++)
        {
            ScenePlane a = art[i];
            Vector3 l = Quaternion.Inverse(a.Rot) * (p - a.Pos);
            if (Mathf.Abs(l.z) > 0.12f) continue;
            Rect rc = a.Rect;
            if (l.x < rc.xMin - pad || l.x > rc.xMax + pad || l.y < rc.yMin - pad || l.y > rc.yMax + pad) continue;
            c = a.Pos + a.Rot * new Vector3(rc.center.x, rc.center.y, 0f);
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
