using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the ghosts and owns the live horde. Each spawn is one bestiary record (Bestiary.cs): its own
/// glb (Assets/Art/Creatures/NNN.glb) when it is in the project, else its archetype's base body glb
/// (Bestiary.BaseBody), else the procedural web soldier (web ghost.ts, 172 triangles). The record sets
/// colour, size, hp and speed. Colours go through one MaterialPropertyBlock per renderer slot over a
/// handful of shared materials, so 100 creatures cost no per-ghost materials.
/// The crawler.glb (task 3.5) stays its own 12% spawn rule; bestiary crawlers use the same drag.
/// All ghosts live under a runtime "Horde" root that KillJuice rotates about the head for the shake.
/// Brief 19: every room distance is in metres here, not web units. Brief 23: the ghosts are 15 cm
/// (ghostHeightM, was 5 cm), every distance tuned for 5 cm is x3, every speed x0.5, and the creature
/// glbs walk on procedural legs (GhostWalk.cs) instead of gliding. Brief 24: 45 cm (ghostHeightM), every
/// creature distance x3, and the room is walked by raycasts on RoomScene's colliders.
/// </summary>
public class GhostFactory : MonoBehaviour
{
    enum Role { Lit, Eye, Void }

    class Model
    {
        public Mesh Mesh;
        public Role[] Roles;
        public Color[] Imported; // per slot; alpha 0 = unreadable, use the palette
        public string[] SlotNames;
        public float CentreY;    // mesh metres, the hit and particle centre
        public bool Creature;    // a bestiary NNN.glb: keep its own painted colours
        public bool VertexColours; // the glb's COLOR_0 carries the palette (brief 22)
        public WalkRig Rig;        // brief 23: creature glbs only; null = the old bob and lean
    }

    [Header("Materials (create per README-ASSEMBLY)")]
    [Tooltip("M_Ghost: URP/Lit, Surface Type Transparent, Emission on. Colours are set by script.")]
    [SerializeField] Material ghostMaterial;
    [Tooltip("M_GhostVC: GOLIATH/Ghost Vertex Colour. Lit slots of creature glbs that carry COLOR_0.")]
    [SerializeField] Material vertexColourMaterial;
    [Tooltip("M_Unlit: URP/Unlit, Surface Type Transparent. Used for eyes, particles, trail, vignette.")]
    [SerializeField] Material unlitMaterial;

    [Header("Models (filled by GOLIATH > Assemble Everything)")]
    [Tooltip("Every glb under Assets/Art, matched by asset name: the 9 base bodies (hood, blob, skull, tall, " +
             "squat, spindly, crowned, horned, crawler) and the creatures 001..100. Missing ones fall back.")]
    [SerializeField] List<GameObject> models = new List<GameObject>();
    [Tooltip("Blender metres to web units: the Blender hood is 1.04 m, the web soldier 2.25 units.")]
    [SerializeField] float meshScale = 2.2f;

    [Header("Scale (brief 19: the room-haunt)")]
    [Tooltip("Height in metres of a size-1 ghost. The web soldier is 2.25 units tall, so the body scale " +
             "(mesh, bob, drift, particles, hit centre) is this / 2.25. Record size multiplies it.")]
    [SerializeField] float ghostHeightM = 0.45f; // brief 24: 45 cm (brief 23: 15 cm)

    [Header("March (room metres; the web's 2 m-ghost numbers no longer apply)")]
    [Tooltip("A 3 m room in about 24 s. Brief 24: kept at 0.125 (not halved again): at 45 cm that is already a slow, heavy stalk, a step every ~1.5 s. Times wave growth, the record's speed (0.45-1.35) and the jitter.")]
    [SerializeField] float marchSpeedMps = 0.125f;
    [Tooltip("Horizontal distance from the head that costs a life: the ghost is at your feet. Brief 24: 0.45 m (one body height), not 1.5 m: it must stay under arm's reach (~0.7 m) or no ghost could ever be grabbed, squashed or pounded before it scores.")]
    [SerializeField] float reachM = 0.45f;
    [SerializeField] float driftAmplitude = 0.15f; // web: waves.ts DRIFT_AMPLITUDE, body units
    [SerializeField] float driftRadPerS = 0.65f; // web: waves.ts DRIFT_RAD_PER_S 1.3, halved (brief 23)
    [Tooltip("web makeMarchGhost: speed * (0.9 + rand * 0.2)")]
    [SerializeField] float speedJitter = 0.2f;
    [SerializeField] int capacity = 512; // web: horde.ts HORDE_CAPACITY
    [Tooltip("Scale up from 0 when a ghost crawls out of the room, ms.")]
    [SerializeField] float materialiseMs = 200f;

