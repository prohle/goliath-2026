using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 27, the held wards. A garlic bulb and a cross (procedural meshes in the creatures' vertex-colour
/// material, no assets) lie on a real surface within reach at boot: the highest walkable top found by a
/// raycast ring in front of the player, else the floor. GhostGrab pinches them like a ghost (they do not
/// struggle, grumble or die). While one is held, every free ghost whose feet are within its radius
/// (garlic radiusGarlicM, cross radiusCrossM) flees it (Ghost.Repel: away, arms up, a shriek; cornered, it
/// cowers), and a faint ring on the ground shows the reach. Let go, it falls to the surface under it and
/// rests, inert. They push, they never kill. Logged as "[GOLIATH ward]".
/// </summary>
[RequireComponent(typeof(GhostFactory))]
public class Wards : MonoBehaviour
{
    [SerializeField] float radiusGarlicM = 0.8f;
    [SerializeField] float radiusCrossM = 1.2f;
    [Tooltip("A pinch within this of a ward's grip takes it.")]
    [SerializeField] float grabRadiusM = 0.05f;
    [SerializeField] float logEveryS = 1f;

    GhostFactory factory;
    FlickRecognizer recognizer;
    TrapCircle trap;
    readonly List<Ward> wards = new List<Ward>();
    readonly HashSet<Ghost> pushed = new HashSet<Ghost>();
    bool placed;
    float bootAt;

    public IReadOnlyList<Ward> All => wards;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        recognizer = GetComponent<FlickRecognizer>();
        trap = GetComponent<TrapCircle>();
    }

    void Start()
    {
        bootAt = Time.unscaledTime;
        wards.Add(Ward.Create(this, Ward.Kind.Garlic, radiusGarlicM));
        wards.Add(Ward.Create(this, Ward.Kind.Cross, radiusCrossM));
    }

    public GhostFactory Factory => factory;
    public Motes Motes => trap != null ? trap.Motes : null;
    public Transform Head => recognizer != null ? recognizer.Head : null;

    void Update()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float now = Time.unscaledTime;
        if (!placed)
        {
            RoomScene room = factory.Room;
            bool ready = room == null || room.Ready || room.NoScan || now - bootAt > 8f;
            if (ready && now - bootAt > 3f && Head != null) Place();
        }
        for (int i = 0; i < wards.Count; i++)
        {
            Ward w = wards[i];
            w.Tick(Mathf.Min(Time.deltaTime, 0.05f), now);
            if (w.IsHeld) Push(w, now);
            else if (placed && !w.Falling && Flat(w.transform.position - factory.HeadWorld) > 3.5f) Home(w, "it was too far to reach");
        }
        FrameCost.Add(FrameCost.Ward, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    /// <summary>Every free ghost with its feet inside the ward's radius flees it this frame.</summary>
    void Push(Ward w, float now)
    {
        Vector3 p = w.transform.position;
        int fleeing = 0, cowering = 0;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Trapped || g.Entombed) continue;
            Vector3 d = g.transform.position - p;
            float reachR = w.Radius + 0.3f + g.HeightM;
            if (d.x * d.x + d.z * d.z > reachR * reachR || Mathf.Abs(d.y) > 1.8f) continue;
            if (g.FlatDistanceTo(p) > w.Radius) continue; // brief 36: the nearest edge of what you see, not its feet
            bool fresh = !g.Repelled;
            g.Repel(p);
            if (!g.Repelled) continue;
            if (fresh && pushed.Add(g) && pushed.Count <= 6)
                Debug.Log($"[GOLIATH ward] t={now:F2}: {g.name} FLEES the {w.Name} ({Flat(d):F2} m, radius {w.Radius:F1} m, {g.Where})");
            if (g.Cowering) cowering++;
            else fleeing++;
        }
        w.Fleeing = fleeing;
        w.Cowering = cowering;
        if (now >= w.NextLog)
        {
            w.NextLog = now + logEveryS;
            Debug.Log($"[GOLIATH ward] t={now:F2}: {w.Name} held at {p.ToString("F2")}, radius {w.Radius:F1} m: " +
                      $"{fleeing} fleeing, {cowering} cowering, {pushed.Count} pushed since it was taken");
        }
    }

    // ------------------------------------------------------------------ GhostGrab

    /// <summary>The free (unheld) ward whose grip is nearest p within grabRadiusM.</summary>
    public Ward Nearest(Vector3 p, out float dist)
    {
        Ward best = null;
        dist = float.PositiveInfinity;
        for (int i = 0; i < wards.Count; i++)
        {
            Ward w = wards[i];
            if (w.IsHeld || !w.gameObject.activeSelf) continue;
            float d = w.DistanceTo(p);
            if (d < dist && d <= grabRadiusM)
            {
                dist = d;
                best = w;
            }
        }
        return best;
    }

    public void Take(Ward w, string by)
    {
        w.Take();
        pushed.Clear();
        w.NextLog = Time.unscaledTime + logEveryS;
        Debug.Log($"[GOLIATH ward] t={Time.unscaledTime:F2}: {by} TAKES the {w.Name} (radius {w.Radius:F1} m)");
    }

    public void HoldAt(Ward w, Vector3 pinch, Transform wrist) => w.HoldAt(pinch, Head);

    public void Let(Ward w, Vector3 velocity)
    {
        w.Let(velocity);
        Debug.Log($"[GOLIATH ward] t={Time.unscaledTime:F2}: the {w.Name} is let go at {velocity.magnitude:F2} m/s " +
                  $"({pushed.Count} ghosts pushed while held, none killed): it falls and rests, inert");
    }

    // ------------------------------------------------------------------ placement

    void Place()
    {
        placed = true;
        for (int i = 0; i < wards.Count; i++) Home(wards[i], "game start");
    }

    void Home(Ward w, string why)
    {
        Transform head = Head;
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = head != null ? head.forward : Vector3.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        float side = w.KindOf == Ward.Kind.Garlic ? -1f : 1f; // garlic on the left, the cross on the right
        // Brief 35: the founder found no weapon. Brief 27 put them 25-73 deg aside and 0.45-0.75 m out, i.e.
        // under the bottom of the view. Now: the spot nearest the centre of the gaze (the whole head
        // direction, pitch included) on a top or the floor, 0.55-1.6 m out, 8-32 deg aside; a top wins ties.
        Vector3 look = head != null ? head.forward : fwd;
        Vector3 best = default;
        float bestScore = float.NegativeInfinity, bestView = 0f;
        string on = "the floor";
        for (int a = 0; a < 5; a++)
        {
            float deg = side * (8f + 6f * a);
            for (int dI = 0; dI < 6; dI++)
            {
                float dist = 0.55f + 0.21f * dI;
                Vector3 p = eye + Quaternion.Euler(0f, deg, 0f) * fwd * dist;
                p.y = eye.y - 0.25f;
                if (!Physics.Raycast(p, Vector3.down, out RaycastHit hit, 3f, RoomScene.Mask, QueryTriggerInteraction.Ignore)) continue;
                if (hit.normal.y < 0.85f || hit.point.y > eye.y - 0.35f) continue;
                float view = Vector3.Angle(look, hit.point - eye);
                bool top = hit.point.y - factory.FloorY > 0.15f;
                float score = -view + (top ? 6f : 0f) - 4f * dist;
                if (score <= bestScore) continue;
                bestScore = score;
                bestView = view;
                best = hit.point;
                on = top ? $"a top {hit.point.y - factory.FloorY:F2} m up" : "the floor";
                w.Where = top ? "on the " + SurfaceName(hit) : "on the floor";
            }
        }
        if (float.IsNegativeInfinity(bestScore))
        {
            // brief 35: no scan, no colliders: the floor ring's near edge, in view (1.1 m out, 18 deg aside)
            best = eye + Quaternion.Euler(0f, side * 18f, 0f) * fwd * 1.1f;
            best.y = factory.FloorY;
            bestView = Vector3.Angle(look, best - eye);
            on = "the floor (no surface hit: the ring's edge)";
            w.Where = "on the floor";
        }
        w.Where += " " + Bearing(best - eye, fwd);
        on += $", {bestView:F0} deg from the gaze";
        w.Rest(best, Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg);
        Debug.Log($"[GOLIATH ward] the {w.Name} lies on {on} at {best.ToString("F2")}, {Flat(best - eye):F2} m from the eye ({why})");
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    /// <summary>Brief 35: the HUD line: where the wards lie, once both are placed ("" before).</summary>
    public string Summary
    {
        get
        {
            if (!placed || wards.Count < 2) return "";
            return wards[0].Where == wards[1].Where ? $"garlic + cross {wards[0].Where}"
                : $"garlic {wards[0].Where} · cross {wards[1].Where}";
        }
    }

    string SurfaceName(RaycastHit hit)
    {
        RoomScene room = factory.Room;
        if (room == null) return "table";
        SurfaceLabel l = room.Classify(hit).Label;
        return l == SurfaceLabel.Couch ? "couch" : l == SurfaceLabel.Bed ? "bed" : l == SurfaceLabel.Storage ? "shelf" : "table";
    }

    /// <summary>"ahead", "ahead-left", "to the left"... from the player's facing.</summary>
    public static string Bearing(Vector3 to, Vector3 fwd)
    {
        to.y = 0f;
        fwd.y = 0f;
        float a = Vector3.SignedAngle(fwd, to, Vector3.up);
        float m = Mathf.Abs(a);
        string side = a < 0f ? "left" : "right";
        return m < 12f ? "ahead" : m < 50f ? "ahead-" + side : m < 120f ? "to the " + side : "behind you";
    }

    // ------------------------------------------------------------------ the off-head soak

    /// <summary>Brief 27 soak: hold the cross 30 cm from the nearest free ghost for 4 s (it must flee, none
    /// may die), then the garlic for 3 s, then let both go.</summary>
    public IEnumerator Soak()
    {
        for (int k = 1; k >= 0; k--)
        {
            Ward w = wards[k];
            Ghost g = NearestFree(factory.HeadWorld);
            if (g == null)
            {
                Debug.Log("[GOLIATH ward] SOAK FAILED: no free ghost to ward off");
                yield break;
            }
            int aliveBefore = CountAlive();
            Take(w, "SOAK");
            float t0 = Time.unscaledTime;
            float hold = k == 1 ? 4f : 3f;
            int maxFled = 0;
            Vector3 toEye = factory.HeadWorld - g.transform.position;
            toEye.y = 0f;
            Vector3 at = g.transform.position + toEye.normalized * 0.3f + Vector3.up * 0.35f;
            while (Time.unscaledTime - t0 < hold)
            {
                w.HoldAt(at, Head);
                maxFled = Mathf.Max(maxFled, w.Fleeing + w.Cowering);
                yield return null;
            }
            int pushedN = pushed.Count;
            Let(w, Vector3.zero);
            int aliveAfter = CountAlive();
            bool ok = pushedN > 0 && aliveAfter >= aliveBefore; // a ward never kills (waves may still spawn more)
            Debug.Log(ok ? $"[GOLIATH ward] SOAK {w.Name} PASSED: {pushedN} ghosts fled (up to {maxFled} at once), alive {aliveBefore} -> {aliveAfter}"
                         : $"[GOLIATH ward] SOAK {w.Name} FAILED: pushed {pushedN}, alive {aliveBefore} -> {aliveAfter}");
            yield return new WaitForSeconds(1.5f);
            Home(w, "soak done");
        }
    }

    int CountAlive()
    {
        int n = 0;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
            if (live[i].Alive) n++;
        return n;
    }

    Ghost NearestFree(Vector3 p)
    {
        Ghost best = null;
        float bd = float.PositiveInfinity;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Trapped || g.Entombed || g.Burrowing || !g.Upright) continue;
            float d = (g.transform.position - p).sqrMagnitude;
            if (d < bd)
            {
                bd = d;
                best = g;
            }
        }
        return best;
    }
}

