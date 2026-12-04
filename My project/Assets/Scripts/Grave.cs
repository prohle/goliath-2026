using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 44, the grave is a black hole (the founder: "the blackhole so i can drop the ghosts it should look like a
/// black hold swirling on a flat surface"; and "a hole for me to drop them in is not accurately placed"). It replaces
/// brief 27's dirt pit and its palm pass.
///
/// At boot a swirling black hole opens on a flat, bare patch of floor in front of the player, in the gaze (the same
/// search as the old pit: the centre and its rim must all hit the bare floor). Its look, all procedural and unlit:
/// an outer shadow that darkens the floor around it, three accretion rings textured with a spiral of hot white-gold
/// at the throat through violet to indigo at the rim, each turning at its own rate (inner fastest, so the arms shear
/// into a vortex), a thin photon ring pulsing at the throat, and the event horizon: an opaque black funnel (a hole in
/// the passthrough).
///
/// What you see is what you touch: the capture volume IS the rendered disc. A falling ghost (dropped or thrown) is
/// taken the moment the bottom of its visual bounds comes down to the disc's plane with the centre of its footprint
/// over the disc (within the rendered radius R plus a third of its own half-width: visibly on the swirl). Beside it,
/// it lands. Taken, it spirals in round the centre, tumbling and shrinking, faster and faster, down through the
/// horizon (Ghost.Vortex), and dies there: the burial, a sanctioned kill (scored, the big shake, a thump). A smug
/// ghost is not taken (it is intangible until roasted). Every take, and every landing that missed the edge by under
/// 15 cm, logs the geometry against the drawn edge. Logged as "[GOLIATH grave]".
///
/// Brief 51, the DRAWN black hole (the founder: "show up when user draw a complete shape like a circle on a surface and
/// after 10 seconds, it will auto disappear"): TrapCircle hands over a closed loop drawn ON a surface (OpenDrawn); a hole
/// of the loop's size opens there (0.35 s), swirls DrawnLifeS (10 s), then implodes (CollapseS: it spins up, shrinks to a
/// point, a violet spark burst and a deep thump). Same look, same capture rule as the standing hole (TakeAt). And
/// "anything dragged in goes": a held ghost pushed down onto any hole's disc is let go there, and falls in.
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(HandPose))]
public class Grave : MonoBehaviour
{
    [Tooltip("The disc's rendered (and capture) radius = max(holeRadiusMinM, holeRadiusPerHeight x the ghost height).")]
    [SerializeField] float holeRadiusMinM = 0.16f;
    [SerializeField] float holeRadiusPerHeight = 1.5f;
    [Tooltip("A take needs the footprint's centre within R + this share of the ghost's half-width (visibly on the swirl).")]
    [SerializeField] float footprintK = 0.35f;
    [SerializeField] float swallowShakeK = 1.8f;

    enum State { Unplaced, Open }

    GhostFactory factory;
    GameManager game;
    GhostVoices voices;
    TrapCircle trap;
    FlickRecognizer recognizer;
    State state = State.Unplaced;
    Transform root, core, photon, halo;
    readonly Transform[] rings = new Transform[3];
    static readonly float[] RingSpin = { 2.6f, 1.5f, 0.75f };
    Material photonMat;
    float R, discY;
    float bootAt;
    // brief 51: the drawn black holes
    sealed class Hole
    {
        public Transform Root, Core, Photon, Halo;
        public readonly Transform[] Rings = new Transform[3];
        public Material PhotonMat;
        public float R, DiscY, BornAt;
        public string On;
    }
    readonly List<Hole> drawn = new List<Hole>();
    readonly Dictionary<Ghost, Vector3> tombAt = new Dictionary<Ghost, Vector3>();
    Texture2D swirlA, swirlB, shadowTex;
    GhostGrab grab;
    public const float DrawnLifeS = 10f;
    const float CollapseS = 0.7f, OpenS = 0.35f;
    const int MaxDrawn = 2;
    /// <summary>Brief 51: drawn holes opened / imploded since boot, and open now.</summary>
    public int DrawnOpened { get; private set; }
    public int DrawnCollapsed { get; private set; }
    public int DrawnOpen => drawn.Count;
    public int Swallowed => swallowed;
    // brief 48: pinch-hold the rim 0.4 s and drag to move the black hole
    HandPose pose;
    HandPose.Hand rimHand;
    float rimSince = -1f;
    Vector3 rimOffset;
    bool moving;
    const float RimHoldS = 0.4f;
    int swallowed;
    readonly List<Ghost> tombs = new List<Ghost>();
    readonly List<Ghost> killBuf = new List<Ghost>();
    readonly Dictionary<Ghost, float> missLogged = new Dictionary<Ghost, float>();
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

