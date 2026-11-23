using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One ghost, one bestiary creature (hp 1-5; a flick is 1 damage, a hit that does not kill flashes and
/// pulses): marches straight at the head with a sideways drift (web waves.ts stepGhost),
/// walks with a bob and a lean (web horde.ts ghostMatrix), dies with the squash (web juice.ts
/// squashScale) and fades out while its particles rise. Built and owned by GhostFactory.
/// Positions are in the factory's Horde-local space (= world, the Horde sits at the origin).
/// A crawler (task 3.5) replaces the walk with a two-beat drag: reach (the front rears up about the
/// torn waist, the march creeps), then pull (the body pitches about the planted hands and surges
/// forward). Pure transforms on the rig-less mesh, no Animator.
/// Brief 19: it materialises (scale 0 to 1 over materialiseMs), can be held by GhostGrab (it struggles
/// at 4 Hz), and when released falls or flies under gravity; it takes 1 damage on landing when thrown
/// or held long enough. Brief 24: it walks on the room's colliders (RoomScene): a downward raycast every
/// groundProbeS steps it onto small rises and drops it off edges (a fall, unhurt); a forward raycast at
/// knee height climbs faces whose top is within climbMaxM, and walks around anything higher.
/// Brief 25: on the scene mesh the probes read each triangle's class and scene label: the ground probe
/// runs every 200 ms and the ghost follows slopes and walks down small drops; a climb turns its up to the
/// face normal and walks up the face; couch slows and sinks it, table speeds it, bed bounces it.
/// Sprinters burst and weave.
/// Brief 23: a creature with a WalkRig walks on its legs (WalkLegs.Stride, the phase locked to the
/// distance walked) and kicks when held, flying or climbing (WalkLegs.Flail); in pinch range it pulses
/// with the grab glow.
/// </summary>
public class Ghost : MonoBehaviour
{
    GhostFactory f;
    Transform body;
    Renderer rend;
    Color[] colours;
    int hp;
    float size;
    float meshK;
    float heightK;
    float hitMs = -1f;
    float bx;
    float by;
    float bz;
    float phase;
    float age;
    float speed;
    float bobT;
    float dyingMs = -1f;
    bool crawler;
    float crawlT;
    float spawnMs;
    float probeT;
    float groundT;
    bool climbing;
    float climbTop = float.NegativeInfinity;
    float mountLeft;
    float detourT;
    float detourSign = 1f;
    Vector3 holdPoint;
    bool flying;
    bool thrown;
    bool hurtOnLand;
    Vector3 vel;
    readonly HashSet<Ghost> thrownHits = new HashSet<Ghost>();
    WalkLegs legs;
    float gaitU;
    float flashK;
    float grabbableAt = -1f;
    Vector3 lastPaint = new Vector3(-1f, -1f, -1f);
    float groundTarget;
    SurfaceLabel ground = SurfaceLabel.None;
    float sinkY = 1f;
    Vector3 climbNormal = Vector3.back;
    Vector3 climbFwd = Vector3.up;

    /// <summary>Brief 25: bursts (sprintBurstS at sprintMul, sprintPauseS standing) and a weave on the heading.</summary>
    public bool Sprinter { get; set; }
    /// <summary>Brief 25: the scene label of the surface under the feet at the last ground probe.</summary>
    public SurfaceLabel GroundLabel => ground;

    public bool Alive => dyingMs < 0f;
    public bool Crawler => crawler;
    /// <summary>Hit and particle centre height relative to the soldier's (1.1 web units).</summary>
    public float HeightK => heightK;
    /// <summary>The record's size: scales the hit radius.</summary>
    public float Size => size;
    public int Hp => hp;
    public bool Held { get; private set; }
    /// <summary>In the air after a drop or a throw.</summary>
    public bool Flying => flying;
    /// <summary>Grumble corpus body (hood, blob, ...): Bestiary.BaseBody of the record's archetype.</summary>
    public string GrumbleBody { get; set; } = "any";
    /// <summary>World centre of the body: the hit, grab and particle point.</summary>
    public Vector3 Centre => transform.position + Vector3.up * CentreOffset;
    float CentreOffset => f.CentreHeight * f.WorldScale * heightK;
    /// <summary>World height of the whole body, about twice the centre height.</summary>
    public float HeightM => 2f * CentreOffset;

    public void Init(GhostFactory factory, Transform bodyTransform, Renderer bodyRenderer, Color[] slotColours,
                     Vector3 local, float marchSpeed, float driftPhase, float bobOffset, bool crawls,
                     int hitPoints, float sizeK, float meshScaleK, float hitHeightK, WalkLegs walkLegs = null)
    {
        legs = walkLegs;
        rend = bodyRenderer;
        colours = slotColours;
        hp = hitPoints;
        size = sizeK;
        meshK = meshScaleK;
        heightK = hitHeightK;
        crawler = crawls;
        crawlT = bobOffset;
        f = factory;
        body = bodyTransform;
        bx = local.x;
        by = local.y;
        bz = local.z;
        speed = marchSpeed;
        phase = driftPhase;
        detourSign = driftPhase < Mathf.PI ? 1f : -1f;
        bobT = bobOffset;
        transform.localPosition = new Vector3(bx, by, bz);
        groundTarget = by;
        FaceHead(bx, bz);
        Pose(Vector3.zero);
        Repaint(1f);
    }

    /// <summary>Brief 25: materialise tilted to the surface it crawls out of (the walkable triangle's
    /// normal); the first step of the march stands it upright.</summary>
    public void SpawnOn(Vector3 up)
    {
        if (up.sqrMagnitude < 1e-6f) return;
        transform.localRotation = Quaternion.FromToRotation(Vector3.up, up.normalized) * transform.localRotation;
    }

    /// <summary>GhostGrab, every frame a free hand's pinch point is in range: start or keep the glow.</summary>
    public void MarkGrabbable()
    {
        grabbableAt = Time.unscaledTime;
    }

    /// <summary>Distance from p to the body's axis (ankle to crown), metres: a pinch on the head, the
    /// torso or the legs all count, not only one near the centre.</summary>
    public float DistanceTo(Vector3 p)
    {
        Vector3 a = transform.position + Vector3.up * (0.1f * HeightM);
        Vector3 b = transform.position + Vector3.up * (0.9f * HeightM);
        Vector3 d = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-8f));
        return Vector3.Distance(p, a + t * d);
    }

    /// <summary>The grab glow: pulses while marked, fades out grabGlowFadeS after the last mark.</summary>
    float GlowK()
    {
        if (grabbableAt < 0f || Held) return 0f;
        float since = Time.unscaledTime - grabbableAt;
        float fade = 1f - Mathf.Clamp01((since - 0.05f) / f.GrabGlowFadeS);
        if (fade <= 0f)
        {
            grabbableAt = -1f;
            return 0f;
        }
        return fade * (0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * Time.unscaledTime / f.GrabGlowPulseS));
    }

    /// <summary>Paint only when the fade, the hit flash or the glow changed.</summary>
    void Repaint(float alphaK)
    {
        Vector3 now = new Vector3(alphaK, flashK, GlowK());
        if (now == lastPaint) return;
        lastPaint = now;
        f.Paint(rend, colours, now.x, now.y, now.z);
    }

    /// <summary>One flick's damage. True when it killed (the caller scores it); else flash and pulse.</summary>
    public bool Hit()
    {
        if (!Alive) return false;
        hp--;
        if (hp <= 0)
        {
            Kill();
            return true;
        }
        hitMs = 0f;
        return false;
    }

    /// <summary>Start the death. Idempotent.</summary>
    public void Kill()
    {
        if (Alive) dyingMs = 0f;
        Held = false;
        flying = false;
    }

    /// <summary>GhostGrab: the pinch closed on this ghost.</summary>
    public void Grab(Vector3 worldCentre)
    {
        if (!Alive) return;
        Held = true;
        flying = false;
        spawnMs = f.MaterialiseMs; // a half-materialised ghost is whole once it is in your fingers
        holdPoint = worldCentre;
    }

    /// <summary>GhostGrab, every frame while held: where the pinch midpoint is.</summary>
    public void HoldAt(Vector3 worldCentre)
    {
        holdPoint = worldCentre;
    }

    /// <summary>GhostGrab: the pinch opened. velocity zero = a drop; else a throw. hurts: 1 damage on landing.</summary>
    public void Drop(Vector3 worldVelocity, bool isThrow, bool hurts = true)
    {
        if (!Held) return;
        Held = false;
        flying = true;
        thrown = isThrow;
        hurtOnLand = hurts;
        vel = isThrow ? worldVelocity : Vector3.zero;
        thrownHits.Clear();
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); // web main loop caps dt at 50 ms
        bobT += dt;
        if (!Alive)
        {
            dyingMs += dt * 1000f;
            if (!f.SquashScale(dyingMs, out Vector3 squash, out float alphaK))
            {
                f.Release(this);
                return;
            }
            Pose(squash);
            flashK = 0f;
            Repaint(alphaK);
            return;
        }
        if (Held)
        {
            Struggle();
            Repaint(1f);
            return;
        }
        if (flying)
        {
            Fly(dt);
            Repaint(1f);
            return;
        }
        if (spawnMs < f.MaterialiseMs)
        {
            spawnMs += dt * 1000f;
            Pose(Vector3.one * Mathf.Clamp01(spawnMs / f.MaterialiseMs));
            Repaint(1f);
            return;
        }
        if (crawler) crawlT += dt;
        March(dt);
        Vector3 pulse = HitPulse(dt);
        pulse.y *= sinkY; // brief 25: sunk into a couch cushion
        Pose(pulse);
        Repaint(1f);
    }

    /// <summary>The non-lethal hit: squash toward hitSquash and back, white flash fading, over hitFlashMs.</summary>
    Vector3 HitPulse(float dt)
    {
        if (hitMs < 0f) return Vector3.one;
        hitMs += dt * 1000f;
        float k = 1f - hitMs / f.HitFlashMs;
        if (k <= 0f)
        {
            hitMs = -1f;
            flashK = 0f;
            return Vector3.one;
        }
        flashK = k;
        float xz = 1f + (f.HitSquashXZ - 1f) * k;
        return new Vector3(xz, 1f + (f.HitSquashY - 1f) * k, xz);
    }

    void March(float dt)
    {
        age += dt;
        Vector3 head = f.HeadLocal;
        float s = f.WorldScale;
        float reach = crawler ? f.CrawlerReachM : f.ReachM;
        Vector3 before = transform.localPosition;
        float dx = head.x - bx;
        float dz = head.z - bz;
        float d = Mathf.Max(Mathf.Sqrt(dx * dx + dz * dz), 1e-6f);
        bool reached = d <= reach;
        Vector2 toHead = new Vector2(dx / d, dz / d);
        if (detourT > 0f) detourT -= dt;
        // Detour: walk along the obstacle (90 degrees off the line to the player) until the way is clear.
        Vector2 heading = detourT > 0f ? new Vector2(-toHead.y, toHead.x) * detourSign : toHead;
        float speedK = f.LabelSpeedK(ground);
        if (Sprinter)
        {
            // Brief 25: burst, stand, burst; the heading weaves left and right.
            speedK *= Mathf.Repeat(age, f.SprintBurstS + f.SprintPauseS) < f.SprintBurstS ? f.SprintMul : 0f;
            if (detourT <= 0f) heading = Rotate(heading, f.SprintWeaveRad * Mathf.Sin(2f * Mathf.PI * f.SprintWeaveHz * age));
        }
        climbing = false;
        float climbed = 0f;
        if (climbTop > by + 1e-4f)
        {
            // Brief 25: up the face along its own slope, feet on the face.
            climbed = f.ClimbSpeedMps * dt;
            by += climbFwd.y * climbed;
            bx += climbFwd.x * climbed;
            bz += climbFwd.z * climbed;
            climbing = true;
            if (by >= climbTop - 1e-4f)
            {
                by = climbTop;
                groundTarget = by;
                climbTop = float.NegativeInfinity;
                mountLeft = f.MountM(HeightM); // over the lip before the ground probe may drop it again
                groundT = f.GroundProbeS;
            }
        }
        else if (!reached)
        {
            climbTop = float.NegativeInfinity;
            groundT -= dt;
            if (groundT <= 0f)
            {
                groundT = f.GroundProbeS;
                if (Ground(heading)) return; // walked off an edge: falling
            }
            probeT -= dt;
            if (probeT <= 0f)
            {
                probeT = f.ProbeIntervalS;
                Forward(heading);
            }
            if (climbTop <= by)
            {
                float step = Mathf.Min(speed * speedK * dt * (crawler ? CrawlSurge() : 1f), d - reach);
                bx += heading.x * step;
                bz += heading.y * step;
                if (mountLeft > 0f) mountLeft -= step;
                if (detourT <= 0f && d - step <= reach + 1e-6f) reached = true;
                // Brief 25: follow the probed ground (slopes, cushions, small steps) between probes.
                by = Mathf.MoveTowards(by, groundTarget, f.GroundFollowMps * dt);
            }
        }
        if (by < f.FloorY - 0.3f)
        {
            by = f.FloorY; // never under the floor: back onto it and keep walking
            groundTarget = by;
        }
        float drift = climbing ? 0f : f.DriftAmplitude * s * Mathf.Sin(age * f.DriftRadPerS + phase);
        float x = bx + (-toHead.y) * drift; // perpendicular to the heading
        float z = bz + toHead.x * drift;
        float stepPhase = legs != null ? 2f * Mathf.PI * gaitU : bobT * f.StepRate;
        float bounce = ground == SurfaceLabel.Bed && !climbing ? f.BedBounceK * HeightM * Mathf.Abs(Mathf.Sin(stepPhase)) : 0f;
        transform.localPosition = new Vector3(x, by + bounce, z);
        if (climbing) transform.localRotation = Quaternion.LookRotation(climbFwd, climbNormal);
        else FaceAlong(heading);
        sinkY = Mathf.MoveTowards(sinkY, climbing ? 1f : f.LabelSinkY(ground), dt / Mathf.Max(f.SurfaceBlendS, 1e-3f));
        if (legs != null)
        {
            // Distance-locked gait: one cycle per stride walked (or climbed), so the planted foot cannot skate.
            float moved = climbing ? climbed : new Vector2(x - before.x, z - before.z).magnitude;
            gaitU += moved / Mathf.Max(legs.StrideM(s * meshK, f.StrideLegs), 1e-4f);
        }
        if (reached) f.Reached(this);
    }

    static Vector2 Rotate(Vector2 v, float a)
    {
        float c = Mathf.Cos(a), sn = Mathf.Sin(a);
        return new Vector2(v.x * c - v.y * sn, v.x * sn + v.y * c);
    }

    /// <summary>
    /// Brief 25, every groundProbeS (200 ms): a raycast straight down from knee height onto the room,
    /// classified. A rise under the knee, or a drop of up to stepDownK of the body onto a surface this
    /// ghost can stand on (dot(n, up) over 0.7, crawlers 0.5), becomes the ground it follows; a deeper drop
    /// starts a fall under gravity, unhurt, with the walking speed carried forward. The surface's scene
    /// label (couch, table, bed) sets the speed, the sink and the bounce. True when it started falling.
    /// </summary>
    bool Ground(Vector2 heading)
    {
        if (mountLeft > 0f) return false;
        float h = HeightM;
        float knee = f.KneeK * h;
        RoomSurface g = f.GroundSurface(new Vector3(bx, by + knee, bz));
        float gy = g.Point.y;
        bool standable = g.Kind == SurfaceKind.Walkable || g.Normal.y > (crawler ? RoomScene.CrawlDot : RoomScene.WalkDot);
        if (standable) ground = g.Label;
        if (gy >= by - f.StepDownM || (standable && gy >= by - f.StepDownK * h))
        {
            groundTarget = Mathf.Min(gy, by + knee);
            return false;
        }
        flying = true;
        thrown = false;
        hurtOnLand = false;
        vel = new Vector3(heading.x, 0f, heading.y) * speed;
        thrownHits.Clear();
        return true;
    }

    /// <summary>
    /// Brief 25, every probeIntervalS: a raycast forward at knee height. A face this ghost cannot walk up
    /// (steeper than 45 degrees, crawlers 60), classified Climbable, with a walkable top within climbMaxM
    /// of the current ground, is climbed: the ghost's up turns to the face normal and it walks up the face,
    /// then across the top. An Obstacle face, or one with no top in reach, sends the ghost sideways around
    /// it (the other side if that way is blocked too).
    /// </summary>
    void Forward(Vector2 heading)
    {
        float h = HeightM;
        Vector3 dir = new Vector3(heading.x, 0f, heading.y);
        Vector3 origin = new Vector3(bx, by + f.KneeK * h, bz);
        float walkDot = crawler ? RoomScene.CrawlDot : RoomScene.WalkDot;
        if (!f.ForwardHit(origin, dir, f.BodyRadiusK * h + f.ProbeAheadM, walkDot, out RoomSurface face)) return;
        if (face.Kind != SurfaceKind.Obstacle && f.ClimbableTop(face.Point + dir * f.TopInsetM, by, out float top))
        {
            climbTop = top;
            Vector3 n = face.Normal;
            Vector3 up = Vector3.up - n * Vector3.Dot(Vector3.up, n); // up the face, in its plane
            if (up.sqrMagnitude < 1e-4f) up = Vector3.up;
            climbNormal = n;
            climbFwd = up.normalized;
            bx = face.Point.x + n.x * 0.01f; // feet on the face
            bz = face.Point.z + n.z * 0.01f;
            detourT = 0f;
            return;
        }
        if (detourT > 0f) detourSign = -detourSign; // that way is blocked too
        detourT = f.DetourS;
    }

    /// <summary>Held: dangle under the pinch, wiggle on all axes at struggleHz, jitter the rotation.</summary>
    void Struggle()
    {
        float w = 2f * Mathf.PI * f.StruggleHz * Time.time;
        float a = f.StruggleAmpM;
        Vector3 wiggle = new Vector3(Mathf.Sin(w) * a, Mathf.Sin(w + 2.1f) * a, Mathf.Sin(w + 4.2f) * a);
        transform.position = holdPoint - Vector3.up * CentreOffset + wiggle;
        Vector3 local = transform.localPosition;
        bx = local.x;
        by = local.y;
        bz = local.z;
        float j = f.StruggleDeg;
        Vector3 head = f.HeadLocal;
        float yaw = Mathf.Atan2(head.x - bx, head.z - bz) * Mathf.Rad2Deg;
        transform.localRotation = Quaternion.Euler(Mathf.Sin(w * 1.3f) * j, yaw + Mathf.Sin(w + 1f) * j, Mathf.Sin(w * 0.7f + 2f) * j);
        bobT += Time.deltaTime * 2f; // the legs kick twice as fast
        Pose(HitPulse(Mathf.Min(Time.deltaTime, 0.05f)));
    }

    /// <summary>Dropped or thrown: gravity, a tumble when thrown, 1 damage on landing.</summary>
    void Fly(float dt)
    {
        vel.y -= f.Gravity * dt;
        Vector3 p = transform.localPosition + vel * dt;
        RoomSurface below = f.GroundSurface(transform.localPosition + Vector3.up * 0.02f);
        float groundY = below.Point.y;
        if (thrown)
        {
            transform.localRotation *= Quaternion.Euler(f.ThrowTumbleDegPerS * dt, 0f, 0f);
            f.ThrowSweep(this, thrownHits);
        }
        if (p.y <= groundY)
        {
            p.y = groundY;
            flying = false;
            thrown = false;
            bx = p.x;
            by = groundY;
            bz = p.z;
            groundTarget = groundY;
            ground = below.Label; // brief 25: landed on a couch, a table, a bed, the floor
            probeT = 0f;
            groundT = f.GroundProbeS;
            mountLeft = 0f;
            climbTop = float.NegativeInfinity;
            transform.localPosition = p;
            FaceHead(p.x, p.z);
            if (hurtOnLand) f.Landed(this); // a fall off an edge, or a grab let straight go, is unhurt
            hurtOnLand = false;
            return;
        }
        transform.localPosition = p;
        Pose(HitPulse(dt));
    }

    void FaceHead(float x, float z)
    {
        Vector3 head = f.HeadLocal;
        float yaw = Mathf.Atan2(head.x - x, head.z - z) * Mathf.Rad2Deg;
        transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>Face the walking direction (the player, or along an obstacle on a detour).</summary>
    void FaceAlong(Vector2 heading)
    {
        float yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
        transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>web horde.ts ghostMatrix: bob on y (scaled by squash y), lean on x, roll on z, then scale.
    /// Climbing: upright, no bob, a fast scramble roll.</summary>
    void Pose(Vector3 squash)
    {
        if (crawler)
        {
            CrawlPose(squash); // brief 25: crawlers crawl up a face too (the root is turned onto it)
            return;
        }
        if (legs != null)
        {
            LegPose(squash);
            return;
        }
        float s = f.WorldScale;
        float step = bobT * f.StepRate;
        if (climbing)
        {
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(step * 2f) * f.RollSwingRad * 3f * Mathf.Rad2Deg);
            body.localScale = squash * s * meshK;
            return;
        }
        body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(step)) * f.BobHeight * s * size * squash.y, 0f);
        float lean = (f.LeanRad + Mathf.Sin(step) * f.LeanSwingRad) * Mathf.Rad2Deg;
        float roll = Mathf.Sin(step * 0.5f) * f.RollSwingRad * Mathf.Rad2Deg;
        body.localRotation = Quaternion.Euler(lean, 0f, roll);
        body.localScale = squash * s * meshK;
    }

    /// <summary>
    /// Brief 23, the legged walk. The hips drop by bobLegs at each double support (u 0.05 and 0.55, both
    /// feet down) and rise over the planted leg at mid-stance; the lean nods twice per cycle; the roll
    /// shifts the weight over the planted foot. Held, flying, climbing: upright and kicking.
    /// </summary>
    void LegPose(Vector3 squash)
    {
        float k = f.WorldScale * meshK;
        if (!Alive)
        {
            body.localScale = squash * k; // the death squash; the legs keep their last pose
            return;
        }
        if (Held || flying)
        {
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            body.localScale = squash * k;
            legs.Flail(bobT, f.FlailHz, f.FlailHipDeg, f.FlailKneeDeg, f.FlailArmDeg); // Struggle runs bobT at 3x
            return;
        }
        // Walking, or (brief 25) climbing: the root is turned onto the face, so the same stride walks up it.
        float u = Mathf.Repeat(gaitU, 1f);
        float leg = legs.Rig.LegLength * k;
        float drop = leg * (f.CrouchLegs + f.BobLegs * 0.5f * (1f + Mathf.Cos(4f * Mathf.PI * (u - 0.05f))));
        body.localPosition = new Vector3(0f, -drop * squash.y, 0f);
        float lean = (f.LeanRad + Mathf.Sin(4f * Mathf.PI * u) * f.LeanSwingRad) * Mathf.Rad2Deg;
        float roll = Mathf.Sin(2f * Mathf.PI * u) * f.RollSwingRad * Mathf.Rad2Deg;
        body.localRotation = Quaternion.Euler(lean, 0f, roll);
        body.localScale = squash * k;
        if (squash.y > 1e-3f) legs.Stride(u, f.Gait); // not while materialising from zero
    }

    /// <summary>Cycle position 0..1: the first half is the reach, the second the pull.</summary>
    float CrawlU => Mathf.Repeat(crawlT / f.CrawlCycleS, 1f);

    /// <summary>March speed multiplier; averages 1 over a cycle (creep on the reach, sin^2 surge on the pull).</summary>
    float CrawlSurge()
    {
        float u = CrawlU;
        float c = f.CrawlCreep;
        if (u < 0.5f) return c;
        float p = Mathf.Sin(Mathf.PI * (u - 0.5f) * 2f);
        return c + 4f * (1f - c) * p * p;
    }

    /// <summary>Reach: rear up about the waist. Pull: pitch about the planted hands. Rolls toward the
    /// reaching hand, alternating left and right each cycle.</summary>
    void CrawlPose(Vector3 squash)
    {
        float k = f.WorldScale * meshK;
        float u = CrawlU;
        bool reach = u < 0.5f;
        float beat = Mathf.Sin(Mathf.PI * (reach ? u : u - 0.5f) * 2f);
        float side = Mathf.Repeat(crawlT / f.CrawlCycleS, 2f) < 1f ? 1f : -1f;
        Vector3 pivot = reach ? new Vector3(0f, 0f, -f.CrawlRearBack * k) : new Vector3(0f, 0f, f.CrawlHandForward * k);
        float pitch = reach ? -f.CrawlReachPitchDeg * beat : f.CrawlPullPitchDeg * beat;
        float roll = (reach ? beat : 1f - beat) * 0.5f * f.CrawlRollDeg * side;
        Quaternion q = Quaternion.Euler(pitch, 0f, roll);
        body.localRotation = q;
        body.localPosition = (pivot - q * pivot) * squash.y;
        body.localScale = squash * k;
    }
}