/// <summary>Brief 27: one ward prop: its mesh, its held/falling/resting state, its glow and its ground ring.</summary>
public class Ward : MonoBehaviour
{
    public enum Kind { Garlic, Cross }

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
    static readonly int ClipYId = Shader.PropertyToID("_ClipY");

    Wards owner;
    MeshRenderer mr;
    MaterialPropertyBlock block;
    LineRenderer aura;
    Material auraMat;
    Vector3 vel;
    float hoverAt = -1f;
    float lastGlow = -1f, lastEmit = -1f;
    float yaw;
    float heldK;

    public Kind KindOf { get; private set; }
    public float Radius { get; private set; }
    public string Name => KindOf == Kind.Garlic ? "garlic" : "cross";
    public bool IsHeld { get; private set; }
    public bool Falling { get; private set; }
    public int Fleeing { get; set; }
    public int Cowering { get; set; }
    /// <summary>Brief 35: where it was put, for the HUD ("on the table ahead-left").</summary>
    public string Where { get; set; } = "on the floor";
    public float NextLog { get; set; }

    /// <summary>Where the fingers close on it, in its own space: the garlic's neck, the cross's foot.</summary>
    Vector3 GripLocal => KindOf == Kind.Garlic ? new Vector3(0f, 0.052f, 0f) : new Vector3(0f, 0.03f, 0f);