    public bool Open => state == State.Open;
    public int Tombs => tombs.Count;
    /// <summary>Brief 44: the rendered radius, which is the capture radius (metres).</summary>
    public float Radius => R;
    public Vector3 Centre => root != null ? root.position : Vector3.zero;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
        voices = GetComponent<GhostVoices>();
        trap = GetComponent<TrapCircle>();
        recognizer = GetComponent<FlickRecognizer>();
        pose = GetComponent<HandPose>();
        grab = GetComponent<GhostGrab>();
    }

    void Start() => bootAt = Time.unscaledTime;

    /// <summary>Brief 35: where it opened, for the HUD ("by the couch ahead-left"); "" before.</summary>
    public string Where { get; private set; } = "";

    void Update()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float now = Time.unscaledTime;
        TickDrawn(now, Time.deltaTime);
        if (state == State.Unplaced)
        {
            RoomScene room = factory.Room;
            // brief 58: the black hole hangs at hand height on the RIGHT of the play frame, so it waits for the frame
            bool ready = PlayFrame.TryEquipmentAt(HoleAhead, HoleSide, HoleUp, out _);
            if (ready && now - bootAt > 3f && recognizer != null && recognizer.Head != null) Place();
            FrameCost.Add(FrameCost.Grave, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
            return;
        }
        // brief 58: the standing hole stays out of the opening's establishing shots
        bool show = !StoryMode.Opening;
        if (root != null && root.gameObject.activeSelf != show) root.gameObject.SetActive(show);
        if (!show) { FrameCost.Add(FrameCost.Grave, System.Diagnostics.Stopwatch.GetTimestamp() - t0); return; }
        float dt = Time.deltaTime;
        Move(now);
        for (int i = 0; i < rings.Length; i++) rings[i].localRotation *= Quaternion.Euler(0f, -RingSpin[i] * Mathf.Rad2Deg * dt, 0f);
        float pulse = 0.75f + 0.25f * Mathf.Sin(now * 5.3f) * Mathf.Sin(now * 1.7f);
        photonMat.SetColor(BaseColorId, new Color(1f, 0.86f, 0.62f, 0.85f * pulse));
        photon.localRotation *= Quaternion.Euler(0f, -3.5f * Mathf.Rad2Deg * dt, 0f);
        halo.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin(now * 2.1f)); // the shadow breathes
        killBuf.Clear();
        for (int i = tombs.Count - 1; i >= 0; i--)
        {
            Ghost g = tombs[i];
            if (g == null || !g.Alive) { tombs.RemoveAt(i); continue; }
            if (!g.VortexDone) continue;
            tombs.RemoveAt(i);
            Vector3 throat = tombAt.TryGetValue(g, out Vector3 ta) ? ta : root.position;
            tombAt.Remove(g);
            g.Unearth(throat + Vector3.up * 0.01f); // the burst comes out of the throat
            killBuf.Add(g);
        }
        if (killBuf.Count > 0) Swallow(now);
        DragIn(root.position, R, discY);
        FrameCost.Add(FrameCost.Grave, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    // ------------------------------------------------------------------ brief 51: the drawn black hole

    /// <summary>TrapCircle: a closed loop drawn on a surface. A hole of the loop's size opens there (centre on the surface).</summary>
    public void OpenDrawn(Vector3 centre, float r, string on)
    {
        if (factory.UnlitMaterial == null) return;
        if (drawn.Count >= MaxDrawn)
        {
            Hole oldest = drawn[0];
            oldest.BornAt = Mathf.Min(oldest.BornAt, Time.unscaledTime - DrawnLifeS); // it implodes now
        }
        r = Mathf.Clamp(r, Mathf.Max(holeRadiusMinM * 0.75f, 0.1f), 0.32f);
        Hole h = BuildLook(centre, r, "Drawn Black Hole");
        h.DiscY = centre.y;
        h.BornAt = Time.unscaledTime;
        h.On = on;
        h.Root.localScale = Vector3.one * 0.01f;
        drawn.Add(h);
        DrawnOpened++;
        if (voices != null)
        {
            voices.Play(Sfx.Whoosh, centre, 1f, 0.5f);
            voices.Play(Sfx.Dirt, centre, 0.6f, 0.6f);
        }
        Motes m = trap != null ? trap.Motes : null;
        if (m != null)
            for (int i = 0; i < 20; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                Vector3 rim = centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r * 1.2f + Vector3.up * 0.01f;
                m.Emit(rim, (centre - rim) * 1.5f + Vector3.up * 0.05f, new Color(0.7f, 0.45f, 1f, 0.9f), Random.Range(0.004f, 0.009f), 0.6f, 0f, 0.4f);
            }
        Debug.Log($"[GOLIATH grave] t={Time.unscaledTime:F2}: a DRAWN black hole opens {on} at {centre.ToString("F3")}, R {r * 100f:F1} cm " +
                  $"(= the capture radius), {Vector3.Distance(factory.HeadWorld, centre):F2} m from the eye: it implodes in {DrawnLifeS:F0} s ({DrawnOpened} drawn so far)");
    }

    void TickDrawn(float now, float dt)
    {
        for (int k = drawn.Count - 1; k >= 0; k--)
        {
            Hole h = drawn[k];
            float age = now - h.BornAt;
            float collapse = Mathf.Clamp01((age - DrawnLifeS) / CollapseS);
            float spin = 1f + 7f * collapse * collapse;
            for (int i = 0; i < h.Rings.Length; i++) h.Rings[i].localRotation *= Quaternion.Euler(0f, -RingSpin[i] * spin * Mathf.Rad2Deg * dt, 0f);
            h.Photon.localRotation *= Quaternion.Euler(0f, -3.5f * spin * Mathf.Rad2Deg * dt, 0f);
            float pulse = 0.75f + 0.25f * Mathf.Sin(now * 5.3f) * Mathf.Sin(now * 1.7f);
            h.PhotonMat.SetColor(BaseColorId, new Color(1f, 0.86f, 0.62f, Mathf.Clamp01(0.85f * pulse + collapse)));
            float open = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / OpenS));
            float shrink = 1f - collapse * collapse;
            h.Root.localScale = Vector3.one * Mathf.Max(open * shrink * (1f + 0.15f * Mathf.Sin(collapse * Mathf.PI)), 0.01f);
            if (collapse < 1f)
            {
                if (age < DrawnLifeS) DragIn(h.Root.position, h.R, h.DiscY);
                continue;
            }
            // the implosion's end: a violet spark burst out of the point, a deep thump
            Vector3 c = h.Root.position;
            Motes m = trap != null ? trap.Motes : null;
            if (m != null)
                for (int i = 0; i < 36; i++)
                    m.Emit(c + Vector3.up * 0.01f, Random.onUnitSphere * Random.Range(0.3f, 1.1f) + Vector3.up * 0.3f,
                           i % 3 == 0 ? new Color(1f, 0.9f, 0.7f, 0.95f) : new Color(0.65f, 0.4f, 1f, 0.9f), Random.Range(0.004f, 0.01f), 0.7f, 0.6f, 1.2f);
            if (voices != null)
            {
                voices.Play(Sfx.Thump, c, 1f, 0.45f);
                voices.Play(Sfx.Pop, c, 0.8f, 0.5f);
            }
            DrawnCollapsed++;
            Debug.Log($"[GOLIATH grave] t={now:F2}: the DRAWN black hole {h.On} IMPLODES after {DrawnLifeS:F0} s ({DrawnCollapsed} collapsed so far, {swallowed} swallowed in all)");
            DestroyHole(h);
            drawn.RemoveAt(k);
        }
    }

    void DestroyHole(Hole h)
    {
        foreach (MeshFilter mf in h.Root.GetComponentsInChildren<MeshFilter>())
            if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
        foreach (MeshRenderer mr in h.Root.GetComponentsInChildren<MeshRenderer>())
            if (mr.sharedMaterial != null) Destroy(mr.sharedMaterial);
        Destroy(h.Root.gameObject);
    }

    /// <summary>Brief 51, "anything dragged in goes": a held ghost whose visual bottom is pushed down to a disc, its centre
    /// over the disc, is let go there (GhostGrab.LetGoOf), and the fall's capture takes it.</summary>
    void DragIn(Vector3 c, float r, float y)
    {
        if (grab == null) return;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || !g.Held || g.Smug) continue;
            Bounds b = g.VisualBounds;
            if (b.min.y > y + 0.02f || b.max.y < y - 0.05f) continue;
            float dx = b.center.x - c.x, dz = b.center.z - c.z;
            if (dx * dx + dz * dz > r * r) continue;
            grab.LetGoOf(g, $"dragged down onto a black hole's disc ({Mathf.Sqrt(dx * dx + dz * dz) * 100f:F1} cm from its centre, R {r * 100f:F1} cm)");
        }
    }
    // ------------------------------------------------------------------ brief 48: movable

    bool AnyHeld()
    {
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
            if (live[i].Held) return true;
        return false;
    }

    /// <summary>Pinch the black hole's rim (its drawn edge, +-5 cm, within 8 cm of the floor plane), hold 0.4 s, drag: it
    /// follows on the floor plane. Never while a ghost is held (that pinch is a drop). shortcut: the plane height stays
    /// where it opened (no re-check of the floor under the new spot); move it over bare floor.</summary>
    void Move(float now)
    {
        if (pose == null) return;
        IReadOnlyList<HandPose.Hand> hs = pose.Hands;
        if (moving)
        {
            bool still = rimHand.Tracked && Pinched(rimHand, out Vector3 mid0);
            if (still)
            {
                Pinched(rimHand, out Vector3 mid);
                Vector3 to = mid + rimOffset;
                root.position = new Vector3(to.x, discY, to.z);
                return;
            }
            moving = false;
            rimHand = null;
            rimSince = -1f;
            Where = "moved by hand";
            Debug.Log($"[GOLIATH grave] t={now:F2}: the black hole is MOVED to {root.position.ToString("F3")} " +
                      $"({Vector3.Distance(new Vector3(factory.HeadWorld.x, discY, factory.HeadWorld.z), root.position):F2} m from the eye)");
            return;
        }
        if (rimHand != null)
        {
            Vector3 mid = Vector3.zero;
            bool ok = rimHand.Tracked && Pinched(rimHand, out mid) && OnRim(mid) && !AnyHeld();
            if (!ok) { rimHand = null; rimSince = -1f; return; }
            if (now - rimSince >= RimHoldS)
            {
                moving = true;
                rimOffset = root.position - mid;
                rimOffset.y = 0f;
                Debug.Log($"[GOLIATH grave] t={now:F2}: the rim is held {RimHoldS:F1} s: dragging the black hole from {root.position.ToString("F3")}");
            }
            return;
        }
        if (AnyHeld()) return;
        for (int i = 0; i < hs.Count; i++)
        {
            HandPose.Hand h = hs[i];
            if (!h.Tracked || !Pinched(h, out Vector3 mid) || !OnRim(mid)) continue;
            rimHand = h;
            rimSince = now;
            return;
        }
    }

    bool Pinched(HandPose.Hand h, out Vector3 mid)
    {
        mid = default;
        if (h.Thumb == null || h.Index == null) return false;
        mid = 0.5f * (h.Thumb.position + h.Index.position);
        float gap = Vector3.Distance(h.Thumb.position, h.Index.position);
        return gap < 0.025f || (h.Ovr != null && h.Ovr.GetFingerPinchStrength(OVRHand.HandFinger.Index) > 0.8f);
    }

    /// <summary>Brief 68 (the founder, 2 Dec: "reposition the blackhole via drag pull, hold or pinch to move"): pinch
    /// ANYWHERE on the swirl — within its rendered radius, at its height — instead of the old 5 cm rim band nobody
    /// could find. The hold-and-drag rule (0.4 s, never while a ghost is held) is unchanged.</summary>
    bool OnRim(Vector3 p)
    {
        float dx = p.x - root.position.x, dz = p.z - root.position.z;
        float r = Mathf.Sqrt(dx * dx + dz * dz);
        return r <= R + 0.05f && Mathf.Abs(p.y - discY) <= 0.10f;
    }

    // ------------------------------------------------------------------ the take

    /// <summary>Ghost.Fly, every frame of a fall (and at the landing): true when the black hole takes it. The rule is
    /// the rendered disc: the bottom of its visual bounds down at the disc's plane, the centre of its footprint within
    /// R + footprintK x its half-width of the centre.</summary>
    public bool TryTake(Ghost g, Vector3 localP)
    {
        if (g == null || !g.Alive || g.InVortex || g.Held || !g.FromHand) return false;
        for (int i = 0; i < drawn.Count; i++)
        {
            Hole h = drawn[i];
            if (Time.unscaledTime - h.BornAt >= DrawnLifeS + CollapseS) continue;
            if (TakeAt(g, localP, h.Root.position, h.R, h.DiscY, "the DRAWN black hole")) return true;
        }
        return Open && root != null && root.gameObject.activeSelf && TakeAt(g, localP, root.position, R, discY, "the black hole");
    }

    /// <summary>Brief 51: one hole's capture (the standing and the drawn ones share it): the rendered disc is the rule.</summary>
    bool TakeAt(Ghost g, Vector3 localP, Vector3 c, float R, float discY, string which)
    {
        Bounds b = g.VisualBounds;
        float half = Mathf.Max(b.extents.x, b.extents.z);
        float dx = b.center.x - c.x, dz = b.center.z - c.z;
        float off = Mathf.Sqrt(dx * dx + dz * dz);
        float edge = R + footprintK * half;
        if (off > R + half + 0.15f) return false; // nowhere near
        Vector3 feet = factory.Horde.TransformPoint(localP);
        bool down = b.min.y <= discY + 0.025f || feet.y <= discY + 0.005f;
        if (!down) return false;
        if (off > edge || g.Smug)
        {
            // landing beside it (or a smug one bounced): log the miss against the drawn edge, once per ghost per second
            if (feet.y <= discY + 0.01f && (!missLogged.TryGetValue(g, out float at) || Time.unscaledTime - at > 1f))
            {
                missLogged[g] = Time.unscaledTime;
                Debug.Log($"[GOLIATH grave] t={Time.unscaledTime:F2}: {g.name} lands {(off - R) * 100f:F1} cm outside the rendered edge " +
                          $"(footprint centre {off * 100f:F1} cm from the centre, R {R * 100f:F1} cm, half-width {half * 100f:F1} cm, take edge {edge * 100f:F1} cm)" +
                          $"{(g.Smug ? ": SMUG, it bounces off the hole" : ": beside it, not taken")}");
                if (g.Smug) g.Rebuff();
            }
            return false;
        }
        g.Vortex(c, discY);
        tombs.Add(g);
        tombAt[g] = c;
        if (voices != null)
        {
            voices.Play(Sfx.Whoosh, c, 1f, 0.45f);
            voices.Say(g, VoiceKind.Scream);
        }
        Motes m = trap != null ? trap.Motes : null;
        if (m != null)
            for (int i = 0; i < 14; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                Vector3 rim = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * R * Random.Range(0.6f, 1f) + Vector3.up * 0.01f;
                Vector3 inward = (c - rim).normalized * 0.25f + Vector3.Cross(Vector3.up, c - rim).normalized * 0.35f;
                m.Emit(rim, inward, new Color(0.7f, 0.45f, 1f, 0.9f), Random.Range(0.004f, 0.009f), 0.5f, 0f, 0.4f);
            }
        Debug.Log($"[GOLIATH grave] t={Time.unscaledTime:F2}: {g.name} TAKEN by {which}: its footprint centre {off * 100f:F1} cm from the centre, " +
                  $"{(R - off) * 100f:F1} cm inside the rendered edge (R {R * 100f:F1} cm; take edge {edge * 100f:F1} cm = R + {footprintK:F2} x its " +
                  $"{half * 100f:F1} cm half-width), its soles {(b.min.y - discY) * 100f:F1} cm over the disc: it spirals in");
        return true;
    }

    void Swallow(float now)
    {
        swallowed += killBuf.Count;
        if (voices != null) voices.Play(Sfx.Thump, root.position, 1f, 0.6f);
        if (game != null && game.IsPlaying) game.InstantKills(killBuf, true, swallowShakeK);
        else foreach (Ghost g in killBuf) g.Kill();
        Debug.Log($"[GOLIATH grave] t={now:F2}: the black hole SWALLOWS {killBuf.Count} ghost(s) through the horizon: buried, scored, " +
                  $"the big shake (x{swallowShakeK:F1}); {swallowed} so far");
    }

    // ------------------------------------------------------------------ placement

    void Place()
    {
        Transform head = recognizer.Head;
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = head.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        R = Mathf.Max(holeRadiusMinM, holeRadiusPerHeight * factory.GhostHeightM);
        float floor = factory.FloorY;
        Vector3 at = default;
        bool found = false;
        if (PlayFrame.Valid)
        {
            // Brief 58 (the founder: "the blackhole and garlic and cross should be within reach hand level, right now, they
            // are on the floor"): a level swirl in mid-air on the RIGHT, under hand height, within arm's reach. The capture
            // rule is unchanged (the rendered disc's plane): a ghost let go over it falls onto the swirl and is taken.
            if (!PlayFrame.TryEquipmentAt(HoleAhead, HoleSide, HoleUp, out at)) return;
            discY = at.y;
            Where = "at hand height, dead ahead"; // brief 68: the user's middle, not off to the right
            Build(at);
            state = State.Open;
            PlayFrame.Rederived -= OnRederived;
            PlayFrame.Rederived += OnRederived;
            Debug.Log($"[GOLIATH grave] the BLACK HOLE opens at HAND HEIGHT dead ahead at {at.ToString("F3")} ({HoleAhead * 100f:F0} cm ahead, " +
                      $"hand height {PlayFrame.HandY:F2} {HoleUp * 100f:+0;-0} cm; floor {floor:F2}, " +
                      $"{at.y - floor:F2} m over it), {Vector3.Distance(eye, at):F2} m from the eye: rendered radius {R * 100f:F1} cm = the capture radius");
            return;
        }
        // Brief 35: the bare patch nearest the centre of the gaze; brief 48: 0.6-1.1 m out, within arm's reach
        Vector3 look = head.forward;
        float bestView = float.MaxValue;
        float[] degs = { 0f, 15f, -15f, 30f, -30f, 45f, -45f };
        float[] dists = { 0.6f, 0.7f, 0.8f, 0.95f, 1.1f }; // brief 48: within arm's reach (the founder's hand drops them in)
        foreach (float dist in dists)
        {
            foreach (float deg in degs)
            {
                Vector3 dir = Quaternion.Euler(0f, deg, 0f) * fwd;
                Vector3 c = eye + dir * dist;
                float view = Vector3.Angle(look, new Vector3(c.x, floor, c.z) - eye) + 3f * dist; // a nearer one wins a tie
                if (view >= bestView || !Bare(c, floor, out float y)) continue;
                bestView = view;
                at = new Vector3(c.x, y, c.z);
                found = true;
            }
        }
        if (!found)
        {
            at = eye + fwd * 0.7f; // no clear patch (or no scan): open floor straight ahead, in view
            at.y = floor;
        }
        discY = at.y;
        string by = factory.Room != null ? factory.Room.NearestFurniture(at, 1.2f) : "";
        Where = (by.Length > 0 ? "by the " + by : "on the floor") + " " + Wards.Bearing(at - eye, fwd);
        Build(at);
        state = State.Open;
        Debug.Log($"[GOLIATH grave] the BLACK HOLE opens {(found ? "on bare flat floor" : "on the floor (no clear patch found: in front)")} " +
                  $"at {at.ToString("F3")}, {Vector3.Distance(new Vector3(eye.x, at.y, eye.z), at):F2} m from the eye, {Vector3.Angle(look, at - eye):F0} deg " +
                  $"from the gaze, {Where}: rendered radius {R * 100f:F1} cm = the capture radius (horizon {0.42f * R * 100f:F1} cm), " +
                  $"the disc's plane at y {discY:F3} (floor {floor:F3})");
    }

    const float HoleAhead = 0.38f, HoleSide = 0f, HoleUp = 0.02f; // brief 68: dead ahead, the user's middle (was 18 cm right)

    /// <summary>Brief 58: an OS recenter re-derived the play frame: the hole keeps its place round the player.</summary>
    void OnRederived()
    {
        if (root == null) return;
        Vector3 was = root.position;
        Vector3 to = PlayFrame.Carry(was);
        root.position = to;
        discY = to.y;
        Debug.Log($"[GOLIATH recenter] the black hole is carried from {was.ToString("F2")} to {to.ToString("F2")}");
    }

    void OnDestroy() => PlayFrame.Rederived -= OnRederived;

    /// <summary>Flat, bare floor under the whole disc and its shadow: the centre and eight points round 1.25 R.</summary>
    bool Bare(Vector3 c, float floor, out float y)
    {
        y = floor;
        float rr = 1.25f * R;
        float sum = 0f;
        int hits = 0;
        for (int i = -1; i < 8; i++)
        {
            Vector3 p = i < 0 ? c : c + new Vector3(Mathf.Cos(i * Mathf.PI / 4f), 0f, Mathf.Sin(i * Mathf.PI / 4f)) * rr;
            p.y = floor + 1.2f;
            if (!Physics.Raycast(p, Vector3.down, out RaycastHit hit, 2f, RoomScene.Mask, QueryTriggerInteraction.Ignore)) continue; // no scan: the tracking floor
            if (Mathf.Abs(hit.point.y - floor) > 0.03f || hit.normal.y < 0.95f) return false;
            sum += hit.point.y;
            hits++;
        }
        if (hits > 0) y = sum / hits; // the disc sits exactly on what the rays met
        return true;
    }

    // ------------------------------------------------------------------ the look

    void Build(Vector3 at)
    {
        Hole h = BuildLook(at, R, "Black Hole");
        root = h.Root;
        halo = h.Halo;
        for (int i = 0; i < rings.Length; i++) rings[i] = h.Rings[i];
        photon = h.Photon;
        photonMat = h.PhotonMat;
        core = h.Core;
    }

    /// <summary>The look of a hole of radius r at at (brief 51: the standing one and every drawn one).</summary>
    Hole BuildLook(Vector3 at, float r, string nm)
    {
        var h = new Hole { R = r, DiscY = at.y };
        h.Root = new GameObject(nm).transform;
        h.Root.position = at;
        Material unlit = factory.UnlitMaterial;
        if (swirlA == null)
        {
            swirlA = SwirlTexture(4, 7.5f, 1);
            swirlB = SwirlTexture(6, -6f, 2);
            shadowTex = ShadowTexture();
        }
        h.Halo = Layer(h.Root, "Shadow", Annulus(r * 0.9f, r * 1.3f, r * 1.3f, 72), unlit, shadowTex, Color.white, 2990, 0.0015f);
        for (int i = 0; i < h.Rings.Length; i++)
        {
            float r0 = r * (i == 0 ? 0.40f : i == 1 ? 0.56f : 0.76f), r1 = r * (i == 0 ? 0.62f : i == 1 ? 0.82f : 1.0f);
            h.Rings[i] = Layer(h.Root, "Accretion " + i, Annulus(r0, r1, r, 72), unlit, i == 1 ? swirlB : swirlA, new Color(1f, 1f, 1f, i == 2 ? 0.9f : 1f), 2991 + i, 0.002f + 0.0006f * i);
            h.Rings[i].localRotation = Quaternion.Euler(0f, i * 47f, 0f);
        }
        h.Photon = Layer(h.Root, "Photon Ring", Annulus(r * 0.415f, r * 0.45f, r, 72), unlit, null, new Color(1f, 0.86f, 0.62f, 0.85f), 2995, 0.0045f);
        h.PhotonMat = h.Photon.GetComponent<MeshRenderer>().sharedMaterial;
        h.Core = Layer(h.Root, "Event Horizon", Funnel(r * 0.43f, r * 0.22f), unlit, null, Color.black, 2996, 0.004f);
        return h;
    }

    Transform Layer(Transform parent, string nm, Mesh mesh, Material unlit, Texture2D tex, Color c, int queue, float lift)
    {
        var go = new GameObject(nm);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.up * lift;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var m = new Material(unlit) { renderQueue = queue };
        if (tex != null)
        {
            m.SetTexture(BaseMapId, tex);
            m.mainTexture = tex;
        }
        m.SetColor(BaseColorId, c);
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go.transform;
    }

    /// <summary>A flat ring r0..r1 facing up, its UVs planar over a disc of radius uvR (the swirl's polar frame).</summary>
    static Mesh Annulus(float r0, float r1, float uvR, int n)
    {
        var v = new Vector3[(n + 1) * 2];
        var uv = new Vector2[v.Length];
        var t = new int[n * 6];
        for (int i = 0; i <= n; i++)
        {
            float a = i / (float)n * Mathf.PI * 2f;
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v[i * 2] = d * r0;
            v[i * 2 + 1] = d * r1;
            uv[i * 2] = new Vector2(0.5f + d.x * r0 / (2f * uvR), 0.5f + d.z * r0 / (2f * uvR));
            uv[i * 2 + 1] = new Vector2(0.5f + d.x * r1 / (2f * uvR), 0.5f + d.z * r1 / (2f * uvR));
        }
        for (int i = 0; i < n; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            t[i * 6] = a; t[i * 6 + 1] = c; t[i * 6 + 2] = b;
            t[i * 6 + 3] = b; t[i * 6 + 4] = c; t[i * 6 + 5] = d;
        }
        var m = new Mesh { name = "Annulus", vertices = v, uv = uv, triangles = t };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>The event horizon: a black disc that sinks to a throat depth at its centre (a well, read at an angle).</summary>
    static Mesh Funnel(float r, float depth)
    {
        const int n = 64, rows = 6;
        var v = new List<Vector3> { new Vector3(0f, -depth, 0f) };
        var t = new List<int>();
        for (int j = 1; j <= rows; j++)
        {
            float k = j / (float)rows;
            float y = -depth * (1f - k) * (1f - k);
            for (int i = 0; i < n; i++)
            {
                float a = i / (float)n * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Cos(a) * r * k, y, Mathf.Sin(a) * r * k));
            }
        }
        for (int i = 0; i < n; i++) { t.Add(0); t.Add(1 + (i + 1) % n); t.Add(1 + i); }
        for (int j = 1; j < rows; j++)
        {
            int o0 = 1 + (j - 1) * n, o1 = 1 + j * n;
            for (int i = 0; i < n; i++)
            {
                int i1 = (i + 1) % n;
                t.Add(o0 + i); t.Add(o0 + i1); t.Add(o1 + i);
                t.Add(o0 + i1); t.Add(o1 + i1); t.Add(o1 + i);
            }
        }
        var m = new Mesh { name = "Event Horizon" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>The accretion swirl, 256 px (brief 48, richer): log-spiral arms (`arms` of them, wound by `pitch`; a negative
    /// pitch winds the other way so adjacent rings shear against each other), a fine second set of filaments, a hash-noise
    /// turbulence breaking the arms into streaks, hot white-gold at the throat (r 0.42) through violet to dark indigo, a
    /// darkening inside 0.55 R (the inner darkness: the light drowns toward the horizon), and the alpha full to 0.9 R and
    /// gone at R (the visible edge is the capture edge). One-off at boot, per-frame cost zero.</summary>
    static Texture2D SwirlTexture(int arms, float pitch, int seed)
    {
        const int N = 256;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        var px = new Color[N * N];
        Color hot = new Color(1f, 0.82f, 0.55f), violet = new Color(0.52f, 0.16f, 0.78f), indigo = new Color(0.07f, 0.02f, 0.16f);
        Color white = new Color(1f, 0.96f, 0.9f);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, w = (y + 0.5f) / N * 2f - 1f;
                float r = Mathf.Sqrt(u * u + w * w);
                float th = Mathf.Atan2(w, u);
                float lr = Mathf.Log(Mathf.Max(r, 0.05f));
                float arm = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(arms * th + pitch * lr), 2.2f);
                float fine = 0.5f + 0.5f * Mathf.Cos((arms * 3 - 1) * th + 2.2f * pitch * lr + 1.3f + seed);
                // turbulence: value noise in the spiral's own frame (angle, log radius), so the streaks follow the arms
                float turb = Noise(th * (16f / (2f * Mathf.PI)) + seed * 3f, lr * 9f);
                float k = Mathf.InverseLerp(0.42f, 1f, r);
                Color c = k < 0.35f ? Color.Lerp(hot, violet, k / 0.35f) : Color.Lerp(violet, indigo, (k - 0.35f) / 0.65f);
                float lum = Mathf.Lerp(0.3f, 1.2f, arm) * (0.75f + 0.25f * fine) * (0.7f + 0.6f * turb) * Mathf.Lerp(1.4f, 0.8f, k);
                c *= lum;
                // hot spots: the arms' crests near the throat burn white
                c = Color.Lerp(c, white, Mathf.Clamp01((arm - 0.7f) * 3f) * Mathf.Clamp01(1f - k * 2.5f) * 0.7f);
                // inner darkness: fade toward black inside 0.55 R
                c *= Mathf.Lerp(0.25f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.62f, r)));
                float a = r < 0.4f ? 0f : r > 1f ? 0f : r > 0.9f ? 1f - (r - 0.9f) / 0.1f : 1f;
                a *= Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(arm + 0.35f * turb));
                c.a = Mathf.Clamp01(a);
                px[y * N + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    static float Hash(int x, int y)
    {
        uint h = (uint)(x * 374761393 + y * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        return ((h ^ (h >> 16)) & 0xFFFFu) / 65535f;
    }

    /// <summary>Smooth value noise 0..1, periodic in x with period 16 cells (so it closes round the disc).</summary>
    static float Noise(float x, float y)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        int x0 = ((xi % 16) + 16) % 16, x1 = (x0 + 1) % 16;
        float a = Mathf.Lerp(Hash(x0, yi), Hash(x1, yi), fx), b = Mathf.Lerp(Hash(x0, yi + 1), Hash(x1, yi + 1), fx);
        return Mathf.Lerp(a, b, fy);
    }

    /// <summary>The shadow round it: black, its alpha 0.65 at 0.9 R falling to 0 at 1.3 R (the floor darkens toward it).</summary>
    static Texture2D ShadowTexture()
    {
        const int N = 128;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, w = (y + 0.5f) / N * 2f - 1f;
                float r = Mathf.Sqrt(u * u + w * w) * 1.3f; // in units of R
                float a = r < 0.9f ? 0.65f : r > 1.3f ? 0f : 0.65f * (1f - (r - 0.9f) / 0.4f) * (1f - (r - 0.9f) / 0.4f);
                px[y * N + x] = new Color(0f, 0f, 0.01f, a);
            }
        tex.SetPixels(px);
        tex.Apply(false);
        return tex;
    }

    // ------------------------------------------------------------------ the off-head soak

    /// <summary>Brief 44 soak: a ghost dropped with its centre 2 cm inside the rendered edge must be taken and swallowed
    /// (the burial kill); one dropped with its footprint 3 cm past the take edge must land beside it. "SHOT" marks the screenshot.</summary>
    public IEnumerator Soak()
    {
        float w0 = Time.unscaledTime;
        while (state == State.Unplaced && Time.unscaledTime - w0 < 10f) yield return null;
        if (root == null)
        {
            Debug.Log("[GOLIATH grave] SOAK FAILED: the black hole never opened");
            yield break;
        }
        Vector3 eye = factory.HeadWorld;
        Vector3 side = Vector3.Cross(Vector3.up, new Vector3(root.position.x - eye.x, 0f, root.position.z - eye.z)).normalized;
        Debug.Log($"[GOLIATH grave] SOAK SHOT blackhole now: the disc at {root.position.ToString("F2")}, R {R * 100f:F1} cm, {Vector3.Distance(eye, root.position):F2} m from the eye");
        yield return new WaitForSecondsRealtime(2.5f);
        // beside: the footprint centre 3 cm past the take edge
        Ghost b = Pick();
        if (b != null)
        {
            float half = b.VisualHalfWidth;
            Vector3 at = root.position + side * (R + footprintK * half + 0.03f);
            b.Grab(at + Vector3.up * 0.25f);
            yield return null;
            b.Drop(Vector3.zero, false);
            float s0 = Time.unscaledTime;
            while (b != null && b.Alive && b.Flying && Time.unscaledTime - s0 < 2f) yield return null;
            Debug.Log(b != null && b.Alive && !b.Entombed
                ? $"[GOLIATH grave] SOAK beside PASSED: {b.name} dropped with its footprint 3 cm past the take edge landed beside the hole"
                : "[GOLIATH grave] SOAK beside FAILED: a ghost dropped beside the black hole was taken");
        }
        Ghost g = Pick();
        if (g == null)
        {
            Debug.Log("[GOLIATH grave] SOAK FAILED: no free ghost to drop in");
            yield break;
        }
        int before = swallowed;
        Vector3 inAt = root.position - side * (R - 0.02f);
        g.Grab(inAt + Vector3.up * 0.25f);
        yield return null;
        g.Drop(Vector3.zero, false);
        float t0 = Time.unscaledTime;
        while (!g.InVortex && g.Alive && Time.unscaledTime - t0 < 2f) yield return null;
        bool taken = g.InVortex;
        if (taken) Debug.Log($"[GOLIATH grave] SOAK SHOT spiral now: {g.name} spiralling down the black hole");
        while (swallowed == before && Time.unscaledTime - t0 < 4f) yield return null;
        Debug.Log(taken && swallowed > before
            ? $"[GOLIATH grave] SOAK PASSED: {g.name} dropped 2 cm inside the rendered edge was taken, spiralled in and swallowed (a kill)"
            : $"[GOLIATH grave] SOAK FAILED: {g.name} dropped 2 cm inside the rendered edge: taken {taken}, swallowed {swallowed > before}");
    }

    /// <summary>Brief 51, the drawn black hole's full cycle off-head: a 30 cm circle "drawn" on the floor ahead-right goes
    /// through TrapCircle's surface classifier (SurfaceHole), the hole opens, a ghost is dropped in (it must be swallowed),
    /// and the hole must implode by itself DrawnLifeS after it opened. SHOT lines at the open, the swallow, the implosion.</summary>
    public IEnumerator SoakDrawn(TrapCircle tc)
    {
        Transform head = recognizer != null ? recognizer.Head : null;
        if (tc == null || head == null) { Debug.Log("[GOLIATH grave] SOAK drawn FAILED: no trap circle or head"); yield break; }
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = head.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        Vector3 c = eye + Quaternion.Euler(0f, 35f, 0f) * fwd * 0.75f;
        float gy = factory.GroundBelow(new Vector3(c.x, eye.y - 0.3f, c.z));
        var pts = new List<Vector3>();
        for (int i = 0; i < 28; i++)
        {
            float a = i / 28f * Mathf.PI * 2f;
            pts.Add(new Vector3(c.x + Mathf.Cos(a) * 0.15f, gy + 0.02f, c.z + Mathf.Sin(a) * 0.15f));
        }
        int opened0 = DrawnOpened, collapsed0 = DrawnCollapsed, sw0 = swallowed;
        float t0 = Time.unscaledTime;
        if (!tc.SurfaceHole(pts, 0, pts.Count, "SOAK", t0) || DrawnOpened <= opened0)
        {
            Debug.Log("[GOLIATH grave] SOAK drawn FAILED: the circle drawn on the surface did not open a black hole");
            yield break;
        }
        Hole h = drawn[drawn.Count - 1];
        yield return new WaitForSecondsRealtime(0.6f);
        Debug.Log($"[GOLIATH grave] SOAK SHOT drawnhole now: the drawn hole open at {h.Root.position.ToString("F2")}, R {h.R * 100f:F1} cm");
        Ghost g = PickNear(h.Root.position);
        bool took = false;
        if (g != null)
        {
            g.Grab(h.Root.position + Vector3.up * 0.25f);
            yield return null;
            g.Drop(Vector3.zero, false);
            while (swallowed == sw0 && Time.unscaledTime - t0 < 5f) yield return null;
            took = swallowed > sw0;
            if (took) Debug.Log($"[GOLIATH grave] SOAK SHOT drawnswallow now: {g.name} swallowed by the drawn hole");
        }
        while (Time.unscaledTime - t0 < DrawnLifeS + 0.3f) yield return null;
        Debug.Log("[GOLIATH grave] SOAK SHOT drawncollapse now: the drawn hole imploding");
        while (DrawnCollapsed == collapsed0 && Time.unscaledTime - t0 < DrawnLifeS + 4f) yield return null;
        float life = Time.unscaledTime - t0;
        bool gone = DrawnCollapsed > collapsed0;
        bool ok = gone && took && life >= DrawnLifeS && life <= DrawnLifeS + CollapseS + 0.5f;
        Debug.Log(ok ? $"[GOLIATH grave] SOAK drawn PASSED: draw -> open -> {g.name} swallowed -> imploded by itself after {life:F2} s (life {DrawnLifeS:F0} s + {CollapseS:F1} s implosion)"
                     : $"[GOLIATH grave] SOAK drawn FAILED: swallowed {took}{(g == null ? " (no free ghost)" : "")}, imploded {gone} after {life:F2} s");
    }

    Ghost PickNear(Vector3 at)
    {
        Ghost best = null;
        float bd = float.PositiveInfinity;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Trapped || g.Entombed || g.Burrowing || g.Flying || g.Smug || g.Lure) continue;
            float d = (g.transform.position - at).sqrMagnitude;
            if (d < bd)
            {
                bd = d;
                best = g;
            }
        }
        return best;
    }

    Ghost Pick()
    {
        Ghost best = null;
        float bd = float.PositiveInfinity;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Trapped || g.Entombed || g.Burrowing || g.Flying || g.Smug || g.Lure) continue;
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
