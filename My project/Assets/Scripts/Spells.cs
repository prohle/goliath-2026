using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 48 (section 3, from brief 37): the two-hand spells.
/// - RIGHT palm up, open, fingers spread, STILL for armHoldS (0.5 s): the TORNADO arms above the palm and grows
///   with hold time (cap tornadoMaxChargeS, 8 s: a curl of wind to a narrow funnel). Hold steady to charge.
///   Release = push the open palm away from the body (palm speed outward >= pushMps), or close the hand while
///   flinging (peak speed >= throwMps). Cancel (safe, nothing happens) = tilt the palm away (palm-up dot under
///   cancelTiltDot for 0.25 s), close the hand slowly, grab a ghost, or lose tracking for 0.3 s. Launched, it runs
///   along the floor in the push direction at tornadoSpeedMps, vacuums every ghost within its funnel radius (they
///   orbit up the axis for 0.55 s, then one burst pop per cluster kills them) and dissipates at a wall or after
///   tornadoLifeS (5 s).
/// - LEFT palm up, open, spread, still 0.5 s: the GALAXY arms (a turning star-speckled spiral disc over the palm).
///   Release (brief 55: the same rule as the tornado, the galaxy is its mirror) = the open-palm push outward, the
///   closing fling, a hard swing (>= swingMps) anywhere but the rear wind-up arc, or tracking lost mid-swing: the galaxy
///   flies the hand's own throw vector (a little gravity),
///   and on impact with the room (RoomScene.Mask colliders or the floor), or any ghost, blooms into a sphere of
///   destruction (bloomRadiusM, a wave of violet galactic light): every ghost it reaches dies. Cooldown 8 s.
///   Cancel = tilt, close slowly, grab, tracking lost.
/// - Neither arms while that hand holds a ghost (GhostGrab.Holding) or is on the gear's panel (GhostGear.Hot).
/// - Kills go through GameManager.InstantKills (a smug ghost is cracked first, so it dies too; a witch's kill drops
///   her broom through HalloweenFx.Died). Extra ghosts in one cast add 2 style points each.
/// The spell logic reads a SpellPose struct that both the OVRSkeleton bones and the soak's synthetic hand fill.
/// Logged as "[GOLIATH tornado]", "[GOLIATH galaxy]", "[GOLIATH spells]".
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(GameManager))]
public class Spells : MonoBehaviour
{
    [Header("Gesture")]
    [SerializeField] float armHoldS = 0.5f;
    [Tooltip("Palm normal . up must be at least this (0.8 = within 37 degrees of facing the ceiling).")]
    [SerializeField] float palmUpDot = 0.8f;
    [Tooltip("Mean fingertip-to-wrist distance at least this: the hand is open (a fist is under 11 cm, open ~17).")]
    [SerializeField] float openM = 0.13f;
    [Tooltip("Index tip to little tip at least this: fingers spread.")]
    [SerializeField] float acrossM = 0.05f;
    [SerializeField] float closedM = 0.11f;
    [SerializeField] float stillMps = 0.3f;
    [SerializeField] float cancelTiltDot = 0.3f;
    [SerializeField] float pushMps = 1.3f;
    [SerializeField] float throwMps = 1.5f;
    [Tooltip("Brief 55: a charged spell also releases on any swing this fast, open or closed, in any direction.")]
    [SerializeField] float swingMps = 2.2f;

    [Header("Tornado")]
    [SerializeField] float tornadoMaxChargeS = 8f;
    [SerializeField] float tornadoSpeedMps = 2.2f;
    [SerializeField] float tornadoLifeS = 5f;
    [SerializeField] float tornadoCooldownS = 1.5f;
    [SerializeField] float popDelayS = 0.55f;

    [Header("Galaxy")]
    [SerializeField] float galaxyCooldownS = 8f;
    [SerializeField] float galaxyFallAcceleration = 0.8f;
    [SerializeField] float galaxyFlightLifetimeS = 8f;
    [Tooltip("The bloom's radius, metres. The brief says a 50 cm sphere: read here as a 50 cm radius (generous); set 0.25 for a 50 cm diameter.")]
    [SerializeField] float bloomRadiusM = 0.5f;
    [SerializeField] float bloomGrowS = 0.6f;
    [SerializeField] float galaxyBloomLifetimeS = 3f;

    // ---- hand pose -------------------------------------------------------------------------------------------
    /// <summary>What the spell logic reads: filled from the tracked bones or by the soak's synthetic hand.</summary>
    struct SpellPose
    {
        public bool Valid;
        public Vector3 Palm;    // palm centre, world
        public Vector3 Normal;  // the direction the palm faces
        public Vector3 Fingers; // wrist toward the middle fingertip, unit
        public float Spread;    // mean fingertip-to-wrist distance
        public float Across;    // index tip to little tip
    }

    enum St : byte { Idle, Charging }

    const int Ring = 32;

    class SpellHand
    {
        public OVRHand Hand;
        public OVRSkeleton Skeleton;
        public Transform Wrist, Knuckle;
        public Transform[] Tips = new Transform[4]; // index, middle, ring, little
        public bool Left, Synthetic;
        public SpellPose Pose, Fake;
        public St State;
        public float ArmT, ChargeT, TiltT, ClosedT, LostT, NextLog;
        public readonly Vector3[] P = new Vector3[Ring];
        public readonly float[] T = new float[Ring];
        public readonly Vector3[] V = new Vector3[Ring];
        public readonly float[] VT = new float[Ring];
        public int Head, Count;
        public float ThrowPendingAt = -1f;
        public Vector3 ThrowVelocity;
        public float PalmUpSmooth;
        public Vector3 Axis = Vector3.up;
    }

    class Caught
    {
        public Ghost G;
        public float T0, Ang, R0, Y0, Pop;
    }

    // ---- particle cloud: one generated mesh of camera-facing quads, one draw call ------------------------------
    class Cloud
    {
        public MeshRenderer Renderer;
        Mesh mesh;
        Vector3[] v;
        Color[] c;
        int cap, n, prevN;

        public Cloud(string name, int capacity, Material mat, Transform parent)
        {
            cap = capacity;
            v = new Vector3[cap * 4];
            c = new Color[cap * 4];
            var uv = new Vector2[cap * 4];
            var tris = new int[cap * 6];
            for (int i = 0; i < cap; i++)
            {
                uv[i * 4] = new Vector2(0f, 0f);
                uv[i * 4 + 1] = new Vector2(1f, 0f);
                uv[i * 4 + 2] = new Vector2(1f, 1f);
                uv[i * 4 + 3] = new Vector2(0f, 1f);
                tris[i * 6] = i * 4; tris[i * 6 + 1] = i * 4 + 2; tris[i * 6 + 2] = i * 4 + 1;
                tris[i * 6 + 3] = i * 4; tris[i * 6 + 4] = i * 4 + 3; tris[i * 6 + 5] = i * 4 + 2;
            }
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            mesh.vertices = v;
            mesh.colors = c;
            mesh.uv = uv;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            Renderer = go.AddComponent<MeshRenderer>();
            Renderer.sharedMaterial = mat;
            Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Renderer.receiveShadows = false;
            Renderer.enabled = false;
        }

        public void Begin() { n = 0; }
        public int Count => n;
        public bool Full => n >= cap;

        public void Add(Vector3 p, float size, Color col, Vector3 right, Vector3 up)
        {
            if (n >= cap) return;
            int i = n * 4;
            Vector3 r = right * (size * 0.5f), u = up * (size * 0.5f);
            v[i] = p - r - u;
            v[i + 1] = p + r - u;
            v[i + 2] = p + r + u;
            v[i + 3] = p - r + u;
            c[i] = c[i + 1] = c[i + 2] = c[i + 3] = col;
            n++;
        }

        public void End()
        {
            if (n == 0 && prevN == 0) { Renderer.enabled = false; return; }
            for (int k = n; k < prevN; k++)
            {
                int i = k * 4;
                v[i] = v[i + 1] = v[i + 2] = v[i + 3] = Vector3.zero;
            }
            prevN = n;
            mesh.vertices = v;
            mesh.colors = c;
            Renderer.enabled = true;
        }
    }

    // ---- state -----------------------------------------------------------------------------------------------
    readonly List<SpellHand> hands = new List<SpellHand>();
    readonly List<Caught> caught = new List<Caught>();
    readonly List<Ghost> batch = new List<Ghost>();
    GhostFactory factory;
    GameManager game;
    GhostGrab grab;
    GhostGear gear;
    Cloud tornadoCloud, galaxyCloud;
    Motes sparks;
    float nextDiscovery;
    float[] hA, hB, hC;
    const int HashN = 640;

