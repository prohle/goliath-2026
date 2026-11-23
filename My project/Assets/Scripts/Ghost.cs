using UnityEngine;

/// <summary>
/// One ghost, one bestiary creature (hp 1-5; a flick is 1 damage, a hit that does not kill flashes and
/// pulses): marches straight at the head with a sideways drift (web waves.ts stepGhost),
/// walks with a bob and a lean (web horde.ts ghostMatrix), dies with the squash (web juice.ts
/// squashScale) and fades out while its particles rise. Built and owned by GhostFactory.
/// Positions are in the factory's Horde-local space, floor at y = 0.
/// A crawler (task 3.5) replaces the walk with a two-beat drag: reach (the front rears up about the
/// torn waist, the march creeps), then pull (the body pitches about the planted hands and surges
/// forward). Pure transforms on the rig-less mesh, no Animator.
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
    float bz;
    float phase;
    float age;
    float speed;
    float bobT;
    float dyingMs = -1f;
    bool crawler;
    float crawlT;

    public bool Alive => dyingMs < 0f;
    public bool Crawler => crawler;
    /// <summary>Hit and particle centre height relative to the soldier's (1.1 web units).</summary>
    public float HeightK => heightK;
    /// <summary>The record's size: scales the hit radius.</summary>
    public float Size => size;
    public int Hp => hp;

    public void Init(GhostFactory factory, Transform bodyTransform, Renderer bodyRenderer, Color[] slotColours,
                     Vector3 local, float marchSpeed, float driftPhase, float bobOffset, bool crawls,
                     int hitPoints, float sizeK, float meshScaleK, float hitHeightK)
    {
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
        bz = local.z;
        speed = marchSpeed;
        phase = driftPhase;
        bobT = bobOffset;
        transform.localPosition = new Vector3(bx, 0f, bz);
        FaceHead(bx, bz);
        Pose(Vector3.one);
        f.Paint(rend, colours, 1f, 0f);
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
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); // web main loop caps dt at 50 ms
        bobT += dt;
        if (crawler && Alive) crawlT += dt;
        if (Alive)
        {
            March(dt);
            Pose(HitPulse(dt));
            return;
        }
        dyingMs += dt * 1000f;
        if (!f.SquashScale(dyingMs, out Vector3 squash, out float alphaK))
        {
            f.Release(this);
            return;
        }
        Pose(squash);
        f.Paint(rend, colours, alphaK, 0f);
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
            f.Paint(rend, colours, 1f, 0f);
            return Vector3.one;
        }
        f.Paint(rend, colours, 1f, k);
        float xz = 1f + (f.HitSquashXZ - 1f) * k;
        return new Vector3(xz, 1f + (f.HitSquashY - 1f) * k, xz);
    }

    void March(float dt)
    {
        age += dt;
        Vector3 head = f.HeadLocal;
        float s = f.WorldScale;
        float reach = (crawler ? f.CrawlerReachDist : f.ReachDist) * s;
        float dx = head.x - bx;
        float dz = head.z - bz;
        float d = Mathf.Max(Mathf.Sqrt(dx * dx + dz * dz), 1e-6f);
        bool reached = d <= reach;
        if (!reached)
        {
            float step = Mathf.Min(speed * s * dt * (crawler ? CrawlSurge() : 1f), d - reach);
            bx += dx / d * step;
            bz += dz / d * step;
            if (d - step <= reach + 1e-6f) reached = true;
        }
        float drift = f.DriftAmplitude * s * Mathf.Sin(age * f.DriftRadPerS + phase);
        float x = bx + (-dz / d) * drift; // perpendicular to the heading
        float z = bz + (dx / d) * drift;
        transform.localPosition = new Vector3(x, 0f, z);
        FaceHead(x, z);
        if (reached) f.Reached(this);
    }

    void FaceHead(float x, float z)
    {
        Vector3 head = f.HeadLocal;
        float yaw = Mathf.Atan2(head.x - x, head.z - z) * Mathf.Rad2Deg;
        transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>web horde.ts ghostMatrix: bob on y (scaled by squash y), lean on x, roll on z, then scale.</summary>
    void Pose(Vector3 squash)
    {
        if (crawler)
        {
            CrawlPose(squash);
            return;
        }
        float s = f.WorldScale;
        float step = bobT * f.StepRate;
        body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(step)) * f.BobHeight * s * size * squash.y, 0f);
        float lean = (f.LeanRad + Mathf.Sin(step) * f.LeanSwingRad) * Mathf.Rad2Deg;
        float roll = Mathf.Sin(step * 0.5f) * f.RollSwingRad * Mathf.Rad2Deg;
        body.localRotation = Quaternion.Euler(lean, 0f, roll);
        body.localScale = squash * s * meshK;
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