    [Header("Room walking (brief 24: raycasts on RoomScene's colliders)")]
    [Tooltip("Seconds between the forward (knee-height) probes.")]
    [SerializeField] float probeIntervalS = 0.1f;
    [Tooltip("Seconds between the downward ground probes (brief 25: every 200 ms).")]
    [SerializeField] float groundProbeS = 0.2f;
    [Tooltip("How far past the body's front the forward probe looks, metres.")]
    [SerializeField] float probeAheadM = 0.10f;
    [Tooltip("Knee height as a share of the body height: the forward probe's height and the biggest rise walked onto.")]
    [SerializeField] float kneeK = 0.25f;
    [Tooltip("Body radius as a share of the body height (a 45 cm soldier is 16 cm wide).")]
    [SerializeField] float bodyRadiusK = 0.18f;
    [Tooltip("A drop deeper than this under the feet is an edge: the ghost falls.")]
    [SerializeField] float stepDownM = 0.04f;
    [Tooltip("The highest top climbed, metres above the current ground; anything higher is walked around. Brief 25: 1.2.")]
    [SerializeField] float climbMaxM = 1.2f;
    [Tooltip("The top is probed this far past the face, metres.")]
    [SerializeField] float topInsetM = 0.06f;
    [SerializeField] float climbSpeedMps = 0.15f;
    [Tooltip("Seconds a blocked ghost walks sideways along the obstacle before heading for the player again.")]
    [SerializeField] float detourS = 1.2f;
    [Tooltip("Brief 25: a walkable drop up to this share of the body height is walked down, not fallen off.")]
    [SerializeField] float stepDownK = 0.25f;
    [Tooltip("Brief 25: vertical speed of following the ground between probes, metres per second.")]
    [SerializeField] float groundFollowMps = 0.4f;

    [Header("Surface labels (brief 25: the Quest's scene classification)")]
    [SerializeField] float couchSpeedK = 0.8f;
    [Tooltip("On a couch the ghost sinks into the cushion: body height x this.")]
    [SerializeField] float couchSinkY = 0.9f;
    [SerializeField] float tableSpeedK = 1.2f;
    [Tooltip("On a bed each step bounces this share of the body height.")]
    [SerializeField] float bedBounceK = 0.08f;
    [Tooltip("Seconds to blend into a new surface's sink.")]
    [SerializeField] float surfaceBlendS = 0.25f;

    [Header("Sprinters (brief 25: bestiary speed >= sprinterMinSpeed)")]
    [SerializeField] float sprinterMinSpeed = 1.25f;
    [SerializeField] float sprintBurstS = 1f;
    [SerializeField] float sprintPauseS = 0.5f;
    [SerializeField] float sprintMul = 2f;
    [SerializeField] float sprintWeaveDeg = 20f;
    [SerializeField] float sprintWeaveHz = 0.67f;

    [Header("Lift (GhostGrab)")]
    [SerializeField] float struggleHz = 4f;
    [SerializeField] float struggleAmpM = 0.036f;
    [SerializeField] float struggleDeg = 20f;
    [SerializeField] float gravity = 9.8f;
    [Tooltip("A thrown ghost damages every other ghost whose centre passes this close, metres. Brief 24: x3.")]
    [SerializeField] float throwHitRadiusM = 0.27f;
    [SerializeField] float throwTumbleDegPerS = 900f;
    [Tooltip("Hit centre height of a size-1 soldier in body units (FlickSweep.hitCentreHeight, web 1.1).")]
    [SerializeField] float centreHeight = 1.1f;

    [Header("Crawler (task 3.5; Unity-only)")]
    [Tooltip("Share of spawns that are the crawler.glb: 12 of the registry's 100 variants were crawlers.")]
    [SerializeField] float crawlerShare = 0.12f;
    [SerializeField] float crawlerSpeedMul = 0.5f;
    [Tooltip("Crawlers are already low: they stop nearer than the others. Brief 24: 0.30 for 45 cm.")]
    [SerializeField] float crawlerReachM = 0.30f;
    [Tooltip("One reach-and-plant plus one pull, seconds. Brief 23: 0.9 x 2, so the half-speed drag covers the same ground per pull.")]
    [SerializeField] float crawlCycleS = 1.8f;
    [Tooltip("Mesh metres: the planted hands sit this far ahead of the origin (build_bodies.py prints it).")]
    [SerializeField] float crawlHandForward = 0.428f;
    [Tooltip("Mesh metres: the torn waist rests this far behind the origin.")]
    [SerializeField] float crawlRearBack = 0.4f;
    [SerializeField] float crawlReachPitchDeg = 7f;
    [SerializeField] float crawlPullPitchDeg = 9f;
    [SerializeField] float crawlRollDeg = 5f;
    [Tooltip("Share of the march speed kept during the reach beat; the pull beat makes up the rest.")]
    [SerializeField] float crawlCreep = 0.15f;