    // tornado flight
    bool tFly;
    Vector3 tPos, tDir;
    float tAge, tK, tHeld, tWhooshAt, tLastLog, tPendingPop = -1f;
    int tKills, tCaughtTotal;
    float tornadoReadyAt;

    // galaxy flight and bloom
    bool gFly, bloomOn;
    Vector3 gPos, gVel, gNormal, bloomAt;
    float gAge, bloomT, galaxyReadyAt;
    int gKills;

    Material materialA, materialB;

    /// <summary>Brief 56, the coaching: a palm is held up (arming for 0.2 s, or a spell charging on it).</summary>
    public bool PalmUpHeld
    {
        get
        {
            for (int i = 0; i < hands.Count; i++)
                if (hands[i].State == St.Charging || hands[i].ArmT >= 0.2f) return true;
            return false;
        }
    }
    readonly Dictionary<Ghost, int> tornadoDamage = new Dictionary<Ghost, int>();
    readonly HashSet<Ghost> tornadoAffected = new HashSet<Ghost>();
    readonly HashSet<Ghost> galaxyAffected = new HashSet<Ghost>();
    readonly List<Ghost> damageTargets = new List<Ghost>();

    public bool TornadoFlying => tFly;
    public bool GalaxyBusy => gFly || bloomOn;
    /// <summary>Kills by the last tornado cast / the last galaxy cast (the soak reads these).</summary>
    public int LastTornadoKills => tKills;
    public int LastGalaxyKills => gKills;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
        grab = GetComponent<GhostGrab>();
        gear = GetComponent<GhostGear>();
        hA = new float[HashN];
        hB = new float[HashN];
        hC = new float[HashN];
        var rng = new System.Random(4821);
        for (int i = 0; i < HashN; i++)
        {
            hA[i] = (float)rng.NextDouble();
            hB[i] = (float)rng.NextDouble();
            hC[i] = (float)rng.NextDouble();
        }
        Debug.Log($"[GOLIATH spells] gates: arm = palm up (normal.up >= {palmUpDot:F2}), open (tips >= {openM * 100f:F0} cm), spread ({acrossM * 100f:F0} cm), " +
                  $"still (< {stillMps:F2} m/s) for {armHoldS:F1} s, not holding a ghost, not on the gear; release (both hands, brief 55) = open-palm push >= {pushMps:F1} m/s outward, closing fling >= {throwMps:F1} m/s, " +
                  $"hard swing >= {swingMps:F1} m/s, or tracking lost mid-swing; bloom radius {bloomRadiusM * 100f:F0} cm, cooldown {galaxyCooldownS:F0} s");
    }

    void Ensure()
    {
        if (tornadoCloud != null || factory.UnlitMaterial == null) return;
        Transform eye = factory.HeadTransform != null ? factory.HeadTransform : Camera.main != null ? Camera.main.transform : null;
        materialA = Arcane.Make(factory.UnlitMaterial, Color.white, Arcane.Dot, false, 8);
        materialB = Arcane.Make(factory.UnlitMaterial, Color.white, Arcane.Dot, false, 9);
        tornadoCloud = new Cloud("Tornado Cloud", 560, materialA, transform);
        galaxyCloud = new Cloud("Galaxy Cloud", 620, materialB, transform);
        sparks = Motes.Create("Spell Sparks", 256, Arcane.Make(factory.UnlitMaterial, Color.white, Arcane.Dot, false, 7), eye);
    }

    // ---- hand discovery and pose ------------------------------------------------------------------------------
    void Discover()
    {
        foreach (OVRSkeleton skel in FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None))
        {
            SpellHand h = hands.Find(x => x.Skeleton == skel);
            if (h == null)
            {
                OVRHand hand = skel.GetComponent<OVRHand>();
                if (hand == null) continue;
                h = new SpellHand
                {
                    Hand = hand,
                    Skeleton = skel,
                    Left = skel.GetSkeletonType().ToString().IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0
                };
                hands.Add(h);
            }
            if (h.Wrist == null) h.Wrist = HandBones.Wrist(skel);
            if (h.Knuckle == null) h.Knuckle = HandBones.MiddleBase(skel);
            if (h.Tips[0] == null) h.Tips[0] = HandBones.IndexTip(skel);
            if (h.Tips[1] == null) h.Tips[1] = HandBones.MiddleTip(skel);
            if (h.Tips[2] == null) h.Tips[2] = HandBones.RingTip(skel);
            if (h.Tips[3] == null) h.Tips[3] = HandBones.LittleTip(skel);
        }
    }

    static bool Fill(SpellHand h, out SpellPose p)
    {
        p = default;
        if (h.Synthetic)
        {
            p = h.Fake;
            return p.Valid;
        }
        if (GoliathSettings.SoakIsolate) return false; // brief 48: the soak's hands run alone
        if (h.Hand == null || !h.Hand.IsTracked || h.Wrist == null || h.Knuckle == null) return false;
        for (int i = 0; i < 4; i++) if (h.Tips[i] == null) return false;
        Vector3 w = h.Wrist.position;
        Vector3 f = h.Tips[1].position - w;
        Vector3 across = h.Tips[0].position - h.Tips[3].position;
        if (f.sqrMagnitude < 1e-6f || across.sqrMagnitude < 1e-8f) return false;
        float sum = 0f;
        for (int i = 0; i < 4; i++) sum += Vector3.Distance(h.Tips[i].position, w);
        p.Valid = true;
        p.Palm = Vector3.Lerp(w, h.Knuckle.position, 0.5f);
        p.Fingers = f.normalized;
        p.Across = across.magnitude;
        p.Spread = sum * 0.25f;
        // the palm faces cross(fingers, index-to-little) on a right hand, mirrored on a left
        p.Normal = (h.Left ? Vector3.Cross(across, f) : Vector3.Cross(f, across)).normalized;
        return true;
    }

    static int Idx(SpellHand h, int k) => (h.Head - k + Ring * 2) % Ring;

    static void Push(SpellHand h, Vector3 p, float t)
    {
        h.Head = (h.Head + 1) % Ring;
        h.P[h.Head] = p;
        h.T[h.Head] = t;
        if (h.Count < Ring) h.Count++;
        Vector3 v = VelOver(h, 0.06f);
        h.V[h.Head] = v;
        h.VT[h.Head] = t;
    }

    static Vector3 VelOver(SpellHand h, float window)
    {
        if (h.Count < 2) return Vector3.zero;
        float tn = h.T[h.Head];
        int use = Idx(h, h.Count - 1);
        for (int k = 1; k < h.Count; k++)
        {
            int i = Idx(h, k);
            if (tn - h.T[i] >= window) { use = i; break; }
        }
        float dt = tn - h.T[use];
        return dt < 0.02f ? Vector3.zero : (h.P[h.Head] - h.P[use]) / dt;
    }

    static Vector3 Peak(SpellHand h, float window)
    {
        Vector3 best = Vector3.zero;
        float bestSq = 0f;
        float tn = h.VT[h.Head];
        for (int k = 0; k < h.Count; k++)
        {
            int i = Idx(h, k);
            if (tn - h.VT[i] > window) break;
            float sq = h.V[i].sqrMagnitude;
            if (sq > bestSq) { bestSq = sq; best = h.V[i]; }
        }
        return best;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    static void Basis(Vector3 axis, out Vector3 ex, out Vector3 ez)
    {
        ex = Vector3.Cross(axis, Mathf.Abs(axis.z) < 0.9f ? Vector3.forward : Vector3.right).normalized;
        ez = Vector3.Cross(axis, ex);
    }

    static string Tag(SpellHand h) => h.Left ? "galaxy" : "tornado";

    Vector3 Outward(Vector3 palm, Vector3 eye)
    {
        Vector3 o = Flat(palm - eye);
        return o.sqrMagnitude > 1e-4f ? o.normalized : Flat(factory.HeadForwardWorld).normalized;
    }

    /// <summary>Brief 55: the one release path both spells share. The tornado runs along the floor, the galaxy flies the
    /// throw's own 3D vector. Logged with the rule that fired and the hand's peak velocity.</summary>
    void Release(SpellHand h, Vector3 peak, Vector3 outward, string rule, float now)
    {
        Releases++;
        LastRule = rule;
        Debug.Log($"[GOLIATH {Tag(h)}] t={now:F2}: RELEASE by {rule}: hand peak {peak.magnitude:F2} m/s along {peak.normalized.ToString("F2")}" +
                  $"{(h.Synthetic ? " [soak hand]" : "")}");
        if (h.Left) ThrowGalaxy(h, peak, now);
        else LaunchTornado(h, peak, outward, now);
    }

    /// <summary>Brief 55: spell releases since boot (the soak counts them).</summary>
    public int Releases { get; private set; }
    /// <summary>Brief 55: the rule that fired the last release.</summary>
    public string LastRule { get; private set; } = "";
    /// <summary>Brief 55: the galaxy's launch direction of the last throw.</summary>
    public Vector3 LastGalaxyDir { get; private set; }

    // ---- the frame --------------------------------------------------------------------------------------------
    void Update()
    {
        Ensure();
        if (tornadoCloud == null) return;
        float now = Time.unscaledTime;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (now >= nextDiscovery)
        {
            Discover();
            nextDiscovery = now + 1f;
        }
        tornadoCloud.Begin();
        galaxyCloud.Begin();
        if (GameManager.Paused || StoryMode.Opening) return; // No combat gestures during setup or the opening.
        Transform cam = factory.HeadTransform != null ? factory.HeadTransform : Camera.main != null ? Camera.main.transform : null;
        Vector3 right = cam != null ? cam.right : Vector3.right;
        Vector3 up = cam != null ? cam.up : Vector3.up;
        for (int i = 0; i < hands.Count; i++) Track(hands[i], now, dt, right, up);
        if (tFly) FlyTornado(now, dt, right, up);
        UpdatePops(now);
        if (gFly) FlyGalaxy(now, dt, right, up);
        if (bloomOn) Bloom(now, dt, right, up);
    }

    void LateUpdate()
    {
        if (tornadoCloud == null) return;
        if (caught.Count > 0) PullCaught(Time.unscaledTime, Mathf.Min(Time.deltaTime, 0.05f));
        tornadoCloud.End();
        galaxyCloud.End();
    }

    void Track(SpellHand h, float now, float dt, Vector3 camRight, Vector3 camUp)
    {
        if (!Fill(h, out SpellPose p))
        {
            // brief 55: hand tracking drops out at the fastest part of a real throw. A charged spell whose hand was
            // swinging hard when it vanished is thrown along that swing (it used to sit on the lost palm and cancel).
            if (h.State == St.Charging && h.LostT <= 0f && h.Count >= 2 && now - h.VT[h.Head] < 0.1f)
            {
                Vector3 lostPk = Peak(h, 0.2f);
                if (lostPk.magnitude >= throwMps)
                {
                    Release(h, lostPk, Outward(h.Pose.Palm, factory.HeadWorld), "tracking lost mid-throw", now);
                    return;
                }
            }
            h.LostT += dt;
            h.ArmT = 0f;
            if (h.State == St.Charging && h.LostT > 0.3f) Cancel(h, "tracking lost", now);
            return;
        }
        h.LostT = 0f;
        h.Pose = p;
        Push(h, p.Palm, now);
        Vector3 vel = VelOver(h, 0.12f);
        Vector3 eye = factory.HeadWorld;
        bool holding = h.Hand != null && grab != null && grab.Holding(h.Hand);
        bool gearHot = !h.Synthetic && gear != null && gear.Hot(p.Palm, eye);
        bool open = p.Spread >= openM && p.Across >= acrossM;
        bool up = p.Normal.y >= palmUpDot;
        bool ready = h.Left ? now >= galaxyReadyAt && !gFly && !bloomOn : now >= tornadoReadyAt && !tFly;

        if (h.State == St.Idle)
        {
            if (ready && open && up && vel.magnitude < stillMps && !holding && !gearHot)
            {
                h.ArmT += dt;
                if (h.ArmT >= armHoldS) Arm(h, now);
                else DrawArming(h, p, h.ArmT / armHoldS, now, camRight, camUp);
            }
            else h.ArmT = Mathf.Max(0f, h.ArmT - dt * 2f);
            return;
        }

        // Charging
        h.ChargeT += dt;
        h.PalmUpSmooth = Mathf.Lerp(h.PalmUpSmooth, p.Normal.y, 1f - Mathf.Exp(-12f * dt));
        h.Axis = Vector3.Slerp(h.Axis, h.Left ? p.Normal : (p.Normal + Vector3.up).normalized, 1f - Mathf.Exp(-10f * dt));
        if (now >= h.NextLog)
        {
            Debug.Log($"[GOLIATH {Tag(h)}] t={now:F2}: charge {Mathf.Floor(h.ChargeT):F0} s" +
                      (h.Left ? "" : $" (k {Mathf.Clamp01(h.ChargeT / tornadoMaxChargeS):F2}, funnel {HeldHeight(h) * 100f:F0} cm)"));
            h.NextLog = now + 1f;
        }
        if (holding)
        {
            Cancel(h, "the hand grabbed a ghost", now);
            return;
        }
        Vector3 pk = h.Left ? VelOver(h, 0.10f) : Peak(h, 0.2f);
        float ps = pk.magnitude;
        bool closed = p.Spread < closedM;
        // brief 55: ONE release rule for both hands (the galaxy is the tornado's mirror, not its own case). The left
        // galaxy used to need a closing fling only, so the founder's open-handed throw tilted the palm and cancelled.
        // Released by: the open-palm push outward, the closing fling, or a hard swing in any direction (aim = throw).
        Vector3 outward = Outward(p.Palm, eye);
        string rule = open && Vector3.Dot(pk, outward) >= (h.Left ? 0.45f : pushMps) ? "open-palm push"
                    : closed && ps >= (h.Left ? 0.65f : throwMps) ? "closing fling"
                    : ps >= (h.Left ? 0.9f : swingMps) && Vector3.Dot(pk / ps, Flat(factory.HeadForwardWorld).normalized) > -0.5f ? "hard swing" : null; // the rear 120 deg is the wind-up
        if (h.Left && (rule != null || h.ThrowPendingAt >= 0f))
        {
            if (h.ThrowPendingAt < 0f) h.ThrowPendingAt = now;
            if (pk.sqrMagnitude > h.ThrowVelocity.sqrMagnitude) h.ThrowVelocity = pk;
            // Capture the throw's acceleration, not just the speed at the first threshold crossing.
            if (now - h.ThrowPendingAt < 0.12f && !closed) {
                DrawGalaxyHeld(h, p, now, camRight, camUp);
                return;
            }
            Vector3 aim = pk.sqrMagnitude > 0.04f ? pk.normalized : h.ThrowVelocity.normalized;
            Release(h, aim * h.ThrowVelocity.magnitude, outward, "measured toss", now);
            h.ThrowPendingAt = -1f;
            return;
        }
        if (rule != null)
        {
            Release(h, pk, outward, rule, now);
            return;
        }
        h.ClosedT = closed ? h.ClosedT + dt : 0f;
        if (h.ClosedT > 0.15f) { Cancel(h, "closed the hand slowly", now); return; }
        h.TiltT = p.Normal.y < cancelTiltDot ? h.TiltT + dt : 0f;
        if (h.TiltT > 0.25f) { Cancel(h, "tilted the palm", now); return; }

        if (h.Left) DrawGalaxyHeld(h, p, now, camRight, camUp);
        else DrawTornadoHeld(h, p, now, camRight, camUp);
    }

    void Arm(SpellHand h, float now)
    {
        h.State = St.Charging;
        h.ArmT = 0f;
        h.ChargeT = 0f;
        h.ThrowPendingAt = -1f;
        h.ThrowVelocity = Vector3.zero;
        h.TiltT = 0f;
        h.ClosedT = 0f;
        h.NextLog = now + 1f;
        h.Axis = h.Left ? h.Pose.Normal : (h.Pose.Normal + Vector3.up).normalized;
        h.PalmUpSmooth = h.Pose.Normal.y;
        Debug.Log($"[GOLIATH {Tag(h)}] t={now:F2}: ARMED at {h.Pose.Palm.ToString("F2")} (palm up {h.Pose.Normal.y:F2}, tips {h.Pose.Spread * 100f:F0} cm, spread {h.Pose.Across * 100f:F0} cm){(h.Synthetic ? " [soak hand]" : "")}");
        if (factory.Voices != null) factory.Voices.Play(Sfx.Chime, h.Pose.Palm, 0.8f, h.Left ? 0.8f : 1.1f);
    }

    void Cancel(SpellHand h, string why, float now)
    {
        Debug.Log($"[GOLIATH {Tag(h)}] t={now:F2}: CANCEL ({why}) after {h.ChargeT:F1} s, nothing launched");
        h.State = St.Idle;
        h.ArmT = 0f;
        Puff(h.Pose.Palm + h.Pose.Normal * 0.08f, new Color(1f, 0.9f, 0.6f, 1f), 12);
        if (h.Left) galaxyReadyAt = now + 0.6f;
        else tornadoReadyAt = now + 0.6f;
    }

    void Puff(Vector3 at, Color col, int n)
    {
        if (sparks == null) return;
        for (int i = 0; i < n; i++) sparks.Emit(at, Random.onUnitSphere * 0.35f, col, 0.012f, 0.5f, 0.2f, 1.5f);
    }

    // ---- shared drawing helpers -------------------------------------------------------------------------------
    void DrawArming(SpellHand h, SpellPose p, float k, float now, Vector3 right, Vector3 up)
    {
        Cloud cl = h.Left ? galaxyCloud : tornadoCloud;
        Basis(p.Normal, out Vector3 ex, out Vector3 ez);
        Vector3 c = p.Palm + p.Normal * 0.05f;
        float r = Mathf.Lerp(0.16f, 0.05f, k);
        Color col = h.Left ? new Color(0.75f, 0.55f, 1f, 1f) : Arcane.Gold;
        col.a = 0.35f + 0.6f * k;
        for (int i = 0; i < 18; i++)
        {
            float a = i / 18f * Mathf.PI * 2f + now * 2.5f;
            cl.Add(c + (ex * Mathf.Cos(a) + ez * Mathf.Sin(a)) * r, 0.014f, col, right, up);
        }
    }

    /// <summary>The trap circle's arcane ring (pale gold dots) round a centre, in the plane normal to axis.</summary>
    void DrawRing(Cloud cl, Vector3 centre, Vector3 axis, float radius, float now, float alpha, float spin, Vector3 right, Vector3 up)
    {
        Basis(axis, out Vector3 ex, out Vector3 ez);
        Color gold = Arcane.PaleGold;
        gold.a = alpha;
        for (int i = 0; i < 28; i++)
        {
            float a = i / 28f * Mathf.PI * 2f + now * spin;
            cl.Add(centre + (ex * Mathf.Cos(a) + ez * Mathf.Sin(a)) * radius, i % 4 == 0 ? 0.016f : 0.008f, gold, right, up);
        }
    }

    // ---- tornado ----------------------------------------------------------------------------------------------
    float HeldHeight(SpellHand h) => Mathf.Lerp(0.12f, 0.45f, Mathf.Clamp01(h.ChargeT / tornadoMaxChargeS));

    // brief 76 (the founder, 2 Dec: "the size of the tornado thrown is the same size grown on the player's hand"):
    // the thrown funnel must DWARF the palm-grown one — a thrown spell grows into a room-scale vortex (was
    // 0.9-2.3 m tall, 25-60 cm top, 0.8-1.7 m suck: barely taller than the hand-held 45 cm).
    static float FlightHeight(float k) => Mathf.Lerp(1.2f, 2.6f, k);
    static float FlightTopRadius(float k) => Mathf.Lerp(0.35f, 0.9f, k);

    void DrawTornadoHeld(SpellHand h, SpellPose p, float now, Vector3 right, Vector3 up)
    {
        float k = Mathf.Clamp01(h.ChargeT / tornadoMaxChargeS);
        float grow = Mathf.Clamp01(h.ChargeT / 0.4f);
        float H = HeldHeight(h) * grow;
        float rTop = Mathf.Lerp(0.04f, 0.13f, k) * grow;
        Vector3 baseP = p.Palm + p.Normal * 0.03f;
        DrawFunnel(tornadoCloud, baseP, h.Axis, H, rTop, 0.008f, now, 1f, 150 + (int)(150f * k), Mathf.Lerp(0.35f, 0.6f, k), right, up);
        DrawRing(tornadoCloud, baseP + p.Normal * 0.01f, p.Normal, 0.1f + 0.05f * k, now, 0.7f, 1.2f, right, up);
    }

    /// <summary>A helix funnel from analytic particle positions: no per-particle state, no allocation.</summary>
    void DrawFunnel(Cloud cl, Vector3 baseP, Vector3 axis, float H, float rTop, float rBot, float now, float alpha, int n, float sizeK, Vector3 right, Vector3 up)
    {
        Basis(axis, out Vector3 ex, out Vector3 ez);
        n = Mathf.Min(n, HashN);
        for (int i = 0; i < n; i++)
        {
            float ph = i * 0.61803f;
            float hh = Frac(ph + now * (0.22f + 0.2f * hB[i]));
            float r = (rBot + (rTop - rBot) * Mathf.Pow(hh, 1.5f)) * (0.7f + 0.6f * hC[i]);
            float ang = i * 2.39996f + now * (9f - 6f * hh) * (0.8f + 0.4f * hB[i]);
            float sway = 0.1f * H * hh * hh;
            Vector3 centre = baseP + axis * (H * hh) + ex * (Mathf.Sin(now * 1.7f + hh * 3f) * sway) + ez * (Mathf.Cos(now * 1.3f + hh * 2.5f) * sway);
            Vector3 pos = centre + (ex * Mathf.Cos(ang) + ez * Mathf.Sin(ang)) * r;
            Color col;
            float size;
            if (i % 5 == 0) // a bright arcane mote
            {
                col = Color.Lerp(Arcane.Gold, Color.white, hA[i]);
                col.a = alpha * (0.6f + 0.4f * hA[i]);
                size = 0.012f + 0.01f * hA[i];
            }
            else // dust
            {
                col = Color.Lerp(new Color(0.55f, 0.48f, 0.42f), new Color(0.95f, 0.88f, 0.72f), hA[i] * 0.6f + hh * 0.4f);
                col.a = alpha * 0.2f * (1f - 0.5f * hh);
                size = sizeK * (0.05f + 0.07f * hh) * (0.7f + 0.6f * hC[i]);
            }
            cl.Add(pos, size, col, right, up);
        }
    }

    static float Frac(float x) => x - Mathf.Floor(x);

    void LaunchTornado(SpellHand h, Vector3 peak, Vector3 outward, float now)
    {
        Vector3 d = Flat(peak);
        if (d.sqrMagnitude < 0.09f) d = outward;
        tDir = d.normalized;
        tK = Mathf.Clamp01(h.ChargeT / tornadoMaxChargeS);
        tHeld = HeldHeight(h);
        tPos = h.Pose.Palm;
        tAge = 0f;
        tKills = 0;
        tornadoAffected.Clear();
        tornadoDamage.Clear();
        tCaughtTotal = 0;
        tPendingPop = -1f;
        tWhooshAt = now;
        tLastLog = now;
        tFly = true;
        h.State = St.Idle;
        h.ArmT = 0f;
        Debug.Log($"[GOLIATH tornado] t={now:F2}: LAUNCH after {h.ChargeT:F1} s charge (k {tK:F2}) toward {tDir.ToString("F2")} at {peak.magnitude:F1} m/s from {tPos.ToString("F2")}" +
                  $"{(h.Synthetic ? " [soak hand]" : "")}; funnel {FlightHeight(tK) * 100f:F0} cm, suck radius {SuckRadius() * 100f:F0} cm");
        if (factory.Voices != null) factory.Voices.Play(Sfx.Whoosh, tPos, 1f, 0.6f);
    }

    float SuckRadius() => Mathf.Lerp(0.8f, 1.6f, tK); // brief 76: the thrown tornado pulls a room-scale radius (was 0.8-1.7 m)

    void FlyTornado(float now, float dt, Vector3 right, Vector3 up)
    {
        tAge += dt;
        float ramp = Mathf.Clamp01(tAge / 0.5f);
        float speed = tornadoSpeedMps * Mathf.Lerp(0.4f, 1f, ramp);
        Vector3 step = tDir * (speed * dt);
        // the far wall: a ray at head height of the funnel, room colliders only
        bool wall = false;
        Vector3 rayFrom = tPos + Vector3.up * 0.9f;
        if (Physics.Raycast(rayFrom, tDir, out RaycastHit hit, step.magnitude + 0.45f, RoomScene.Mask, QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < 0.6f)
            wall = true;
        if (!wall) tPos += step;
        float gy = factory.GroundBelow(tPos + Vector3.up * 0.3f);
        tPos.y = Mathf.MoveTowards(tPos.y, gy, 2.5f * dt);

        float H = Mathf.Lerp(tHeld, FlightHeight(tK), ramp);
        float rTop = Mathf.Lerp(Mathf.Lerp(0.04f, 0.13f, tK), FlightTopRadius(tK), ramp);
        Draw(now, H, rTop, 1f, right, up);

        float suck = SuckRadius();
        float yMin = tPos.y - 0.4f, yMax = tPos.y + Mathf.Max(H, 1.2f) + 0.6f;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (g == null || !g.Alive || g.Held || g.Trapped || g.Entombed || tornadoAffected.Contains(g)) continue;
            Vector3 gp = g.transform.position;
            if (gp.y < yMin || gp.y > yMax) continue;
            float dx = gp.x - tPos.x, dz = gp.z - tPos.z;
            Vector3 funnelContact = new Vector3(tPos.x, Mathf.Clamp(g.Centre.y, tPos.y, tPos.y + H), tPos.z);
            if (g.DistanceTo(funnelContact) <= rTop) {
                if (!tornadoDamage.ContainsKey(g)) tornadoDamage[g] = 4;
                batch.Clear(); batch.Add(g);
                tKills += KillBatch("tornado", batch, true, 0.3f);
                continue;
            }
            if (dx * dx + dz * dz > suck * suck || IsCaught(g)) continue;
            if (g.Smug) { g.Rebuff(); tornadoAffected.Add(g); continue; }
            float distanceFraction = Mathf.Sqrt(dx * dx + dz * dz) / Mathf.Max(suck, 0.01f);
            tornadoDamage[g] = distanceFraction <= 0.33f ? 4 : distanceFraction <= 0.66f ? 3 : 2;
            float pop = tPendingPop > now + 0.2f ? tPendingPop : now + popDelayS;
            tPendingPop = pop;
            caught.Add(new Caught { G = g, T0 = now, Ang = Mathf.Atan2(dz, dx), R0 = Mathf.Sqrt(dx * dx + dz * dz), Y0 = gp.y, Pop = pop });
            tCaughtTotal++;
            Debug.Log($"[GOLIATH tornado] t={now:F2}: CAUGHT {g.name} at {Mathf.Sqrt(dx * dx + dz * dz) * 100f:F0} cm from the funnel{(g.Locomotion == Ghost.Loco.Broom ? " (the witch: off her broom)" : "")}");
        }

        if (now >= tWhooshAt && factory.Voices != null)
        {
            tWhooshAt = now + 0.9f;
            factory.Voices.Play(Sfx.Whoosh, tPos + Vector3.up * 0.5f, 0.6f, 0.5f);
        }
        if (now - tLastLog >= 1f)
        {
            tLastLog = now;
            Debug.Log($"[GOLIATH tornado] t={now:F2}: travelling {tAge:F1} s at {tPos.ToString("F2")}, {tCaughtTotal} caught, {tKills} dead");
        }
        if (wall || tAge >= tornadoLifeS)
        {
            // everything still in the funnel is squished as it falls apart
            if (caught.Count > 0) PopCaught(now, true);
            tFly = false;
            tornadoReadyAt = now + tornadoCooldownS;
            Debug.Log($"[GOLIATH tornado] t={now:F2}: DISSIPATED {(wall ? "at the far wall" : $"after {tAge:F1} s")} at {tPos.ToString("F2")}: {tKills} killed ({tCaughtTotal} caught)");
            Puff(tPos + Vector3.up * 0.4f, new Color(0.9f, 0.8f, 0.6f, 1f), 30);
        }
    }

    void Draw(float now, float H, float rTop, float alpha, Vector3 right, Vector3 up)
    {
        DrawFunnel(tornadoCloud, tPos, Vector3.up, H, rTop, 0.03f, now, alpha, 470, 1f, right, up);
        // the trap circle's ring at the foot, and a dust skirt on the floor
        DrawRing(tornadoCloud, tPos + Vector3.up * 0.02f, Vector3.up, rTop * 0.8f + 0.1f, now, 0.55f, 1.5f, right, up);
    }

    bool IsCaught(Ghost g)
    {
        for (int i = 0; i < caught.Count; i++) if (caught[i].G == g) return true;
        return false;
    }

    void PullCaught(float now, float dt)
    {
        for (int i = caught.Count - 1; i >= 0; i--)
        {
            Caught c = caught[i];
            if (c.G == null || !c.G.Alive) { caught.RemoveAt(i); continue; }
            float a = now - c.T0;
            float k = Mathf.Clamp01(a / (c.Pop - c.T0));
            float ang = c.Ang + a * 10f;
            float r = Mathf.Lerp(c.R0, 0.07f, k * k);
            float H = Mathf.Lerp(tHeld, FlightHeight(tK), 1f);
            c.G.transform.position = new Vector3(tPos.x + Mathf.Cos(ang) * r, Mathf.Lerp(c.Y0, tPos.y + 0.3f + 0.35f * H * k, k), tPos.z + Mathf.Sin(ang) * r);
            c.G.transform.Rotate(Vector3.up, 720f * dt, Space.World);
        }
    }

    void UpdatePops(float now)
    {
        if (caught.Count == 0) return;
        bool any = false;
        for (int i = 0; i < caught.Count; i++) if (now >= caught[i].Pop) { any = true; break; }
        if (any) PopCaught(now, false);
    }

    /// <summary>One burst pop per cluster: every caught ghost that is due (or all, when force) dies together.</summary>
    void PopCaught(float now, bool force)
    {
        batch.Clear();
        Vector3 centre = Vector3.zero;
        for (int i = caught.Count - 1; i >= 0; i--)
        {
            Caught c = caught[i];
            if (c.G == null || !c.G.Alive) { caught.RemoveAt(i); continue; }
            if (!force && now < c.Pop) continue;
            batch.Add(c.G);
            centre += c.G.Centre;
            caught.RemoveAt(i);
        }
        if (batch.Count == 0) return;
        centre /= batch.Count;
        tPendingPop = -1f;
        int n = KillBatch("tornado", batch, true, 1.2f);
        tKills += n;
        Burst(centre, n);
        Debug.Log($"[GOLIATH tornado] t={now:F2}: SQUISHED {n}/{batch.Count} in one burst at {centre.ToString("F2")} (+{(n > 1 ? (n - 1) * 2 : 0)} style)");
    }

    void Burst(Vector3 at, int n)
    {
        if (sparks == null) return;
        for (int i = 0; i < 28 + 6 * n; i++)
        {
            Color c = i % 3 == 0 ? Color.white : i % 3 == 1 ? Arcane.Gold : new Color(0.85f, 0.75f, 0.6f, 1f);
            sparks.Emit(at, Random.onUnitSphere * Random.Range(0.6f, 1.8f), c, Random.Range(0.012f, 0.03f), Random.Range(0.4f, 0.9f), 1.2f, 1.2f);
        }
        if (factory.Voices != null) factory.Voices.Play(Sfx.Pop, at, 1f, 0.8f);
    }

    // Ranged spells have one damage budget per target per cast, including direct impact + bloom.
    int KillBatch(string tag, List<Ghost> list, bool big, float shake)
    {
        bool galaxy = tag == "galaxy";
        var affected = galaxy ? galaxyAffected : tornadoAffected;
        damageTargets.Clear();
        foreach (Ghost ghost in list)
        {
            if (ghost == null || !ghost.Alive || !affected.Add(ghost)) continue;
            if (galaxy && ghost.Smug) ghost.CrackSmug(tag);
            damageTargets.Add(ghost);
        }
        game.DamageKills(damageTargets, 2, tag, galaxy ? null : tornadoDamage);
        int killed = 0;
        foreach (Ghost ghost in damageTargets)
        {
            if (!ghost.Alive) { killed++; continue; }
            if (galaxy) ghost.Knockback(ghost.Centre - gPos, 1.5f);
            else ghost.Banish(tPos, 2f);
        }
        if (damageTargets.Count > 0 && factory.Voices != null)
            factory.Voices.Play(galaxy ? Sfx.Bang : Sfx.Thump,
                galaxy ? gPos : tPos, 1f, galaxy ? 0.7f : 0.9f);
        if (killed > 1) game.AddScore((killed - 1) * 2);
        return killed;
    }

    // ---- galaxy -----------------------------------------------------------------------------------------------
    void DrawGalaxyHeld(SpellHand h, SpellPose p, float now, Vector3 right, Vector3 up)
    {
        float grow = Mathf.Clamp01(h.ChargeT / 0.5f);
        float R = 0.11f * grow;
        Vector3 centre = p.Palm + h.Axis * (0.06f + R);
        DrawGalaxy(centre, h.Axis, R, now, 1f, 420, right, up);
        DrawRing(galaxyCloud, centre, h.Axis, R * 1.25f, now, 0.55f, -0.8f, right, up);
    }

    /// <summary>A two-armed spiral disc: a pale-gold core, violet and blue arms, star specks; turning slowly.</summary>
    void DrawGalaxy(Vector3 centre, Vector3 normal, float R, float now, float alpha, int n, Vector3 right, Vector3 up)
    {
        if (R < 0.005f) return;
        Basis(normal, out Vector3 ex, out Vector3 ez);
        n = Mathf.Min(n, HashN);
        float sc = R / 0.11f;
        for (int i = 0; i < n; i++)
        {
            float rk = Mathf.Sqrt(hA[i]);
            float r = R * rk;
            float theta = (i & 1) * Mathf.PI + rk * 4.2f + (hB[i] - 0.5f) * 0.9f * (1f - rk * 0.4f) + now * 0.7f / (0.35f + rk);
            Vector3 pos = centre + (ex * Mathf.Cos(theta) + ez * Mathf.Sin(theta)) * r + normal * ((hC[i] - 0.5f) * 0.14f * R * (1f - rk));
            Color col;
            float size;
            if (i % 4 == 0) // a star
            {
                col = Color.Lerp(Color.white, new Color(0.85f, 0.8f, 1f), hB[i]);
                col.a = alpha * (0.7f + 0.3f * hC[i]);
                size = 0.007f * sc * (0.7f + hA[i]);
            }
            else
            {
                col = rk < 0.3f ? Color.Lerp(Arcane.PaleGold, new Color(0.8f, 0.55f, 1f), rk / 0.3f)
                    : Color.Lerp(new Color(0.65f, 0.38f, 1f), new Color(0.35f, 0.45f, 1f), (rk - 0.3f) / 0.7f);
                col.a = alpha * 0.4f * (1f - 0.5f * rk);
                size = 0.026f * sc * (0.7f + 0.6f * hC[i]);
            }
            galaxyCloud.Add(pos, size, col, right, up);
        }
        Color core = Arcane.PaleGold;
        core.a = alpha * 0.7f;
        galaxyCloud.Add(centre, R * 0.9f, core, right, up);
        core = Color.white;
        core.a = alpha * 0.9f;
        galaxyCloud.Add(centre, R * 0.4f, core, right, up);
    }

    void ThrowGalaxy(SpellHand h, Vector3 peak, float now)
    {
        float sp = Mathf.Clamp(peak.magnitude * 1.25f, 0.45f, 8f);
        Vector3 aim = peak.sqrMagnitude > 0.001f ? peak.normalized : Outward(h.Pose.Palm, factory.HeadWorld);
        gVel = aim * sp;
        gPos = h.Pose.Palm + aim * 0.05f;
        gNormal = h.Axis;
        LastGalaxyDir = gVel.normalized;
        gAge = 0f;
        gKills = 0;
        galaxyAffected.Clear();
        gFly = true;
        h.State = St.Idle;
        h.ArmT = 0f;
        galaxyReadyAt = now + galaxyCooldownS;
        Debug.Log($"[GOLIATH galaxy] t={now:F2}: LAUNCH (thrown, hand peak {peak.magnitude:F1} m/s -> {sp:F1}) toward {gVel.normalized.ToString("F2")} from {gPos.ToString("F2")}{(h.Synthetic ? " [soak hand]" : "")}; cooldown {galaxyCooldownS:F0} s");
        if (factory.Voices != null) {
            factory.Voices.Play(Sfx.Whoosh, gPos, 0.85f, 1.2f);
            factory.Voices.Play(Sfx.Chime, gPos, 0.7f, 1.35f);
        }
    }

    void FlyGalaxy(float now, float dt, Vector3 right, Vector3 up)
    {
        gAge += dt;
        gVel.y -= galaxyFallAcceleration * dt;
        Vector3 step = gVel * dt;
        float d = step.magnitude;
        Vector3 at = gPos + step;
        string why = null;
        Vector3 nrm = Vector3.up;
        if (d > 1e-5f && Physics.SphereCast(gPos, 0.05f, step / d, out RaycastHit hit, d, RoomScene.Mask, QueryTriggerInteraction.Ignore))
        {
            at = gPos + (step / d) * hit.distance;
            nrm = hit.normal;
            why = "the room (" + (hit.collider != null ? hit.collider.name : "collider") + ")";
        }
        else if (at.y <= factory.FloorY + 0.03f)
        {
            at.y = factory.FloorY + 0.03f;
            why = "the floor";
        }
        if (why == null) // brief 55: it clears the palm first (a ghost by the hand never blooms it there)
        {
            IReadOnlyList<Ghost> live = factory.Live;
            for (int i = 0; i < live.Count; i++)
            {
                Ghost g = live[i];
                if (g == null || !g.Alive || g.Held) continue;
                bool contact = false;
                int samples = Mathf.Clamp(Mathf.CeilToInt(d / 0.04f), 1, 12);
                for (int sample = 0; sample <= samples; sample++) {
                    Vector3 probe = Vector3.Lerp(gPos, at, (float)sample / samples);
                    if (g.DistanceTo(probe) > 0.1f) continue;
                    at = probe;
                    contact = true;
                    break;
                }
                if (contact) {
                    batch.Clear(); batch.Add(g);
                    gKills += KillBatch("galaxy", batch, true, 0.3f);
                    why = "ghost " + g.name; break;
                }
            }
        }
        if (why == null && gAge >= galaxyFlightLifetimeS) why = "its own life running out";
        gPos = at;
        DrawGalaxy(gPos, gNormal, 0.1f, now, 1f, 360, right, up);
        if (sparks != null)
            for (int i = 0; i < 2; i++) sparks.Emit(gPos, Random.onUnitSphere * 0.2f - gVel * 0.05f, i == 0 ? new Color(0.7f, 0.45f, 1f, 1f) : Color.white, 0.014f, 0.45f, 0f, 2f);
        if (why == null) return;
        gFly = false;
        bloomOn = true;
        bloomT = 0f;
        bloomAt = gPos + nrm * 0.1f;
        bloomAt.y = Mathf.Max(bloomAt.y, factory.FloorY + 0.12f);
        Debug.Log($"[GOLIATH galaxy] t={now:F2}: IMPACT on {why} after {gAge:F1} s at {gPos.ToString("F2")}: blooms {bloomRadiusM * 100f:F0} cm");
        if (factory.Voices != null)
        {
            factory.Voices.Play(Sfx.Bang, bloomAt, 1f, 0.7f);
            factory.Voices.Play(Sfx.Chime, bloomAt, 1f, 0.5f);
        }
    }

    void Bloom(float now, float dt, Vector3 right, Vector3 up)
    {
        bloomT += dt;
        float grow = Mathf.Clamp01(bloomT / bloomGrowS);
        float R = bloomRadiusM * (1f - (1f - grow) * (1f - grow) * (1f - grow));
        float fade = Mathf.Clamp01(1f - (bloomT - bloomGrowS) / Mathf.Max(galaxyBloomLifetimeS - bloomGrowS, 0.1f));
        if (bloomT <= bloomGrowS + 0.25f) // the wave kills every ghost it reaches
        {
            batch.Clear();
            IReadOnlyList<Ghost> live = factory.Live;
            for (int i = 0; i < live.Count; i++)
            {
                Ghost g = live[i];
                if (g == null || !g.Alive || g.Held || g.Entombed || galaxyAffected.Contains(g)) continue;
                if (g.DistanceTo(bloomAt) <= Mathf.Max(R, 0.12f)) batch.Add(g);
            }
            if (batch.Count > 0)
            {
                int n = KillBatch("galaxy", batch, true, 1.4f);
                gKills += n;
                Debug.Log($"[GOLIATH galaxy] t={now:F2}: BLOOM reached {batch.Count}, {n} killed at wave radius {R * 100f:F0} cm (+{(n > 1 ? (n - 1) * 2 : 0)} style)");
            }
        }
        int pts = 420;
        float spin = bloomT * 2.2f;
        for (int i = 0; i < pts; i++)
        {
            // fibonacci sphere, a shell and a filled core, rotated about the vertical
            float yy = 1f - 2f * (i + 0.5f) / pts;
            float rr = Mathf.Sqrt(Mathf.Max(0f, 1f - yy * yy));
            float phi = i * 2.39996f + spin;
            Vector3 dir = new Vector3(Mathf.Cos(phi) * rr, yy, Mathf.Sin(phi) * rr);
            float rad = R * (i % 3 == 0 ? 1f : 0.35f + 0.65f * hC[i % HashN]);
            Color col = i % 5 == 0 ? Color.Lerp(Color.white, new Color(0.9f, 0.8f, 1f), hA[i % HashN])
                : Color.Lerp(new Color(0.55f, 0.25f, 1f), new Color(0.85f, 0.55f, 1f), hB[i % HashN]);
            col.a = fade * (i % 3 == 0 ? 0.55f : 0.3f);
            galaxyCloud.Add(bloomAt + dir * rad, (i % 5 == 0 ? 0.03f : 0.075f) * (0.7f + 0.6f * hA[i % HashN]), col, right, up);
        }
        // the shock ring on the horizontal plane and the white flash at the heart
        Basis(Vector3.up, out Vector3 ex, out Vector3 ez);
        Color ring = new Color(0.8f, 0.6f, 1f, fade * 0.8f);
        for (int i = 0; i < 48; i++)
        {
            float a = i / 48f * Mathf.PI * 2f;
            galaxyCloud.Add(bloomAt + (ex * Mathf.Cos(a) + ez * Mathf.Sin(a)) * R, 0.03f, ring, right, up);
        }
        Color flash = Color.white;
        flash.a = Mathf.Clamp01(1f - bloomT / 0.35f);
        if (flash.a > 0.01f) galaxyCloud.Add(bloomAt, 0.7f * bloomRadiusM * (0.4f + grow), flash, right, up);
        if (bloomT >= galaxyBloomLifetimeS)
        {
            bloomOn = false;
            Debug.Log($"[GOLIATH galaxy] t={now:F2}: DISSIPATED after {bloomT:F1} s: {gKills} killed");
        }
    }

    // ---- soak: synthetic hands, full cycles against live ghosts ------------------------------------------------
    SpellHand MakeSoakHand(bool left)
    {
        var h = new SpellHand { Synthetic = true, Left = left };
        hands.Add(h);
        return h;
    }

    void SetSoakPose(SpellHand h, Vector3 palm, float spread) => SetSoakPose(h, palm, spread, Vector3.up);

    void SetSoakPose(SpellHand h, Vector3 palm, float spread, Vector3 normal)
    {
        h.Fake = new SpellPose { Valid = true, Palm = palm, Normal = normal.normalized, Fingers = Flat(factory.HeadForwardWorld).normalized, Spread = spread, Across = spread > closedM ? 0.09f : 0.03f };
    }

    Ghost SoakTarget()
    {
        Vector3 eye = factory.HeadWorld;
        Ghost best = null;
        float bestD = float.MaxValue;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (g == null || !g.Alive || g.Held || g.Trapped || g.Entombed || g.Burrowing || g.Smug) continue;
            float d = Vector3.Distance(g.transform.position, eye);
            // brief 48: a ghost the throw can reach (no room surface between the hand and it): on the first batch soak the
            // nearest ghosts stood behind the depth mesh's desk and every galaxy bloomed on the desk, 0 kills
            Vector3 to = g.Centre - eye;
            bool clear = !Physics.Raycast(eye, to.normalized, out RaycastHit rh, Mathf.Max(to.magnitude - g.VisualHalfWidth - 0.05f, 0.01f),
                                          RoomScene.Mask, QueryTriggerInteraction.Ignore);
            if (!clear) d += 100f;
            if (d < bestD) { bestD = d; best = g; }
        }
        return best;
    }

    IEnumerator Shot(string file)
    {
        yield return new WaitForEndOfFrame();
        string path = System.IO.Path.Combine(Application.persistentDataPath, file);
        ScreenCapture.CaptureScreenshot(path);
        Debug.Log($"[GOLIATH spells] screenshot {path}");
        yield return null;
        yield return null;
    }

    public IEnumerator SoakSpells()
    {
        yield return null;
        for (int k = 0; k < 200 && tornadoCloud == null; k++) yield return null;
        if (!game.IsPlaying) game.Soak(2);
        for (int k = 0; k < 120 && !game.IsPlaying; k++) yield return new WaitForSeconds(0.25f);
        Debug.Log($"[GOLIATH spells] SOAK begins: playing {game.IsPlaying}, {factory.Live.Count} ghosts live");
        for (int run = 1; run <= 3; run++) yield return SoakTornado(run);
        for (int run = 1; run <= 3; run++) yield return SoakGalaxy(run);
        Debug.Log("[GOLIATH spells] SOAK done");
    }

    IEnumerator SoakTornado(int run)
    {
        tornadoReadyAt = 0f;
        Ghost target = null;
        for (int k = 0; k < 160 && target == null; k++)
        {
            target = SoakTarget();
            if (target == null) yield return new WaitForSeconds(0.25f);
        }
        if (target == null)
        {
            Debug.Log($"[GOLIATH spells] SOAK tornado FAILED (0 kills) run {run}/3: no free ghost to aim at");
            yield break;
        }
        SpellHand h = MakeSoakHand(false);
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = Flat(factory.HeadForwardWorld).normalized;
        Vector3 sideR = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 palm = eye + fwd * 0.45f + sideR * 0.2f + Vector3.down * 0.4f;
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 0.9f && h.State != St.Charging) { SetSoakPose(h, palm, 0.17f); yield return null; }
        if (h.State != St.Charging)
        {
            hands.Remove(h);
            Debug.Log($"[GOLIATH spells] SOAK tornado FAILED (0 kills) run {run}/3: never armed (arm {h.ArmT:F2} s)");
            yield break;
        }
        t0 = Time.unscaledTime;
        bool shot = false;
        while (Time.unscaledTime - t0 < 3f)
        {
            SetSoakPose(h, palm, 0.17f);
            if (run == 1 && !shot && Time.unscaledTime - t0 > 2.5f)
            {
                shot = true;
                yield return Shot("b48-tornado.png");
            }
            yield return null;
        }
        target = SoakTarget() ?? target;
        Vector3 aim = Flat(target.transform.position - palm).normalized;
        float push = 0f;
        Vector3 p = palm;
        while (push < 0.16f && !tFly)
        {
            p += aim * 3.5f * Time.deltaTime;
            push += Time.deltaTime;
            SetSoakPose(h, p, 0.17f);
            yield return null;
        }
        h.Fake.Valid = false;
        float t1 = Time.unscaledTime;
        while (!tFly && Time.unscaledTime - t1 < 1f) yield return null;
        while (tFly && Time.unscaledTime - t1 < 12f) yield return null;
        for (int k = 0; k < 40 && caught.Count > 0; k++) yield return null;
        int kills = tKills;
        hands.Remove(h);
        Debug.Log(kills >= 1
            ? $"[GOLIATH spells] SOAK tornado PASSED ({kills} kills) run {run}/3"
            : $"[GOLIATH spells] SOAK tornado FAILED ({kills} kills) run {run}/3");
        yield return new WaitForSeconds(2f);
    }

    IEnumerator SoakGalaxy(int run)
    {
        galaxyReadyAt = 0f;
        Ghost target = null;
        for (int k = 0; k < 160 && target == null; k++)
        {
            target = SoakTarget();
            if (target == null) yield return new WaitForSeconds(0.25f);
        }
        if (target == null)
        {
            Debug.Log($"[GOLIATH spells] SOAK galaxy FAILED (0 kills) run {run}/3: no free ghost to aim at");
            yield break;
        }
        SpellHand h = MakeSoakHand(true);
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = Flat(factory.HeadForwardWorld).normalized;
        Vector3 sideR = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 palm = eye + fwd * 0.45f - sideR * 0.2f + Vector3.down * 0.4f;
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 0.9f && h.State != St.Charging) { SetSoakPose(h, palm, 0.17f); yield return null; }
        if (h.State != St.Charging)
        {
            hands.Remove(h);
            Debug.Log($"[GOLIATH spells] SOAK galaxy FAILED (0 kills) run {run}/3: never armed (arm {h.ArmT:F2} s)");
            yield break;
        }
        t0 = Time.unscaledTime;
        bool shot = false;
        while (Time.unscaledTime - t0 < 1.2f)
        {
            SetSoakPose(h, palm, 0.17f);
            if (run == 1 && !shot && Time.unscaledTime - t0 > 0.8f)
            {
                shot = true;
                yield return Shot("b48-galaxy.png");
            }
            yield return null;
        }
        target = SoakTarget() ?? target;
        // aim with the drop of gravity over the flight folded in, so the flung galaxy lands on the ghost
        const float speed = 5f;
        Vector3 start = palm + Vector3.up * 0.17f;
        Vector3 to = target.Centre - start;
        float tf = to.magnitude / speed;
        Vector3 dir = (to + Vector3.up * (0.5f * galaxyFallAcceleration * tf * tf)).normalized;
        float fling = 0f;
        Vector3 p = palm;
        while (fling < 0.2f && !gFly)
        {
            p += dir * speed * Time.deltaTime;
            fling += Time.deltaTime;
            SetSoakPose(h, p, Mathf.Lerp(0.17f, 0.07f, Mathf.Clamp01(fling / 0.1f))); // closing as it flings
            yield return null;
        }
        h.Fake.Valid = false;
        float t1 = Time.unscaledTime;
        while (!gFly && !bloomOn && Time.unscaledTime - t1 < 1f) yield return null;
        while ((gFly || bloomOn) && Time.unscaledTime - t1 < 14f) yield return null;
        int kills = gKills;
        hands.Remove(h);
        Debug.Log(kills >= 1
            ? $"[GOLIATH spells] SOAK galaxy PASSED ({kills} kills) run {run}/3"
            : $"[GOLIATH spells] SOAK galaxy FAILED ({kills} kills) run {run}/3");
        yield return new WaitForSeconds(1.5f);
    }
    // ---- brief 55: the galaxy throw soak, ten different hand motions through the real release path ----------------

    struct ThrowCase
    {
        public string Name;
        public Vector3 Dir;        // the hand's motion, world (unit)
        public float Speed;        // m/s
        public bool Closing;       // the hand closes as it throws
        public bool TiltForward;   // the palm rolls forward as it throws
        public bool LoseTracking;  // the hand vanishes 90 ms into the motion (fast throws drop tracking)
    }

    /// <summary>Brief 55 (-e goliath_b55 1, or after the world photos): the left hand arms the galaxy, holds it, then
    /// throws it ten different ways. Each throw must leave the hand (a LAUNCH) along the hand's own motion
    /// (within 20 deg). Logs "[GOLIATH b55] galaxy throw k/10 PASSED|FAILED" and the tally.</summary>
    public IEnumerator SoakGalaxy10()
    {
        yield return null;
        for (int k = 0; k < 200 && tornadoCloud == null; k++) yield return null;
        bool iso = GoliathSettings.SoakIsolate;
        GoliathSettings.SoakIsolate = true; // the real hands sit out
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = Flat(factory.HeadForwardWorld).normalized;
        if (fwd.sqrMagnitude < 0.5f) fwd = Vector3.forward;
        Vector3 sideR = Vector3.Cross(Vector3.up, fwd).normalized;
        Vector3 up = Vector3.up;
        ThrowCase[] cases =
        {
            new ThrowCase { Name = "closing fling ahead", Dir = (fwd + up * 0.25f).normalized, Speed = 4.5f, Closing = true },
            new ThrowCase { Name = "open-palm push ahead", Dir = fwd, Speed = 3f },
            new ThrowCase { Name = "open push out to the left", Dir = (-sideR + fwd * 0.3f).normalized, Speed = 3f },
            new ThrowCase { Name = "open throw across the body to the right", Dir = (sideR + fwd * 0.2f).normalized, Speed = 3.2f },
            new ThrowCase { Name = "upward lob", Dir = (fwd * 0.6f + up * 0.8f).normalized, Speed = 3.2f },
            new ThrowCase { Name = "downward slam at the floor ahead", Dir = (fwd * 0.7f - up * 0.7f).normalized, Speed = 3.5f },
            new ThrowCase { Name = "palm rolls forward as it throws", Dir = fwd, Speed = 3.5f, TiltForward = true },
            new ThrowCase { Name = "a lift, tracking lost mid-throw", Dir = up, Speed = 1.9f, LoseTracking = true },
            new ThrowCase { Name = "gentle push ahead (1.6 m/s)", Dir = fwd, Speed = 1.6f },
            new ThrowCase { Name = "sidearm sweep to the left, closing", Dir = (-sideR + fwd * 0.5f).normalized, Speed = 5f, Closing = true },
        };
        Debug.Log($"[GOLIATH b55] galaxy throw SOAK begins: 10 hand motions, the left hand, the shared release rule (push >= {pushMps:F1}, fling >= {throwMps:F1}, swing >= {swingMps:F1} m/s)");
        int passed = 0;
        for (int c = 0; c < cases.Length; c++)
        {
            ThrowCase tc = cases[c];
            for (int k = 0; k < 160 && GalaxyBusy; k++) yield return new WaitForSecondsRealtime(0.05f);
            galaxyReadyAt = 0f;
            SpellHand h = MakeSoakHand(true);
            eye = factory.HeadWorld;
            Vector3 palm = eye + fwd * 0.4f - sideR * 0.2f + Vector3.down * 0.35f;
            float t0 = Time.unscaledTime;
            while (Time.unscaledTime - t0 < 1.2f && h.State != St.Charging) { SetSoakPose(h, palm, 0.17f); yield return null; }
            if (h.State != St.Charging)
            {
                hands.Remove(h);
                Debug.Log($"[GOLIATH b55] galaxy throw {c + 1}/10 FAILED: {tc.Name}: never armed");
                continue;
            }
            t0 = Time.unscaledTime;
            while (Time.unscaledTime - t0 < 0.6f) { SetSoakPose(h, palm, 0.17f); yield return null; } // held, charging
            int rel0 = Releases;
            bool launched = false;
            Vector3 p = palm;
            float m = 0f;
            while (m < 0.25f && !launched)
            {
                float dt = Mathf.Max(Time.deltaTime, 1e-3f);
                p += tc.Dir * tc.Speed * dt;
                m += dt;
                float k01 = Mathf.Clamp01(m / 0.1f);
                float spread = tc.Closing ? Mathf.Lerp(0.17f, 0.07f, k01) : 0.17f;
                Vector3 n = tc.TiltForward ? Vector3.Slerp(Vector3.up, fwd, Mathf.Clamp01(m / 0.12f)) : Vector3.up;
                if (tc.LoseTracking && m > 0.09f) h.Fake.Valid = false;
                else SetSoakPose(h, p, spread, n);
                yield return null;
                launched = Releases > rel0;
            }
            for (int k = 0; k < 10 && !launched; k++) { yield return null; launched = Releases > rel0; }
            h.Fake.Valid = false;
            float ang = launched ? Vector3.Angle(LastGalaxyDir, tc.Dir) : 180f;
            bool ok = launched && ang <= 20f;
            if (ok) passed++;
            for (int k = 0; k < 160 && gFly; k++) yield return new WaitForSecondsRealtime(0.05f);
            Debug.Log(ok
                ? $"[GOLIATH b55] galaxy throw {c + 1}/10 PASSED: {tc.Name} (hand {tc.Speed:F1} m/s along {tc.Dir.ToString("F2")}): released by {LastRule}, " +
                  $"flew {LastGalaxyDir.ToString("F2")} ({ang:F0} deg off the hand motion), bloomed {Flat(bloomAt - palm).magnitude:F1} m out at {bloomAt.ToString("F2")}"
                : $"[GOLIATH b55] galaxy throw {c + 1}/10 FAILED: {tc.Name}: {(launched ? $"launched {ang:F0} deg off the hand motion ({LastRule})" : $"never left the hand (state {h.State})")}");
            hands.Remove(h);
            yield return new WaitForSecondsRealtime(0.3f);
        }
        GoliathSettings.SoakIsolate = iso;
        Debug.Log($"[GOLIATH b55] galaxy throws {passed}/10 {(passed == 10 ? "PASSED" : "FAILED")}");
    }
}
