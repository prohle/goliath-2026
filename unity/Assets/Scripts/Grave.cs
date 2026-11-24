using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 27, the grave (the founder: "a hole to put them in and glide dirt on top to grave them"). At boot
/// a dark rectangular pit opens in open floor in front of the player (four corner raycasts must all find
/// the bare floor): inward-facing earth walls fading to black, a lumpy dirt rim, a leaning headstone at
/// the far end and the spoil heap along one side. No collider: a ghost DROPPED (or thrown) whose feet
/// come down inside the opening falls on in (Ghost.Entomb, cut at the floor line, out of sight, its
/// gurgles muffled); one dropped beside it just lands. Then one slow horizontal pass of a flat palm over
/// the pit (entering from one side, crossing at least closeAt of it, under passMaxH, under passMaxMps)
/// slides a dirt layer across behind the hand; it closes into a mound with a thump: every ghost in it is
/// buried - the full kill juice, the biggest shake (the signature kill). After holdS the mound sinks and
/// the pit is open again. Logged as "[GOLIATH grave]".
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(HandPose))]
public class Grave : MonoBehaviour
{
    [Tooltip("Pit length = max(minLengthM, lengthPerHeight x the ghost height); width 0.55 of it.")]
    [SerializeField] float minLengthM = 0.30f;
    [SerializeField] float lengthPerHeight = 2.6f;
    [SerializeField] float passMaxH = 0.5f;
    [SerializeField] float passMarginM = 0.08f;
    [SerializeField] float passMaxMps = 2.5f;
    [SerializeField] float closeAt = 0.85f;
    [SerializeField] float buriedShakeK = 2.5f;
    [SerializeField] float holdS = 2f;

    enum State { Unplaced, Open, Passing, Retract, Closing, Settling }

    GhostFactory factory;
    GameManager game;
    GhostGrab grab;
    HandPose pose;
    GhostVoices voices;
    TrapCircle trap;
    FlickRecognizer recognizer;
    State state = State.Unplaced;
    Transform root, lid, heap;
    float L, W, D;
    readonly List<Ghost> tombs = new List<Ghost>();
    readonly List<Ghost> killBuf = new List<Ghost>();
    HandPose.Hand passHand;
    int axis;      // 0 = across x, 2 = along z
    float sign;
    float progress, shown, stateT, offAt = -1f, emptyLogAt, nextDirt;
    float bootAt;
    int buried;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
    static readonly int ClipYId = Shader.PropertyToID("_ClipY");