    public static Ward Create(Wards owner, Kind kind, float radius)
    {
        var go = new GameObject(kind == Kind.Garlic ? "Ward Garlic" : "Ward Cross");
        var w = go.AddComponent<Ward>();
        w.owner = owner;
        w.KindOf = kind;
        w.Radius = radius;
        go.AddComponent<MeshFilter>().sharedMesh = kind == Kind.Garlic ? GarlicMesh() : CrossMesh();
        w.mr = go.AddComponent<MeshRenderer>();
        Material m = owner.Factory.VertexMaterial != null ? owner.Factory.VertexMaterial : owner.Factory.UnlitMaterial;
        w.mr.sharedMaterial = m;
        w.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        w.mr.receiveShadows = false;
        w.block = new MaterialPropertyBlock();
        Color ac = kind == Kind.Garlic ? new Color(0.85f, 0.95f, 0.6f, 0.4f) : new Color(0.85f, 0.92f, 1f, 0.45f);
        w.auraMat = Arcane.Make(owner.Factory.UnlitMaterial, ac, Arcane.Band, false, 0);
        var ag = new GameObject(go.name + " Aura");
        w.aura = ag.AddComponent<LineRenderer>();
        w.aura.sharedMaterial = w.auraMat;
        w.aura.loop = true;
        w.aura.useWorldSpace = true;
        w.aura.positionCount = 64;
        w.aura.widthMultiplier = 0.02f;
        w.aura.alignment = LineAlignment.TransformZ;
        w.aura.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        w.aura.receiveShadows = false;
        w.aura.enabled = false;
        ag.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // flat on the ground
        go.SetActive(false);
        w.Paint(0f, 0f);
        return w;
    }

