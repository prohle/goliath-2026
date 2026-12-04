using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 27, the held wards; brief 51, the wards that never run out (the founder: "there should be as many cross and
/// garlic as needed once user use them (i.e. throw them) separate effect").
///
/// A garlic bulb and a cross (procedural meshes in the creatures' vertex-colour material, no assets) stand on a small
/// bone rack under the gear (GhostGear.RackSlots: the player's left, about arm height; the rack follows the gear when the
/// player moves it). Taking one off the rack puts a fresh one in its slot at once: as many as needed, forever (at most
/// maxLoose used ones lie about; the oldest crumbles first). GhostGrab pinches them like a ghost.
///
/// Two different weapons, visually and mechanically:
/// - GARLIC, the stink: held, every free ghost within radiusGarlicM flees it (Ghost.Repel: away, arms up, a shriek;
///   cornered, it cowers) inside a green ring with rising green wisps. Thrown or dropped, it lands and STINKS there for
///   stinkS (the same repelling aura on the ground, thicker wisps), then shrivels away.
/// - THE CROSS, the banishing burst: held UP (over the chin) it flashes white holy light every crossEveryS: every free
///   ghost within radiusCrossM inside the crossArcDeg arc in front of it is knocked down and cowers, frozen, for
///   stunS (Ghost.Banish). Thrown or dropped, it bursts all round where it lands, then crumbles to ash.
/// They push and freeze; they never kill. Logged as "[GOLIATH ward]".
/// </summary>
[RequireComponent(typeof(GhostFactory))]
public class Wards : MonoBehaviour
{
    [SerializeField] float radiusGarlicM = 0.8f;
    [SerializeField] float radiusCrossM = 1.2f;
    [Tooltip("A pinch within this of a ward's grip takes it.")]
    [SerializeField] float grabRadiusM = 0.05f;
    [SerializeField] float logEveryS = 1f;

    // brief 51 (consts: no stale scene value can shadow them)
    const float StinkS = 8f;          // a thrown garlic stinks where it lands this long
    const float CrossEveryS = 2.5f;   // a held-up cross bursts at most this often
    const float CrossArcDeg = 75f;    // half-angle of the held cross's arc
    const float CrossBurstM = 1.6f;   // the burst's reach (the held aura radius is radiusCrossM)
    const float StunS = 3f;           // knocked down this long
    const int MaxLoose = 6;           // used wards lying about at most (the oldest crumbles)

    GhostFactory factory;
    FlickRecognizer recognizer;
    TrapCircle trap;
    readonly List<Ward> wards = new List<Ward>();
    readonly HashSet<Ghost> pushed = new HashSet<Ghost>();
    bool placed;
    float bootAt;
    Transform rack, rack2; // brief 58: the garlic's rack (left, under the gear) and the cross's rack (right)
    int fresh, bursts, stinks;
    float crossReadyAt;

    public IReadOnlyList<Ward> All => wards;
    /// <summary>Brief 51: fresh wards put on the rack since boot (the two first ones not counted).</summary>
    public int Restocked => fresh;
    public int Bursts => bursts;
    public int Stinks => stinks;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        recognizer = GetComponent<FlickRecognizer>();
        trap = GetComponent<TrapCircle>();
    }

    void Start()
    {
        bootAt = Time.unscaledTime;
        wards.Add(NewRackWard(Ward.Kind.Garlic));
        wards.Add(NewRackWard(Ward.Kind.Cross));
    }

    Ward NewRackWard(Ward.Kind kind)
    {
        Ward w = Ward.Create(this, kind, kind == Ward.Kind.Garlic ? radiusGarlicM : radiusCrossM);
        w.InRack = true;
        w.Where = "on the rack under the gear";
        return w;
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
            GhostGear gear = GhostGear.Instance;
            bool gearReady = gear != null && gear.Anchored;
            if (Head != null && now - bootAt > 1.5f && (gearReady || now - bootAt > 15f)) Place(); // brief 58: the gear waits for the play frame (<= 12 s)
        }
        bool haveRack = Rack(out Vector3 gs, out Vector3 cs, out float yaw);
        for (int i = wards.Count - 1; i >= 0; i--)
        {
            Ward w = wards[i];
            if (w == null || w.Gone)
            {
                if (w != null) Destroy(w.gameObject);
                wards.RemoveAt(i);
                continue;
            }
            if (w.InRack && placed && haveRack)
            {
                // brief 58: the racks stay out of the opening's establishing shots
                if (StoryMode.Opening) { if (w.gameObject.activeSelf) w.gameObject.SetActive(false); continue; }
                w.OnRack(w.KindOf == Ward.Kind.Garlic ? gs : cs, yaw);
            }
            w.Tick(Mathf.Min(Time.deltaTime, 0.05f), now);
            if (w.IsHeld)
            {
                if (w.KindOf == Ward.Kind.Garlic) Push(w, now);
                else if (now >= crossReadyAt && Head != null && w.transform.position.y > Head.position.y - 0.15f)
                {
                    crossReadyAt = now + CrossEveryS;
                    Vector3 fwd = Head.forward;
                    fwd.y = 0f;
                    Burst(w, fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward, "held up");
                }
            }
            else if (w.Stinking) Push(w, now);
            else if (w.Planted && w.KindOf == Ward.Kind.Cross && now >= w.NextBurst) // brief 68: the planted cross flares on a timer
            {
                w.NextBurst = now + CrossEveryS;
                Burst(w, Vector3.zero, "planted");
            }
        }
        if (rack != null && rack.gameObject.activeSelf == StoryMode.Opening) rack.gameObject.SetActive(!StoryMode.Opening);
        if (rack2 != null && rack2.gameObject.activeSelf == StoryMode.Opening) rack2.gameObject.SetActive(!StoryMode.Opening);
        if (rack != null && haveRack) rack.SetPositionAndRotation(gs, Quaternion.Euler(0f, yaw, 0f));
        if (rack2 != null && haveRack) rack2.SetPositionAndRotation(cs, Quaternion.Euler(0f, yaw, 0f));
        FrameCost.Add(FrameCost.Ward, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    /// <summary>The rack's two slots: under the gear (GhostGear.RackSlots), else where Home put the first pair.</summary>
    bool rackAnchored;
    Vector3 fixedGarlic, fixedCross;
    float fixedRackYaw;
    bool Rack(out Vector3 garlic, out Vector3 cross, out float yaw)
    {
        GhostGear gear = GhostGear.Instance;
        if (rackAnchored) { garlic=fixedGarlic; cross=fixedCross; yaw=fixedRackYaw; return true; }
        if (gear != null && gear.Anchored && !StoryMode.Opening && gear.RackSlots(out garlic, out cross, out yaw)) {
            fixedGarlic=garlic; fixedCross=cross; fixedRackYaw=yaw; rackAnchored=true;
            return true;
        }
        garlic = cross = default;
        yaw = 0f;
        return false;
    }

    /// <summary>Every free ghost with its feet inside the ward's radius flees it this frame (the garlic's stink).</summary>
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
            {
                Debug.Log($"[GOLIATH ward] t={now:F2}: {g.name} FLEES the {w.Name}{(w.Stinking ? " stink" : "")} ({Flat(d):F2} m, radius {w.Radius:F1} m, {g.Where}), gagging");
                if (factory.Voices != null) factory.Voices.Play(Sfx.Squelch, g.Centre, 0.35f, 0.55f); // the gag
            }
            if (g.Cowering) cowering++;
            else fleeing++;
        }
        w.Fleeing = fleeing;
        w.Cowering = cowering;
        if (now >= w.NextLog)
        {
            w.NextLog = now + logEveryS;
            Debug.Log($"[GOLIATH ward] t={now:F2}: {w.Name} {(w.Stinking ? "stinking on the ground" : "held")} at {p.ToString("F2")}, radius {w.Radius:F1} m: " +
                      $"{fleeing} fleeing, {cowering} cowering, {pushed.Count} pushed");
        }
    }

    /// <summary>Brief 51, the cross: a white flash of holy light. Every free ghost within CrossBurstM (inside the arc in front
    /// of a held cross; all round a landed one) is knocked down and cowers, frozen, StunS. None dies.</summary>
    void Burst(Ward w, Vector3 arcFwd, string why)
    {
        Vector3 p = w.transform.position;
        bool all = arcFwd.sqrMagnitude < 1e-6f;
        int hit = 0;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Trapped || g.Entombed || g.Burrowing) continue;
            Vector3 d = g.Centre - p;
            if (Mathf.Abs(d.y) > 1.8f || g.FlatDistanceTo(p) > CrossBurstM) continue;
            Vector3 flat = new Vector3(d.x, 0f, d.z);
            if (!all && flat.sqrMagnitude > 1e-4f && Vector3.Angle(arcFwd, flat) > CrossArcDeg) continue;
            g.Banish(p, StunS);
            hit++;
        }
        bursts++;
        w.Flash(arcFwd, CrossBurstM);
        if (factory.Voices != null)
        {
            factory.Voices.Play(Sfx.Chime, p, 1f, 0.5f); // the bell's strike
            factory.Voices.Play(Sfx.Whoosh, p, 0.5f, 1.4f);
        }
        Debug.Log($"[GOLIATH ward] t={Time.unscaledTime:F2}: the CROSS BURSTS ({why}): holy light {(all ? "all round" : $"in a {2f * CrossArcDeg:F0} deg arc")} " +
                  $"{CrossBurstM:F1} m, {hit} ghost(s) knocked down and cowering {StunS:F0} s (none killed); {bursts} bursts so far");
    }

    /// <summary>Ward.Tick: a used ward came to rest. Garlic stinks where it lies; the cross bursts all round and crumbles.</summary>
    public void Landed(Ward w)
    {
        if (w.InRack || w.Spent) return;
        if (w.KindOf == Ward.Kind.Garlic)
        {
            stinks++;
            w.Stink(StinkS);
            if (factory.Voices != null) factory.Voices.Play(Sfx.Squelch, w.transform.position, 0.6f, 0.7f);
            Debug.Log($"[GOLIATH ward] t={Time.unscaledTime:F2}: the garlic lands and STINKS there {StinkS:F0} s (radius {w.Radius:F1} m, green wisps); {stinks} so far");
        }
        else
        {
            Burst(w, Vector3.zero, "it landed");
            w.Crumble(1.2f);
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
            if (w == null || w.IsHeld || w.Spent || !w.gameObject.activeSelf) continue;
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
        bool fromRack = w.InRack;
        w.Take();
        pushed.Clear();
        w.NextLog = Time.unscaledTime + logEveryS;
        if (fromRack)
        {
            // brief 51: never runs out: a fresh one in the slot at once
            w.InRack = false;
            w.Where = "in the hand";
            wards.Add(NewRackWard(w.KindOf));
            fresh++;
            Retire();
            if (factory.Voices != null) factory.Voices.Play(Sfx.Clatter, w.transform.position, 0.4f, 1.3f);
        }
        Debug.Log($"[GOLIATH ward] t={Time.unscaledTime:F2}: {by} TAKES the {w.Name} (radius {w.Radius:F1} m)" +
                  (fromRack ? $" off the rack: a FRESH {w.Name} is in its slot ({fresh} restocked so far)" : ""));
    }

    /// <summary>At most MaxLoose used wards lie about: the oldest crumbles.</summary>
    void Retire()
    {
        int loose = 0;
        Ward oldest = null;
        for (int i = 0; i < wards.Count; i++)
        {
            Ward w = wards[i];
            if (w == null || w.InRack || w.IsHeld || w.Spent || w.Planted) continue; // brief 68: a planted ward is wanted, never retired
            loose++;
            if (oldest == null || w.LooseSince < oldest.LooseSince) oldest = w;
        }
        if (loose > MaxLoose && oldest != null) oldest.Crumble(0.6f);
    }

    public void HoldAt(Ward w, Vector3 pinch, Transform wrist) => w.HoldAt(pinch, Head);

    public void Let(Ward w, Vector3 velocity)
    {
        Vector3 hand = velocity;
        velocity = w.Let(velocity); // brief 55: the hold's own swing peak when the release sample lags it
        // brief 68: a gentle let-go PLANTS it (drag, hold or pinch to move): it keeps warding where it lies — the
        // garlic stinks on, the cross flares every few seconds — until it is pinched again and moved. A real swing
        // still throws and spends it like always.
        if (velocity.magnitude <= 0.9f)
        {
            Vector3 p = w.transform.position;
            float ground = factory.GroundBelow(p + Vector3.up * 0.05f);
            bool onSurface = p.y - ground <= 0.30f;
            w.Plant(onSurface ? new Vector3(p.x, ground, p.z) : p, onSurface);
            w.NextBurst = Time.unscaledTime + CrossEveryS;
            Debug.Log($"[GOLIATH ward] t={Time.unscaledTime:F2}: the {w.Name} is PLANTED {(onSurface ? "on the surface" : "mid-air")} at {w.transform.position.ToString("F2")} " +
                      $"(a gentle {velocity.magnitude:F2} m/s let-go): it keeps warding — pinch it again to move it");
            return;
        }
        Debug.Log($"[GOLIATH ward] t={Time.unscaledTime:F2}: the {w.Name} is {(velocity.magnitude > 1f ? "THROWN" : "let go")} at {velocity.magnitude:F2} m/s " +
                  $"along {velocity.normalized.ToString("F2")} (release sample {hand.magnitude:F2} m/s) " +
                  $"({pushed.Count} ghosts pushed while held, none killed): " + (w.KindOf == Ward.Kind.Garlic ? "it will stink where it lands" : "it will burst where it lands"));
    }

    // ------------------------------------------------------------------ placement

    void Place()
    {
        placed = true;
        if (Rack(out Vector3 gs, out Vector3 cs, out float yaw))
        {
            BuildRack();
            for (int i = 0; i < wards.Count; i++)
                if (wards[i].InRack) wards[i].OnRack(wards[i].KindOf == Ward.Kind.Garlic ? gs : cs, yaw);
            Debug.Log($"[GOLIATH ward] the RACKS stand at hand height: the garlic's on the LEFT under the gear at {gs.ToString("F2")} " +
                      $"({Vector3.Distance(gs, factory.HeadWorld):F2} m from the eye), the cross's on the RIGHT at {cs.ToString("F2")} " +
                      $"({Vector3.Distance(cs, factory.HeadWorld):F2} m from the eye), floor y {factory.FloorY:F2}; take one and a fresh one replaces it");
            return;
        }
        for (int i = 0; i < wards.Count; i++) Home(wards[i], "game start, no gear to hang the rack on");
    }

    /// <summary>Brief 51: the rack, a little bone shelf (vertex colours, no assets); brief 58: one per ward, left and right.</summary>
    void BuildRack()
    {
        if (rack == null) rack = OneRack("Garlic Rack");
        if (rack2 == null) rack2 = OneRack("Cross Rack");
    }

    Transform OneRack(string name)
    {
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        Color lit = new Color(0.86f, 0.8f, 0.66f), shade = new Color(0.42f, 0.36f, 0.28f);
        Ward.Box(v, c, t, new Vector3(0f, -0.006f, 0f), new Vector3(0.08f, 0.008f, 0.05f), lit, shade);
        Ward.Box(v, c, t, new Vector3(-0.035f, -0.04f, 0f), new Vector3(0.008f, 0.07f, 0.008f), lit, shade);
        Ward.Box(v, c, t, new Vector3(0.035f, -0.04f, 0f), new Vector3(0.008f, 0.07f, 0.008f), lit, shade);
        var m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = factory.VertexMaterial != null ? factory.VertexMaterial : factory.UnlitMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go.transform;
    }

    void Home(Ward w, string why)
    {
        Transform head = Head;
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = head != null ? head.forward : Vector3.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        float side = w.KindOf == Ward.Kind.Garlic ? -1f : 1f; // garlic on the left, the cross on the right
        // Brief 35: the spot nearest the centre of the gaze on a top or the floor, 0.55-1.6 m out, 8-32 deg aside.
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
            best = eye + Quaternion.Euler(0f, side * 18f, 0f) * fwd * 1.1f;
            best.y = factory.FloorY;
            bestView = Vector3.Angle(look, best - eye);
            on = "the floor (no surface hit: the ring's edge)";
            w.Where = "on the floor";
        }
        w.Where += " " + Bearing(best - eye, fwd);
        on += $", {bestView:F0} deg from the gaze";
        w.InRack = false;
        w.Rest(best, Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg);
        Debug.Log($"[GOLIATH ward] the {w.Name} lies on {on} at {best.ToString("F2")}, {Flat(best - eye):F2} m from the eye ({why})");
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    /// <summary>Brief 35: the HUD line: where the wards are ("" before they are placed).</summary>
    public string Summary
    {
        get
        {
            if (!placed || wards.Count < 2) return "";
            if (rack != null) return "garlic on the left rack, the cross on the right one, at hand height";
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

    Ward RackWard(Ward.Kind k)
    {
        for (int i = 0; i < wards.Count; i++)
            if (wards[i] != null && wards[i].InRack && wards[i].KindOf == k && !wards[i].IsHeld) return wards[i];
        return null;
    }

    /// <summary>Brief 27 soak, brief 51 shape: take the garlic off the rack (a fresh one must appear), hold it 30 cm from the
    /// nearest free ghost 3 s (it must flee, none may die), throw it (it must stink where it lands); then the cross, held up
    /// in front of the ghosts (a burst: knocked down), then thrown (a burst where it lands). The rack must hold both after.</summary>
    public IEnumerator Soak()
    {
        float w0 = Time.unscaledTime;
        while (!placed && Time.unscaledTime - w0 < 10f) yield return null;
        Debug.Log($"[GOLIATH ward] SOAK SHOT rack now: the rack {(rack != null ? "under the gear at " + rack.position.ToString("F2") : "MISSING (no gear)")}");
        yield return new WaitForSecondsRealtime(1.5f);
        for (int k = 0; k < 2; k++)
        {
            Ward.Kind kind = k == 0 ? Ward.Kind.Garlic : Ward.Kind.Cross;
            Ward w = RackWard(kind);
            Ghost g = NearestFree(factory.HeadWorld);
            if (w == null || g == null)
            {
                Debug.Log($"[GOLIATH ward] SOAK FAILED: {(w == null ? "no " + kind + " on the rack" : "no free ghost to ward off")}");
                yield break;
            }
            int aliveBefore = CountAlive();
            int fresh0 = fresh, bursts0 = bursts, stinks0 = stinks;
            Take(w, "SOAK");
            bool restocked = RackWard(kind) != null && fresh == fresh0 + 1;
            float t0 = Time.unscaledTime;
            int maxFled = 0;
            Vector3 toEye = factory.HeadWorld - g.transform.position;
            toEye.y = 0f;
            Vector3 at = g.transform.position + toEye.normalized * 0.3f + Vector3.up * (kind == Ward.Kind.Cross && Head != null ? 0f : 0.35f);
            if (kind == Ward.Kind.Cross && Head != null) at.y = Head.position.y; // held UP, over the chin
            crossReadyAt = 0f;
            int stunned = 0;
            while (Time.unscaledTime - t0 < 3f)
            {
                w.HoldAt(at, Head);
                maxFled = Mathf.Max(maxFled, w.Fleeing + w.Cowering);
                if (kind == Ward.Kind.Cross) stunned = Mathf.Max(stunned, CountStunned());
                yield return null;
            }
            int pushedN = pushed.Count;
            Vector3 throwV = (toEye.sqrMagnitude > 1e-6f ? -toEye.normalized : Vector3.forward) * 2f + Vector3.up * 1.2f;
            Let(w, throwV);
            float l0 = Time.unscaledTime;
            while (w != null && w.Falling && Time.unscaledTime - l0 < 3f) yield return null;
            yield return new WaitForSecondsRealtime(0.3f);
            if (kind == Ward.Kind.Garlic) Debug.Log($"[GOLIATH ward] SOAK SHOT stink now: the thrown garlic stinking on the ground");
            int aliveAfter = CountAlive();
            bool effect = kind == Ward.Kind.Garlic ? pushedN > 0 && stinks > stinks0 : bursts >= bursts0 + 2 && stunned > 0;
            bool ok = restocked && effect && aliveAfter >= aliveBefore;
            Debug.Log(ok ? $"[GOLIATH ward] SOAK {kind} PASSED: restocked {restocked}, " +
                           (kind == Ward.Kind.Garlic ? $"{pushedN} ghosts fled (up to {maxFled} at once), the thrown one stinks" : $"{bursts - bursts0} bursts (held up + landed), up to {stunned} knocked down") +
                           $", alive {aliveBefore} -> {aliveAfter} (none killed)"
                         : $"[GOLIATH ward] SOAK {kind} FAILED: restocked {restocked}, pushed {pushedN}, stinks {stinks - stinks0}, bursts {bursts - bursts0}, stunned {stunned}, alive {aliveBefore} -> {aliveAfter}");
            yield return new WaitForSecondsRealtime(2f);
        }
        Debug.Log($"[GOLIATH ward] SOAK rack after: garlic {(RackWard(Ward.Kind.Garlic) != null ? "IN ITS SLOT" : "MISSING")}, cross {(RackWard(Ward.Kind.Cross) != null ? "IN ITS SLOT" : "MISSING")}, {fresh} restocked");
    }

    /// <summary>Brief 55, the throw soak: each ward thrown three ways through the real hold-and-release path (the hand
    /// swings, then slows as the pinch opens, as a real release does): a hard throw, a lob, a low flick that skips. Each
    /// must fly with the swing's momentum (the hard one 2+ m, or to the wall when the room is shorter), arc (the lob
    /// highest), bounce, and trigger its effect where it hits. Logs "[GOLIATH b55] ward throw ... PASSED|FAILED".</summary>
    public IEnumerator SoakThrows()
    {
        float w0 = Time.unscaledTime;
        while (!placed && Time.unscaledTime - w0 < 10f) yield return null;
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = Head != null ? Head.forward : Vector3.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        // the clearest bearing in the front arc (a throw into a near wall proves nothing about range)
        Vector3 aim = fwd;
        float room = 0f;
        for (int a = -60; a <= 60; a += 20)
        {
            Vector3 d = Quaternion.Euler(0f, a, 0f) * fwd;
            float free = Physics.Raycast(eye + Vector3.down * 0.4f, d, out RaycastHit h, 30f, RoomScene.Mask, QueryTriggerInteraction.Ignore) ? h.distance : 30f;
            if (free > room + 0.3f || (a == 0 && free >= room - 0.3f)) { room = free; aim = d; }
        }
        Debug.Log($"[GOLIATH b55] ward throw SOAK begins: aim {aim.ToString("F2")} with {room:F1} m clear ahead at chest height");
        (string name, float speed, float upDeg)[] throws = { ("hard throw", 5.5f, 18f), ("lob", 3.4f, 58f), ("low flick (skips)", 4.5f, -6f) };
        int passed = 0, total = 0;
        for (int k = 0; k < 2; k++)
        {
            Ward.Kind kind = k == 0 ? Ward.Kind.Garlic : Ward.Kind.Cross;
            float lobApex = 0f, hardApex = 0f;
            for (int t = 0; t < throws.Length; t++)
            {
                total++;
                Ward w = RackWard(kind);
                if (w == null)
                {
                    Debug.Log($"[GOLIATH b55] ward throw {kind} {throws[t].name} FAILED: no {kind} on the rack");
                    continue;
                }
                int stinks0 = stinks, bursts0 = bursts;
                Take(w, "SOAK b55");
                eye = factory.HeadWorld;
                Vector3 dir = Quaternion.AngleAxis(-throws[t].upDeg, Vector3.Cross(Vector3.up, aim)) * aim;
                Vector3 p = eye + aim * 0.15f + Vector3.down * 0.3f - dir * 0.35f; // the wind-up behind the release point
                // the swing: 0.18 s accelerating to full speed, then 60 ms slowing to 40% as the fingers open
                float t0 = Time.unscaledTime;
                Vector3 last = p;
                Vector3 lastV = Vector3.zero;
                var tail = new List<(Vector3 p, float t)>();
                while (true)
                {
                    float e = Time.unscaledTime - t0;
                    if (e > 0.24f) break;
                    float sp = e < 0.18f ? throws[t].speed * Mathf.SmoothStep(0.2f, 1f, e / 0.18f) : throws[t].speed * Mathf.Lerp(1f, 0.4f, (e - 0.18f) / 0.06f);
                    p += dir * sp * Mathf.Max(Time.deltaTime, 1e-3f);
                    w.HoldAt(p + Vector3.up * 0.05f, Head);
                    tail.Add((p, Time.unscaledTime));
                    while (tail.Count > 2 && Time.unscaledTime - tail[0].t > 0.06f) tail.RemoveAt(0);
                    yield return null;
                }
                float tdt = tail.Count >= 2 ? tail[tail.Count - 1].t - tail[0].t : 0f;
                Vector3 sample = tdt > 1e-4f ? (tail[tail.Count - 1].p - tail[0].p) / tdt : Vector3.zero; // GhostGrab's 60 ms release sample
                Vector3 from = w.transform.position;
                Let(w, sample);
                float l0 = Time.unscaledTime;
                while (w != null && w.Falling && Time.unscaledTime - l0 < 6f) yield return null;
                if (w == null) continue;
                float carry = w.Reach;
                bool effect = kind == Ward.Kind.Garlic ? stinks > stinks0 : bursts > bursts0;
                bool far = t != 0 || carry >= 2f || carry >= room - 0.6f;
                if (t == 0) hardApex = w.ApexY - from.y;
                if (t == 1) lobApex = w.ApexY - from.y;
                bool arc = t != 1 || lobApex > hardApex + 0.2f;
                bool ok = !w.Falling && effect && far && arc && w.LastSpeed > sample.magnitude;
                if (ok) passed++;
                Debug.Log($"[GOLIATH b55] ward throw {kind} {throws[t].name} {(ok ? "PASSED" : "FAILED")}: swing {throws[t].speed:F1} m/s at {throws[t].upDeg:F0} deg " +
                          $"(release sample {sample.magnitude:F2} m/s), flew {w.LastSpeed:F2} m/s, apex {w.ApexY - from.y:+0.00;-0.00} m, reached {carry:F2} m (rests {w.Carry:F2} m out), " +
                          $"{w.Bounces} bounce(s), effect {(kind == Ward.Kind.Garlic ? "stink" : "burst")} {(effect ? "TRIGGERED" : "MISSING")}");
                if (t == 0) Debug.Log($"[GOLIATH b55] SOAK SHOT ward-{kind.ToString().ToLowerInvariant()} now: the thrown {kind} where it landed");
                yield return new WaitForSecondsRealtime(1.2f);
            }
        }
        Debug.Log($"[GOLIATH b55] ward throws {passed}/{total} {(passed == total ? "PASSED" : "FAILED")}");
    }

    int CountStunned()
    {
        int n = 0;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
            if (live[i].Alive && live[i].Stunned) n++;
        return n;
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
            if (!g.Alive || g.Held || g.Trapped || g.Entombed || g.Burrowing || g.Stunned) continue;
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
    /// <summary>Brief 51: standing in its rack slot (taking it restocks the slot).</summary>
    public bool InRack { get; set; }
    /// <summary>Brief 51: used up (stink over, burst done): crumbling, no longer pinchable.</summary>
    public bool Spent { get; private set; }
    /// <summary>Brief 51: crumbled away; Wards destroys it.</summary>
    public bool Gone { get; private set; }
    /// <summary>Brief 68 (the founder, 2 Dec: "allow user to reposition the garlic, cross, and blackhole via drag
    /// pull, hold or pinch to move"): a gentle let-go PLANTS the ward where it lies — it keeps warding (the garlic
    /// stinks on, the cross flares on a timer) until it is pinched again and moved. Never crumbles.</summary>
    public bool Planted { get; private set; }
    /// <summary>Brief 68: a planted cross's next burst time (Wards drives the cadence).</summary>
    public float NextBurst { get; set; } = -1f;
    /// <summary>Brief 51: a thrown garlic stinking where it landed. Brief 68: a PLANTED garlic stinks on forever.</summary>
    public bool Stinking => (Planted && KindOf == Kind.Garlic) || stinkUntil > Time.unscaledTime;
    public float LooseSince { get; private set; }
    float stinkUntil = -1f, crumbleAt = -1f, crumbleS = 1f;
    float flashAt = -1f, flashR = 1f;
    Vector3 flashFwd;
    static Mesh garlicMesh, crossMesh;

    /// <summary>Where the fingers close on it, in its own space: the garlic's neck, the cross's foot.</summary>
    Vector3 GripLocal => KindOf == Kind.Garlic ? new Vector3(0f, 0.052f, 0f) : new Vector3(0f, 0.03f, 0f);

    public static Ward Create(Wards owner, Kind kind, float radius)
    {
        var go = new GameObject(kind == Kind.Garlic ? "Ward Garlic" : "Ward Cross");
        var w = go.AddComponent<Ward>();
        w.owner = owner;
        w.KindOf = kind;
        w.Radius = radius;
        if (garlicMesh == null) garlicMesh = GarlicMesh(); // brief 51: built once, shared by every restocked ward
        if (crossMesh == null) crossMesh = CrossMesh();
        go.AddComponent<MeshFilter>().sharedMesh = kind == Kind.Garlic ? garlicMesh : crossMesh;
        w.mr = go.AddComponent<MeshRenderer>();
        Material m = owner.Factory.VertexMaterial != null ? owner.Factory.VertexMaterial : owner.Factory.UnlitMaterial;
        w.mr.sharedMaterial = m;
        w.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        w.mr.receiveShadows = false;
        w.block = new MaterialPropertyBlock();
        Color ac = kind == Kind.Garlic ? new Color(0.55f, 0.9f, 0.3f, 0.4f) : new Color(0.85f, 0.92f, 1f, 0.45f);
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
        Planted = false; // brief 68: picked up again — its spot is given up, carry it where you want it
        Falling = false;
        vel = Vector3.zero;
        stinkUntil = -1f;
        LooseSince = Time.unscaledTime;
    }

    /// <summary>Brief 68: planted where let go (a gentle release, not a throw): the garlic stinks on, the cross
    /// flares every few seconds, until it is pinched again and moved. On a surface if one lies within 30 cm below,
    /// else floating where it was set (a ward of the air).</summary>
    public void Plant(Vector3 at, bool onSurface)
    {
        Planted = true;
        IsHeld = false;
        Falling = false;
        vel = Vector3.zero;
        stinkUntil = -1f;
        gameObject.SetActive(true);
        if (onSurface) Rest(at, yaw);
        else transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
    }

    /// <summary>Brief 51: in its rack slot: upright, still, glowing softly (the cross stands on its foot).</summary>
    public void OnRack(Vector3 slot, float yawDeg)
    {
        if (IsHeld || Falling) return;
        if (!gameObject.activeSelf) gameObject.SetActive(true);
        yaw = yawDeg;
        transform.SetPositionAndRotation(slot, Quaternion.Euler(0f, yawDeg + (KindOf == Kind.Garlic ? 20f : 0f), 0f));
    }

    /// <summary>Brief 51: the garlic's stink where it lies, then it shrivels.</summary>
    public void Stink(float seconds)
    {
        stinkUntil = Time.unscaledTime + seconds;
        Crumble(seconds + 0.8f);
    }

    /// <summary>Brief 51: used: it crumbles to nothing over its last 0.6 s, seconds from now.</summary>
    public void Crumble(float seconds)
    {
        Spent = true;
        crumbleS = Mathf.Max(seconds, 0.1f);
        crumbleAt = Time.unscaledTime + crumbleS;
    }

    /// <summary>Brief 51: the cross's white flash: a ring of holy light racing out to r (in the arc, or all round), motes.</summary>
    public void Flash(Vector3 arcFwd, float r)
    {
        flashAt = Time.unscaledTime;
        flashR = r;
        flashFwd = arcFwd;
        Motes m = owner.Motes;
        if (m == null) return;
        Vector3 p = transform.position;
        for (int i = 0; i < 48; i++)
        {
            Vector3 d = Random.onUnitSphere;
            if (arcFwd.sqrMagnitude > 1e-6f && Vector3.Dot(d, arcFwd) < 0f) d = Vector3.Reflect(d, arcFwd);
            m.Emit(p, d * Random.Range(0.8f, 2.2f), new Color(1f, 0.98f, 0.9f, 0.95f), Random.Range(0.006f, 0.014f), 0.6f, 0f, 1.5f);
        }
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
        heldHead = (heldHead + 1) % HeldRing;
        heldP[heldHead] = newPos;
        heldT[heldHead] = Time.unscaledTime;
        if (heldN < HeldRing) heldN++;
    }

    // brief 55: the throw's momentum. The hand is sampled while it holds the ward; the release takes the fastest
    // 40 ms stretch of the last 120 ms (the pinch opens as the hand already slows, and fast throws drop tracking,
    // which used to hand the ward a near-zero velocity: "they dont fly very far").
    const int HeldRing = 32;
    const float ThrowGain = 1.15f;   // hand-tracked releases read a little under the real swing
    const float MaxThrowMps = 12f;
    readonly Vector3[] heldP = new Vector3[HeldRing];
    readonly float[] heldT = new float[HeldRing];
    int heldHead, heldN;
    Vector3 spinAxis = Vector3.right, releaseAt;
    float spinDps, flightT;
    bool impacted;
    /// <summary>Brief 55: the last throw, for the log and the soak: release speed, bounces, apex, flat carry.</summary>
    public float LastSpeed { get; private set; }
    public int Bounces { get; private set; }
    public float ApexY { get; private set; }
    public float Carry { get; private set; }
    /// <summary>The farthest it got from the release, flat (a wall bounce brings it back).</summary>
    public float Reach { get; private set; }

    int HeldIdx(int k) => (heldHead - k + HeldRing * 2) % HeldRing;

    /// <summary>The fastest 40 ms of hand travel over the last window seconds of the hold.</summary>
    Vector3 HeldPeak(float window)
    {
        if (heldN < 3) return Vector3.zero;
        float tn = heldT[heldHead];
        Vector3 best = Vector3.zero;
        for (int k = 0; k < heldN - 1; k++)
        {
            int i = HeldIdx(k);
            if (tn - heldT[i] > window) break;
            for (int j = k + 1; j < heldN; j++) // the sample 40 ms before sample i
            {
                int o = HeldIdx(j);
                float dt = heldT[i] - heldT[o];
                if (dt < 0.04f) continue;
                Vector3 v = (heldP[i] - heldP[o]) / dt;
                if (v.sqrMagnitude > best.sqrMagnitude) best = v;
                break;
            }
        }
        return best;
    }

    /// <summary>Let go. handVelocity is GhostGrab's release sample; the ward's own hold history recovers the swing's
    /// peak when the release lags it. Returns the velocity it flies with.</summary>
    public Vector3 Let(Vector3 handVelocity)
    {
        IsHeld = false;
        Falling = true;
        Vector3 peak = HeldPeak(0.12f);
        Vector3 v = peak.sqrMagnitude > handVelocity.sqrMagnitude ? peak : handVelocity;
        if (v.magnitude > 1.2f) v *= ThrowGain;
        v = Vector3.ClampMagnitude(v, MaxThrowMps);
        vel = v;
        heldN = 0;
        LastSpeed = v.magnitude;
        Bounces = 0;
        impacted = false;
        flightT = 0f;
        releaseAt = transform.position;
        ApexY = releaseAt.y;
        Carry = 0f;
        Reach = 0f;
        // it tumbles end over end along the throw, faster the harder it went
        Vector3 flat = new Vector3(v.x, 0f, v.z);
        spinAxis = flat.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, flat.normalized) : Vector3.right;
        spinDps = Mathf.Clamp(v.magnitude * 140f, 60f, 900f) * Random.Range(0.8f, 1.2f);
        return v;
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
        if (Falling) Fly(dt);
        if (crumbleAt > 0f)
        {
            float left = crumbleAt - now;
            if (left <= 0f)
            {
                Gone = true;
                return;
            }
            if (left < 0.6f) transform.localScale = Vector3.one * Mathf.Max(left / 0.6f, 0.01f);
        }
        heldK = Mathf.MoveTowards(heldK, IsHeld ? 1f : 0f, dt * 4f);
        float hover = hoverAt >= 0f && now - hoverAt < 0.1f ? 0.6f + 0.4f * Mathf.Sin(now * 12f) : 0f;
        // Brief 35: at rest it glows softly and breathes motes, so it is found in one look (brief 51: on the rack).
        bool resting = !IsHeld && !Falling && heldK < 0.01f && !Spent;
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

    /// <summary>Brief 55: ballistic flight with gravity and a tumble; the room's surfaces (RoomScene colliders, else the
    /// ground under it) stop it. The FIRST impact is the ward's landing effect (the cross bursts, the garlic starts to
    /// stink, both where they hit); it then bounces (a skip on a shallow hit, at most two) and comes to rest.</summary>
    void Fly(float dt)
    {
        flightT += dt;
        vel.y -= 9.8f * dt;
        Vector3 pos = transform.position;
        Vector3 c0 = pos + Vector3.up * 0.03f;
        Vector3 step = vel * dt;
        float d = step.magnitude;
        Vector3 at = pos + step;
        Vector3 n = Vector3.up;
        bool hit = false;
        if (d > 1e-5f && Physics.SphereCast(c0, 0.025f, step / d, out RaycastHit rh, d, RoomScene.Mask, QueryTriggerInteraction.Ignore))
        {
            hit = true;
            n = rh.normal;
            at = c0 + step / d * rh.distance - Vector3.up * 0.03f;
        }
        else
        {
            float ground = owner.Factory.GroundBelow(pos + Vector3.up * 0.05f);
            if (at.y <= ground)
            {
                hit = true;
                at.y = ground;
            }
        }
        transform.position = at;
        transform.Rotate(spinAxis, spinDps * dt, Space.World);
        ApexY = Mathf.Max(ApexY, at.y);
        Reach = Mathf.Max(Reach, Flat(at - releaseAt));
        if (hit) Impact(n, at);
        else if (flightT > 6f) // out of every collider (a gap in the scan): it comes down where it is
        {
            Settle(new Vector3(at.x, owner.Factory.GroundBelow(at + Vector3.up * 0.05f), at.z), "lost in flight");
        }
    }

    void Impact(Vector3 n, Vector3 at)
    {
        bool floorish = n.y > 0.6f;
        if (!impacted)
        {
            impacted = true;
            Debug.Log($"[GOLIATH ward] t={Time.unscaledTime:F2}: the {Name} HITS {(floorish ? "a surface" : "a wall")} {Flat(at - releaseAt):F2} m from the release " +
                      $"after {flightT:F2} s (thrown {LastSpeed:F1} m/s, apex {ApexY - releaseAt.y:+0.00;-0.00} m)");
            owner.Landed(this); // brief 51: the garlic stinks, the cross bursts (brief 55: at the impact point)
        }
        float vn = Vector3.Dot(vel, n);
        if (vn >= 0f) return;
        if (floorish && (-vn < 1.1f || Bounces >= 2))
        {
            Settle(at, "at rest");
            return;
        }
        Vector3 vN = n * vn;
        vel = (vel - vN) * 0.7f - vN * 0.38f; // friction along, restitution off the surface
        Bounces++;
        spinDps *= 0.6f;
        transform.position = at + n * 0.006f;
        if (owner.Factory.Voices != null) owner.Factory.Voices.PlaySoft(Sfx.Clatter, at, 0.3f, KindOf == Kind.Garlic ? 0.8f : 1.4f);
    }

    void Settle(Vector3 at, string why)
    {
        Carry = Flat(at - releaseAt);
        Rest(at, yaw);
        Debug.Log($"[GOLIATH ward] t={Time.unscaledTime:F2}: the {Name} comes to rest {why}, {at.y - owner.Factory.FloorY:F2} m up at {at.ToString("F2")}: " +
                  $"carried {Carry:F2} m in {flightT:F2} s, {Bounces} bounce(s), apex {ApexY - releaseAt.y:+0.00;-0.00} m over the release");
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    void Aura(float now)
    {
        // Brief 51: the garlic's green ring (held or stinking on the ground); the cross's white flash ring as it bursts
        float fk = flashAt >= 0f ? (now - flashAt) / 0.5f : 2f;
        if (KindOf == Kind.Cross)
        {
            bool fl = fk < 1f;
            aura.enabled = fl;
            if (!fl) return;
            Vector3 c0 = transform.position;
            float y0 = owner.Factory.GroundBelow(c0 + Vector3.up * 0.02f) + 0.006f;
            float rr = flashR * Mathf.SmoothStep(0.05f, 1f, fk);
            bool arc = flashFwd.sqrMagnitude > 1e-6f;
            float a0 = arc ? Mathf.Atan2(flashFwd.z, flashFwd.x) : 0f;
            for (int i = 0; i < 64; i++)
            {
                float a = arc ? a0 + (i / 63f - 0.5f) * 2.6f : i / 64f * Mathf.PI * 2f;
                aura.SetPosition(i, new Vector3(c0.x + Mathf.Cos(a) * rr, arc ? Mathf.Lerp(c0.y, y0, 0.5f) : y0, c0.z + Mathf.Sin(a) * rr));
            }
            aura.loop = !arc;
            aura.widthMultiplier = 0.05f * (1f - fk) + 0.01f;
            auraMat.SetColor("_BaseColor", new Color(1f, 0.98f, 0.9f, 0.9f * (1f - fk)));
            Paint(1f - fk, 2f * (1f - fk));
            return;
        }
        bool on = heldK > 0.01f || Stinking;
        aura.enabled = on;
        if (!on) return;
        float stinkK = Stinking ? 1f : heldK;
        Vector3 p = transform.position;
        float ground = owner.Factory.GroundBelow(p + Vector3.up * 0.02f) + 0.004f;
        float r = Radius * (0.97f + 0.03f * Mathf.Sin(now * 2.3f));
        for (int i = 0; i < 64; i++)
        {
            float a = i / 64f * Mathf.PI * 2f + now * 0.15f;
            aura.SetPosition(i, new Vector3(p.x + Mathf.Cos(a) * r, ground, p.z + Mathf.Sin(a) * r));
        }
        Color c = auraMat.GetColor("_BaseColor");
        c.a = stinkK * (0.28f + 0.14f * Mathf.Sin(now * 3.1f));
        auraMat.SetColor("_BaseColor", c);
        Motes m = owner.Motes;
        if (m != null && Random.value < (Stinking ? 0.9f : 0.5f))
        {
            // brief 51: green stink wisps curling up off the ring and the bulb
            float a = Random.value * Mathf.PI * 2f;
            float rk = Random.value < 0.4f ? Random.value * 0.4f : 1f;
            Vector3 at = new Vector3(p.x + Mathf.Cos(a) * r * rk, ground, p.z + Mathf.Sin(a) * r * rk);
            Vector3 curl = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * 0.05f;
            m.Emit(at, Vector3.up * Random.Range(0.08f, 0.18f) + curl, new Color(0.55f, 0.85f, 0.25f, 0.55f), Random.Range(0.006f, 0.012f), 1.6f, -0.03f, 0.5f);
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
        if (auraMat != null) Destroy(auraMat);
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
    internal static void Box(List<Vector3> v, List<Color> c, List<int> t, Vector3 centre, Vector3 size, Color lit, Color shade)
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
