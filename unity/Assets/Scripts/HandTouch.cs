using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 39, the founder: "the ghosts should have collision so they can't passthrough my ghost hands" and
/// "they can stand on my hand". The tracked hand is solid to a ghost and its open palm is terrain.
///
/// Contact dents: every frame, each tracked hand's five fingertips (0.9 cm) and its palm (3 cm) press any
/// live ghost whose body sphere (0.42 of its height round its centre) they enter: the ghost flattens toward
/// the contact by the depth of the press (Ghost.Dent: follows in ~30 ms, springs back with a 4 Hz wobble),
/// and the first touch of skin plays a soft squelch "boop" (hand tracking has no rumble). A ghost this hand
/// holds, or that rides this palm, is not dented by it. Visual and audible only: a dent never hurts.
///
/// The palm platform: an open (curl over 13 cm), palm-up (normal within 32 deg of up), still (under 0.3 m/s)
/// hand that is not pinching or holding is a surface in the ghost world. Free ghosts on the ground whose feet
/// are within 18 cm of the palm (and 4 cm under to 20 cm below its surface) step on, one every 0.35 s, up to
/// four. A scoop: an open palm-up hand swept level (over 0.35 m/s) along the floor collects every ghost it
/// passes. Riders stand in the palm's frame and ride it as it moves, amble about its 7 x 11 cm, and face the
/// eye (the gaze never leaves you). Tilt past 38 deg and they slide downhill and fall off the edge, unhurt;
/// the hand lost or the palm turned over: they fall, unhurt. Flung (the palm over 1.6 m/s): thrown, 1 damage
/// on landing (the throw rule). The hand closed to a fist round them: all squish at once, one burst.
/// Logged as "[GOLIATH palm]" (mounts, scoops, slides, flings, squishes) and "[GOLIATH touch]" (dents).
/// </summary>
[RequireComponent(typeof(GhostFactory))]
public class HandTouch : MonoBehaviour
{
    [Header("Contact dents")]
    [SerializeField] float tipRadiusM = 0.009f;
    [SerializeField] float palmRadiusM = 0.03f;
    [Tooltip("The body sphere a hand point presses: this share of the ghost's height round its centre.")]
    [SerializeField] float bodyRadiusK = 0.42f;
    [Tooltip("Full dent at this share of the body radius of penetration.")]
    [SerializeField] float fullDentK = 0.5f;
    [SerializeField] float boopVolume = 0.35f;
    [SerializeField] float boopEveryS = 0.3f;

    [Header("Palm platform")]
    [SerializeField] float openCurlM = 0.13f;
    [SerializeField] float fistCurlM = 0.10f;
    [SerializeField] float palmUpMinY = 0.85f;
    [SerializeField] float stillMps = 0.3f;
    [SerializeField] float stepReachM = 0.18f;
    [SerializeField] float stepEveryS = 0.35f;
    [SerializeField] int maxRiders = 4;
    [SerializeField] float slideDeg = 38f;
    [SerializeField] float flingMps = 1.6f;
    [SerializeField] float scoopMps = 0.35f;
    [SerializeField] float ambleMps = 0.03f;
    [Tooltip("Palm half extents in its plane: across (x), and along the fingers from the palm centre (y min, y max).")]
    [SerializeField] Vector3 palmExtent = new Vector3(0.035f, -0.035f, 0.075f);

    /// <summary>A hand as the ghost world sees it this frame (a tracked hand's bones, or the soak's synthetic one).</summary>
    class Palm
    {
        public string Name;
        public OVRHand Hand;
        public OVRSkeleton Skeleton;
        public bool Right;
        public Transform Wrist, IndexProx, LittleProx, MiddleProx;
        public readonly Transform[] Tips = new Transform[5];
        public readonly Vector3[] TipPos = new Vector3[5];
        public readonly Vector3[] TipVel = new Vector3[5]; // brief 57: the flick
        public int TrackedFrames;
        public bool Tracked;
        public Vector3 Centre, Normal = Vector3.up, Along = Vector3.forward, Across = Vector3.right;
        public Vector3 LastCentre;
        public Vector3 Vel;
        public float Curl = 1f;
        public bool Pinching;
        public bool Holding;
        public float PlatformSince = -1f;
        public float NextStep;
        public bool WasPlatform;
        public readonly List<Rider> Riders = new List<Rider>();
        public bool Synthetic;
    }

    class Rider
    {
        public Ghost G;
        public Vector2 Uv;
        public Vector2 Goal;
        public float NextGoal;
        public Vector2 Slide;
        public float HopT;
        public Vector3 HopFrom;
        public bool Sliding;
    }

