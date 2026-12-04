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
/// Brief 26: 11 cm (a quarter), and the size is live: GhostGear sets a target, the height eases to it
/// over ~0.5 s and every body-proportional distance (the *AtRef fields, tuned at referenceHeightM)
/// re-derives from the live value (SizeK). Room-scale distances (spawn ring, climb height) stay metres;
/// the player-facing ones (reach, grab, throw hit, fist) are a fixed part plus a share of the height.
/// Risers: a share of spawns climbs out of the floor through a GraveMound.
/// </summary>
/// <summary>A renderer slot's role: Lit (the body), Eye (glowing, unlit), Void (black interiors).</summary>
public enum SlotRole : byte { Lit, Eye, Void }

public class GhostFactory : MonoBehaviour
{

    class Model
    {
        public Mesh Mesh;
        public SlotRole[] Roles;
        public Color[] Imported; // per slot; alpha 0 = unreadable, use the palette
        public string[] SlotNames;
        public float CentreY;    // mesh metres, the hit and particle centre
        public float FeetLift;   // brief 36: -bounds.min.y, mesh units (the soles onto the root)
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
             "(mesh, bob, drift, particles, hit centre) is this / 2.25. Record size multiplies it. " +
             "Brief 26: 0.11 (a quarter of brief 24's 45 cm); GhostGear changes it live (5-45 cm).")]
    [SerializeField] float ghostHeightM = 0.11f;
    [Tooltip("Brief 26: the height every *AtRef distance below was tuned at. SizeK = live height / this.")]
    [SerializeField] float referenceHeightM = 0.11f;
    [Tooltip("Brief 26: seconds the live height takes to ease to the gear's new value (SmoothDamp time; settles in ~3x).")]
    [SerializeField] float resizeSmoothS = 0.15f;
    [SerializeField] float minHeightM = 0.05f;
    [SerializeField] float maxHeightM = 0.45f;

    [Header("March (room metres; the web's 2 m-ghost numbers no longer apply)")]
    [Tooltip("A 3 m room in about 24 s. Brief 24: kept at 0.125 (not halved again): at 45 cm that is already a slow, heavy stalk, a step every ~1.5 s. Times wave growth, the record's speed (0.45-1.35) and the jitter.")]
    [SerializeField] float marchSpeedMps = 0.125f;
    [Tooltip("Brief 26: the attack distance (horizontal, from the head) is reachBaseM + reachPerHeight x the live height: " +
             "0.255 m at 11 cm, 0.425 m at 45 cm (brief 24's 0.45). Arriving there is an attack: a life, then a hop back.")]
    [SerializeField] float reachBaseM = 0.2f;
    [SerializeField] float reachPerHeight = 0.5f;
    [Tooltip("Brief 26: seconds between two attacks by the same ghost (divided by the gear's attack speed).")]
    [SerializeField] float attackCooldownS = 1.5f;
    [Tooltip("Brief 26: the hop back after an attack: up speed, and the hop covers this many reach distances. " +
             "Brief 31: a flinch (0.5 m/s, a quarter reach; was 1.2 and 1.2, which read as magnetic repulsion).")]
    [SerializeField] float recoilUpMps = 0.5f;
    [SerializeField] float recoilReaches = 0.25f;

    [Header("The player is terrain (brief 31)")]
    [Tooltip("The capsule climbers latch onto: this radius about the head's vertical axis, floor to eye.")]
    [SerializeField] float playerRadiusM = 0.13f;
    [Tooltip("Climbing speed up the player (times the gear's attack speed).")]
    [SerializeField] float playerClimbMps = 0.18f;
    [Tooltip("The bite lands at this share of the eye height above the floor (the torso: 1.1 m for a 1.6 m eye).")]
    [SerializeField] float biteHeightK = 0.68f;
    [Tooltip("At most this many ghosts on the player at once; the rest wait at waitReachM, watching.")]
    [SerializeField] int maxClimbers = 4;
    [SerializeField] float waitReachM = 0.55f;
    [Tooltip("Brief 40, the founder: floor ghosts end up inside full arm reach. Horizontal distance from the head; a floor " +
             "ghost never stands, lures, waits or idles farther out (elevated ghosts, archers and fleeing ones are exempt).")]
    [SerializeField] float armReachM = 0.75f;
    [Tooltip("Brief 40, the glass crawl: at most this many ghosts on the headset's front glass at once...")]
    [SerializeField] int maxGlass = 2;
    [Tooltip("...a climber at bite height tops out onto the glass instead with this chance, when a slot is free...")]
    [SerializeField] float glassChance = 0.35f;
    [Tooltip("...and no sooner than this after the last one latched.")]
    [SerializeField] float glassEveryS = 15f;
    [Header("Brief 42: the floor is lava")]
    [Tooltip("On the floor a ghost gets up after this long and runs for the nearest wall (or the player's legs) at this speed.")]
    [SerializeField] float floorGetUpS = 0.12f;
    [SerializeField] float floorDashMps = 1.5f;
    [Tooltip("The strata census ([GOLIATH strata]) and the floor summary ([GOLIATH floor]) every this many seconds.")]
    [SerializeField] float censusEveryS = 10f;
    [Tooltip("A ghost walking off furniture within this horizontal distance of the player leaps at them...")]
    [SerializeField] float leapMaxM = 1.6f;
    [Tooltip("...when the drop is at least this deep (a table, a seat; not a kerb in the mesh).")]
    [SerializeField] float leapMinDropM = 0.2f;
    [Tooltip("A ceiling crawler lets go once it is this close (horizontally) over the player.")]
    [SerializeField] float dropRadiusM = 0.3f;
    [Tooltip("The Hanged drop off their rope once the player comes this close (horizontally).")]
    [SerializeField] float hangDropM = 0.5f;
    [SerializeField] float hangSwayDeg = 6f;
    [Tooltip("Falling off a wall, the ceiling or a rope, it turns feet-down at this rate.")]
    [SerializeField] float flipDegPerS = 540f;
    [SerializeField] Color ropeColor = new Color32(0x4a, 0x3a, 0x26, 0xff);
    [SerializeField] float ropeWidthM = 0.004f;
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
    [Tooltip("How far past the body's front the forward probe looks, metres at referenceHeightM (brief 24: 0.10 at 45 cm).")]
    [SerializeField] float probeAheadAtRef = 0.025f;
    [Tooltip("Knee height as a share of the body height: the forward probe's height and the biggest rise walked onto.")]
    [SerializeField] float kneeK = 0.25f;
    [Tooltip("Body radius as a share of the body height (a 45 cm soldier is 16 cm wide).")]
    [SerializeField] float bodyRadiusK = 0.18f;
    [Tooltip("A drop deeper than this under the feet is an edge: the ghost falls. Metres at referenceHeightM (brief 24: 0.04 at 45 cm).")]
    [SerializeField] float stepDownAtRef = 0.012f;
    [Tooltip("The highest top climbed, metres above the current ground (room scale, not scaled). Brief 26: 0.8 " +
             "(tables and couches yes, shelves no; brief 25's 1.2 was for 45 cm bodies).")]
    [SerializeField] float climbMaxM = 0.8f;
    [Tooltip("The top is probed this far past the face, metres at referenceHeightM (brief 24: 0.06 at 45 cm).")]
    [SerializeField] float topInsetAtRef = 0.02f;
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
    [Tooltip("Metres at referenceHeightM (brief 24: 0.036 at 45 cm).")]
    [SerializeField] float struggleAmpAtRef = 0.009f;
    [SerializeField] float struggleDeg = 20f;
    [SerializeField] float gravity = 9.8f;
    [Tooltip("Brief 36: a thrown ghost damages every other ghost whose visual bounds its own visual bounds touch, " +
             "both grown by this slack (and the throw's frame of travel).")]
    [SerializeField] float throwSlackM = 0.01f;
    [Tooltip("Brief 26, pull-apart: at full tension the body is this much longer along the hands' axis (1 = twice).")]
    [SerializeField] float stretchMax = 0.9f;
    [SerializeField] float throwTumbleDegPerS = 900f;
    [Tooltip("Hit centre height of a size-1 soldier in body units (FlickSweep.hitCentreHeight, web 1.1).")]
    [SerializeField] float centreHeight = 1.1f;

    [Header("Crawler (task 3.5; Unity-only)")]
    [Tooltip("Share of spawns that are the crawler.glb: 12 of the registry's 100 variants were crawlers.")]
    [SerializeField] float crawlerShare = 0.12f;
    [SerializeField] float crawlerSpeedMul = 0.5f;
    [Tooltip("Crawlers are already low: they attack nearer than the others, at this share of the reach.")]
    [SerializeField] float crawlerReachShare = 0.85f;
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
    [Tooltip("Brief 26: the pulse's dip (0.3 brief 23); deeper so an 11 cm body still reads as pulsing at 35 cm.")]
    [SerializeField] float grabGlowPulseDepth = 0.45f;
    [Tooltip("Fade-out once the hand leaves, seconds.")]
    [SerializeField] float grabGlowFadeS = 0.3f;

    [Header("Gaze (brief 26: every free ghost watches the player's eyes)")]
    [SerializeField] float gazeYawMaxDeg = 50f;
    [SerializeField] float gazePitchMaxDeg = 60f;
    [Tooltip("Rig-less bodies pitch the whole body toward the eyes, up to this.")]
    [SerializeField] float bodyGazeMaxDeg = 20f;
    [Tooltip("The slow drift between saccades.")]
    [SerializeField] float gazeDriftDegPerS = 10f;
    [Tooltip("A saccade: the snap.")]
    [SerializeField] float saccadeDegPerS = 900f;
    [Tooltip("Each saccade cocks the head up to this much.")]
    [SerializeField] float headCockDeg = 14f;

    [Header("Risers (brief 26: a share of spawns climbs out of the floor)")]
    [Tooltip("The mound bulges this long before the body starts to come up.")]
    [SerializeField] float riseDelayS = 0.35f;
    [SerializeField] float riseS = 1.0f;
    [Tooltip("The restart's fresh board: the old horde sinks under the floor over this.")]
    [SerializeField] float sinkS = 0.8f;
    [SerializeField] float riseWobbleDeg = 9f;
    [Tooltip("Mound radius in body heights.")]
    [SerializeField] float moundRadiusK = 1.0f; // brief 35: unmissable (0.75)
    [Tooltip("Mound lip height in body heights.")]
    [SerializeField] float moundHeightK = 0.2f; // brief 35 (0.12)
    [SerializeField] int moundPool = 6;

    [Header("Lures (brief 30: the founder could not find the ghosts for 10 minutes)")]
    [Tooltip("Before the first grab, the nearest a lure comes (horizontal, from the head). Brief 30: it stops sooner " +
             "while the player looks level (GhostFactory.LureReachM keeps it in view) and comes on to this as they look down.")]
    [SerializeField] float lureStandM = 0.3f;
    [Tooltip("Once it stands, a lure waves for waveBurstS, watches for wavePauseS, and repeats until the first grab.")]
    [SerializeField] float waveBurstS = 3f;
    [SerializeField] float wavePauseS = 3f;
    [Tooltip("Hand waves per second.")]
    [SerializeField] float waveHz = 2.2f;
    [Tooltip("The waving arm raised this far from hanging (180 = straight up).")]
    [SerializeField] float waveLiftDeg = 155f;
    [Tooltip("The waving arm sweeps side to side this far each way.")]
    [SerializeField] float waveSwingDeg = 32f;
    [Tooltip("A small hop on each wave, in body heights; a rig-less body rocks side to side instead of raising an arm.")]
    [SerializeField] float waveHopK = 0.06f;
    [SerializeField] float waveRockDeg = 16f;
    [Tooltip("Brief 30: a lure walks in only while it stays this many degrees inside the bottom edge of the view " +
             "(the eye's vertical half-FOV less this). Look down at it and it comes on to lureStandM.")]
    [SerializeField] float lureViewMarginDeg = 14f;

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
    static readonly int ClipYId = Shader.PropertyToID("_ClipY");
    static readonly int ClipPlaneId = Shader.PropertyToID("_ClipPlane");
    static readonly Vector4 NoClipPlane = new Vector4(0f, 0f, 0f, -1f);

    readonly List<Ghost> live = new List<Ghost>();
    readonly Dictionary<string, GameObject> byName = new Dictionary<string, GameObject>();
    readonly Dictionary<GameObject, Model> modelCache = new Dictionary<GameObject, Model>();
    MaterialPropertyBlock block;
    Model soldier;
    Material litShared;
    Material glowShared;
    Material voidShared;
    Material sceneryVoid;

    /// <summary>Brief 39, no alpha on a living monster: the eye and void slots draw with GOLIATH/Monster Glow
    /// (opaque, Geometry+1, Blend Off, ZWrite On). Missing shader: URP/Unlit forced opaque, logged loud.</summary>
    Material MonsterGlow(string role)
    {
        Shader s = Shader.Find("GOLIATH/Monster Glow");
        Material m;
        if (s != null) m = new Material(s) { renderQueue = 2001, name = "Monster " + role };
        else
        {
            Debug.LogError($"[GOLIATH opaque] GOLIATH/Monster Glow missing from the build: the {role} slot falls back to URP/Unlit forced opaque");
            m = new Material(unlitMaterial) { name = "Monster " + role + " (fallback)" };
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);
            RestoreOpaque(m);
        }
        return m;
    }
    Material vertexShared;
    Transform horde;
    FlickRecognizer recognizer;
    GameManager game;
    RoomScene room;
    readonly List<Ghost> hitBuf = new List<Ghost>();
    readonly List<GraveMound> mounds = new List<GraveMound>();
    float targetHeightM;
    float heightVel;

    const float SoldierHeightUnits = 2.25f; // web ghost.ts: hood tip at y 2.25

    public static int TriangleCount { get; private set; }
    /// <summary>Brief 31: the ghost the last successful Spawn made (WaveManager sets its habitat).</summary>
    public Ghost LastSpawned { get; private set; }
    public IReadOnlyList<Ghost> Live => live;
    public Transform Horde => horde;
    public Material UnlitMaterial => unlitMaterial;
    public Vector3 HeadLocal { get; private set; }
    public Vector3 HeadForwardLocal { get; private set; } = Vector3.forward;
    /// <summary>Brief 58, orientation pinning: the play frame's reference forward (tracking-space pinned, PlayFrame), flat,
    /// horde-local; the head's flat forward until the frame is derived. The Director's front arc and the troop lane use it.</summary>
    public Vector3 FrameForwardLocal
    {
        get
        {
            if (!PlayFrame.Valid || horde == null) return HeadForwardLocal;
            Vector3 f = horde.InverseTransformDirection(PlayFrame.Forward);
            f.y = 0f;
            return f.sqrMagnitude > 1e-6f ? f.normalized : HeadForwardLocal;
        }
    }
    public Vector3 FrameForwardWorld => PlayFrame.Valid ? PlayFrame.Forward : HeadForwardWorld;
    public bool HasCrawler => Find("crawler") != null;
    public float CrawlerShare => crawlerShare;
    public float CrawlerReachM => ReachM * crawlerReachShare;
    /// <summary>Brief 26: the eye (HMD centre), world.</summary>
    public Vector3 HeadWorld { get; private set; } = new Vector3(0f, 1.5f, 0f);
    /// <summary>Brief 26: the live size-1 ghost height, metres (eases to the gear's target).</summary>
    public float GhostHeightM => ghostHeightM;
    public float TargetHeightM => targetHeightM;
    public float MinHeightM => minHeightM;
    public float MaxHeightM => maxHeightM;
    /// <summary>Live height over the reference the *AtRef distances were tuned at.</summary>
    public float SizeK => ghostHeightM / referenceHeightM;
    /// <summary>Brief 26, GhostGear: the ghosts' march and attack rate, 0-2x.</summary>
    public float SpeedMul { get; set; } = 1f;
    /// <summary>Brief 26: game over. The horde stays where it is, watching; nothing marches or attacks.</summary>
    public bool Frozen { get; set; }
    /// <summary>The march multiplier every ghost applies: the gear's speed, 0 while frozen.</summary>
    public float MarchK => Frozen || GameManager.Paused ? 0f : SpeedMul;
    public float AttackCooldownS => attackCooldownS / Mathf.Max(SpeedMul, 0.1f);
    public float RecoilUpMps => recoilUpMps;
    public float PlayerRadiusM => playerRadiusM;
    public float PlayerClimbMps => playerClimbMps;
    /// <summary>Brief 31: metres above the floor where a climber bites (never under 0.5 m).</summary>
    public float BiteHeightM => Mathf.Max(biteHeightK * (HeadLocal.y - FloorY), 0.5f);
    public float WaitReachM => waitReachM;
    /// <summary>Brief 40: the floor ghosts' arm-reach envelope, horizontal metres from the head.</summary>
    public float ArmReachM => armReachM;
    /// <summary>Brief 40: ghosts on the headset's front glass now (counted each frame, plus this frame's new ones).</summary>
    public int GlassCount { get; private set; }
    /// <summary>Brief 44: the glass-crawl-on-lens feature existed to block the view; it is forbidden now.</summary>
    public const bool GlassRemoved = true;
    /// <summary>Brief 44: tokens, the stalk, the cap of 4, the sectors and the entry tear.</summary>
    public CombatDirector Director { get; private set; }
    Ghost splitting; // brief 44: a smug split's parent does not count against the cap
    float glassLastAt = -1e9f;
    /// <summary>Brief 40: a climber at bite height asks; true takes a glass slot (it climbs on to the lens).
    /// force: the soak (no roll, no spacing).</summary>
    public bool TryGlass(bool force = false)
    {
        // Brief 44, the founder: "the ghost should never block the user view": the glass crawl is REMOVED.
        if (GlassRemoved) return false;
        if (GlassCount >= maxGlass) return false;
        float now = Time.unscaledTime;
        if (!force && (now - glassLastAt < glassEveryS || UnityEngine.Random.value >= glassChance)) return false;
        glassLastAt = now;
        GlassCount++;
        return true;
    }
    /// <summary>Brief 40: the head (the HMD's tracked pose, the centre eye) the glass crawlers are parented to.</summary>
    public Transform HeadTransform => recognizer != null ? recognizer.Head : null;
    public float LeapMaxM => leapMaxM;
    public float FloorGetUpS => floorGetUpS;
    public float FloorDashMps => floorDashMps;
    public float LeapMinDropM => leapMinDropM;
    public float DropRadiusM => dropRadiusM;
    public float HangDropM => hangDropM;
    public float HangSwayDeg => hangSwayDeg;
    public float FlipDegPerS => flipDegPerS;
    /// <summary>Brief 31: ghosts on the player right now (counted each frame, plus this frame's new latches).</summary>
    public int ClimberCount { get; private set; }
    public bool ClimbSlotFree => ClimberCount < maxClimbers;
    Material ropeMat;

    /// <summary>Brief 31: take a climbing slot (false when maxClimbers are already on the player).</summary>
    public bool TryLatch(Ghost g)
    {
        if (ClimberCount >= maxClimbers) return false;
        ClimberCount++;
        return true;
    }

    /// <summary>Brief 31: an angle round the player's capsule at least 40 degrees from every other climber
    /// (the swarm spreads round the giant), starting from where it arrived.</summary>
    public float SpreadAngle(Ghost self, float a)
    {
        const float gap = 0.7f;
        for (int pass = 0; pass < 8; pass++)
        {
            bool moved = false;
            for (int i = 0; i < live.Count; i++)
            {
                Ghost o = live[i];
                if (o == self || !o.Alive || !o.Latched) continue;
                float d = Mathf.DeltaAngle(o.LatchAngle * Mathf.Rad2Deg, a * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                if (Mathf.Abs(d) >= gap) continue;
                a = o.LatchAngle + (d >= 0f ? gap : -gap);
                moved = true;
            }
            if (!moved) break;
        }
        return a;
    }

    /// <summary>Brief 31: The Hanged's rope, a two-point line in Horde space.</summary>
    public LineRenderer MakeRope()
    {
        if (ropeMat == null)
        {
            ropeMat = new Material(unlitMaterial);
            ropeMat.SetColor(BaseColorId, ropeColor);
        }
        var go = new GameObject("Rope");
        go.transform.SetParent(horde, false);
        LineRenderer lr = go.AddComponent<LineRenderer>();
        lr.useWorldSpace = false;
        lr.positionCount = 2;
        lr.startWidth = ropeWidthM;
        lr.endWidth = ropeWidthM;
        lr.sharedMaterial = ropeMat;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        return lr;
    }

    /// <summary>Brief 31: a wall walker's step direction, turned to go round any frame or art on its wall.</summary>
    public Vector3 AroundArt(Vector3 p, Vector3 wallNormal, Vector3 dir)
    {
        if (room == null || !room.ArtAhead(p + dir * (0.6f * ghostHeightM + 0.03f), 0.03f, out Vector3 c)) return dir;
        Vector3 away = p - c;
        away -= wallNormal * Vector3.Dot(away, wallNormal);
        if (away.sqrMagnitude < 1e-8f) away = Vector3.down;
        away.Normalize();
        Vector3 tangent = Vector3.Cross(wallNormal, away);
        if (Vector3.Dot(tangent, dir) < 0f) tangent = -tangent;
        return (tangent + 0.4f * away).normalized;
    }
    /// <summary>The hop back covers recoilReaches x the reach: horizontal speed over the hop's airtime.</summary>
    public float RecoilHorizontalMps => recoilReaches * ReachM / Mathf.Max(2f * recoilUpMps / gravity, 0.05f);
    public float StretchMax => stretchMax;
    public float GazeYawMaxDeg => gazeYawMaxDeg;
    public float GazePitchMaxDeg => gazePitchMaxDeg;
    public float BodyGazeMaxDeg => bodyGazeMaxDeg;
    public float GazeDriftDegPerS => gazeDriftDegPerS;
    public float SaccadeDegPerS => saccadeDegPerS;
    public float HeadCockDeg => headCockDeg;
    public float RiseS => riseS;
    public float SinkS => sinkS;
    public float RiseWobbleDeg => riseWobbleDeg;
    public float LureStandM => lureStandM;
    public float ViewBottomDegNow => viewHalfFovDeg;
    public float WaveBurstS => waveBurstS;
    public float WavePauseS => wavePauseS;
    public float WaveHz => waveHz;
    public float WaveLiftDeg => waveLiftDeg;
    public float WaveSwingDeg => waveSwingDeg;
    public float WaveHopK => waveHopK;
    public float WaveRockDeg => waveRockDeg;
    /// <summary>Brief 30: the game has started (a lure stops luring and becomes a wave 1 ghost).</summary>
    public bool Playing => game != null && game.IsPlaying;
    /// <summary>Brief 30: the eye's look direction, world (with its pitch).</summary>
    public Vector3 HeadForwardWorld { get; private set; } = Vector3.forward;
    float viewHalfFovDeg = 45f;
    Camera eyeCam;

    /// <summary>Brief 30: degrees from the view centre down to the bottom edge. Camera.fieldOfView is the
    /// mono default (60) on the Quest; the left eye's off-axis projection holds the real edge:
    /// tan(bottom) = (1 - m12) / m11.</summary>
    static float ViewBottomDeg(Camera c)
    {
        if (!c.stereoEnabled) return Mathf.Clamp(c.fieldOfView * 0.5f, 30f, 60f);
        Matrix4x4 p = c.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left);
        if (Mathf.Abs(p.m11) < 1e-4f) return 45f;
        return Mathf.Clamp(Mathf.Atan((1f - p.m12) / p.m11) * Mathf.Rad2Deg, 30f, 60f);
    }

    /// <summary>
    /// Brief 30: the nearest horizontal distance from the eye at which a point at height y still shows
    /// lureViewMarginDeg inside the bottom of the view, for the current gaze pitch; never under lureStandM.
    /// Looking level from 1.6 m: about 2.4 m. Looking 40 degrees down: lureStandM.
    /// </summary>
    public float LureReachM(float y)
    {
        float gazeDown = -Mathf.Asin(Mathf.Clamp(HeadForwardWorld.y, -1f, 1f)) * Mathf.Rad2Deg;
        float allowed = gazeDown + viewHalfFovDeg - lureViewMarginDeg;
        float drop = HeadWorld.y - y;
        if (allowed >= 89f || drop <= 0f) return lureStandM;
        if (allowed <= 1f) return 3f;
        return Mathf.Max(lureStandM, drop / Mathf.Tan(allowed * Mathf.Deg2Rad));
    }
    public float ThrowSlackM => throwSlackM;

    /// <summary>Brief 26, GhostGear: ease every ghost to this size-1 height (clamped 5-45 cm).</summary>
    public void SetTargetHeight(float metres)
    {
        targetHeightM = Mathf.Clamp(metres, minHeightM, maxHeightM);
    }
    public RoomScene Room => room;
    /// <summary>Brief 27: the voices, the grave, and the materials the props are drawn with.</summary>
    public GhostVoices Voices { get; private set; }
    /// <summary>Brief 32/34: the broom prop, the pumpkin guts, the bats; the archers' arrows; the roast; the scan offer.</summary>
    public HalloweenFx Fx { get; private set; }
    public Arrows Arrows { get; private set; }
    public SmugRoast Roast { get; private set; }
    WaveManager waves;
    public Grave Grave { get; private set; }
    public Material VertexMaterial => vertexShared;
    public Material VoidMaterial => voidShared;
    /// <summary>The walking floor: the scene's floor plane when read, else the tracking floor (0).</summary>
    public float FloorY => PlayFrame.Valid ? Mathf.Max(room != null && room.Ready ? room.FloorY : 0f, PlayFrame.HandY - 0.05f) : room != null && room.Ready ? room.FloorY : 0f;
    public float MaterialiseMs => materialiseMs;
    public float ProbeIntervalS => probeIntervalS;
    public float GroundProbeS => groundProbeS;
    public float ProbeAheadM => probeAheadAtRef * SizeK;
    public float KneeK => kneeK;
    public float BodyRadiusK => bodyRadiusK;
    public float StepDownM => stepDownAtRef * SizeK;
    public float TopInsetM => topInsetAtRef * SizeK;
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
    public float MountM(float bodyHeight) => 2f * bodyRadiusK * bodyHeight + TopInsetM;

    const float RayUp = 0.02f;

    /// <summary>The ground under a Horde-local point (= world): a raycast down onto the room colliders,
    /// else the walking floor.</summary>
    public float GroundBelow(Vector3 from)
    {
        return Physics.Raycast(from, Vector3.down, out RaycastHit hit, 10f, RoomScene.Mask, QueryTriggerInteraction.Ignore)
            ? Mathf.Max(hit.point.y, FloorY)
            : FloorY;
    }

    /// <summary>Brief 25: the ground under a point, classified. No hit (a hole, an edge case): the walking
    /// floor, Walkable, label None, so a ghost never falls through.</summary>
    public RoomSurface GroundSurface(Vector3 from)
    {
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 10f, RoomScene.Mask, QueryTriggerInteraction.Ignore))
        {
            if (hit.point.y < FloorY) return new RoomSurface { Kind = SurfaceKind.Walkable, Normal = Vector3.up, Point = new Vector3(from.x, FloorY, from.z) };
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
        return top > ground + StepDownM && top <= ground + climbMaxM;
    }
    public float StruggleHz => struggleHz;
    public float StruggleAmpM => struggleAmpAtRef * SizeK;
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
    public float ReachM => reachBaseM + reachPerHeight * ghostHeightM;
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
    public float GrabGlowPulseDepth => grabGlowPulseDepth;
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
        Voices = GetComponent<GhostVoices>();
        Grave = GetComponent<Grave>();
        waves = GetComponent<WaveManager>();
        // Brief 32/34: the new systems are added at runtime (no scene edit needed): each finds its neighbours itself.
        Fx = GetComponent<HalloweenFx>() ?? gameObject.AddComponent<HalloweenFx>();
        Arrows = GetComponent<Arrows>() ?? gameObject.AddComponent<Arrows>();
        Roast = GetComponent<SmugRoast>() ?? gameObject.AddComponent<SmugRoast>();
        if (GetComponent<ScanOffer>() == null) gameObject.AddComponent<ScanOffer>();
        Director = GetComponent<CombatDirector>() ?? gameObject.AddComponent<CombatDirector>(); // brief 44
        horde = new GameObject("Horde").transform;
        targetHeightM = ghostHeightM;
        block = new MaterialPropertyBlock();
        foreach (GameObject m in models)
            if (m != null) byName[m.name.ToLowerInvariant()] = m;

        Mesh mesh = BuildMesh();
        if (TriangleCount >= 200) Debug.LogError($"GhostFactory: ghost mesh has {TriangleCount} triangles (must be < 200)");
        soldier = new Model
        {
            Mesh = mesh,
            Roles = new[] { SlotRole.Lit, SlotRole.Void },
            Imported = new[] { Color.clear, Color.clear },
            SlotNames = new[] { "Body", "Void" },
            CentreY = 1.1f, // web main.ts rebuildHash: y = 1.1 * size
            FeetLift = -mesh.bounds.min.y,
        };
        Debug.Log($"[GOLIATH anchor] model soldier: soles at {mesh.bounds.min.y:F4}, crown {mesh.bounds.max.y:F3} (web units), feet offset {-mesh.bounds.min.y:F4}");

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
        // Brief 31: opaque flesh on the URP/Lit fallback too (the crawler and the base bodies). Brief 38: One/Zero.
        // Brief 39, no alpha: M_Ghost is an opaque asset now (the opaque variant ships), and RestoreOpaque drops
        // the transparent-surface keyword: no blend factor and no blend keyword on any living pixel.
        RestoreOpaque(litShared);
        litShared.renderQueue = 2450;
        if (litShared.HasProperty("_Smoothness")) litShared.SetFloat("_Smoothness", 0.22f); // matte flesh, no glassy highlight
        glowShared = MonsterGlow("eye");
        voidShared = MonsterGlow("void");
        sceneryVoid = new Material(unlitMaterial); // brief 39: mounds and cracks keep their alpha fade (scenery, not a monster)
        if (vertexColourMaterial != null) vertexShared = new Material(vertexColourMaterial);
        else Debug.LogError("GhostFactory: Vertex Colour Material (M_GhostVC) is not assigned; creatures fall back to M_Ghost and render in their material colour only.");

        int creatures = 0;
        for (int id = 1; id <= 100; id++) if (Find(id.ToString("000")) != null) creatures++;
        Debug.Log($"GhostFactory: lures stay {lureViewMarginDeg:F0} deg inside the bottom of the view");
        Debug.Log($"GhostFactory: bestiary {Bestiary.Count} records, {creatures} creature glbs, " +
                  $"{models.Count - creatures} other glbs linked; missing creatures use their base body.");
    }

    void Update()
    {
        int climbers = 0, glass = 0;
        for (int i = 0; i < live.Count; i++)
        {
            if (live[i].Alive && live[i].Latched) climbers++;
            if (live[i].Alive && (live[i].OnGlass || live[i].GlassBound)) glass++;
        }
        ClimberCount = climbers;
        GlassCount = glass;
        if (Time.unscaledTime >= censusAt)
        {
            censusAt = Time.unscaledTime + censusEveryS;
            if (live.Count > 0) Census();
        }
        OpaqueTick();
        if (Mathf.Abs(ghostHeightM - targetHeightM) > 1e-5f)
            ghostHeightM = Mathf.SmoothDamp(ghostHeightM, targetHeightM, ref heightVel, resizeSmoothS, Mathf.Infinity, Time.unscaledDeltaTime);
        else heightVel = 0f;
        if (recognizer != null && recognizer.Head != null)
        {
            HeadWorld = recognizer.Head.position;
            HeadForwardWorld = recognizer.Head.forward;
            if (eyeCam == null) eyeCam = recognizer.Head.GetComponent<Camera>();
            if (eyeCam != null) viewHalfFovDeg = ViewBottomDeg(eyeCam);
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
                Roles = new SlotRole[n],
                Imported = new Color[n],
                SlotNames = new string[n],
                CentreY = mesh.bounds.center.y,
                FeetLift = -mesh.bounds.min.y,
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
                m.Roles[i] = name.Contains("void") ? SlotRole.Void : name.Contains("eye") ? SlotRole.Eye : SlotRole.Lit;
                m.Imported[i] = ImportedColor(im);
            }
        }
        else Debug.LogError($"GhostFactory: {asset.name} has no mesh; is glTFast installed? Using the fallback.");
        if (m != null)
            Debug.Log($"[GOLIATH anchor] model {asset.name}: soles at {m.Mesh.bounds.min.y:F4}, crown {m.Mesh.bounds.max.y:F3} mesh units, " +
                      $"feet offset {m.FeetLift:F4} ({(Mathf.Abs(m.FeetLift) < 0.002f ? "anchored" : m.FeetLift > 0f ? "was SUNK" : "was FLOATING")}: " +
                      $"{m.FeetLift / Mathf.Max(m.Mesh.bounds.size.y, 1e-4f) * ghostHeightM * 1000f:F1} mm at {ghostHeightM * 100f:F0} cm)");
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
    Color PaletteColor(Bestiary.Record rec, SlotRole role, string slot)
    {
        Bestiary.Palette p = rec != null ? rec.palette : null;
        if (role == SlotRole.Void) return Color.black;
        if (p == null) return role == SlotRole.Eye ? new Color(0.85f, 1f, 0.92f, 1f) : bodyColor;
        if (role == SlotRole.Eye) return Bestiary.Hex(p.fluid, Color.white);
        if (slot.Contains("accent")) return Bestiary.Hex(p.bone, bodyColor);
        if (slot.Contains("bone")) return Bestiary.Hex(p.bone, bodyColor);
        if (slot.Contains("raw") || slot.Contains("wet")) return Bestiary.Hex(p.accent, bodyColor);
        return Bestiary.Hex(p.body, bodyColor);
    }

    Model ModelFor(Bestiary.Record rec, bool crawlerGlb)
    {
        if (crawlerGlb) return Load(Find("crawler"));
        if (rec != null) return Load(Find(rec.id.ToString("000"))) ?? Load(Find(Bestiary.BaseBody(rec.archetype)));
        return null;
    }

    /// <summary>Brief 26: only a vertex-colour creature can rise (the shader clips its body at the floor).</summary>
    public bool CanRise(Bestiary.Record rec, bool crawlerGlb)
    {
        Model m = ModelFor(rec, crawlerGlb);
        return m != null && m.Creature && m.VertexColours && vertexShared != null;
    }

    /// <summary>
    /// Brief 26: an open floor point for a riser, between minM and maxM (horizontal) from the player: a
    /// raycast down from above lands on the walking floor itself (not a table top, not a hole). False after
    /// a few misses (the caller spawns from an edge instead).
    /// </summary>
    public bool TryPickFloor(Vector3 player, Func<float> r, float minM, float maxM, Vector3 avoid, bool hasAvoid,
                             out Vector3 point)
    {
        point = default;
        float best = -1f;
        float floor = FloorY;
        for (int i = 0; i < 6; i++)
        {
            float a = r() * Mathf.PI * 2f;
            float d = Mathf.Lerp(minM, maxM, r());
            Vector3 p = new Vector3(player.x + Mathf.Cos(a) * d, floor + 1.5f, player.z + Mathf.Sin(a) * d);
            RoomSurface g = GroundSurface(p);
            if (Mathf.Abs(g.Point.y - floor) > 0.03f || g.Normal.y < 0.9f) continue;
            if (g.Label != SurfaceLabel.Floor && g.Label != SurfaceLabel.None) continue;
            float score = hasAvoid ? Flat(g.Point - avoid) : 1f;
            if (score <= best) continue;
            best = score;
            point = g.Point;
        }
        return best >= 0f;
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    /// <summary>Brief 26: a dirt mound bulges at a riser's hole (pooled, moundPool at once).</summary>
    void PlayMound(Vector3 at, float bodyHeight)
    {
        GraveMound m = null;
        for (int i = 0; i < mounds.Count; i++)
            if (!mounds[i].Playing) { m = mounds[i]; break; }
        if (m == null)
        {
            if (mounds.Count >= moundPool) return;
            if (vertexShared == null) return;
            m = GraveMound.Create(horde, vertexShared, sceneryVoid);
            mounds.Add(m);
        }
        m.Play(at, moundRadiusK * bodyHeight, moundHeightK * bodyHeight, riseDelayS, riseS);
    }

    readonly List<WallCrack> cracks = new List<WallCrack>();

    /// <summary>Brief 35: a crack splits the wall at a crack riser's seam (pooled like the mounds), with
    /// the same dirt burst and crumble as a mound.</summary>
    void PlayCrack(Vector3 seam, Vector3 normal, float bodyHeight)
    {
        WallCrack c = null;
        for (int i = 0; i < cracks.Count; i++)
            if (!cracks[i].Playing) { c = cracks[i]; break; }
        if (c == null)
        {
            if (cracks.Count >= moundPool || sceneryVoid == null) return;
            c = WallCrack.Create(horde, sceneryVoid);
            cracks.Add(c);
        }
        c.Play(seam, normal, bodyHeight, riseDelayS, riseS * CrackRiseK);
    }

    /// <summary>A crack riser takes this many rise times to drag itself out of the wall.</summary>
    public const float CrackRiseK = 1.4f;

    /// <summary>Brief 35: every material class a ghost can wear, with its queue and alpha blend, once per
    /// launch (the founder still saw through them after brief 31: this line proves what each slot draws with).</summary>
    public void LogMaterials()
    {
        var sb = new System.Text.StringBuilder("[GOLIATH quality] materials:");
        void One(string role, Material m)
        {
            if (m == null) { sb.Append($" {role} MISSING;"); return; }
            string F(string prop) => m.HasProperty(prop) ? m.GetFloat(prop).ToString("F0") : "-";
            sb.Append($" {role} = {m.shader.name} queue {m.renderQueue}, surface {F("_Surface")}, zwrite {F("_ZWrite")}, " +
                      $"blend rgb {F("_SrcBlend")}/{F("_DstBlend")} alpha {F("_SrcBlendAlpha")}/{F("_DstBlendAlpha")};");
        }
        One("creature body (vertex colour)", vertexShared);
        One("base/soldier body (lit)", litShared);
        One("eye", glowShared);
        One("void", voidShared);
        int vcN = 0, litN = 0, base_ = 0;
        foreach (Model m in modelCache.Values)
        {
            if (m.Creature && m.VertexColours && vertexShared != null) vcN++;
            else if (m.Creature) litN++;
            else base_++;
        }
        sb.Append($" loaded models: {vcN} vertex-colour creatures (opaque), {litN} creatures on the lit body, {base_} base bodies/crawler; soldier {(soldier != null ? "lit" : "none")}");
        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// Spawn one ghost at a Horde-local point (on the floor, or on a furniture top). rec = the bestiary creature (null = the crawler.glb
    /// when crawlerGlb, else the fallback soldier). rnd = the wave's seeded generator.
    /// False when over capacity (web: it never existed).
    /// </summary>
    public bool Spawn(Vector3 local, float waveSpeedMul, Bestiary.Record rec, bool crawlerGlb, Func<float> rnd,
                      Vector3 spawnUp = default, bool rise = false, bool lure = false, string source = "edge",
                      Vector3 crackNormal = default)
    {
        if (live.Count >= capacity) return false;
        if (Director != null && !Director.HasRoom(splitting)) return false; // brief 44: exactly 4 alive at most, every moment
        Model model = ModelFor(rec, crawlerGlb);
        bool fromGlb = true;
        if (model == null)
        {
            model = soldier;
            fromGlb = false;
        }
        bool crawls = crawlerGlb || (rec != null && rec.archetype == "crawler");
        float size = rec != null && rec.size > 0f ? rec.size : 1f;
        int hp = rec != null ? Mathf.Clamp(rec.hp, 1, 5) : 1;
        float meshK = (fromGlb ? meshScale : 1f) * size;

        // Brief 40: nobody lives under the floor: a lure spot, an edge spot or a furniture miss under the floor plane
        // stands on it instead (risers start under it by design: the mound clip-hides them; cracks are in a wall).
        if (!rise && crackNormal == Vector3.zero && local.y < FloorY)
        {
            Debug.Log($"[GOLIATH clamp] spawn ({source}) {(FloorY - local.y) * 100f:F1} cm under the floor {FloorY:F2}: onto it");
            local.y = FloorY;
        }
        GameObject root = new GameObject(rec != null ? $"Ghost {rec.id:000} {rec.name}" : crawlerGlb ? "Ghost crawler" : "Ghost");
        root.transform.SetParent(horde, false);
        GameObject bodyGo = new GameObject("Body");
        bodyGo.transform.SetParent(root.transform, false);
        WalkLegs legs = null;
        Renderer mr;
        bool special = rec != null && !string.IsNullOrEmpty(rec.locomotion); // brief 32: the witch rides, the pumpkin hops: no legs
        if (model.Rig != null && !crawls && !special)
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
            SlotRole role = model.Roles[i];
            slots[i] = role == SlotRole.Lit ? (vc ? vertexShared : litShared) : role == SlotRole.Eye ? glowShared : voidShared;
            Color c = vc && role == SlotRole.Lit ? Color.white // the palette is in the vertex colours
                : model.Creature && model.Imported[i].a > 0f && role != SlotRole.Void
                ? model.Imported[i]
                : PaletteColor(rec, role, model.SlotNames[i]);
            c.a = role == SlotRole.Lit ? opacity : 1f;
            colours[i] = c;
        }
        mr.sharedMaterials = slots;

        Ghost g = root.AddComponent<Ghost>();
        float recSpeed = rec != null && rec.speed > 0f ? rec.speed : 1f;
        float speed = marchSpeedMps * waveSpeedMul * recSpeed * (1f - speedJitter * 0.5f + rnd() * speedJitter);
        if (crawlerGlb) speed *= crawlerSpeedMul;
        // Brief 36 (33's anchor audit): soles on the surface. A creature designed to hover (its gait floats) keeps its air.
        float lift = (Hovers(rec) || special || rec != null && rec.flies) && fromGlb ? 0f : model.FeetLift;
        float heightK = (model.CentreY + lift) * meshK / soldier.CentreY;
        g.FeetLift = lift;
        g.Skin = vc ? SkinFor(rec) : DefaultSkin;
        g.Init(this, bodyGo.transform, mr, colours, local, speed, rnd() * Mathf.PI * 2f, rnd() * 10f,
               crawls, hp, size, meshK, heightK, legs, model.Roles, vc);
        g.Sprinter = !crawls && rec != null && rec.speed >= sprinterMinSpeed && !rec.flies && !special;
        g.Lure = lure;
        g.Record = rec;
        if (rec != null && !crawls)
        {
            // Brief 32/34: the movement class from the bestiary record
            g.Locomotion = rec.locomotion == "broom" ? Ghost.Loco.Broom : rec.locomotion == "hop" ? Ghost.Loco.Hop
                         : rec.flies ? Ghost.Loco.Hover : Ghost.Loco.Walk;
            g.Archer = rec.archer;
        }
        if (crackNormal != Vector3.zero && vc)
        {
            g.Crack(local, crackNormal, riseDelayS);
            PlayCrack(local, crackNormal, g.HeightM);
            source = "crack";
        }
        else if (rise && vc)
        {
            g.Rise(local.y, riseDelayS);
            PlayMound(local, g.HeightM);
            source = "riser";
        }
        else g.SpawnOn(spawnUp);
        // Brief 30: where every ghost appears, against the floor the app believes in and the eye.
        Vector3 eye = HeadWorld;
        Debug.Log($"[GOLIATH spawn] {root.name} ({source}{(lure ? ", lure" : "")}) at {local.ToString("F2")}, " +
                  $"{Flat(local - HeadLocal):F2} m from the eye, floor {FloorY:F2} ({(room != null ? room.Source : "none")}), " +
                  $"eye {eye.ToString("F2")}, {g.HeightM * 100f:F0} cm, {(legs != null ? "legs" : "rig-less")}");
        if (anchorLogged < 3 || lure)
        {
            anchorLogged++;
            float track = room != null ? room.TrackingFloorY : 0f;
            Debug.Log($"[GOLIATH anchor] spawn {root.name}: model {(fromGlb ? model.Mesh.name : "soldier")}, feet offset {lift:F4} mesh units " +
                      $"({lift * WorldScale * meshK * 1000f:F1} mm), FloorY {FloorY:F3} vs tracking floor {track:F3} " +
                      $"(delta {(FloorY - track) * 100f:F1} cm, {(room != null && room.Ready ? "scene floor won" : "tracking floor won")}), " +
                      $"spawn Y {horde.TransformPoint(local).y:F3} ({source})");
        }
        g.GrumbleBody = rec != null ? Bestiary.BaseBody(rec.archetype) : crawlerGlb ? "any" : "hood";
        if (Voices != null) Voices.Assign(g, rec); // brief 27: its theme's throat, its size's pitch
        live.Add(g);
        LastSpawned = g;
        GuardOpaque(g, "spawn");
        return true;
    }

    /// <summary>A dropped or thrown ghost hit the ground: 1 damage, scored and juiced like a flick.</summary>
    public void Landed(Ghost g)
    {
        hitBuf.Clear();
        hitBuf.Add(g);
        Damage(hitBuf);
    }

    /// <summary>A thrown ghost in flight: every other live ghost whose visual bounds its own visual bounds
    /// touch (brief 36: grown by one frame of travel, so a fast throw cannot tunnel) takes 1 damage, once per throw.</summary>
    public void ThrowSweep(Ghost thrown, HashSet<Ghost> already)
    {
        hitBuf.Clear();
        Bounds tb = thrown.VisualBounds;
        tb.Expand(2f * (thrown.FlightVelocity.magnitude * Mathf.Min(Time.deltaTime, 0.05f) + throwSlackM));
        Vector3 c = tb.center;
        float near2 = (tb.extents.magnitude + 0.6f) * (tb.extents.magnitude + 0.6f);
        for (int i = 0; i < live.Count; i++)
        {
            Ghost o = live[i];
            if (o == thrown || !o.Alive || o.Held || o.Trapped || o.Entombed || already.Contains(o)) continue;
            if ((o.transform.position - c).sqrMagnitude > near2 || !tb.Intersects(o.VisualBounds)) continue;
            already.Add(o);
            hitBuf.Add(o);
        }
        if (hitBuf.Count > 0) Damage(hitBuf);
    }

    /// <summary>Brief 36: the bestiary's floaters (a gait that floats or hovers) keep their designed air under the feet.</summary>
    static bool Hovers(Bestiary.Record rec)
    {
        string gait = rec != null && rec.movement != null ? rec.movement.gait : null;
        return gait != null && (gait.Contains("float") || gait.Contains("hover") || gait.Contains("levitat"));
    }

    int anchorLogged;

    void Damage(List<Ghost> hits)
    {
        if (game != null) game.DamageKills(hits);
        else foreach (Ghost h in hits) h.Hit();
    }

    /// <summary>
    /// Write a ghost's slot colours through the shared property block: alphaK fades (death), flashK
    /// blends to white (a hit that did not kill), glowK is the grab indicator's rim glow (brief 23).
    /// Lit slots glow with their own colour.
    /// </summary>
    public void Paint(Renderer r, Color[] colours, SlotRole[] roles, float alphaK, float flashK, float glowK,
                      float clipY, float eyeA, float voidA, Vector4 clipPlane = default, Vector4 skin = default)
    {
        if (clipPlane == Vector4.zero) clipPlane = NoClipPlane;
        if (skin == Vector4.zero) skin = DefaultSkin;
        Color glow = grabGlowColor * glowK;
        glow.a = 1f;
        for (int i = 0; i < colours.Length; i++)
        {
            SlotRole role = roles != null && i < roles.Length ? roles[i] : SlotRole.Lit;
            float slotA = role == SlotRole.Eye ? eyeA : role == SlotRole.Void ? voidA : 1f;
            Color c = Color.Lerp(colours[i], Color.white, flashK);
            c.a = colours[i].a * alphaK * slotA;
            block.Clear();
            block.SetColor(BaseColorId, c);
            block.SetFloat(ClipYId, clipY);
            block.SetVector(ClipPlaneId, clipPlane);
            block.SetVector(SkinId, skin);
            // Brief 38: living flesh carries no emission (a self-lit body read as glass): only the hit flash
            // and the grab glow light a lit slot; the eyes and the glow slots keep their own light.
            Color e = role == SlotRole.Lit
                ? Color.Lerp(colours[i], Color.white, flashK) * flashK
                : (flashK > 0f ? Color.Lerp(colours[i], Color.white, flashK) : colours[i]) * (emissiveIntensity + flashK);
            e += glow; // URP/Lit slots: the glow as emission; the vertex-colour shader adds it as a rim
            e.a = 1f;
            block.SetColor(EmissionColorId, e);
            block.SetColor(GlowColorId, glow);
            r.SetPropertyBlock(block, i);
        }
    }

    // ---------------------------------------------------------------- brief 38: the opaque invariant

    static readonly int SkinId = Shader.PropertyToID("_Skin");
    /// <summary>Sheen strength, sheen power, light wrap, rim darkening (the shader's _Skin).</summary>
    public static readonly Vector4 DefaultSkin = new Vector4(0.03f, 8f, 0.35f, 0.45f);

    /// <summary>Brief 38: the theme's skin through the shader's one knob, never a per-creature material.
    /// Drowned skin glistens, burned is charred matte, frozen has a faint sheen.</summary>
    public static Vector4 SkinFor(Bestiary.Record rec)
    {
        string t = rec != null ? rec.theme : null;
        switch (t)
        {
            case "The Drowned": return new Vector4(0.2f, 28f, 0.4f, 0.35f);
            case "The Burned": return new Vector4(0f, 4f, 0.15f, 0.6f);
            case "The Frozen": return new Vector4(0.1f, 12f, 0.5f, 0.3f);
            case "The Plague-Dead": return new Vector4(0.06f, 18f, 0.35f, 0.45f);
            case "The Anatomised": return new Vector4(0.07f, 22f, 0.3f, 0.4f);
            default: return DefaultSkin;
        }
    }

    [Header("Brief 38: the opaque invariant")]
    [Tooltip("Every live ghost's paint state is checked this often (and at spawn, grab and release).")]
    [SerializeField] float opaqueCheckEveryS = 2f;
    [SerializeField] float opaqueSummaryEveryS = 20f;
    MaterialPropertyBlock probe;
    float nextOpaqueCheck, nextOpaqueSummary;
    int opaqueGhosts, opaqueSlots, opaqueBad, opaqueBadTotal;

    /// <summary>
    /// Brief 38: a live ghost renders 100% opaque; the only transparency in its life is death's dither.
    /// Every body (lit) slot must draw in the opaque range (queue under 2500; alpha-clip is fine), with no
    /// blending and depth written; every slot of a settled ghost (not rising, cracking out or entombed)
    /// must hold alpha 1 in its property block. Brief 39: the same opaque rules for EVERY slot (eyes, glow,
    /// void too) plus no transparent-surface keyword. A violation is logged and corrected on the spot.
    /// </summary>
    public int GuardOpaque(Ghost g, string why)
    {
        if (g == null || !g.Alive || g.BodyRenderer == null) return 0;
        if (probe == null) probe = new MaterialPropertyBlock();
        Renderer r = g.BodyRenderer;
        Material[] mats = r.sharedMaterials;
        SlotRole[] roles = g.SlotRoles;
        bool settled = g.PaintSettled;
        int bad = 0;
        bool repaint = false;
        opaqueGhosts++;
        for (int i = 0; i < mats.Length; i++)
        {
            Material m = mats[i];
            if (m == null) continue;
            opaqueSlots++;
            SlotRole role = roles != null && i < roles.Length ? roles[i] : SlotRole.Lit;
            r.GetPropertyBlock(probe, i);
            float a = probe.isEmpty ? 1f : probe.GetColor(BaseColorId).a;
            string fault = null;
            // Brief 39, no alpha: EVERY slot of a living monster (body, eyes, glow, void) draws in the opaque range,
            // never blends, writes depth and carries no transparent-surface keyword.
            if (m.renderQueue >= 2500) fault = "transparent queue";
            else if (Blends(m)) fault = "alpha blend";
            else if (m.HasProperty("_ZWrite") && m.GetFloat("_ZWrite") < 0.5f) fault = "no depth write";
            else if (TransparentKeyword(m) is string kw) fault = "blend keyword " + kw;
            if (fault == null && settled && a < 0.999f) fault = "alpha below 1";
            if (fault == null) continue;
            bad++;
            Debug.LogWarning($"[GOLIATH opaque] VIOLATION {g.name} slot {i} ({role}, {m.shader.name}) queue={m.renderQueue} alpha={a:F3}: " +
                             $"{fault} (at {why}); restored opaque");
            RestoreOpaque(m);
            repaint |= a < 0.999f;
        }
        if (repaint) g.ForceRepaint();
        opaqueBad += bad;
        opaqueBadTotal += bad;
        return bad;
    }

    static bool Blends(Material m) =>
        m.HasProperty("_DstBlend") && m.GetFloat("_DstBlend") != (float)UnityEngine.Rendering.BlendMode.Zero ||
        m.HasProperty("_DstBlendAlpha") && m.GetFloat("_DstBlendAlpha") != (float)UnityEngine.Rendering.BlendMode.Zero;

    static readonly string[] BlendKeywords = { "_SURFACE_TYPE_TRANSPARENT", "_ALPHAPREMULTIPLY_ON", "_ALPHAMODULATE_ON" };

    /// <summary>Brief 39: the first transparent-surface keyword the material carries, null when none.</summary>
    static string TransparentKeyword(Material m)
    {
        for (int i = 0; i < BlendKeywords.Length; i++)
            if (m.IsKeywordEnabled(BlendKeywords[i])) return BlendKeywords[i];
        return null;
    }

    /// <summary>A monster material back to opaque: no blending, depth on, the opaque range, no blend keyword.</summary>
    static void RestoreOpaque(Material m)
    {
        for (int i = 0; i < BlendKeywords.Length; i++) m.DisableKeyword(BlendKeywords[i]);
        if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);
        if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
        if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.Zero);
        if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 1f);
        if (m.renderQueue >= 2500) m.renderQueue = 2001;
    }

    /// <summary>Brief 38: every live ghost every opaqueCheckEveryS, and the invariant's clean (or not) log.</summary>
    void OpaqueTick()
    {
        float now = Time.unscaledTime;
        if (now >= nextOpaqueCheck)
        {
            nextOpaqueCheck = now + opaqueCheckEveryS;
            for (int i = 0; i < live.Count; i++) GuardOpaque(live[i], "periodic check");
        }
        if (now < nextOpaqueSummary) return;
        nextOpaqueSummary = now + opaqueSummaryEveryS;
        if (opaqueGhosts > 0)
            Debug.Log($"[GOLIATH opaque] invariant t={now:F1}: {opaqueGhosts} ghost checks, {opaqueSlots} slots over the last {opaqueSummaryEveryS:F0} s: " +
                      $"{(opaqueBad == 0 ? "clean" : opaqueBad + " VIOLATIONS (corrected)")}, {opaqueBadTotal} since launch");
        opaqueGhosts = opaqueSlots = opaqueBad = 0;
    }

    /// <summary>Brief 38: one ghost's full paint state per slot (queue, blend, depth, the block's alpha, the
    /// shader keywords = the variant drawn), at grab, every hold log, and release.</summary>
    public void DumpPaint(Ghost g, string phase)
    {
        if (g == null || g.BodyRenderer == null) return;
        if (probe == null) probe = new MaterialPropertyBlock();
        Renderer r = g.BodyRenderer;
        Material[] mats = r.sharedMaterials;
        SlotRole[] roles = g.SlotRoles;
        var sb = new System.Text.StringBuilder(256);
        sb.Append("[GOLIATH opaque] ").Append(phase).Append(' ').Append(g.name).Append(": enabled ").Append(r.enabled)
          .Append(", settled ").Append(g.PaintSettled);
        for (int i = 0; i < mats.Length; i++)
        {
            Material m = mats[i];
            if (m == null) { sb.Append("; s").Append(i).Append(" null"); continue; }
            r.GetPropertyBlock(probe, i);
            float a = probe.isEmpty ? -1f : probe.GetColor(BaseColorId).a;
            string F(string p) => m.HasProperty(p) ? m.GetFloat(p).ToString("F0") : "-";
            sb.Append("; s").Append(i).Append(' ').Append(roles != null && i < roles.Length ? roles[i].ToString() : "?")
              .Append(' ').Append(m.shader.name).Append(" queue=").Append(m.renderQueue)
              .Append(" surface=").Append(F("_Surface")).Append(" blend=").Append(F("_SrcBlend")).Append('/').Append(F("_DstBlend"))
              .Append(" a-blend=").Append(F("_SrcBlendAlpha")).Append('/').Append(F("_DstBlendAlpha"))
              .Append(" zw=").Append(F("_ZWrite")).Append(" alpha=").Append(a.ToString("F3"))
              .Append(" kw=[").Append(string.Join(",", m.shaderKeywords)).Append(']');
        }
        Debug.Log(sb.ToString());
    }

    /// <summary>Brief 26: a ghost arrived at the player. True when that was an attack (a life lost):
    /// the ghost hops back. False (not playing, frozen): it stands there and watches.</summary>
    /// <summary>Brief 40: where the floor ghosts stand relative to the arm-reach envelope (logged at each wave
    /// start and 10 s into it): the horizontal distance from the head of every ghost walking the floor.</summary>
    // --- brief 42: the floor is lava: the audit -----------------------------------------------------------

    int transits, loiterers;
    float transitSum, transitMax;
    float censusAt = 10f;
    readonly Dictionary<string, int> strata = new Dictionary<string, int>();
    readonly Dictionary<string, int> strataEver = new Dictionary<string, int>();

    /// <summary>Brief 42: a floor stint ended (it left the floor for a wall, the player, the hand, a top, the air).</summary>
    public void FloorTransit(Ghost g, float s, string why, string to)
    {
        transits++;
        transitSum += s;
        transitMax = Mathf.Max(transitMax, s);
        Debug.Log($"[GOLIATH floor] t={Time.unscaledTime:F2}: {g.name} crossed the floor in {s:F2} s ({why}) -> {to}");
    }

    /// <summary>Brief 42: on the floor over 2 s: it should be almost impossible.</summary>
    public void FloorLoiter(Ghost g, string why)
    {
        loiterers++;
        Debug.Log($"[GOLIATH floor] t={Time.unscaledTime:F2}: LOITER {g.name} has stood on the floor {g.FloorSeconds:F1} s ({why}) " +
                  $"at {g.transform.localPosition.ToString("F2")}, {Flat(g.transform.localPosition - HeadLocal):F2} m from the player");
    }

    /// <summary>Brief 42: every censusEveryS, where the live ghosts are (a line), and the floor's record so far.</summary>
    /// <summary>Brief 42, the soak's verdict: the census now, labelled.</summary>
    public void CensusNow(string label)
    {
        Debug.Log($"[GOLIATH strata] {label}:");
        Census();
    }

    void Census()
    {
        strata.Clear();
        int n = 0;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (g == null || !g.Alive) continue;
            n++;
            string k = g.Stratum;
            strata.TryGetValue(k, out int c);
            strata[k] = c + 1;
            strataEver.TryGetValue(k, out int e);
            strataEver[k] = e + 1;
        }
        var sb = new System.Text.StringBuilder();
        sb.Append($"[GOLIATH strata] t={Time.unscaledTime:F1}: {n} live:");
        foreach (var kv in strata) sb.Append($" {kv.Key} {kv.Value}");
        strata.TryGetValue("FLOOR", out int onFloor);
        sb.Append($" | room {(room != null ? room.Source : "none")}; floor now {onFloor}, transits {transits} (mean {(transits > 0 ? transitSum / transits : 0f):F2} s, " +
                  $"max {transitMax:F2} s), loiterers over 2 s {loiterers}; seen so far:");
        foreach (var kv in strataEver) sb.Append($" {kv.Key} {kv.Value}");
        Debug.Log(sb.ToString());
    }

    public void LogStandoff(string when)
    {
        int n = 0, standing = 0, outside = 0, outsideStanding = 0, elevated = 0;
        float min = float.PositiveInfinity, max = 0f, sum = 0f;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.FloorBound) continue;
            if (!g.OnTheFloor || g.Archer) { elevated++; continue; }
            float d = Flat(g.transform.localPosition - HeadLocal);
            n++;
            sum += d;
            min = Mathf.Min(min, d);
            max = Mathf.Max(max, d);
            bool st = g.Standing;
            if (st) standing++;
            if (d > armReachM) { outside++; if (st) outsideStanding++; }
        }
        Debug.Log(n == 0 ? $"[GOLIATH reach] {when}: no ghost on the floor ({elevated} elevated/archers, exempt)"
            : $"[GOLIATH reach] {when}: {n} floor ghosts {min:F2}-{max:F2} m from the head (mean {sum / n:F2}), envelope {armReachM:F2} m: " +
              $"{standing} standing (stand-off), {outside} outside the envelope ({outsideStanding} of them standing still: must be 0), " +
              $"{elevated} elevated/archers exempt");
    }

    public bool Reached(Ghost g)
    {
        bool hit = game != null && game.GhostReached(g);
        if (hit && Director != null) Director.Return(g, "hit: the attack landed"); // brief 44: then the 1 s cooldown
        return hit;
    }

    /// <summary>
    /// Brief 29: squashed while smug. It puffs up to 1.2x for a beat (the tell), then splits into two smaller
    /// (60%), faster (1.5x), non-smug copies that cannot split again. The pair replaces it in the wave's count.
    /// </summary>
    public void SplitSmug(Ghost g)
    {
        if (g == null || !g.Alive || !g.Smug) return;
        StartCoroutine(Split(g));
    }

    System.Collections.IEnumerator Split(Ghost g)
    {
        g.Puff();
        Debug.Log($"[GOLIATH smug] t={Time.unscaledTime:F2}: {g.name} squashed while SMUG: puffs up 1.2x...");
        if (Voices != null) Voices.Play(Sfx.Boing, g.Centre, 1f, 0.7f);
        yield return new WaitForSeconds(0.3f);
        if (g == null || !g.Alive) yield break;
        Vector3 at = g.transform.localPosition;
        Bestiary.Record rec = g.Record;
        Vector3 side = Vector3.Cross(Vector3.up, HeadLocal - at);
        side.y = 0f;
        side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.right;
        float h = g.HeightM;
        float speedK = 1.5f * (waves != null ? waves.SpeedFor(Mathf.Max(waves.Wave, 1)) : 1f);
        int made = 0;
        splitting = g;
        for (int k = -1; k <= 1; k += 2)
        {
            Vector3 p = at + side * (k * h * 0.55f);
            if (!Spawn(p, speedK, rec, false, () => UnityEngine.Random.value, Vector3.up, false, false, "split")) continue;
            Ghost c = LastSpawned;
            c.SplitChild = true;
            c.Extra = g.Extra;
            c.ScaleTo(0.6f, true);
            made++;
        }
        splitting = null;
        if (Voices != null) Voices.Play(Sfx.Pop, g.Centre, 0.9f, 1.3f);
        if (waves != null && !g.Extra) waves.Adopt(made - 1); // two replace one in the count
        Debug.Log($"[GOLIATH smug] t={Time.unscaledTime:F2}: {g.name} SPLITS into {made} smaller, faster, non-smug copies (they cannot split again)");
        Release(g);
    }

    public void Release(Ghost g)
    {
        live.Remove(g);
        Destroy(g.gameObject);
    }

    /// <summary>Brief 26, the restart's fresh board: every live ghost but keep sinks under the floor,
    /// rippling outward from the player (nearest first, up to 0.5 s later); no score, no mass pop.</summary>
    public void Dismiss(Ghost keep)
    {
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (g == keep || !g.Alive) continue;
            float d = Flat(g.transform.position - HeadWorld);
            g.Sink(Mathf.Clamp01(d / 3f) * 0.5f);
        }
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