    public float DistanceTo(Vector3 p)
    {
        if (KindOf == Kind.Garlic) return Mathf.Max(0f, Vector3.Distance(p, transform.TransformPoint(new Vector3(0f, 0.03f, 0f))) - 0.028f);
        // the cross: its upright and its arm, as segments
        Vector3 a = transform.TransformPoint(new Vector3(0f, 0f, 0f)), b = transform.TransformPoint(new Vector3(0f, 0.15f, 0f));
        Vector3 c = transform.TransformPoint(new Vector3(-0.045f, 0.1f, 0f)), d = transform.TransformPoint(new Vector3(0.045f, 0.1f, 0f));
        return Mathf.Max(0f, Mathf.Min(Seg(p, a, b), Seg(p, c, d)) - 0.012f);
    }

    static float Seg(Vector3 p, Vector3 a, Vector3 b)
    {
        Vector3 d = b - a;
        float t = Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(d.sqrMagnitude, 1e-8f));
        return Vector3.Distance(p, a + t * d);
    }

    public void Hover() => hoverAt = Time.unscaledTime;

    public void Take()
    {
        IsHeld = true;
        Falling = false;
        vel = Vector3.zero;
    }

    /// <summary>Held: upright, its face to the ghosts (away from the eye), the grip at the pinch point.</summary>
    public void HoldAt(Vector3 pinch, Transform head)
    {
        if (!IsHeld) Take();
        Vector3 f = head != null ? head.forward : Vector3.forward;
        f.y = 0f;
        if (f.sqrMagnitude > 1e-6f) yaw = Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        Vector3 newPos = pinch - q * GripLocal;
        float dt = Mathf.Max(Time.deltaTime, 1e-3f);
        vel = (newPos - transform.position) / dt;
        transform.SetPositionAndRotation(newPos, q);
    }

    public void Let(Vector3 velocity)
    {
        IsHeld = false;
        Falling = true;
        vel = velocity;
    }

    /// <summary>At rest on a surface point: the garlic upright, the cross on its back.</summary>
    public void Rest(Vector3 surface, float yawDeg)
    {
        gameObject.SetActive(true);
        IsHeld = false;
        Falling = false;
        vel = Vector3.zero;
        yaw = yawDeg;
        if (KindOf == Kind.Garlic) transform.SetPositionAndRotation(surface + Vector3.up * 0.002f, Quaternion.Euler(0f, yawDeg + 20f, 0f));
        else transform.SetPositionAndRotation(surface + Vector3.up * 0.008f, Quaternion.Euler(90f, yawDeg - 15f, 0f));
    }

    public void Tick(float dt, float now)
    {
        if (Falling)
        {
            vel.y -= 9.8f * dt;
            Vector3 p = transform.position + vel * dt;
            float ground = owner.Factory.GroundBelow(transform.position + Vector3.up * 0.05f);
            if (p.y <= ground)
            {
                Rest(new Vector3(p.x, ground, p.z), yaw);
                Debug.Log($"[GOLIATH ward] the {Name} lands {ground - owner.Factory.FloorY:F2} m up at {p.ToString("F2")}");
            }
            else transform.position = p;
        }
        heldK = Mathf.MoveTowards(heldK, IsHeld ? 1f : 0f, dt * 4f);
        float hover = hoverAt >= 0f && now - hoverAt < 0.1f ? 0.6f + 0.4f * Mathf.Sin(now * 12f) : 0f;
        // Brief 35: at rest it glows softly and breathes motes, so it is found in one look.
        bool resting = !IsHeld && !Falling && heldK < 0.01f;
        float rest = resting ? 0.28f + 0.12f * Mathf.Sin(now * 2.2f + (KindOf == Kind.Garlic ? 0f : 1.7f)) : 0f;
        Paint(Mathf.Max(hover, rest), Mathf.Max(heldK * (0.75f + 0.25f * Mathf.Sin(now * 5f)), rest * 0.8f));
        if (resting && owner.Motes != null && Random.value < 0.12f)
        {
            Vector3 p = transform.position + Random.insideUnitSphere * 0.03f;
            Color mc = KindOf == Kind.Garlic ? new Color(0.9f, 1f, 0.7f, 0.45f) : new Color(0.9f, 0.95f, 1f, 0.5f);
            owner.Motes.Emit(p, Vector3.up * 0.06f, mc, 0.005f, 1.4f, -0.01f, 0.5f);
        }
        Aura(now);
    }

    void Aura(float now)
    {
        bool on = heldK > 0.01f;
        aura.enabled = on;
        if (!on) return;
        Vector3 p = transform.position;
        float ground = owner.Factory.GroundBelow(p + Vector3.up * 0.02f) + 0.004f;
        float r = Radius * (0.97f + 0.03f * Mathf.Sin(now * 2.3f));
        for (int i = 0; i < 64; i++)
        {
            float a = i / 64f * Mathf.PI * 2f + now * 0.15f;
            aura.SetPosition(i, new Vector3(p.x + Mathf.Cos(a) * r, ground, p.z + Mathf.Sin(a) * r));
        }
        Color c = auraMat.GetColor("_BaseColor");
        c.a = heldK * (0.28f + 0.14f * Mathf.Sin(now * 3.1f));
        auraMat.SetColor("_BaseColor", c);
        Motes m = owner.Motes;
        if (m != null && Random.value < 0.5f)
        {
            float a = Random.value * Mathf.PI * 2f;
            Color mc = KindOf == Kind.Garlic ? new Color(0.9f, 1f, 0.7f, 0.5f) : new Color(0.9f, 0.95f, 1f, 0.6f);
            m.Emit(new Vector3(p.x + Mathf.Cos(a) * r, ground, p.z + Mathf.Sin(a) * r), Vector3.up * 0.08f, mc, 0.006f, 1.2f, -0.02f, 0.5f);
        }
    }

    void Paint(float glow, float emit)
    {
        if (glow == lastGlow && emit == lastEmit) return;
        lastGlow = glow;
        lastEmit = emit;
        block.Clear();
        block.SetColor(BaseColorId, Color.white);
        Color e = (KindOf == Kind.Cross ? new Color(0.35f, 0.4f, 0.5f) : new Color(0.16f, 0.18f, 0.08f)) * emit;
        e += new Color(0.03f, 0.03f, 0.03f);
        e.a = 1f;
        block.SetColor(EmissionColorId, e);
        Color g = new Color(0.55f, 0.6f, 0.7f) * glow;
        g.a = 1f;
        block.SetColor(GlowColorId, g);
        block.SetFloat(ClipYId, -1000f);
        mr.SetPropertyBlock(block);
    }

    void OnDestroy()
    {
        if (aura != null) Destroy(aura.gameObject);
    }

    // ------------------------------------------------------------------ the meshes

    /// <summary>A garlic bulb, 5.7 cm: five lobed cloves on a lathe, papery off-white with purple seams,
    /// a dirty basal plate, a dry neck and a tuft of roots.</summary>
    static Mesh GarlicMesh()
    {
        const float R = 0.026f, H = 0.05f;
        const int seg = 30;
        Vector2[] prof =
        {
            new Vector2(0.00f, 0.00f), new Vector2(0.45f, 0.02f), new Vector2(0.78f, 0.08f), new Vector2(0.95f, 0.20f),
            new Vector2(1.00f, 0.35f), new Vector2(0.95f, 0.50f), new Vector2(0.78f, 0.63f), new Vector2(0.50f, 0.74f),
            new Vector2(0.25f, 0.82f), new Vector2(0.14f, 0.90f), new Vector2(0.10f, 1.00f), new Vector2(0.08f, 1.12f),
            new Vector2(0.00f, 1.14f),
        };
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        var rnd = new System.Random(27);
        int row = seg + 1;
        for (int j = 0; j < prof.Length; j++)
        {
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                float ridge = Mathf.Sqrt(Mathf.Abs(Mathf.Cos(2.5f * a)));
                bool bulb = j >= 1 && j <= 8;
                float rr = prof[j].x * R * (bulb ? 0.9f + 0.13f * ridge : 1f);
                v.Add(new Vector3(Mathf.Cos(a) * rr, prof[j].y * H, Mathf.Sin(a) * rr));
                float speck = 0.92f + 0.12f * (float)rnd.NextDouble();
                Color col = new Color(0.9f, 0.86f, 0.78f) * speck;
                if (bulb && ridge < 0.35f) col = Color.Lerp(new Color(0.52f, 0.3f, 0.47f), col, prof[j].y / 0.8f);
                if (j <= 1) col = new Color(0.38f, 0.28f, 0.18f) * speck;          // the dirty basal plate
                if (j >= 9) col = new Color(0.74f, 0.66f, 0.48f) * speck;           // the dry neck
                if (rnd.NextDouble() < 0.04) col *= 0.6f;                          // grave dirt
                col.a = 1f;
                c.Add(col);
            }
        }
        for (int j = 0; j < prof.Length - 1; j++)
            for (int i = 0; i < seg; i++)
            {
                int a = j * row + i, b = a + 1, d = a + row, e = d + 1;
                t.Add(a); t.Add(d); t.Add(b);
                t.Add(b); t.Add(d); t.Add(e);
            }
        // the roots: thin hanging blades, both faces
        for (int k = 0; k < 10; k++)
        {
            float a = k / 10f * Mathf.PI * 2f + (float)rnd.NextDouble() * 0.3f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 side = Vector3.Cross(Vector3.up, dir) * 0.0015f;
            Vector3 root = dir * 0.006f + Vector3.up * 0.001f;
            Vector3 tip = dir * (0.012f + 0.006f * (float)rnd.NextDouble()) + Vector3.down * (0.008f + 0.004f * (float)rnd.NextDouble());
            int o = v.Count;
            v.Add(root - side); v.Add(root + side); v.Add(tip);
            v.Add(root - side); v.Add(root + side); v.Add(tip); // the back face on its own vertices (its own normals)
            Color rc = new Color(0.62f, 0.52f, 0.36f);
            c.Add(rc); c.Add(rc); c.Add(rc * 0.8f);
            c.Add(rc); c.Add(rc); c.Add(rc * 0.8f);
            t.Add(o); t.Add(o + 2); t.Add(o + 1);
            t.Add(o + 3); t.Add(o + 4); t.Add(o + 5);
        }
        var m = new Mesh { name = "Garlic" };
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>A 15 cm tarnished-silver Latin cross: chamfer-free boxes with finials on its three ends, a
    /// base block, and a dark red stone at the crossing. Shading baked into the vertex colours.</summary>
    static Mesh CrossMesh()
    {
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        Color silver = new Color(0.68f, 0.66f, 0.6f), dark = new Color(0.36f, 0.34f, 0.3f), gem = new Color(0.45f, 0.02f, 0.04f);
        Box(v, c, t, new Vector3(0f, 0.075f, 0f), new Vector3(0.018f, 0.15f, 0.012f), silver, dark);    // the upright
        Box(v, c, t, new Vector3(0f, 0.1f, 0f), new Vector3(0.09f, 0.018f, 0.012f), silver, dark);      // the arm
        Box(v, c, t, new Vector3(0f, 0.152f, 0f), new Vector3(0.026f, 0.014f, 0.016f), silver, dark);   // finials
        Box(v, c, t, new Vector3(-0.047f, 0.1f, 0f), new Vector3(0.014f, 0.026f, 0.016f), silver, dark);
        Box(v, c, t, new Vector3(0.047f, 0.1f, 0f), new Vector3(0.014f, 0.026f, 0.016f), silver, dark);
        Box(v, c, t, new Vector3(0f, 0.008f, 0f), new Vector3(0.032f, 0.016f, 0.02f), dark, dark * 0.7f); // the base
        Box(v, c, t, new Vector3(0f, 0.1f, -0.0075f), new Vector3(0.011f, 0.011f, 0.004f), gem, gem * 0.5f); // the stone
        var m = new Mesh { name = "Cross" };
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>An axis box, 24 vertices (flat faces); the top faces lit, the undersides in tarnish.</summary>
    static void Box(List<Vector3> v, List<Color> c, List<int> t, Vector3 centre, Vector3 size, Color lit, Color shade)
    {
        Vector3 h = size * 0.5f;
        Vector3[] n = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (Vector3 f in n)
        {
            Vector3 u = Mathf.Abs(f.y) > 0.5f ? Vector3.right : Vector3.up;
            Vector3 w = Vector3.Cross(f, u);
            int o = v.Count;
            Vector3 fc = centre + Vector3.Scale(f, h);
            Vector3 uu = Vector3.Scale(u, h), ww = Vector3.Scale(w, h);
            v.Add(fc - uu - ww); v.Add(fc + uu - ww); v.Add(fc + uu + ww); v.Add(fc - uu + ww);
            float k = 0.55f + 0.45f * Mathf.Clamp01(0.5f + 0.5f * f.y - 0.25f * f.z);
            Color col = Color.Lerp(shade, lit, k);
            col.a = 1f;
            for (int i = 0; i < 4; i++) c.Add(i == 0 ? col * 0.85f : col);
            t.Add(o); t.Add(o + 1); t.Add(o + 2);
            t.Add(o); t.Add(o + 2); t.Add(o + 3);
        }
    }
}