    public bool Open => state == State.Open || state == State.Passing || state == State.Retract;
    public int Tombs => tombs.Count;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
        grab = GetComponent<GhostGrab>();
        pose = GetComponent<HandPose>();
        voices = GetComponent<GhostVoices>();
        trap = GetComponent<TrapCircle>();
        recognizer = GetComponent<FlickRecognizer>();
    }

    void Start() => bootAt = Time.unscaledTime;

    /// <summary>Brief 35: where it opened, for the HUD ("by the couch ahead-left"); "" before.</summary>
    public string Where { get; private set; } = "";

    void Update()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float now = Time.unscaledTime;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (state == State.Unplaced)
        {
            RoomScene room = factory.Room;
            bool ready = room == null || room.Ready || room.NoScan || now - bootAt > 8f;
            if (ready && now - bootAt > 3f && recognizer != null && recognizer.Head != null) Place();
            FrameCost.Add(FrameCost.Grave, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
            return;
        }
        for (int i = tombs.Count - 1; i >= 0; i--)
            if (tombs[i] == null || !tombs[i].Alive) tombs.RemoveAt(i); // dismissed on a restart
        stateT += dt;
        switch (state)
        {
            case State.Open: Watch(now); break;
            case State.Passing: Pass(now); break;
            case State.Retract:
                progress = 0f;
                if (shown <= 0.01f) state = State.Open;
                break;
            case State.Closing: Close(now); break;
            case State.Settling: Settle(); break;
        }
        if (state == State.Passing || state == State.Retract) shown = Mathf.MoveTowards(shown, progress, dt * (state == State.Retract ? 2.5f : 6f));
        if (state != State.Closing && state != State.Settling) ShowLid(shown, 1f);
        FrameCost.Add(FrameCost.Grave, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    // ------------------------------------------------------------------ the drop

    /// <summary>Ghost.Fly, as a falling ghost reaches the floor at Horde-local p: inside the opening it is
    /// swallowed (true); anywhere else it lands as usual (false).</summary>
    public bool TryTake(Ghost g, Vector3 localP)
    {
        if (!Open || g == null || !g.Alive || root == null) return false;
        Vector3 world = factory.Horde.TransformPoint(localP);
        Vector3 l = root.InverseTransformPoint(world);
        if (Mathf.Abs(l.x) > W * 0.5f + 0.015f || Mathf.Abs(l.z) > L * 0.5f + 0.015f) return false;
        if (Mathf.Abs(l.y) > 0.12f) return false; // the pit is in this floor, not under a table top
        float inset = Mathf.Max(W * 0.5f - 0.3f * g.HeightM, 0f);
        Vector3 bottom = root.TransformPoint(new Vector3(Mathf.Clamp(l.x, -inset, inset), -D * 0.92f,
                                                         Mathf.Clamp(l.z, -L * 0.5f + 0.3f * g.HeightM, L * 0.5f - 0.3f * g.HeightM)));
        g.Entomb(bottom, root.position.y + 0.001f);
        tombs.Add(g);
        if (voices != null) voices.Say(g, VoiceKind.Death);
        Debug.Log($"[GOLIATH grave] t={Time.unscaledTime:F2}: {g.name} FALLS INTO the grave ({l.x * 100f:F0}, {l.z * 100f:F0} cm off its centre), " +
                  $"{tombs.Count} in the pit; a palm pass over it buries");
        return true;
    }

    // ------------------------------------------------------------------ the palm pass

    bool Flat(HandPose.Hand h) => h.Tracked && h.Flat && !(h.Ovr != null && grab != null && grab.Busy(h.Ovr));

    bool InZone(Vector3 l) =>
        Mathf.Abs(l.x) <= W * 0.5f + passMarginM && Mathf.Abs(l.z) <= L * 0.5f + passMarginM && l.y >= -0.02f && l.y <= passMaxH;

    float Half(int ax) => (ax == 0 ? W : L) * 0.5f + passMarginM * 0.5f;

    float Progress(Vector3 l) => Mathf.Clamp01((l[axis] * sign + Half(axis)) / (2f * Half(axis)));

    void Watch(float now)
    {
        IReadOnlyList<HandPose.Hand> hands = pose.Hands;
        for (int i = 0; i < hands.Count; i++)
        {
            HandPose.Hand h = hands[i];
            if (!Flat(h)) continue;
            Vector3 l = root.InverseTransformPoint(h.Palm);
            if (!InZone(l)) continue;
            if (tombs.Count == 0)
            {
                if (now >= emptyLogAt)
                {
                    emptyLogAt = now + 3f;
                    Debug.Log($"[GOLIATH grave] t={now:F2}: a palm passes over the EMPTY pit: nothing to bury (drop a ghost in first)");
                }
                return;
            }
            Vector3 v = root.InverseTransformVector(h.PalmVel);
            if (new Vector2(v.x, v.z).magnitude < 0.08f) continue; // it must be moving to say which way
            axis = Mathf.Abs(v.x) >= Mathf.Abs(v.z) ? 0 : 2;
            sign = Mathf.Sign(v[axis]);
            float p0 = Progress(l);
            if (p0 > 0.35f) continue; // it must come in from one side, not land in the middle
            passHand = h;
            progress = p0;
            shown = 0f;
            offAt = -1f;
            state = State.Passing;
            stateT = 0f;
            OrientLid();
            if (voices != null) voices.Play(Sfx.Dirt, root.position, 0.8f);
            nextDirt = now + 0.45f;
            Debug.Log($"[GOLIATH grave] t={now:F2}: {h.Side} palm PASS begins along {(axis == 0 ? "the width" : "the length")} " +
                      $"at {l.y * 100f:F0} cm over the pit, {new Vector2(v.x, v.z).magnitude:F2} m/s, {tombs.Count} in it");
            return;
        }
    }

    void Pass(float now)
    {
        HandPose.Hand h = passHand;
        bool ok = h != null && Flat(h);
        Vector3 l = ok ? root.InverseTransformPoint(h.Palm) : Vector3.zero;
        if (ok && !InZone(l)) ok = false;
        if (ok)
        {
            offAt = -1f;
            float speed = new Vector2(h.PalmVel.x, h.PalmVel.z).magnitude;
            if (speed <= passMaxMps) progress = Mathf.Max(progress, Progress(l)); // a slow pass drags the earth
            if (now >= nextDirt && voices != null)
            {
                nextDirt = now + 0.45f;
                voices.Play(Sfx.Dirt, h.Palm, 0.6f, Random.Range(0.9f, 1.1f));
            }
            Motes m = trap != null ? trap.Motes : null;
            if (m != null && Random.value < 0.7f)
                m.Emit(LidEdgeWorld(shown) + Random.insideUnitSphere * 0.01f, Vector3.up * 0.06f + Random.insideUnitSphere * 0.05f,
                       new Color(0.32f, 0.22f, 0.13f, 0.9f), Random.Range(0.004f, 0.008f), 0.4f, 1.2f, 1f);
        }
        else if (offAt < 0f) offAt = now;
        if (progress >= closeAt)
        {
            state = State.Closing;
            stateT = 0f;
            Debug.Log($"[GOLIATH grave] t={now:F2}: the dirt covers {progress * 100f:F0}% of the pit: the mound CLOSES");
            return;
        }
        if (offAt >= 0f && now - offAt > 0.25f)
        {
            Debug.Log($"[GOLIATH grave] t={now:F2}: the palm left at {progress * 100f:F0}% (needs {closeAt * 100f:F0}%): the dirt slides back");
            state = State.Retract;
            stateT = 0f;
        }
    }

    void Close(float now)
    {
        // the layer runs home, the mound heaves up (easeOutBack), the heap is spent
        shown = Mathf.MoveTowards(shown, 1f, Time.deltaTime * 8f);
        float k = Mathf.Clamp01(stateT / 0.3f);
        float heave = 1f + 1.3f * EaseOutBack(k);
        ShowLid(shown, heave);
        heap.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.35f, k), 1f);
        if (stateT >= 0.12f && tombs.Count > 0) Bury(now);
        if (stateT >= 0.3f + holdS)
        {
            state = State.Settling;
            stateT = 0f;
        }
    }

    void Settle()
    {
        float k = Mathf.Clamp01(stateT / 0.6f);
        ShowLid(1f - k, 2.3f * (1f - k));
        heap.localScale = new Vector3(1f, Mathf.Lerp(0.35f, 1f, k), 1f);
        if (k < 1f) return;
        shown = progress = 0f;
        state = State.Open;
        Debug.Log($"[GOLIATH grave] t={Time.unscaledTime:F2}: the mound settles: the grave is open again ({buried} buried so far)");
    }

    /// <summary>Everyone in the pit dies under the mound: up to its surface for the burst, the full kill juice,
    /// the biggest shake, the grave's thump and a spray of earth.</summary>
    void Bury(float now)
    {
        killBuf.Clear();
        for (int i = 0; i < tombs.Count; i++)
        {
            Ghost g = tombs[i];
            if (g == null || !g.Alive) continue;
            Vector3 l = root.InverseTransformPoint(g.transform.position);
            g.Unearth(root.TransformPoint(new Vector3(l.x, 0.01f + 0.03f * L, l.z)));
            killBuf.Add(g);
        }
        tombs.Clear();
        if (voices != null) voices.Play(Sfx.Thump, root.position, 1f);
        Motes m = trap != null ? trap.Motes : null;
        if (m != null)
            for (int i = 0; i < 40; i++)
                m.Emit(root.TransformPoint(new Vector3(Random.Range(-W, W) * 0.5f, 0.03f * L, Random.Range(-L, L) * 0.5f)),
                       Vector3.up * Random.Range(0.3f, 0.9f) + Random.insideUnitSphere * 0.25f,
                       new Color(0.3f, 0.2f, 0.12f, 1f), Random.Range(0.005f, 0.012f), Random.Range(0.4f, 0.8f), 3.5f, 0.5f);
        if (killBuf.Count == 0) return;
        buried += killBuf.Count;
        if (game != null && game.IsPlaying) game.InstantKills(killBuf, true, buriedShakeK);
        else foreach (Ghost g in killBuf) g.Kill();
        Debug.Log($"[GOLIATH grave] t={now:F2}: BURIED {killBuf.Count} ghost(s): scored, the biggest shake (x{buriedShakeK:F1}); {buried} buried so far");
    }

    // ------------------------------------------------------------------ the dirt layer

    /// <summary>The lid's frame for this pass: its +z along the pass, its origin on the entry edge.</summary>
    void OrientLid()
    {
        Vector3 dir = (axis == 0 ? Vector3.right : Vector3.forward) * sign;
        lid.localRotation = Quaternion.LookRotation(dir, Vector3.up);
        lid.localPosition = -dir * (axis == 0 ? W : L) * 0.5f - dir * 0.01f;
    }

    void ShowLid(float k, float heave)
    {
        bool on = k > 0.005f;
        if (lid.gameObject.activeSelf != on) lid.gameObject.SetActive(on);
        if (!on) return;
        float across = (axis == 0 ? L : W) + 0.03f;
        float along = ((axis == 0 ? W : L) + 0.02f) * k;
        lid.localScale = new Vector3(across, Mathf.Max(heave, 0.05f), Mathf.Max(along, 1e-3f));
    }

    Vector3 LidEdgeWorld(float k) => lid.TransformPoint(new Vector3(Random.Range(-0.4f, 0.4f), 0.02f, 1f));

    // ------------------------------------------------------------------ placement and meshes

    void Place()
    {
        Transform head = recognizer.Head;
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = head.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        L = Mathf.Max(minLengthM, lengthPerHeight * factory.GhostHeightM);
        W = 0.55f * L;
        D = 0.5f * L;
        float floor = factory.FloorY;
        Vector3 at = default;
        Quaternion rot = Quaternion.identity;
        bool found = false;
        // Brief 35: the founder never found it. 0.7-1.25 m out on the floor is 55-65 deg under a standing
        // eye: below the view. Now the bare patch nearest the centre of the gaze, 1.1-2.2 m out.
        Vector3 look = head.forward;
        float bestView = float.MaxValue;
        float[] degs = { 0f, 15f, -15f, 30f, -30f, 45f, -45f };
        float[] dists = { 1.1f, 1.4f, 1.7f, 2.0f, 2.3f };
        foreach (float dist in dists)
        {
            foreach (float deg in degs)
            {
                Vector3 dir = Quaternion.Euler(0f, deg, 0f) * fwd;
                Vector3 c = eye + dir * dist;
                Quaternion q = Quaternion.LookRotation(dir, Vector3.up); // the long axis away from the player
                float view = Vector3.Angle(look, new Vector3(c.x, floor, c.z) - eye) + 3f * dist; // a nearer one wins a tie
                if (view >= bestView || !Bare(c, q, floor)) continue;
                bestView = view;
                at = new Vector3(c.x, floor, c.z);
                rot = q;
                found = true;
            }
        }
        if (!found)
        {
            at = eye + fwd * 1.4f; // no clear patch (or no scan): open floor straight ahead, in view
            at.y = floor;
            rot = Quaternion.LookRotation(fwd, Vector3.up);
        }
        string by = factory.Room != null ? factory.Room.NearestFurniture(at, 1.2f) : "";
        Where = (by.Length > 0 ? "by the " + by : "on the floor") + " " + Wards.Bearing(at - eye, fwd);
        root = new GameObject("Grave").transform;
        root.SetPositionAndRotation(at, rot);
        Material m = factory.VertexMaterial != null ? factory.VertexMaterial : factory.UnlitMaterial;
        Make("Grave Pit", root, PitMesh(L, W, D), m);
        heap = Make("Grave Heap", root, HeapMesh(L, W), m).transform;
        heap.localPosition = new Vector3(W * 0.5f + 0.13f * L + 0.11f * L, 0f, 0f);
        lid = Make("Grave Earth", root, LidMesh(L), m).transform;
        lid.gameObject.SetActive(false);
        state = State.Open;
        Debug.Log($"[GOLIATH grave] the grave opens {(found ? "on bare floor" : "on the floor (no clear patch found: in front)")} " +
                  $"at {at.ToString("F2")}, {Vector3.Distance(new Vector3(eye.x, at.y, eye.z), at):F2} m from the eye: " +
                  $"pit {L * 100f:F0} x {W * 100f:F0} cm, {D * 100f:F0} cm deep, headstone at the far end, the heap on its right; " +
                  $"{Vector3.Angle(look, at - eye):F0} deg from the gaze, {Where}");
    }

    /// <summary>Open floor: the centre, the four corners and the heap all hit the bare floor (no furniture).</summary>
    bool Bare(Vector3 c, Quaternion q, float floor)
    {
        float hx = W * 0.5f + 0.13f * L, hz = L * 0.5f + 0.13f * L;
        Vector3[] pts = { Vector3.zero, new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz), new Vector3(hx, 0, -hz), new Vector3(-hx, 0, -hz),
                          new Vector3(hx + 0.22f * L, 0, 0) };
        foreach (Vector3 o in pts)
        {
            Vector3 p = c + q * o;
            p.y = floor + 1.2f;
            if (!Physics.Raycast(p, Vector3.down, out RaycastHit hit, 2f, RoomScene.Mask, QueryTriggerInteraction.Ignore)) continue; // no scan: the tracking floor
            if (Mathf.Abs(hit.point.y - floor) > 0.03f || hit.normal.y < 0.9f) return false;
        }
        return true;
    }

    GameObject Make(string nm, Transform parent, Mesh mesh, Material m)
    {
        var go = new GameObject(nm);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        var b = new MaterialPropertyBlock();
        b.SetColor(BaseColorId, Color.white);
        b.SetColor(EmissionColorId, new Color(0.015f, 0.01f, 0.008f, 1f));
        b.SetColor(GlowColorId, Color.black);
        b.SetFloat(ClipYId, -1000f);
        mr.SetPropertyBlock(b);
        return go;
    }

    static Color Dirt(System.Random r, float darkK)
    {
        float k = 0.82f + 0.36f * (float)r.NextDouble();
        Color c = Color.Lerp(new Color(0.27f, 0.18f, 0.11f), new Color(0.03f, 0.02f, 0.015f), darkK) * k;
        if (darkK < 0.3f && r.NextDouble() < 0.08) c = new Color(0.3f, 0.07f, 0.05f) * k; // wet, red-brown
        c.a = 1f;
        return c;
    }

    /// <summary>The pit (walls facing in, darkening to black, a black floor), its lumpy rim and the headstone.</summary>
    static Mesh PitMesh(float L, float W, float D)
    {
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        var r = new System.Random(2727);
        float hx = W * 0.5f, hz = L * 0.5f;
        // the walls: 4 sides x 6 columns x 5 rows, facing into the pit
        Vector3[] a = { new Vector3(-hx, 0, -hz), new Vector3(hx, 0, -hz), new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz) };
        const int cols = 6, rows = 5;
        for (int s = 0; s < 4; s++)
        {
            Vector3 p0 = a[s], p1 = a[(s + 1) % 4];
            Vector3 inward = Vector3.Cross(p1 - p0, Vector3.up).normalized; // the rectangle runs anticlockwise from above: this points in
            int o = v.Count;
            for (int y = 0; y <= rows; y++)
                for (int x = 0; x <= cols; x++)
                {
                    float u = x / (float)cols, k = y / (float)rows;
                    bool edge = x == 0 || x == cols || y == 0;
                    Vector3 p = Vector3.Lerp(p0, p1, u) + Vector3.down * (D * k);
                    if (!edge) p += inward * (float)(r.NextDouble() - 0.5) * 0.06f * D; // clods in the wall
                    v.Add(p);
                    c.Add(Dirt(r, 0.25f + 0.75f * k));
                }
            for (int y = 0; y < rows; y++)
                for (int x = 0; x < cols; x++)
                {
                    int i0 = o + y * (cols + 1) + x, i1 = i0 + 1, i2 = i0 + cols + 1, i3 = i2 + 1;
                    t.Add(i0); t.Add(i2); t.Add(i1); // facing into the pit
                    t.Add(i1); t.Add(i2); t.Add(i3);
                }
        }
        // the bottom: black
        int b0 = v.Count;
        v.Add(new Vector3(-hx, -D, -hz)); v.Add(new Vector3(hx, -D, -hz)); v.Add(new Vector3(hx, -D, hz)); v.Add(new Vector3(-hx, -D, hz));
        for (int i = 0; i < 4; i++) c.Add(new Color(0.01f, 0.008f, 0.006f, 1f));
        t.Add(b0); t.Add(b0 + 2); t.Add(b0 + 1);
        t.Add(b0); t.Add(b0 + 3); t.Add(b0 + 2);
        // the rim: a lumpy band round the opening, up to rimH and back down to the floor
        float rimW = 0.13f * L, rimH = 0.05f * L;
        const int ring = 56;
        int r0 = v.Count;
        float[] off = { 0f, 0.35f, 1f };
        float[] hgt = { 0.004f, 1f, 0f };
        for (int j = 0; j < 3; j++)
            for (int i = 0; i <= ring; i++)
            {
                float ang = i / (float)ring * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Sin(ang), 0f, Mathf.Cos(ang));
                // the rectangle's edge in this direction, rounded at the corners
                float sx = Mathf.Abs(dir.x) > 1e-4f ? hx / Mathf.Abs(dir.x) : 1e9f, sz = Mathf.Abs(dir.z) > 1e-4f ? hz / Mathf.Abs(dir.z) : 1e9f;
                Vector3 e = dir * Mathf.Min(sx, sz);
                float lump = 0.75f + 0.5f * (float)r.NextDouble();
                Vector3 p = e + dir * (rimW * off[j] * (j == 1 ? lump : 1f)) + Vector3.up * (j == 1 ? rimH * hgt[j] * lump : rimH * hgt[j]);
                v.Add(p);
                c.Add(Dirt(r, j == 0 ? 0.5f : 0f));
            }
        for (int j = 0; j < 2; j++)
            for (int i = 0; i < ring; i++)
            {
                int i0 = r0 + j * (ring + 1) + i, i1 = i0 + 1, i2 = i0 + ring + 1, i3 = i2 + 1;
                t.Add(i0); t.Add(i2); t.Add(i1);
                t.Add(i1); t.Add(i2); t.Add(i3);
            }
        Headstone(v, c, t, new Vector3(0f, 0f, hz + rimW * 0.75f), 0.62f * W, 0.5f * L, 0.08f * L, r);
        var m = new Mesh { name = "Grave Pit" };
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>A round-topped slab, leaning back, weathered grey with moss at its foot and dark blotches.</summary>
    static void Headstone(List<Vector3> v, List<Color> c, List<int> t, Vector3 foot, float w, float h, float thick, System.Random r)
    {
        const int arc = 12;
        var outline = new List<Vector2> { new Vector2(-w * 0.5f, -0.03f * h), new Vector2(w * 0.5f, -0.03f * h) };
        float sh = h - w * 0.5f;
        outline.Add(new Vector2(w * 0.5f, sh));
        for (int i = 1; i < arc; i++)
        {
            float a = i / (float)arc * Mathf.PI;
            outline.Add(new Vector2(Mathf.Cos(a) * w * 0.5f, sh + Mathf.Sin(a) * w * 0.5f));
        }
        outline.Add(new Vector2(-w * 0.5f, sh));
        Quaternion lean = Quaternion.Euler(-8f, 0f, 4f);
        int n = outline.Count;
        Color Stone(float y)
        {
            float k = 0.85f + 0.25f * (float)r.NextDouble();
            Color s = new Color(0.42f, 0.42f, 0.4f) * k;
            if (y < 0.2f * h) s = Color.Lerp(new Color(0.2f, 0.27f, 0.12f), s, y / (0.2f * h)); // moss
            if (r.NextDouble() < 0.12) s *= 0.6f;
            s.a = 1f;
            return s;
        }
        for (int face = 0; face < 2; face++)
        {
            float z = face == 0 ? -thick * 0.5f : thick * 0.5f;
            int o = v.Count;
            Vector3 cen = foot + lean * new Vector3(0f, sh * 0.6f, z);
            v.Add(cen);
            c.Add(Stone(sh * 0.6f));
            for (int i = 0; i < n; i++)
            {
                v.Add(foot + lean * new Vector3(outline[i].x, outline[i].y, z));
                c.Add(Stone(outline[i].y));
            }
            for (int i = 0; i < n; i++)
            {
                int a0 = o + 1 + i, a1 = o + 1 + (i + 1) % n;
                if (face == 0) { t.Add(o); t.Add(a1); t.Add(a0); }
                else { t.Add(o); t.Add(a0); t.Add(a1); }
            }
        }
        int s0 = v.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 p = new Vector3(outline[i].x, outline[i].y, 0f);
            v.Add(foot + lean * (p + Vector3.back * thick * 0.5f));
            v.Add(foot + lean * (p + Vector3.forward * thick * 0.5f));
            Color sc = Stone(outline[i].y) * 0.85f;
            sc.a = 1f;
            c.Add(sc);
            c.Add(sc);
        }
        for (int i = 0; i < n; i++)
        {
            int a0 = s0 + i * 2, a1 = s0 + ((i + 1) % n) * 2;
            t.Add(a0); t.Add(a1); t.Add(a0 + 1);
            t.Add(a1); t.Add(a1 + 1); t.Add(a0 + 1);
        }
    }

    /// <summary>The spoil heap beside the pit: a long lumpy mound of fresh earth.</summary>
    static Mesh HeapMesh(float L, float W)
    {
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        var r = new System.Random(2728);
        const int nx = 6, nz = 12;
        float hw = 0.11f * L, hl = 0.48f * L, hh = 0.11f * L;
        for (int z = 0; z <= nz; z++)
            for (int x = 0; x <= nx; x++)
            {
                float u = x / (float)nx * 2f - 1f, w = z / (float)nz * 2f - 1f;
                float d = Mathf.Clamp01(1f - (u * u + w * w * 0.9f));
                float lump = 0.8f + 0.4f * (float)r.NextDouble();
                v.Add(new Vector3(u * hw, hh * Mathf.Pow(d, 0.7f) * (d > 0f ? lump : 0f), w * hl));
                c.Add(Dirt(r, 0f));
            }
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                int i0 = z * (nx + 1) + x, i1 = i0 + 1, i2 = i0 + nx + 1, i3 = i2 + 1;
                t.Add(i0); t.Add(i2); t.Add(i1);
                t.Add(i1); t.Add(i2); t.Add(i3);
            }
        var m = new Mesh { name = "Grave Heap" };
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>The dirt layer, unit across (x -0.5..0.5) and along (z 0..1), a lumpy top up to 1 x 0.06 L
    /// (the transform's y scale heaves it into the mound), its leading edge rounded off.</summary>
    static Mesh LidMesh(float L)
    {
        var v = new List<Vector3>();
        var c = new List<Color>();
        var t = new List<int>();
        var r = new System.Random(2729);
        const int nx = 8, nz = 12;
        float top = 0.06f * L;
        for (int z = 0; z <= nz; z++)
            for (int x = 0; x <= nx; x++)
            {
                float u = x / (float)nx - 0.5f, w = z / (float)nz;
                float edge = Mathf.Clamp01((1f - w) / 0.15f);
                float side = Mathf.Clamp01((0.5f - Mathf.Abs(u)) / 0.12f);
                float y = top * (0.6f + 0.5f * (float)r.NextDouble()) * Mathf.Sqrt(edge * side) * (0.75f + 0.25f * Mathf.Sin(w * 9f + u * 7f));
                v.Add(new Vector3(u, y, w));
                c.Add(Dirt(r, 0.05f));
            }
        for (int z = 0; z < nz; z++)
            for (int x = 0; x < nx; x++)
            {
                int i0 = z * (nx + 1) + x, i1 = i0 + 1, i2 = i0 + nx + 1, i3 = i2 + 1;
                t.Add(i0); t.Add(i2); t.Add(i1);
                t.Add(i1); t.Add(i2); t.Add(i3);
            }
        var m = new Mesh { name = "Grave Earth" };
        m.SetVertices(v);
        m.SetColors(c);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    static float EaseOutBack(float k)
    {
        const float c = 1.7f;
        return 1f + (c + 1f) * Mathf.Pow(k - 1f, 3f) + c * Mathf.Pow(k - 1f, 2f);
    }

    // ------------------------------------------------------------------ the off-head soak

    /// <summary>Brief 27 soak: drop a ghost beside the pit (it must land), drop one over it (it must fall in),
    /// then a synthetic flat palm passes across the pit at 15 cm, 0.6 m/s: it must bury.</summary>
    public IEnumerator Soak()
    {
        float w0 = Time.unscaledTime;
        while (state == State.Unplaced && Time.unscaledTime - w0 < 10f) yield return null;
        if (root == null)
        {
            Debug.Log("[GOLIATH grave] SOAK FAILED: the grave never opened");
            yield break;
        }
        // beside: 0.25 m off the pit's side
        Ghost side = Pick();
        if (side != null)
        {
            Vector3 at = root.TransformPoint(new Vector3(-(W * 0.5f + 0.25f), 0f, 0f));
            side.Grab(at + Vector3.up * 0.25f);
            yield return null;
            side.Drop(Vector3.zero, false);
            float s0 = Time.unscaledTime;
            while (side != null && side.Alive && side.Flying && Time.unscaledTime - s0 < 2f) yield return null;
            Debug.Log(side != null && side.Alive && !side.Entombed
                ? $"[GOLIATH grave] SOAK beside PASSED: {side.name} dropped 25 cm beside the pit just landed"
                : "[GOLIATH grave] SOAK beside FAILED: a ghost dropped beside the pit was swallowed");
        }
        Ghost g = Pick();
        if (g == null)
        {
            Debug.Log("[GOLIATH grave] SOAK FAILED: no free ghost to drop in");
            yield break;
        }
        g.Grab(root.position + Vector3.up * 0.3f);
        yield return null;
        g.Drop(Vector3.zero, false);
        float t0 = Time.unscaledTime;
        while (tombs.Count == 0 && Time.unscaledTime - t0 < 2f) yield return null;
        if (tombs.Count == 0)
        {
            Debug.Log($"[GOLIATH grave] SOAK FAILED: {g.name} dropped over the pit did not fall in");
            yield break;
        }
        yield return new WaitForSeconds(0.8f);
        int before = buried;
        HandPose.Hand h = pose.AddSynthetic("SoakPalm");
        float span = W * 0.5f + passMarginM;
        float p0 = Time.unscaledTime;
        const float passS = 1.2f;
        while (Time.unscaledTime - p0 < passS + 0.3f && buried == before)
        {
            float k = Mathf.Clamp01((Time.unscaledTime - p0) / passS);
            Vector3 palm = root.TransformPoint(new Vector3(Mathf.Lerp(-span, span, k), 0.15f, 0f));
            h.Tracked = true;
            h.Flat = true;
            h.Pointing = false;
            h.PalmVel = (palm - h.Palm) / Mathf.Max(Time.deltaTime, 1e-3f);
            if (k == 0f) h.PalmVel = root.right * (2f * span / passS);
            h.Palm = palm;
            h.Tip = palm + root.right * 0.08f;
            h.TipVel = h.PalmVel;
            yield return null;
        }
        float c0 = Time.unscaledTime;
        while (buried == before && Time.unscaledTime - c0 < 1f) yield return null;
        pose.Remove(h);
        Debug.Log(buried > before
            ? $"[GOLIATH grave] SOAK PASSED: {g.name} fell in, a palm pass closed the mound, {buried - before} buried"
            : $"[GOLIATH grave] SOAK FAILED: the palm pass did not bury (state {state}, progress {progress:F2})");
    }

    Ghost Pick()
    {
        Ghost best = null;
        float bd = float.PositiveInfinity;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Trapped || g.Entombed || g.Burrowing || g.Flying || !g.Upright) continue;
            float d = (g.transform.position - root.position).sqrMagnitude;
            if (d < bd)
            {
                bd = d;
                best = g;
            }
        }
        return best;
    }
}