    [Header("Walk (web horde.ts ghostMatrix; the lean and roll also drive the legged walk)")]
    [Tooltip("Bodies without legs (base bodies, the soldier): bob cycles per second x 2pi. Brief 23: 6, halved.")]
    [SerializeField] float stepRate = 3f;
    [SerializeField] float bobHeight = 0.12f;
    [SerializeField] float leanRad = 0.12f;
    [SerializeField] float leanSwingRad = 0.05f;
    [SerializeField] float rollSwingRad = 0.08f;

    [Header("Legs (brief 23: creature glbs; the gait phase advances with distance, so feet never skate)")]
    [Tooltip("Ground covered per full cycle (left step + right step), in leg lengths (hip to ankle).")]
    [SerializeField] float strideLegs = 2.0f;
    [Tooltip("Share of the cycle a foot is planted.")]
    [SerializeField] float stanceShare = 0.6f;
    [Tooltip("Swing foot lift at mid-swing, leg lengths.")]
    [SerializeField] float footLiftLegs = 0.2f;
    [Tooltip("Hip drop at double support (both feet down), leg lengths: 0.2 = 1.2 cm on a 15 cm creature.")]
    [SerializeField] float bobLegs = 0.2f;
    [Tooltip("Permanent knee bend at mid-stance, leg lengths: keeps the IK off the straight-leg snap.")]
    [SerializeField] float crouchLegs = 0.03f;
    [SerializeField] float armSwingDeg = 22f;
    [SerializeField] float toeDownDeg = 20f;
    [Tooltip("Held, flying, climbing: kick rate per second of the ghost's clock (a held ghost's clock runs 3x: ~4.5 kicks/s).")]
    [SerializeField] float flailHz = 1.5f;
    [SerializeField] float flailHipDeg = 35f;
    [SerializeField] float flailKneeDeg = 55f;
    [SerializeField] float flailArmDeg = 50f;

    [Header("Grab indicator (brief 23)")]
    [Tooltip("A live ghost in pinch range pulses with this rim glow: brighter than the hands.")]
    [SerializeField] Color grabGlowColor = new Color(1f, 0.95f, 0.6f, 1f);
    [Tooltip("One pulse, seconds.")]
    [SerializeField] float grabGlowPulseS = 0.3f;
    [Tooltip("Fade-out once the hand leaves, seconds.")]
    [SerializeField] float grabGlowFadeS = 0.3f;

    [Header("Death (web juice.ts squashScale)")]
    [SerializeField] float squashInMs = 120f; // web: juice.ts SQUASH_IN_MS
    [SerializeField] float squashOutMs = 130f; // web: juice.ts SQUASH_OUT_MS
    [SerializeField] float squashY = 0.1f; // web: juice.ts SQUASH_Y
    [SerializeField] float squashXZ = 1.6f; // web: juice.ts SQUASH_XZ

    [Header("Hit that does not kill (hp > 1; Unity-only)")]
    [Tooltip("White flash and a squash pulse, so a flick on a 5-hp creature still lands.")]
    [SerializeField] float hitFlashMs = 120f;
    [SerializeField] float hitSquashY = 0.75f;
    [SerializeField] float hitSquashXZ = 1.2f;

    [Header("Look (web ghost.ts createGhost; the fallback when a record has no palette)")]
    [SerializeField] Color bodyColor = new Color32(0xcf, 0xee, 0xdd, 0xff); // 0xcfeedd
    [SerializeField] float emissiveIntensity = 0.35f;
    [Tooltip("Brief 23: 1 (was 0.8). The creatures are opaque flesh; 20% passthrough through them read as blur.")]
    [SerializeField] float opacity = 1f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");

    readonly List<Ghost> live = new List<Ghost>();
    readonly Dictionary<string, GameObject> byName = new Dictionary<string, GameObject>();
    readonly Dictionary<GameObject, Model> modelCache = new Dictionary<GameObject, Model>();
    MaterialPropertyBlock block;
    Model soldier;
    Material litShared;
    Material glowShared;
    Material voidShared;
    Material vertexShared;
    Transform horde;
    FlickRecognizer recognizer;
    GameManager game;
    RoomScene room;
    readonly List<Ghost> hitBuf = new List<Ghost>();

    const float SoldierHeightUnits = 2.25f; // web ghost.ts: hood tip at y 2.25