    readonly List<Palm> palms = new List<Palm>();
    readonly HashSet<Ghost> touchedNow = new HashSet<Ghost>();
    readonly HashSet<Ghost> touchedLast = new HashSet<Ghost>();
    readonly Dictionary<Ghost, float> boopAt = new Dictionary<Ghost, float>();
    readonly List<Ghost> killBuf = new List<Ghost>();
    readonly List<Vector3> soakTips = new List<Vector3>();
    GhostFactory factory;
    GhostGrab grab;
    GameManager game;
    float nextDiscovery;
    float nextDentLog;
    int mounts, scoops;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        grab = GetComponent<GhostGrab>();
        game = GetComponent<GameManager>();
    }

    void Update()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        if (Time.unscaledTime >= nextDiscovery)
        {
            nextDiscovery = Time.unscaledTime + 1f;
            Discover();
        }
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        for (int i = 0; i < palms.Count; i++)
        {
            Palm p = palms[i];
            if (!p.Synthetic) Read(p, dt);
            Platform(p, dt);
        }
        Dents();
        FrameCost.Add(FrameCost.Touch, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    void Discover()
    {
        foreach (OVRSkeleton skel in FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None))
        {
            Palm p = palms.Find(x => x.Skeleton == skel);
            if (p == null)
            {
                OVRHand hand = skel.GetComponent<OVRHand>();
                if (hand == null) continue;
                p = new Palm { Hand = hand, Skeleton = skel };
                palms.Add(p);
            }
            if (p.Wrist != null && p.IndexProx != null && p.LittleProx != null && p.MiddleProx != null && p.Tips[4] != null) continue;
            p.Name = skel.GetSkeletonType().ToString();
            p.Right = p.Name.IndexOf("Right", System.StringComparison.OrdinalIgnoreCase) >= 0;
            p.Wrist = HandBones.Wrist(skel);
            p.MiddleProx = HandBones.MiddleBase(skel);
            p.IndexProx = HandBones.Find(skel, "IndexProximal", "Index1");
            p.LittleProx = HandBones.Find(skel, "LittleProximal", "Pinky1");
            p.Tips[0] = HandBones.Find(skel, "ThumbTip");
            p.Tips[1] = HandBones.IndexTip(skel);
            p.Tips[2] = HandBones.MiddleTip(skel);
            p.Tips[3] = HandBones.RingTip(skel);
            p.Tips[4] = HandBones.LittleTip(skel);
        }
    }

    /// <summary>The palm frame from the bones: centre between the wrist and the middle knuckle, lifted 1.2 cm off
    /// the bones onto the skin; the normal out of the palm (fingers x knuckle line, mirrored for the left hand).</summary>
    void Read(Palm p, float dt)
    {
        p.Tracked = p.Hand != null && p.Hand.IsTracked && p.Wrist != null && p.MiddleProx != null && p.IndexProx != null && p.LittleProx != null;
        if (!p.Tracked) { p.TrackedFrames = 0; return; }
        p.TrackedFrames++;
        Vector3 w = p.Wrist.position, m = p.MiddleProx.position;
        Vector3 along = m - w;
        Vector3 across = p.IndexProx.position - p.LittleProx.position;
        Vector3 n = Vector3.Cross(along, across) * (p.Right ? 1f : -1f);
        if (n.sqrMagnitude < 1e-10f || along.sqrMagnitude < 1e-8f) { p.Tracked = false; return; }
        p.Normal = n.normalized;
        p.Along = Vector3.ProjectOnPlane(along, p.Normal).normalized;
        p.Across = Vector3.Cross(p.Normal, p.Along);
        Vector3 c = Vector3.Lerp(w, m, 0.55f) + p.Normal * 0.012f;
        p.Vel = Vector3.Lerp(p.Vel, (c - p.Centre) / dt, 1f - Mathf.Exp(-dt / 0.06f));
        p.LastCentre = p.Centre;
        p.Centre = c;
        float sum = 0f;
        int k = 0;
        for (int i = 0; i < 5; i++)
        {
            if (p.Tips[i] == null) continue;
            Vector3 was = p.TipPos[i];
            p.TipPos[i] = p.Tips[i].position;
            float udt = Mathf.Max(Time.unscaledDeltaTime, 1e-3f);
            Vector3 v = p.TrackedFrames > 1 ? (p.TipPos[i] - was) / udt : Vector3.zero;
            p.TipVel[i] = Vector3.Lerp(p.TipVel[i], v, 0.6f); // light smoothing: a flick lasts 3-6 frames
            if (i >= 2)
            {
                sum += Vector3.Distance(p.TipPos[i], w);
                k++;
            }
        }
        p.Curl = k >= 2 ? sum / k : 1f;
        p.Pinching = p.Tips[0] != null && p.Tips[1] != null && Vector3.Distance(p.TipPos[0], p.TipPos[1]) < 0.03f;
        p.Holding = grab != null && grab.Holding(p.Hand);
    }

    // ------------------------------------------------------------------------------------------ the platform

    void Platform(Palm p, float dt)
    {
        float now = Time.unscaledTime;
        PruneRiders(p);
        if (!p.Tracked || p.Normal.y < 0f)
        {
            if (p.Riders.Count > 0) DropAll(p, p.Tracked ? "the palm turned over" : "the hand lost", false);
            p.PlatformSince = -1f;
            return;
        }
        bool open = p.Curl > openCurlM;
        bool up = p.Normal.y > palmUpMinY;
        float speed = p.Vel.magnitude;
        if (p.Riders.Count > 0)
        {
            if (p.Curl < fistCurlM)
            {
                Squish(p);
                return;
            }
            if (speed > flingMps)
            {
                DropAll(p, $"FLUNG at {speed:F2} m/s", true);
                return;
            }
        }
        bool platform = open && up && !p.Pinching && !p.Holding;
        if (platform && p.PlatformSince < 0f) p.PlatformSince = now;
        if (!platform) p.PlatformSince = -1f;
        if (platform != p.WasPlatform)
        {
            p.WasPlatform = platform;
            if (platform) Debug.Log($"[GOLIATH palm] {p.Name} t={now:F2}: the open palm is ground (normal {p.Normal.y:F2} up, curl {p.Curl * 100f:F1} cm) at {p.Centre.ToString("F2")}");
        }
        // scoop: level, palm up, swept along the floor through a cluster
        Vector3 hv = new Vector3(p.Vel.x, 0f, p.Vel.z);
        if (open && p.Normal.y > 0.6f && !p.Holding && hv.magnitude > scoopMps && p.Riders.Count < maxRiders) Scoop(p);
        else if (platform && now - p.PlatformSince > 0.25f && speed < stillMps && now >= p.NextStep && p.Riders.Count < maxRiders) StepOn(p, now);
        Ride(p, dt);
    }

    bool Free(Ghost g) => g != null && g.Alive && !g.Held && !g.Riding && !g.Flying && g.OnGround && !g.Trapped && !g.Entombed &&
                          !g.Burrowing && !g.Airborne && !(g.Smug && !g.Flickering);

    void StepOn(Palm p, float now)
    {
        IReadOnlyList<Ghost> live = factory.Live;
        Ghost best = null;
        float bd = stepReachM;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!Free(g)) continue;
            Vector3 feet = g.transform.position;
            float below = p.Centre.y - feet.y;
            if (below < -0.04f || below > 0.2f) continue;
            float d = Flat(feet - p.Centre);
            if (d >= bd) continue;
            bd = d;
            best = g;
        }
        if (best == null) return;
        p.NextStep = now + stepEveryS;
        Mount(p, best, "steps onto");
    }

    void Scoop(Palm p)
    {
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count && p.Riders.Count < maxRiders; i++)
        {
            Ghost g = live[i];
            if (!Free(g)) continue;
            Vector3 feet = g.transform.position;
            float above = p.Centre.y - feet.y;
            if (above < -0.03f || above > Mathf.Max(0.1f, 0.6f * g.HeightM)) continue;
            if (Flat(g.Centre - p.Centre) > g.VisualHalfWidth + 0.05f) continue;
            Mount(p, g, "is SCOOPED up by");
            scoops++;
        }
    }

    void Mount(Palm p, Ghost g, string how)
    {
        Vector3 rel = g.transform.position - p.Centre;
        var r = new Rider
        {
            G = g,
            Uv = Clamp(new Vector2(Vector3.Dot(rel, p.Across), Vector3.Dot(rel, p.Along)), 0.6f),
            HopT = 0f,
            HopFrom = g.transform.position,
            NextGoal = Time.unscaledTime + Random.Range(0.8f, 2f),
        };
        r.Goal = r.Uv;
        g.Mount();
        p.Riders.Add(r);
        mounts++;
        Debug.Log($"[GOLIATH palm] {p.Name} t={Time.unscaledTime:F2}: {g.name} {how} the palm ({p.Riders.Count} on it, {mounts} mounts / {scoops} scooped this launch); " +
                  $"palm {p.Centre.ToString("F2")}, {Vector3.Distance(p.Centre, factory.HeadWorld):F2} m from the eye");
        if (factory.Voices != null) factory.Voices.Play(Sfx.Scuff, g.transform.position, 0.5f, 1.3f);
    }

    Vector2 Clamp(Vector2 uv, float k) => new Vector2(Mathf.Clamp(uv.x, -palmExtent.x * k, palmExtent.x * k),
                                                      Mathf.Clamp(uv.y, palmExtent.y * k, palmExtent.z * k));

    bool Outside(Vector2 uv, float m) => uv.x < -palmExtent.x - m || uv.x > palmExtent.x + m || uv.y < palmExtent.y - m || uv.y > palmExtent.z + m;

    /// <summary>The riders, in the palm's frame: amble or slide, then placed (feet on the skin, standing along the
    /// palm's normal, facing the eye). Off the edge: the fall.</summary>
    void Ride(Palm p, float dt)
    {
        if (p.Riders.Count == 0) return;
        float tilt = Vector3.Angle(p.Normal, Vector3.up);
        bool slide = tilt > slideDeg;
        Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, p.Normal);
        Vector2 dh = new Vector2(Vector3.Dot(downhill, p.Across), Vector3.Dot(downhill, p.Along));
        Vector3 eye = factory.HeadWorld;
        for (int i = p.Riders.Count - 1; i >= 0; i--)
        {
            Rider r = p.Riders[i];
            Vector2 before = r.Uv;
            if (slide)
            {
                if (!r.Sliding)
                {
                    r.Sliding = true;
                    Debug.Log($"[GOLIATH palm] {p.Name} t={Time.unscaledTime:F2}: {r.G.name} STUMBLES: the palm tilts {tilt:F0} deg");
                }
                r.Slide += dh * (9.81f * 0.55f * dt);
                r.Uv += r.Slide * dt;
            }
            else
            {
                r.Sliding = false;
                r.Slide = Vector2.Lerp(r.Slide, Vector2.zero, 1f - Mathf.Exp(-dt / 0.1f));
                if (Time.unscaledTime >= r.NextGoal)
                {
                    r.NextGoal = Time.unscaledTime + Random.Range(1.5f, 3f);
                    r.Goal = Clamp(new Vector2(Random.Range(-1f, 1f) * palmExtent.x, Random.Range(palmExtent.y, palmExtent.z)), 0.7f);
                }
                r.Uv = Vector2.MoveTowards(r.Uv, r.Goal, ambleMps * dt) + r.Slide * dt;
                // two riders never stand in each other
                for (int j = 0; j < p.Riders.Count; j++)
                {
                    if (j == i) continue;
                    Vector2 d = r.Uv - p.Riders[j].Uv;
                    float minD = 0.8f * (r.G.VisualHalfWidth + p.Riders[j].G.VisualHalfWidth);
                    if (d.sqrMagnitude < minD * minD && d.sqrMagnitude > 1e-8f) r.Uv += d.normalized * (minD - d.magnitude) * 0.5f;
                }
                r.Uv = Clamp(r.Uv, 1f);
            }
            if (Outside(r.Uv, 0.01f))
            {
                Vector3 off = p.Across * r.Slide.x + p.Along * r.Slide.y;
                Debug.Log($"[GOLIATH palm] {p.Name} t={Time.unscaledTime:F2}: {r.G.name} SLIDES OFF the edge (tilt {tilt:F0} deg) and falls, unhurt");
                r.G.Dismount(p.Vel + off, false);
                p.Riders.RemoveAt(i);
                continue;
            }
            Vector3 feet = p.Centre + p.Across * r.Uv.x + p.Along * r.Uv.y;
            if (r.HopT < 1f)
            {
                r.HopT = Mathf.Min(1f, r.HopT + dt / 0.25f);
                float k = r.HopT;
                feet = Vector3.Lerp(r.HopFrom, feet, k) + Vector3.up * (4f * k * (1f - k) * 0.06f);
            }
            Vector3 face = Vector3.ProjectOnPlane(eye - feet, p.Normal);
            if (face.sqrMagnitude < 1e-6f) face = p.Along;
            r.G.RideAt(feet, Quaternion.LookRotation(face.normalized, p.Normal), (r.Uv - before).magnitude);
        }
    }

    void PruneRiders(Palm p)
    {
        for (int i = p.Riders.Count - 1; i >= 0; i--)
            if (p.Riders[i].G == null || !p.Riders[i].G.Alive || !p.Riders[i].G.Riding) p.Riders.RemoveAt(i);
    }

    void DropAll(Palm p, string why, bool flung)
    {
        int n = p.Riders.Count;
        for (int i = 0; i < n; i++)
        {
            Rider r = p.Riders[i];
            Vector3 v = p.Vel;
            if (flung) v = Quaternion.AngleAxis(Random.Range(-15f, 15f), Vector3.up) * v * Random.Range(0.85f, 1.1f);
            r.G.Dismount(v, flung);
        }
        p.Riders.Clear();
        Debug.Log($"[GOLIATH palm] {p.Name} t={Time.unscaledTime:F2}: {n} rider(s) off the palm: {why}" +
                  (flung ? " (thrown: 1 damage on landing)" : " (they fall, unhurt)"));
    }

    void Squish(Palm p)
    {
        killBuf.Clear();
        for (int i = 0; i < p.Riders.Count; i++) killBuf.Add(p.Riders[i].G);
        Vector3 at = p.Centre;
        Debug.Log($"[GOLIATH palm] {p.Name} t={Time.unscaledTime:F2}: the hand closes to a fist ({p.Curl * 100f:F1} cm) round {killBuf.Count} rider(s): SQUISH, one burst");
        p.Riders.Clear();
        if (factory.Voices != null)
        {
            for (int i = 0; i < killBuf.Count; i++) factory.Voices.Silence(killBuf[i]);
            factory.Voices.Play(Sfx.Pop, at, 1f, 1f);
        }
        if (game != null) game.InstantKills(killBuf, true);
        else for (int i = 0; i < killBuf.Count; i++) killBuf[i].Kill();
    }

    /// <summary>Brief 39, HandSmash/GhostGrab: this ghost stands on a palm (a ride is not a carry).</summary>
    public bool OnPalm(Ghost g) => g != null && g.Riding;

    // ------------------------------------------------------------------------------------------ the dents

    void Dents()
    {
        touchedNow.Clear();
        IReadOnlyList<Ghost> live = factory.Live;
        for (int pi = 0; pi < palms.Count; pi++)
        {
            Palm p = palms[pi];
            if (!p.Tracked) continue;
            Vector3 w = p.Synthetic ? p.Centre : p.Wrist.position;
            for (int i = 0; i < live.Count; i++)
            {
                Ghost g = live[i];
                if (!g.Alive) continue;
                float reach = 0.25f + g.HeightM;
                if ((g.Centre - w).sqrMagnitude > reach * reach) continue;
                if (p.Hand != null && grab != null && grab.HeldBy(p.Hand, g)) continue;
                if (g.Riding && RidesOn(p, g)) continue;
                float rad = bodyRadiusK * g.HeightM;
                if (!p.Synthetic)
                    for (int t = 0; t < 5; t++)
                        if (p.Tips[t] != null) Press(g, p.TipPos[t], tipRadiusM, rad, p.Name, t);
                if (!p.Synthetic && p.TrackedFrames >= 4 && !p.Holding) Flicks(p, g, rad);
                Press(g, p.Centre, palmRadiusM, rad, p.Name, 5);
                // Brief 44 (the founder: "the ghost go through my hands, there should be collision control"): the hand is
                // solid. A hand moving slowly into a free ghost meets its visual bounds and pushes it out: the palm and the
                // middle, ring and little tips (the thumb and index only dent: they are the pinch, and a pushed ghost
                // would slide out of every grasp). A fast hand is a slap or a squash (HandSmash), never a shove.
                if (!p.Pinching && !p.Holding && p.Vel.magnitude < blockMaxMps)
                {
                    if (!p.Synthetic)
                        for (int t = 2; t < 5; t++)
                            if (p.Tips[t] != null) Block(g, p.TipPos[t], tipRadiusM, p.Name, t);
                    Block(g, p.Centre, palmRadiusM, p.Name, 5);
                }
            }
        }
        for (int s = 0; s < soakTips.Count; s++)
            for (int i = 0; i < live.Count; i++)
                if (live[i].Alive) Press(live[i], soakTips[s], tipRadiusM, bodyRadiusK * live[i].HeightM, "soak", 1);
        touchedLast.Clear();
        foreach (Ghost g in touchedNow) touchedLast.Add(g);
    }

    static readonly string[] PointNames = { "thumb tip", "index tip", "middle tip", "ring tip", "little tip", "palm" };

    // ------------------------------------------------------------------------------------------ brief 57: the flick

    [Header("Brief 57: the flick hurts")]
    [Tooltip("A fingertip faster than this, moving into a ghost's body, flicks it: 1 damage and a knockback.")]
    [SerializeField] float flickMps = 0.9f;
    [Tooltip("A fingertip this fast flicks even when the whole hand moves with it (a swat with one finger).")]
    [SerializeField] float flickFastMps = 1.5f;
    [SerializeField] float flickReachM = 0.012f;   // skin: the fingertip counts this far outside the body sphere
    [SerializeField] float flickEveryS = 0.35f;    // one flick per ghost per this
    readonly Dictionary<Ghost, float> flickedAt = new Dictionary<Ghost, float>();

    /// <summary>Brief 57: any fingertip of this hand flicked into g. An open hand moving at slap speed is left to the slap
    /// (HandSmash kills it outright: the mosquito slap is never downgraded to a flick).</summary>
    void Flicks(Palm p, Ghost g, float rad)
    {
        if (!g.Alive || g.Held || g.Trapped || g.Entombed || g.Riding || g.Burrowing) return;
        if (p.Curl > 0.12f && p.Vel.magnitude >= 1.0f) return; // the slap's
        float now = Time.unscaledTime;
        if (flickedAt.TryGetValue(g, out float last) && now - last < flickEveryS) return;
        // the grasp is never downgraded to a flick: a thumb and index closing on it (under 4 cm) are a pinch, and a reaching
        // hand needs a real finger snap (the tip fast against the palm) or a very fast tip before it counts as a flick
        bool pinchy = p.Tips[0] != null && p.Tips[1] != null && Vector3.Distance(p.TipPos[0], p.TipPos[1]) < 0.04f;
        for (int t = 0; t < 5; t++)
        {
            if (p.Tips[t] == null) continue;
            if (pinchy && t <= 1) continue;
            Vector3 v = p.TipVel[t];
            float sp = v.magnitude;
            float rel = (v - p.Vel).magnitude;
            if (rel < flickMps && sp < flickFastMps) continue;
            Vector3 tip = p.TipPos[t];
            Vector3 toG = g.Centre - tip;
            float d = toG.magnitude;
            if (d > rad + tipRadiusM + flickReachM) continue;
            if (Vector3.Dot(v, toG) <= 0f && d > rad * 0.5f) continue; // moving away from it: not a flick into it
            flickedAt[g] = now;
            if (flickedAt.Count > 64) PruneFlicks(now);
            if (game != null) game.FlickHit(g, tip, v, $"{p.Name} {PointNames[t]}");
            return;
        }
    }

    void PruneFlicks(float now)
    {
        var stale = new List<Ghost>();
        foreach (var kv in flickedAt) if (kv.Key == null || now - kv.Value > 2f) stale.Add(kv.Key);
        foreach (Ghost g in stale) flickedAt.Remove(g);
    }

    /// <summary>Brief 57 soak: a synthetic fingertip flicked at 2 m/s through n free ghosts in turn (the same gate the
    /// tracked fingertips take). PASSED when every flick landed: 1 damage (or the kill) and the knockback.</summary>
    public IEnumerator SoakFlick(int n)
    {
        int ok = 0, tried = 0;
        float t0 = Time.unscaledTime;
        while (tried < n && Time.unscaledTime - t0 < 120f)
        {
            Ghost g = null;
            float best = float.MaxValue;
            Vector3 eye = factory.HeadWorld;
            IReadOnlyList<Ghost> live = factory.Live;
            for (int i = 0; i < live.Count; i++)
            {
                Ghost c = live[i];
                if (!c.Alive || c.Held || c.Trapped || c.Entombed || c.Riding || c.Burrowing || c.Smug) continue;
                if (flickedAt.TryGetValue(c, out float la) && Time.unscaledTime - la < flickEveryS) continue;
                float dd = (c.Centre - eye).sqrMagnitude;
                if (dd < best) { best = dd; g = c; }
            }
            if (g == null) { yield return new WaitForSecondsRealtime(0.5f); continue; }
            tried++;
            int hp0 = g.Hp, flicks0 = GameManager.Flicks;
            Vector3 from0 = g.transform.position;
            float rad = bodyRadiusK * g.HeightM;
            Vector3 side = Vector3.Cross(Vector3.up, (g.Centre - eye).normalized).normalized;
            Vector3 dir = side;
            // the fingertip sweeps through the body in 4 frames at 2 m/s
            bool hit = false;
            for (int f = 0; f < 6 && g != null; f++)
            {
                Vector3 tip = g.Centre - dir * (rad + 0.02f) + dir * (f * 2f * 0.011f);
                var fake = new Palm { Name = "soak", Curl = 0.08f, Tracked = true };
                fake.Tips[1] = transform; // non-null: the loop reads TipPos/TipVel only
                fake.TipPos[1] = tip;
                fake.TipVel[1] = dir * 2f;
                Flicks(fake, g, rad);
                if (GameManager.Flicks > flicks0) { hit = true; break; }
                yield return null;
            }
            yield return new WaitForSecondsRealtime(0.35f);
            bool hurt = g == null || !g.Alive || g.Hp < hp0;
            float moved = g != null ? Vector3.Distance(from0, g.transform.position) : 0f;
            if (hit && hurt) ok++;
            Debug.Log($"[GOLIATH flick] SOAK {tried}/{n}: {(g != null ? g.name : "a ghost")} {(hit ? "flicked" : "NOT flicked")}: hp {hp0} -> " +
                      $"{(g != null && g.Alive ? g.Hp.ToString() : "dead")}, knocked {moved * 100f:F1} cm {(hit && hurt ? "OK" : "FAILED")}");
            yield return new WaitForSecondsRealtime(0.6f);
        }
        Debug.Log($"[GOLIATH flick] SOAK {(ok == n ? "PASSED" : "FAILED")}: {ok}/{n} flicks hurt their ghost " +
                  $"({GameManager.Flicks} flicks, {GameManager.FlickKills} of them kills, since launch)");
    }

    [Header("Brief 44: the hand is solid")]
    [Tooltip("A hand slower than this pushes ghosts out of it; faster is a slap or a squash.")]
    [SerializeField] float blockMaxMps = 0.6f;
    float nextBlockLog;
    /// <summary>Brief 44: shoves since launch (the soak's evidence).</summary>
    public static int Blocks;

    /// <summary>Brief 44: the sphere (at, r) against the ghost's visual bounds: inside or touching, the ghost moves out of it
    /// along the shortest way (the box's nearest face; outside, straight away from the point). What you see is what blocks.</summary>
    void Block(Ghost g, Vector3 at, float r, string hand, int point)
    {
        if (g.Held || g.Riding || g.Trapped || g.Entombed || g.Latched || g.Snapping) return;
        Bounds b = g.VisualBounds;
        Vector3 q = b.ClosestPoint(at);
        Vector3 d = q - at;
        float dist = d.magnitude;
        Vector3 push;
        if (dist > 1e-5f)
        {
            if (dist >= r) return;
            push = d / dist * (r - dist);
        }
        else
        {
            // the point is inside the box: out through the nearest face
            Vector3 lo = at - b.min, hi = b.max - at;
            float m = lo.x; push = new Vector3(lo.x + r, 0f, 0f);
            if (hi.x < m) { m = hi.x; push = new Vector3(-(hi.x + r), 0f, 0f); }
            if (lo.z < m) { m = lo.z; push = new Vector3(0f, 0f, lo.z + r); }
            if (hi.z < m) { m = hi.z; push = new Vector3(0f, 0f, -(hi.z + r)); }
            if (lo.y < m) { m = lo.y; push = new Vector3(0f, lo.y + r, 0f); }
            if (hi.y < m) { push = new Vector3(0f, -(hi.y + r), 0f); }
        }
        g.Shove(push, hand + " " + PointNames[point]);
        Blocks++;
        float now = Time.unscaledTime;
        if (now >= nextBlockLog)
        {
            nextBlockLog = now + 1f;
            Debug.Log($"[GOLIATH touch] {hand} t={now:F2}: {PointNames[point]} BLOCKS {g.name}: {push.magnitude * 100f:F1} cm out of the hand " +
                      $"({g.Where}); the hand is solid ({Blocks} blocks so far)");
        }
    }

    /// <summary>Brief 44 soak: a synthetic slow palm pushed into a free ghost's middle for 1 s: it must end outside the palm.</summary>
    public IEnumerator Soak44Block(Ghost g)
    {
        if (g == null) yield break;
        Vector3 eye = factory.HeadWorld;
        Vector3 start = g.Centre + (eye - g.Centre).normalized * (g.VisualHalfWidth + palmRadiusM + 0.03f);
        Vector3 goal = g.Centre;
        int before = Blocks;
        float t0 = Time.unscaledTime;
        float minGap = float.MaxValue;
        Vector3 from0 = g.transform.position;
        while (Time.unscaledTime - t0 < 1.2f && g != null && g.Alive)
        {
            float k = Mathf.Clamp01((Time.unscaledTime - t0) / 1f);
            Vector3 at = Vector3.Lerp(start, goal, k);
            Block(g, at, palmRadiusM, "soak palm", 5);
            Press(g, at, palmRadiusM, bodyRadiusK * g.HeightM, "soak palm", 5);
            float gap = Ghost.BoxDistance(g.VisualBounds, at);
            if (k >= 1f) minGap = Mathf.Min(minGap, gap);
            yield return null;
        }
        if (g == null) yield break;
        float moved = Vector3.Distance(from0, g.transform.position);
        bool pass = Blocks > before && minGap > palmRadiusM * 0.5f;
        Debug.Log($"[GOLIATH b44] SOAK hand collision {(pass ? "PASSED" : "FAILED")}: a slow synthetic palm pushed into {g.name}'s middle: " +
                  $"{Blocks - before} blocks, the ghost moved {moved * 100f:F1} cm, the palm ends {minGap * 100f:F1} cm off its visual bounds (never inside)");
    }

    void Press(Ghost g, Vector3 at, float pr, float rad, string hand, int point)
    {
        float pen = rad + pr - Vector3.Distance(at, g.Centre);
        if (pen <= 0f) return;
        float k = Mathf.Clamp01(pen / (fullDentK * rad));
        g.Dent(at, k);
        if (!touchedNow.Add(g)) return;
        float now = Time.unscaledTime;
        if (!touchedLast.Contains(g) && (!boopAt.TryGetValue(g, out float last) || now - last > boopEveryS))
        {
            boopAt[g] = now;
            if (factory.Voices != null)
                factory.Voices.Play(Sfx.Squelch, at, boopVolume, Mathf.Clamp(1.5f * 0.11f / Mathf.Max(g.HeightM, 0.03f), 1.1f, 2f));
            if (now >= nextDentLog)
            {
                nextDentLog = now + 1f;
                Debug.Log($"[GOLIATH touch] {hand} t={now:F2}: {PointNames[point]} presses {g.name}: dent {k:F2} ({pen * 100f:F1} cm into its " +
                          $"{rad * 100f:F1} cm body), boop; {(g.Held ? "held" : g.Riding ? "on a palm" : "free")}");
            }
        }
    }

    bool RidesOn(Palm p, Ghost g)
    {
        for (int i = 0; i < p.Riders.Count; i++)
            if (p.Riders[i].G == g) return true;
        return false;
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    // ------------------------------------------------------------------------------------------ brief 39 soak

    /// <summary>
    /// Brief 39, off-head (adb extra goliath_b39 1), in the Ready state with the three lures:
    /// 1. the glove proof: a synthetic hold 30 cm from the eye with two glove fingers (one behind the body, one
    ///    across its front at the bounds) for 8 s: the screenshot shows the body solid, the glove behind it;
    /// 2. the scoop: a synthetic open palm (glove material) sweeps level along the floor through the lures, then
    ///    rises to 32 cm ahead of the eye and holds still 7 s with its riders (the screenshot);
    /// 3. the dent: a glove fingertip pokes one rider for 1.5 s and withdraws (dent, boop, wobble);
    /// 4. the handful: a synthetic pinch takes the riders as one handful and throws it (the scatter).
    /// </summary>
    public void Soak39() => StartCoroutine(Soak());

    IEnumerator Soak()
    {
        GhostGrab.SoakNearM = 0.3f;
        GhostGrab.SoakHoldOnly = true;
        if (grab != null) grab.SoakHold(8f);
        Debug.Log("[GOLIATH palm] SOAK 39: 1/4 the glove proof: a synthetic hold 30 cm from the eye from t=6 s for 8 s");
        yield return new WaitForSeconds(17f);

        var p = new Palm { Name = "soak palm", Synthetic = true, Tracked = true, Curl = 0.17f, Right = true };
        palms.Add(p);
        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(disc.GetComponent<Collider>());
        disc.name = "Soak palm";
        if (GhostHands.Glove != null) disc.GetComponent<Renderer>().sharedMaterial = GhostHands.Glove;
        disc.transform.localScale = new Vector3(0.08f, 0.018f, 0.1f);
        var lures = new List<Ghost>();
        foreach (Ghost g in factory.Live) if (Free(g)) lures.Add(g);
        Vector3 head = factory.HeadWorld;
        lures.Sort((a, b) => Vector3.SignedAngle(Vector3.forward, a.transform.position - head, Vector3.up)
                     .CompareTo(Vector3.SignedAngle(Vector3.forward, b.transform.position - head, Vector3.up)));
        Debug.Log($"[GOLIATH palm] SOAK 39: 2/4 the scoop: a synthetic palm sweeps the floor through {lures.Count} free ghost(s)");
        // the path: just before the first, through each in turn, at 0.5 m/s, level, the skin 1 cm over the floor
        var path = new List<Vector3>();
        for (int i = 0; i < lures.Count && i < 3; i++)
        {
            Vector3 q = lures[i].transform.position + Vector3.up * 0.01f;
            if (i == 0) path.Add(q + (q - head).normalized * -0.15f);
            path.Add(q);
        }
        Vector3 at = path.Count > 0 ? path[0] : head + Vector3.forward * 0.4f;
        Place(p, disc, at, Vector3.up, 0f, 0.016f);
        for (int s = 1; s < path.Count; s++)
        {
            Vector3 a = path[s - 1], b = path[s];
            float len = Vector3.Distance(a, b);
            for (float t = 0f; t < len; t += 0.5f * Time.deltaTime)
            {
                Place(p, disc, Vector3.Lerp(a, b, t / len), Vector3.up, 0.5f, Time.deltaTime);
                yield return null;
            }
            at = b;
        }
        // rise to 32 cm ahead of the eye, 12 cm below its line, then hold still
        Transform eye = Camera.main != null ? Camera.main.transform : null;
        Vector3 fwd = eye != null ? Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized : Vector3.forward;
        Vector3 show = (eye != null ? eye.position : head) + fwd * 0.32f - Vector3.up * 0.12f;
        Vector3 from = at;
        for (float t = 0f; t < 1.4f; t += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, t / 1.4f);
            Place(p, disc, Vector3.Lerp(from, show, k), Vector3.up, 0.25f, Time.deltaTime);
            yield return null;
        }
        Debug.Log($"[GOLIATH palm] SOAK 39: the palm holds still 32 cm ahead of the eye with {p.Riders.Count} rider(s) (the screenshot, 7 s)");
        for (float t = 0f; t < 7f; t += Time.deltaTime)
        {
            Place(p, disc, show, Vector3.up, 0f, Time.deltaTime);
            yield return null;
        }
        Debug.Log($"[GOLIATH palm] SOAK palm {(p.Riders.Count >= 2 ? "PASSED" : "FAILED")}: {p.Riders.Count} ghost(s) stood on a still open palm 7 s");

        // 3. the dent
        Ghost target = p.Riders.Count > 0 ? p.Riders[0].G : null;
        GameObject tip = null;
        if (target != null)
        {
            Debug.Log($"[GOLIATH touch] SOAK 39: 3/4 the dent: a fingertip pokes {target.name}");
            tip = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(tip.GetComponent<Collider>());
            tip.name = "Soak fingertip";
            if (GhostHands.Glove != null) tip.GetComponent<Renderer>().sharedMaterial = GhostHands.Glove;
            tip.transform.localScale = Vector3.one * 0.018f;
            float peak = 0f;
            for (float t = 0f; t < 2.6f && target != null && target.Alive; t += Time.deltaTime)
            {
                Place(p, disc, show, Vector3.up, 0f, Time.deltaTime);
                Vector3 side = eye != null ? eye.right : Vector3.right;
                float rad = bodyRadiusK * target.HeightM;
                // in 0.5 s from 3 cm off the body to 45% of the body radius in, held 1.5 s, out in 0.3 s
                float depth = t < 0.5f ? Mathf.Lerp(-0.03f, 0.45f * rad, t / 0.5f) : t < 2f ? 0.45f * rad : Mathf.Lerp(0.45f * rad, -0.05f, (t - 2f) / 0.3f);
                Vector3 pt = target.Centre + side * (rad + tipRadiusM - depth);
                tip.transform.position = pt;
                soakTips.Clear();
                soakTips.Add(pt);
                peak = Mathf.Max(peak, target.Dented);
                if (t > 1.2f && t - Time.deltaTime <= 1.2f)
                    Debug.Log($"[GOLIATH touch] SOAK 39: MID-DENT {target.name} dent {target.Dented:F2} (the screenshot)");
                yield return null;
            }
            soakTips.Clear();
            Destroy(tip);
            // the wobble back
            float minK = 0f;
            for (float t = 0f; t < 0.8f; t += Time.deltaTime)
            {
                Place(p, disc, show, Vector3.up, 0f, Time.deltaTime);
                if (target != null) minK = Mathf.Min(minK, target.Dented);
                yield return null;
            }
            Debug.Log($"[GOLIATH touch] SOAK dent {(peak > 0.3f ? "PASSED" : "FAILED")}: {target.name} dented to {peak:F2}, sprang back through {minK:F2} (the wobble), alive {target.Alive}");
        }

        // 4. the handful: the riders are a cluster; one pinch takes them, a throw scatters them
        Debug.Log("[GOLIATH palm] SOAK 39: 4/4 the handful: one pinch on the riders, then a throw");
        Vector3 pinch = target != null && target.Alive ? target.Centre : show + Vector3.up * 0.05f;
        if (grab != null) yield return grab.SoakHandful(pinch); // the palm stays under them until the pinch plucks them
        palms.Remove(p);
        if (p.Riders.Count > 0) DropAll(p, "the soak palm goes", false);
        Destroy(disc);
        GhostGrab.SoakHoldOnly = false;
        Debug.Log("[GOLIATH palm] SOAK 39 done");
    }

    void Place(Palm p, GameObject disc, Vector3 centre, Vector3 normal, float speedHint, float dt)
    {
        Vector3 v = (centre - p.Centre) / Mathf.Max(dt, 1e-4f);
        p.Vel = Vector3.Lerp(p.Vel, v, 0.5f);
        p.Centre = centre;
        p.Normal = normal;
        Vector3 head = factory.HeadWorld;
        Vector3 along = Vector3.ProjectOnPlane(centre - head, normal);
        p.Along = along.sqrMagnitude > 1e-6f ? along.normalized : Vector3.forward;
        p.Across = Vector3.Cross(p.Normal, p.Along);
        p.Tracked = true;
        if (disc != null) disc.transform.SetPositionAndRotation(centre - normal * 0.009f, Quaternion.LookRotation(p.Along, p.Normal));
    }
}