    public static int TriangleCount { get; private set; }
    public IReadOnlyList<Ghost> Live => live;
    public Transform Horde => horde;
    public Material UnlitMaterial => unlitMaterial;
    public Vector3 HeadLocal { get; private set; }
    public Vector3 HeadForwardLocal { get; private set; } = Vector3.forward;
    public bool HasCrawler => Find("crawler") != null;
    public float CrawlerShare => crawlerShare;
    public float CrawlerReachM => crawlerReachM;
    public RoomScene Room => room;
    /// <summary>The walking floor: the scene's floor plane when read, else the tracking floor (0).</summary>
    public float FloorY => room != null && room.Ready ? room.FloorY : 0f;
    public float MaterialiseMs => materialiseMs;
    public float ProbeIntervalS => probeIntervalS;
    public float GroundProbeS => groundProbeS;
    public float ProbeAheadM => probeAheadM;
    public float KneeK => kneeK;
    public float BodyRadiusK => bodyRadiusK;
    public float StepDownM => stepDownM;
    public float TopInsetM => topInsetM;
    public float ClimbSpeedMps => climbSpeedMps;
    public float DetourS => detourS;
    public float StepDownK => stepDownK;
    public float GroundFollowMps => groundFollowMps;
    public float SurfaceBlendS => surfaceBlendS;
    public float BedBounceK => bedBounceK;
    public float SprintBurstS => sprintBurstS;
    public float SprintPauseS => sprintPauseS;
    public float SprintMul => sprintMul;
    public float SprintWeaveRad => sprintWeaveDeg * Mathf.Deg2Rad;
    public float SprintWeaveHz => sprintWeaveHz;

    /// <summary>Brief 25: walking speed multiplier and body height multiplier on a labelled surface.</summary>
    public float LabelSpeedK(SurfaceLabel l) => l == SurfaceLabel.Couch ? couchSpeedK : l == SurfaceLabel.Table ? tableSpeedK : 1f;
    public float LabelSinkY(SurfaceLabel l) => l == SurfaceLabel.Couch ? couchSinkY : 1f;
    /// <summary>After a climb: walk this far onto the top before the ground probe runs (centre past the lip).</summary>
    public float MountM(float bodyHeight) => 2f * bodyRadiusK * bodyHeight + topInsetM;

    const float RayUp = 0.02f;

    /// <summary>The ground under a Horde-local point (= world): a raycast down onto the room colliders,
    /// else the walking floor.</summary>
    public float GroundBelow(Vector3 from)
    {
        return Physics.Raycast(from, Vector3.down, out RaycastHit hit, 10f, RoomScene.Mask, QueryTriggerInteraction.Ignore)
            ? hit.point.y
            : FloorY;
    }

    /// <summary>Brief 25: the ground under a point, classified. No hit (a hole, an edge case): the walking
    /// floor, Walkable, label None, so a ghost never falls through.</summary>
    public RoomSurface GroundSurface(Vector3 from)
    {
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 10f, RoomScene.Mask, QueryTriggerInteraction.Ignore))
        {
            if (room != null) return room.Classify(hit);
            return new RoomSurface { Kind = hit.normal.y > RoomScene.WalkDot ? SurfaceKind.Walkable : SurfaceKind.Obstacle,
                                     Normal = hit.normal, Point = hit.point };
        }
        return new RoomSurface { Kind = SurfaceKind.Walkable, Normal = Vector3.up, Point = new Vector3(from.x, FloorY, from.z) };
    }

    /// <summary>Brief 25: a room face ahead within dist that this ghost cannot simply walk up (its normal is
    /// steeper than walkDot: 0.7 walkers, 0.5 crawlers), classified.</summary>
    public bool ForwardHit(Vector3 from, Vector3 dir, float dist, float walkDot, out RoomSurface face)
    {
        face = default;
        if (!Physics.Raycast(from, dir, out RaycastHit hit, dist, RoomScene.Mask, QueryTriggerInteraction.Ignore)) return false;
        if (hit.normal.y > walkDot) return false;
        face = room != null ? room.Classify(hit) : new RoomSurface { Kind = SurfaceKind.Obstacle, Normal = hit.normal, Point = hit.point };
        return true;
    }

    /// <summary>The top over p, if it is a surface between a knee-step and climbMaxM above ground. A
    /// taller obstacle holds the ray's start inside it, so the ray finds only what is under it: no climb.</summary>
    public bool ClimbableTop(Vector3 p, float ground, out float top)
    {
        top = ground;
        Vector3 from = new Vector3(p.x, ground + climbMaxM + RayUp, p.z);
        if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, climbMaxM + 2f * RayUp, RoomScene.Mask, QueryTriggerInteraction.Ignore))
            return false;
        if (hit.normal.y < 0.7f) return false;
        top = hit.point.y;
        return top > ground + stepDownM && top <= ground + climbMaxM;
    }
    public float StruggleHz => struggleHz;
    public float StruggleAmpM => struggleAmpM;
    public float StruggleDeg => struggleDeg;
    public float Gravity => gravity;
    public float ThrowTumbleDegPerS => throwTumbleDegPerS;
    public float CentreHeight => centreHeight;
    public float CrawlCycleS => crawlCycleS;
    public float CrawlHandForward => crawlHandForward;
    public float CrawlRearBack => crawlRearBack;
    public float CrawlReachPitchDeg => crawlReachPitchDeg;
    public float CrawlPullPitchDeg => crawlPullPitchDeg;
    public float CrawlRollDeg => crawlRollDeg;
    public float CrawlCreep => crawlCreep;
    /// <summary>Metres per web body unit: ghostHeightM / 2.25 (0.0222 at 5 cm).</summary>
    public float WorldScale => ghostHeightM / SoldierHeightUnits;
    public float ReachM => reachM;
    public float DriftAmplitude => driftAmplitude;
    public float DriftRadPerS => driftRadPerS;
    public float StepRate => stepRate;
    public float BobHeight => bobHeight;
    public float LeanRad => leanRad;
    public float LeanSwingRad => leanSwingRad;
    public float RollSwingRad => rollSwingRad;
    public float StrideLegs => strideLegs;
    public float BobLegs => bobLegs;
    public float CrouchLegs => crouchLegs;
    public float FlailHz => flailHz;
    public float FlailHipDeg => flailHipDeg;
    public float FlailKneeDeg => flailKneeDeg;
    public float FlailArmDeg => flailArmDeg;
    public float GrabGlowPulseS => grabGlowPulseS;
    public float GrabGlowFadeS => grabGlowFadeS;
    public WalkLegs.Gait Gait => new WalkLegs.Gait
    {
        StanceShare = stanceShare,
        StrideLegs = strideLegs,
        FootLiftLegs = footLiftLegs,
        LeanRad = leanRad,
        ArmSwingDeg = armSwingDeg,
        ToeDownDeg = toeDownDeg,
    };
    public float HitFlashMs => hitFlashMs;
    public float HitSquashY => hitSquashY;
    public float HitSquashXZ => hitSquashXZ;
    /// <summary>Linked glbs, for Verify and the log.</summary>
    public int ModelCount => models.Count;

    void Awake()
    {
        recognizer = GetComponent<FlickRecognizer>();
        game = GetComponent<GameManager>();
        room = GetComponent<RoomScene>();
        horde = new GameObject("Horde").transform;
        block = new MaterialPropertyBlock();
        foreach (GameObject m in models)
            if (m != null) byName[m.name.ToLowerInvariant()] = m;

        Mesh mesh = BuildMesh();
        if (TriangleCount >= 200) Debug.LogError($"GhostFactory: ghost mesh has {TriangleCount} triangles (must be < 200)");
        soldier = new Model
        {
            Mesh = mesh,
            Roles = new[] { Role.Lit, Role.Void },
            Imported = new[] { Color.clear, Color.clear },
            SlotNames = new[] { "Body", "Void" },
            CentreY = 1.1f, // web main.ts rebuildHash: y = 1.1 * size
        };

        if (ghostMaterial == null)
        {
            Debug.LogError("GhostFactory: Ghost Material (M_Ghost) is not assigned; falling back to an opaque URP/Lit.");
            ghostMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        }
        if (unlitMaterial == null)
        {
            Debug.LogError("GhostFactory: Unlit Material (M_Unlit) is not assigned; falling back to an opaque URP/Unlit.");
            unlitMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        }
        litShared = new Material(ghostMaterial);
        litShared.EnableKeyword("_EMISSION");
        glowShared = new Material(unlitMaterial);
        voidShared = new Material(unlitMaterial);
        if (vertexColourMaterial != null) vertexShared = new Material(vertexColourMaterial);
        else Debug.LogError("GhostFactory: Vertex Colour Material (M_GhostVC) is not assigned; creatures fall back to M_Ghost and render in their material colour only.");

        int creatures = 0;
        for (int id = 1; id <= 100; id++) if (Find(id.ToString("000")) != null) creatures++;
        Debug.Log($"GhostFactory: bestiary {Bestiary.Count} records, {creatures} creature glbs, " +
                  $"{models.Count - creatures} other glbs linked; missing creatures use their base body.");
    }

    void Update()
    {
        if (recognizer != null && recognizer.Head != null)
        {
            HeadLocal = horde.InverseTransformPoint(recognizer.Head.position);
            Vector3 fwd = horde.InverseTransformDirection(recognizer.Head.forward);
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 1e-6f) HeadForwardLocal = fwd.normalized;
        }
    }

    GameObject Find(string name) => byName.TryGetValue(name, out GameObject g) ? g : null;

    /// <summary>The mesh out of an imported glb, its slots mapped by material name (Body/Eye/Void/Accent).</summary>
    Model Load(GameObject asset)
    {
        if (asset == null) return null;
        if (modelCache.TryGetValue(asset, out Model cached)) return cached;
        Model m = null;
        MeshFilter mf = asset.GetComponentInChildren<MeshFilter>(true);
        MeshRenderer src = asset.GetComponentInChildren<MeshRenderer>(true);
        if (mf != null && mf.sharedMesh != null && src != null)
        {
            Mesh mesh = mf.sharedMesh;
            Material[] imported = src.sharedMaterials;
            int n = mesh.subMeshCount;
            m = new Model
            {
                Mesh = mesh,
                Roles = new Role[n],
                Imported = new Color[n],
                SlotNames = new string[n],
                CentreY = mesh.bounds.center.y,
                Creature = char.IsDigit(asset.name[0]),
                VertexColours = mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color),
            };
            if (m.Creature)
            {
                m.Rig = WalkRig.Build(mesh);
                if (m.Rig == null) Debug.LogWarning($"GhostFactory: {asset.name} mesh is not CPU-readable; it glides with the bob instead of walking.");
            }
            for (int i = 0; i < n; i++)
            {
                Material im = i < imported.Length ? imported[i] : null;
                string name = im != null ? im.name.ToLowerInvariant() : "body";
                m.SlotNames[i] = name;
                m.Roles[i] = name.Contains("void") ? Role.Void : name.Contains("eye") ? Role.Eye : Role.Lit;
                m.Imported[i] = ImportedColor(im);
            }
        }
        else Debug.LogError($"GhostFactory: {asset.name} has no mesh; is glTFast installed? Using the fallback.");
        modelCache[asset] = m;
        return m;
    }

    /// <summary>glTFast's shaders name the colour baseColorFactor; URP's _BaseColor. Clear when neither.</summary>
    static Color ImportedColor(Material im)
    {
        if (im == null) return Color.clear;
        if (im.HasProperty("baseColorFactor")) return Opaque(im.GetColor("baseColorFactor"));
        if (im.HasProperty(BaseColorId)) return Opaque(im.GetColor(BaseColorId));
        if (im.HasProperty("_Color")) return Opaque(im.GetColor("_Color"));
        return Color.clear;
    }

    static Color Opaque(Color c)
    {
        c.a = 1f;
        return c;
    }

    /// <summary>A base-body slot, or an unreadable creature slot, coloured from the record's palette.</summary>
    Color PaletteColor(Bestiary.Record rec, Role role, string slot)
    {
        Bestiary.Palette p = rec != null ? rec.palette : null;
        if (role == Role.Void) return Color.black;
        if (p == null) return role == Role.Eye ? new Color(0.85f, 1f, 0.92f, 1f) : bodyColor;
        if (role == Role.Eye) return Bestiary.Hex(p.fluid, Color.white);
        if (slot.Contains("accent")) return Bestiary.Hex(p.bone, bodyColor);
        if (slot.Contains("bone")) return Bestiary.Hex(p.bone, bodyColor);
        if (slot.Contains("raw") || slot.Contains("wet")) return Bestiary.Hex(p.accent, bodyColor);
        return Bestiary.Hex(p.body, bodyColor);
    }

    /// <summary>
    /// Spawn one ghost at a Horde-local point (on the floor, or on a furniture top). rec = the bestiary creature (null = the crawler.glb
    /// when crawlerGlb, else the fallback soldier). rnd = the wave's seeded generator.
    /// False when over capacity (web: it never existed).
    /// </summary>
    public bool Spawn(Vector3 local, float waveSpeedMul, Bestiary.Record rec, bool crawlerGlb, Func<float> rnd,
                      Vector3 spawnUp = default)
    {
        if (live.Count >= capacity) return false;
        Model model = null;
        bool fromGlb = true;
        if (crawlerGlb) model = Load(Find("crawler"));
        else if (rec != null) model = Load(Find(rec.id.ToString("000"))) ?? Load(Find(Bestiary.BaseBody(rec.archetype)));
        if (model == null)
        {
            model = soldier;
            fromGlb = false;
        }
        bool crawls = crawlerGlb || (rec != null && rec.archetype == "crawler");
        float size = rec != null && rec.size > 0f ? rec.size : 1f;
        int hp = rec != null ? Mathf.Clamp(rec.hp, 1, 5) : 1;
        float meshK = (fromGlb ? meshScale : 1f) * size;

        GameObject root = new GameObject(rec != null ? $"Ghost {rec.id:000} {rec.name}" : crawlerGlb ? "Ghost crawler" : "Ghost");
        root.transform.SetParent(horde, false);
        GameObject bodyGo = new GameObject("Body");
        bodyGo.transform.SetParent(root.transform, false);
        WalkLegs legs = null;
        Renderer mr;
        if (model.Rig != null && !crawls)
        {
            // Brief 23: legs. The skinned copy of the glb, its bones under the body.
            legs = new WalkLegs(model.Rig, bodyGo.transform);
            SkinnedMeshRenderer smr = bodyGo.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = model.Rig.Mesh;
            smr.bones = legs.Bones;
            smr.rootBone = bodyGo.transform;
            Bounds lb = model.Rig.Mesh.bounds;
            lb.Expand(lb.size.magnitude * 0.5f); // a stride and a kick stay inside the culling box
            smr.localBounds = lb;
            smr.updateWhenOffscreen = false;
            smr.skinnedMotionVectors = false;
            mr = smr;
        }
        else
        {
            bodyGo.AddComponent<MeshFilter>().sharedMesh = model.Mesh;
            mr = bodyGo.AddComponent<MeshRenderer>();
        }
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        int n = model.Roles.Length;
        Material[] slots = new Material[n];
        Color[] colours = new Color[n];
        bool vc = model.Creature && model.VertexColours && vertexShared != null;
        for (int i = 0; i < n; i++)
        {
            Role role = model.Roles[i];
            slots[i] = role == Role.Lit ? (vc ? vertexShared : litShared) : role == Role.Eye ? glowShared : voidShared;
            Color c = vc && role == Role.Lit ? Color.white // the palette is in the vertex colours
                : model.Creature && model.Imported[i].a > 0f && role != Role.Void
                ? model.Imported[i]
                : PaletteColor(rec, role, model.SlotNames[i]);
            c.a = role == Role.Lit ? opacity : 1f;
            colours[i] = c;
        }
        mr.sharedMaterials = slots;

        Ghost g = root.AddComponent<Ghost>();
        float recSpeed = rec != null && rec.speed > 0f ? rec.speed : 1f;
        float speed = marchSpeedMps * waveSpeedMul * recSpeed * (1f - speedJitter * 0.5f + rnd() * speedJitter);
        if (crawlerGlb) speed *= crawlerSpeedMul;
        float heightK = model.CentreY * meshK / soldier.CentreY;
        g.Init(this, bodyGo.transform, mr, colours, local, speed, rnd() * Mathf.PI * 2f, rnd() * 10f,
               crawls, hp, size, meshK, heightK, legs);
        g.Sprinter = !crawls && rec != null && rec.speed >= sprinterMinSpeed;
        g.SpawnOn(spawnUp);
        g.GrumbleBody = rec != null ? Bestiary.BaseBody(rec.archetype) : crawlerGlb ? "any" : "hood";
        live.Add(g);
        return true;
    }

    /// <summary>A dropped or thrown ghost hit the ground: 1 damage, scored and juiced like a flick.</summary>
    public void Landed(Ghost g)
    {
        hitBuf.Clear();
        hitBuf.Add(g);
        Damage(hitBuf);
    }

    /// <summary>A thrown ghost in flight: every other live ghost its centre passes within
    /// throwHitRadiusM of takes 1 damage, once per throw.</summary>
    public void ThrowSweep(Ghost thrown, HashSet<Ghost> already)
    {
        hitBuf.Clear();
        Vector3 c = thrown.Centre;
        float r2 = throwHitRadiusM * throwHitRadiusM;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost o = live[i];
            if (o == thrown || !o.Alive || o.Held || already.Contains(o)) continue;
            if ((o.Centre - c).sqrMagnitude > r2) continue;
            already.Add(o);
            hitBuf.Add(o);
        }
        if (hitBuf.Count > 0) Damage(hitBuf);
    }

    void Damage(List<Ghost> hits)
    {
        if (game != null) game.FlickKills(hits);
        else foreach (Ghost h in hits) h.Hit();
    }

    /// <summary>
    /// Write a ghost's slot colours through the shared property block: alphaK fades (death), flashK
    /// blends to white (a hit that did not kill), glowK is the grab indicator's rim glow (brief 23).
    /// Lit slots glow with their own colour.
    /// </summary>
    public void Paint(Renderer r, Color[] colours, float alphaK, float flashK, float glowK = 0f)
    {
        Color glow = grabGlowColor * glowK;
        glow.a = 1f;
        for (int i = 0; i < colours.Length; i++)
        {
            Color c = Color.Lerp(colours[i], Color.white, flashK);
            c.a = colours[i].a * alphaK;
            block.Clear();
            block.SetColor(BaseColorId, c);
            Color e = (flashK > 0f ? Color.Lerp(colours[i], Color.white, flashK) : colours[i]) *
                      (emissiveIntensity + flashK);
            e += glow; // URP/Lit slots: the glow as emission; the vertex-colour shader adds it as a rim
            e.a = 1f;
            block.SetColor(EmissionColorId, e);
            block.SetColor(GlowColorId, glow);
            r.SetPropertyBlock(block, i);
        }
    }

    public void Reached(Ghost g)
    {
        if (game != null) game.GhostReached(g);
        else g.Kill();
    }

    public void Release(Ghost g)
    {
        live.Remove(g);
        Destroy(g.gameObject);
    }

    /// <summary>Every live ghost plays its death; no score.</summary>
    public void KillAll()
    {
        for (int i = 0; i < live.Count; i++) live[i].Kill();
    }

    /// <summary>web juice.ts squashScale. False once the ghost has popped out of existence.</summary>
    public bool SquashScale(float ms, out Vector3 scale, out float alphaK)
    {
        if (ms < 0f) ms = 0f;
        scale = Vector3.one;
        alphaK = 1f;
        if (ms >= squashInMs + squashOutMs) return false;
        if (ms <= squashInMs)
        {
            float k = ms / squashInMs;
            float xz = 1f + (squashXZ - 1f) * k;
            scale = new Vector3(xz, 1f + (squashY - 1f) * k, xz);
            return true;
        }
        float o = 1f - (ms - squashInMs) / squashOutMs;
        scale = new Vector3(squashXZ * o, squashY * o, squashXZ * o);
        alphaK = o; // the dissolve: fade while the particles rise
        return true;
    }

    // --- the mesh: web ghost.ts, same dimensions, built as lathes ---

    static Mesh BuildMesh()
    {
        List<Vector3> verts = new List<Vector3>();
        List<int> body = new List<int>();
        List<int> eyes = new List<int>();

        // torso: CapsuleGeometry(0.4, 0.8, 2, 8) at y 0.8, so y 0..1.6
        List<Vector2> torso = new List<Vector2>();
        for (int i = 0; i <= 2; i++)
        {
            float a = (-90f + 45f * i) * Mathf.Deg2Rad;
            torso.Add(new Vector2(0.4f * Mathf.Cos(a), 0.4f + 0.4f * Mathf.Sin(a)));
        }
        for (int i = 0; i <= 2; i++)
        {
            float a = (45f * i) * Mathf.Deg2Rad;
            torso.Add(new Vector2(0.4f * Mathf.Cos(a), 1.2f + 0.4f * Mathf.Sin(a)));
        }
        Lathe(verts, body, torso, 8, Vector3.zero);

        // hood: ConeGeometry(0.42, 0.6, 8) at y 1.95, so base 1.65, tip 2.25, with its base cap
        List<Vector2> hood = new List<Vector2>
        {
            new Vector2(0f, 1.65f),
            new Vector2(0.42f, 1.65f),
            new Vector2(0f, 2.25f),
        };
        Lathe(verts, body, hood, 8, Vector3.zero);

        // eyes: radius 0.07 pits at (+-0.14, 1.6, 0.34)
        List<Vector2> eye = new List<Vector2>();
        for (int i = 0; i <= 3; i++)
        {
            float a = (-90f + 60f * i) * Mathf.Deg2Rad;
            eye.Add(new Vector2(0.07f * Mathf.Cos(a), 0.07f * Mathf.Sin(a)));
        }
        Lathe(verts, eyes, eye, 5, new Vector3(-0.14f, 1.6f, 0.34f));
        Lathe(verts, eyes, eye, 5, new Vector3(0.14f, 1.6f, 0.34f));

        Mesh m = new Mesh { name = "GhostSoldier" };
        m.SetVertices(verts);
        m.subMeshCount = 2;
        m.SetTriangles(body, 0);
        m.SetTriangles(eyes, 1);
        m.RecalculateNormals();
        m.RecalculateBounds();
        TriangleCount = (body.Count + eyes.Count) / 3;
        return m;
    }

    /// <summary>Revolve a (radius, y) profile, bottom to top, around the Y axis. Outward-facing in Unity's winding.</summary>
    static void Lathe(List<Vector3> verts, List<int> tris, List<Vector2> profile, int radial, Vector3 offset)
    {
        int start = verts.Count;
        for (int j = 0; j < profile.Count; j++)
        {
            for (int i = 0; i <= radial; i++)
            {
                float t = i / (float)radial * Mathf.PI * 2f;
                verts.Add(offset + new Vector3(profile[j].x * Mathf.Cos(t), profile[j].y, profile[j].x * Mathf.Sin(t)));
            }
        }
        int row = radial + 1;
        for (int j = 0; j < profile.Count - 1; j++)
        {
            for (int i = 0; i < radial; i++)
            {
                int a = start + j * row + i;
                int b = a + 1;
                int d = a + row;
                int c = d + 1;
                tris.Add(a); tris.Add(d); tris.Add(c);
                tris.Add(a); tris.Add(c); tris.Add(b);
            }
        }
    }
}
