using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 27, the bubble trap (the founder: "draw a circle around some ghosts and they will be trapped in
/// there like a bubble"). Point (HandPose.Pointing: the index out, the others curled, the hand not holding
/// or pinching) and the fingertip draws a spell: a pale-gold trail with a soft halo, a shimmer travelling
/// along it toward the tip, and motes drifting up off the line. A closed loop (the tip comes back within
/// max(closeMinM, closeK x its size) of an earlier point, at least minLoopM drawn, minAcrossM-maxAcrossM
/// across, within maxDrawS, winding at least windingDeg as seen from the eye) around at least one live
/// free ghost, as seen from the eye, SEALS: the drawn line snaps to a perfect ring while a white flash
/// chases round it (chaseS), a chime rings, the ring holds and brightens (holdS) with motes orbiting,
/// then the spell flies down to the ghosts and the bubble (TrapBubble) blooms around all of them. A loop
/// round nothing, or outside play, fizzles (the ring flashes dim and crumbles). Logged as "[GOLIATH trap]".
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(HandPose))]
public class TrapCircle : MonoBehaviour
{
    [Header("The loop")]
    [SerializeField] float minAcrossM = 0.05f;
    [SerializeField] float maxAcrossM = 0.40f;
    [SerializeField] float maxDrawS = 2.0f;
    [SerializeField] float minLoopM = 0.15f;
    [SerializeField] float closeK = 0.22f;
    [SerializeField] float closeMinM = 0.03f;
    [SerializeField] float windingDeg = 300f;
    [Tooltip("Pointing may flicker off this long without ending the stroke (tracking noise).")]
    [SerializeField] float endGraceS = 0.15f;

    [Header("The spell's look")]
    [SerializeField] float coreWidthM = 0.0045f;
    [SerializeField] float haloWidthM = 0.026f;
    [SerializeField] float motesPerS = 45f;
    [SerializeField] float shimmerHz = 1.4f;
    [SerializeField] float chaseS = 0.2f;
    [SerializeField] float holdS = 0.35f;
    [SerializeField] float flyS = 0.3f;

    class Stroke
    {
        public HandPose.Hand Hand;
        public readonly List<Vector3> P = new List<Vector3>();
        public readonly List<float> T = new List<float>();
        public LineRenderer Core, Halo;
        public Material CoreMat, HaloMat;
        public Transform Tip;
        public Material TipMat;
        public bool Drawing;
        public float LastPointing = -1f;
        public float FadeAt = -1f;
        public float FadeS = 0.3f;
        public float NearMissLogAt;
        public float StartedAt;
        public bool Committed; // brief 57: a deliberate slow curve in progress: the grab is suppressed for this hand
    }

    class Seal
    {
        public LineRenderer Core, Halo;
        public Material CoreMat, HaloMat;
        public Vector3[] From, To, Now;
        public Vector3 C, N, U, V;
        public float R;
        public float T;
        public List<Ghost> Ghosts;
        public bool Fizzle;
        public TrapBubble Bubble;
        public Vector3 Target;
    }

    GhostFactory factory;
    GameManager game;
    GhostGrab grab;
    HandPose pose;
    FlickRecognizer recognizer;
    GhostVoices voices;
    readonly List<Stroke> strokes = new List<Stroke>();
    readonly List<Seal> seals = new List<Seal>();
    readonly List<TrapBubble> bubbles = new List<TrapBubble>();
    readonly List<Vector2> poly = new List<Vector2>();
    readonly List<float> cum = new List<float>();
    readonly List<Ghost> inside = new List<Ghost>();
    Motes motes;
    Gradient grad;
    GradientColorKey[] ck = new GradientColorKey[5];
    GradientAlphaKey[] ak = new GradientAlphaKey[3];
    float moteAcc;
    int popped;
    int poppedKills;

    public Motes Motes => motes;
    public GhostFactory Factory => factory;
    public GameManager Game => game;
    public GhostVoices Voices => voices;
    public HandPose Pose => pose;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
        grab = GetComponent<GhostGrab>();
        pose = GetComponent<HandPose>();
        recognizer = GetComponent<FlickRecognizer>();
        voices = GetComponent<GhostVoices>();
        grad = new Gradient();
    }

    void Start()
    {
        motes = Motes.Create("Spell Motes", 384, Arcane.Make(factory.UnlitMaterial, Color.white, Arcane.Dot, false, 5),
                            recognizer != null ? recognizer.Head : null);
    }

    void Update()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float now = Time.unscaledTime;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        IReadOnlyList<HandPose.Hand> hands = pose.Hands;
        for (int i = 0; i < hands.Count; i++)
        {
            Stroke s = StrokeFor(hands[i]);
            Draw(s, now, dt);
        }
        for (int i = seals.Count - 1; i >= 0; i--)
            if (!Animate(seals[i], dt)) seals.RemoveAt(i);
        for (int i = bubbles.Count - 1; i >= 0; i--)
            if (bubbles[i] == null) bubbles.RemoveAt(i);
        FrameCost.Add(FrameCost.Trap, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    /// <summary>TrapBubble: it popped (for the soak's verdict and the log).</summary>
    public void Popped(TrapBubble b, int kills)
    {
        popped++;
        poppedKills += kills;
        bubbles.Remove(b);
    }

    public void Track(TrapBubble b) => bubbles.Add(b);

    // ------------------------------------------------------------------ drawing

    Stroke StrokeFor(HandPose.Hand h)
    {
        for (int i = 0; i < strokes.Count; i++)
            if (strokes[i].Hand == h) return strokes[i];
        var s = new Stroke { Hand = h };
        s.CoreMat = Arcane.Make(factory.UnlitMaterial, Arcane.PaleGold, Arcane.Band, false, 2);
        s.HaloMat = Arcane.Make(factory.UnlitMaterial, new Color(1f, 0.78f, 0.35f, 0.55f), Arcane.Band, false, 1);
        s.Core = Line("Spell Core " + h.Side, s.CoreMat, false);
        s.Halo = Line("Spell Halo " + h.Side, s.HaloMat, false);
        s.Core.widthCurve = AnimationCurve.Linear(0f, 0.3f, 1f, 1f); // thin at the tail, full at the tip
        s.Halo.widthCurve = s.Core.widthCurve;
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(q.GetComponent<Collider>());
        q.name = "Spell Tip " + h.Side;
        s.TipMat = Arcane.Make(factory.UnlitMaterial, Arcane.PaleGold, Arcane.Dot, false, 3);
        var mr = q.GetComponent<MeshRenderer>();
        mr.sharedMaterial = s.TipMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        s.Tip = q.transform;
        q.SetActive(false);
        strokes.Add(s);
        return s;
    }

    LineRenderer Line(string nm, Material m, bool loop)
    {
        var go = new GameObject(nm);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = m;
        lr.useWorldSpace = true;
        lr.loop = loop;
        lr.numCapVertices = 4;
        lr.numCornerVertices = 2;
        lr.textureMode = LineTextureMode.Stretch;
        lr.alignment = LineAlignment.View;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.positionCount = 0;
        lr.enabled = false;
        return lr;
    }

    // Brief 48, the bubble regression: Busy used GhostGrab.Busy, which counts the PINCH flag. Since briefs 40/44 the lenient
    // grasp opens a pinch on the proximity gap with any candidate (or the gear) near, and only closes it when strength AND
    // gap AND curl all read open, so a pointing hand that had just pinched (or whose thumb rests near the index) stayed
    // "pinching" and every stroke was refused silently. Only a real carry blocks the drawing now, and a refusal is logged.
    bool Busy(HandPose.Hand h) => h.Ovr != null && grab != null && grab.Carrying(h.Ovr);
    float busyLogAt;

    // ---------------------------------------------------------------- brief 57: the stroke outranks the grasp

    // The founder: "sometime bubble drawing does not work". The lenient grasp (the magnet: any ghost within arm's reach
    // on a fair pinch) took a ghost mid-circle whenever the drawing hand's thumb came near its index, and the carry ended
    // the stroke. Now a stroke that is clearly a deliberate circle (drawn for 0.2 s, 6 cm long, turned 45 deg, slow) is
    // COMMITTED: GhostGrab takes nothing with that hand until the loop closes or the stroke ends. A stroke never starts on
    // a pinching hand (thumb and index within 3.5 cm), so a fast pinch never becomes a draw.
    const float CommitS = 0.2f, CommitLenM = 0.06f, CommitTurnDeg = 45f, CommitMaxMps = 1.4f, PinchGapM = 0.035f;
    /// <summary>Brief 57: grabs refused because a circle was being drawn (the soak's and the log's evidence).</summary>
    public static int GrabsSuppressed;
    /// <summary>Brief 57: loops closed (cast) and loops that sealed ghosts in a bubble, since launch.</summary>
    public static int Casts, Seals;

    /// <summary>GhostGrab: true while this hand draws a committed circle (no grab may start on it).</summary>
    public bool Committed(OVRHand hand)
    {
        if (hand == null) return false;
        for (int i = 0; i < strokes.Count; i++)
            if (strokes[i].Hand.Ovr == hand) return strokes[i].Drawing && strokes[i].Committed;
        return false;
    }

    /// <summary>The soak's synthetic hand: the same question by HandPose hand.</summary>
    public bool Committed(HandPose.Hand h)
    {
        for (int i = 0; i < strokes.Count; i++)
            if (strokes[i].Hand == h) return strokes[i].Drawing && strokes[i].Committed;
        return false;
    }

    static bool PinchShaped(HandPose.Hand h) =>
        h.Thumb != null && h.Index != null && Vector3.Distance(h.Thumb.position, h.Index.position) < PinchGapM;

    void Commit(Stroke s, float now)
    {
        if (s.Committed) return;
        int n = s.P.Count;
        if (n < 6 || now - s.StartedAt < CommitS) return;
        float len = 0f, turn = 0f;
        Vector3 prevD = Vector3.zero;
        for (int i = 1; i < n; i++)
        {
            Vector3 d = s.P[i] - s.P[i - 1];
            float m = d.magnitude;
            len += m;
            if (m < 0.002f) continue;
            if (prevD != Vector3.zero) turn += Vector3.Angle(prevD, d);
            prevD = d;
        }
        float dur = Mathf.Max(s.T[n - 1] - s.T[0], 1e-3f);
        float speed = len / dur;
        if (len < CommitLenM || turn < CommitTurnDeg || speed > CommitMaxMps) return;
        s.Committed = true;
        Debug.Log($"[GOLIATH trap] t={now:F2}: {s.Hand.Side} stroke COMMITTED ({len * 100f:F0} cm, turned {turn:F0} deg, {speed:F2} m/s): " +
                  "the grab is suppressed on this hand until the loop closes or the stroke ends");
    }

    void Draw(Stroke s, float now, float dt)
    {
        HandPose.Hand h = s.Hand;
        bool isolated = GoliathSettings.SoakIsolate && !h.Synthetic; // brief 48: the soak's hand draws alone
        bool pointing = h.Tracked && h.Pointing && !Busy(h) && !isolated && (s.Drawing || !PinchShaped(h)); // brief 57: a pinch never starts a draw
        if (h.Tracked && h.Pointing && !pointing && !isolated && now >= busyLogAt)
        {
            busyLogAt = now + 2f;
            Debug.Log($"[GOLIATH trap] t={now:F2}: {h.Side} points but carries something: no drawing");
        }
        if (pointing) s.LastPointing = now;
        float grace = s.Committed ? endGraceS * 2f : endGraceS; // brief 57: a committed circle survives a longer pose flicker
        bool live = h.Tracked && s.LastPointing >= 0f && now - s.LastPointing <= grace && !Busy(h) && !isolated;
        if (live)
        {
            if (!s.Drawing)
            {
                s.Drawing = true;
                s.Committed = false;
                s.StartedAt = now;
                s.FadeAt = -1f;
                s.P.Clear();
                s.T.Clear();
            }
            if (s.P.Count == 0 || (h.Tip - s.P[s.P.Count - 1]).sqrMagnitude > 1e-6f)
            {
                s.P.Add(h.Tip);
                s.T.Add(now);
            }
            while (s.T.Count > 2 && now - s.T[0] > maxDrawS)
            {
                s.P.RemoveAt(0);
                s.T.RemoveAt(0);
            }
            TipGlow(s, h.Tip, now, true);
            Render(s, now, 1f);
            Sparkle(s, dt);
            Commit(s, now);
            if (Closed(s, now, out int from)) Cast(s, from, now);
            return;
        }
        TipGlow(s, h.Tip, now, false);
        if (s.Drawing)
        {
            if (s.Committed) Debug.Log($"[GOLIATH trap] t={now:F2}: {h.Side} committed stroke ENDED without closing: the grab is free again");
            s.Committed = false;
            s.Drawing = false;
            NearMiss(s, now);
            s.FadeAt = now;
            s.FadeS = 0.3f;
        }
        if (s.FadeAt >= 0f)
        {
            float k = (now - s.FadeAt) / s.FadeS;
            if (k >= 1f)
            {
                s.FadeAt = -1f;
                s.Core.enabled = s.Halo.enabled = false;
                s.P.Clear();
                s.T.Clear();
                return;
            }
            Render(s, now, 1f - k);
        }
    }

    void TipGlow(Stroke s, Vector3 tip, float now, bool on)
    {
        if (s.Tip.gameObject.activeSelf != on) s.Tip.gameObject.SetActive(on);
        if (!on) return;
        Transform head = recognizer != null ? recognizer.Head : null;
        s.Tip.SetPositionAndRotation(tip, head != null ? head.rotation : Quaternion.identity);
        s.Tip.localScale = Vector3.one * (0.022f * (0.85f + 0.15f * Mathf.Sin(now * 9f)));
    }

    /// <summary>The trail: thin at the tail, full at the tip; a white shimmer travels along it.</summary>
    void Render(Stroke s, float now, float alpha)
    {
        int n = s.P.Count;
        if (n < 2)
        {
            s.Core.enabled = s.Halo.enabled = false;
            return;
        }
        s.Core.enabled = s.Halo.enabled = true;
        s.Core.positionCount = n;
        s.Halo.positionCount = n;
        for (int i = 0; i < n; i++)
        {
            s.Core.SetPosition(i, s.P[i]);
            s.Halo.SetPosition(i, s.P[i]);
        }
        float sh = 0.12f + 0.76f * Mathf.Repeat(now * shimmerHz, 1f);
        ck[0] = new GradientColorKey(Arcane.Gold, 0f);
        ck[1] = new GradientColorKey(Arcane.Gold, Mathf.Max(0.01f, sh - 0.1f));
        ck[2] = new GradientColorKey(Color.white, sh);
        ck[3] = new GradientColorKey(Arcane.PaleGold, Mathf.Min(0.99f, sh + 0.1f));
        ck[4] = new GradientColorKey(Color.white, 1f);
        ak[0] = new GradientAlphaKey(0f, 0f);
        ak[1] = new GradientAlphaKey(0.8f, 0.25f);
        ak[2] = new GradientAlphaKey(1f, 1f);
        grad.SetKeys(ck, ak);
        s.Core.colorGradient = grad;
        s.Halo.colorGradient = grad;
        float pulse = 0.9f + 0.1f * Mathf.Sin(now * 11f);
        s.Core.widthMultiplier = coreWidthM * pulse;
        s.Halo.widthMultiplier = haloWidthM * pulse;
        Color c = Arcane.PaleGold;
        c.a = alpha;
        s.CoreMat.SetColor("_BaseColor", c);
        Color hc = new Color(1f, 0.78f, 0.35f, 0.55f * alpha);
        s.HaloMat.SetColor("_BaseColor", hc);
    }

    void Sparkle(Stroke s, float dt)
    {
        if (motes == null || s.P.Count < 2) return;
        moteAcc += motesPerS * dt;
        while (moteAcc >= 1f)
        {
            moteAcc -= 1f;
            int n = s.P.Count;
            float r = Random.value;
            int idx = Mathf.Clamp(n - 1 - (int)(r * r * n), 0, n - 1);
            Vector3 p = s.P[idx] + Random.insideUnitSphere * 0.004f;
            Vector3 v = Random.insideUnitSphere * 0.02f + Vector3.up * 0.035f;
            Color c = Random.value < 0.35f ? Color.white : Arcane.Gold;
            c.a = 0.9f;
            motes.Emit(p, v, c, Random.Range(0.003f, 0.007f), Random.Range(0.5f, 1.0f), -0.02f, 1f);
        }
    }

    // ------------------------------------------------------------------ the loop test

    /// <summary>Has the tip just come back round? from: the loop's first sample.</summary>
    bool Closed(Stroke s, float now, out int from)
    {
        from = -1;
        int n = s.P.Count;
        if (n < 12) return false;
        cum.Clear();
        cum.Add(0f);
        for (int i = 1; i < n; i++) cum.Add(cum[i - 1] + Vector3.Distance(s.P[i], s.P[i - 1]));
        Vector3 last = s.P[n - 1];
        for (int i = 0; i < n - 10; i++)
        {
            float len = cum[n - 1] - cum[i];
            if (len < minLoopM) break; // later starts only get shorter
            float gap = Vector3.Distance(last, s.P[i]);
            if (gap > Mathf.Max(closeMinM, closeK * maxAcrossM)) continue;
            Vector3 c = Vector3.zero;
            for (int j = i; j < n; j++) c += s.P[j];
            c /= n - i;
            float rmax = 0f;
            for (int j = i; j < n; j++) rmax = Mathf.Max(rmax, Vector3.Distance(s.P[j], c));
            float across = 2f * rmax;
            if (across < minAcrossM || across > maxAcrossM) continue;
            if (gap > Mathf.Max(closeMinM, closeK * across)) continue;
            if (Mathf.Abs(Winding(s, i, n, c)) < windingDeg) continue;
            from = i;
            return true;
        }
        return false;
    }

    /// <summary>Degrees the loop i..n-1 turns round c, as seen from the eye.</summary>
    float Winding(Stroke s, int i, int n, Vector3 c)
    {
        Vector3 eye = factory.HeadWorld;
        Basis(eye, c, out Vector3 fwd, out Vector3 right, out Vector3 up);
        float sum = 0f;
        Vector2 prev = Proj(s.P[i], eye, fwd, right, up) - Proj(c, eye, fwd, right, up);
        Vector2 cc = Proj(c, eye, fwd, right, up);
        for (int j = i + 1; j < n; j++)
        {
            Vector2 cur = Proj(s.P[j], eye, fwd, right, up) - cc;
            sum += Vector2.SignedAngle(prev, cur);
            prev = cur;
        }
        return sum;
    }

    static void Basis(Vector3 eye, Vector3 c, out Vector3 fwd, out Vector3 right, out Vector3 up)
    {
        fwd = (c - eye).normalized;
        right = Vector3.Cross(Vector3.up, fwd);
        if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
        right.Normalize();
        up = Vector3.Cross(fwd, right);
    }

    /// <summary>Gnomonic projection from the eye onto the loop's view plane.</summary>
    static Vector2 Proj(Vector3 p, Vector3 eye, Vector3 fwd, Vector3 right, Vector3 up)
    {
        Vector3 d = p - eye;
        float z = Mathf.Max(Vector3.Dot(d, fwd), 1e-3f);
        return new Vector2(Vector3.Dot(d, right) / z, Vector3.Dot(d, up) / z);
    }

    static bool InPoly(List<Vector2> pts, Vector2 q)
    {
        bool c = false;
        for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
        {
            Vector2 a = pts[i], b = pts[j];
            if ((a.y > q.y) != (b.y > q.y) && q.x < (b.x - a.x) * (q.y - a.y) / (b.y - a.y + 1e-9f) + a.x) c = !c;
        }
        return c;
    }

    /// <summary>Logged once a second: a drawn stroke that turned most of the way round but never closed.</summary>
    void NearMiss(Stroke s, float now)
    {
        int n = s.P.Count;
        if (n < 12 || now < s.NearMissLogAt) return;
        Vector3 c = Vector3.zero;
        for (int j = 0; j < n; j++) c += s.P[j];
        c /= n;
        float w = Mathf.Abs(Winding(s, 0, n, c));
        if (w < 200f) return;
        s.NearMissLogAt = now + 1f;
        float rmax = 0f, len = 0f;
        for (int j = 0; j < n; j++) rmax = Mathf.Max(rmax, Vector3.Distance(s.P[j], c));
        for (int j = 1; j < n; j++) len += Vector3.Distance(s.P[j], s.P[j - 1]);
        Debug.Log($"[GOLIATH trap] t={now:F2}: {s.Hand.Side} loop NOT closed: turned {w:F0} deg (needs {windingDeg:F0}), " +
                  $"{rmax * 200f:F0} cm across ({minAcrossM * 100f:F0}-{maxAcrossM * 100f:F0}), {len * 100f:F0} cm drawn in {s.T[n - 1] - s.T[0]:F2} s, " +
                  $"ends {Vector3.Distance(s.P[n - 1], s.P[0]) * 100f:F1} cm apart");
    }

    // ------------------------------------------------------------------ the seal

    void Cast(Stroke s, int from, float now)
    {
        Casts++;
        s.Committed = false;
        int n = s.P.Count;
        Vector3 eye = factory.HeadWorld;
        Vector3 c = Vector3.zero;
        for (int j = from; j < n; j++) c += s.P[j];
        c /= n - from;
        if (SurfaceHole(s.P, from, n, s.Hand.Side.ToString(), now))
        {
            // brief 51: drawn ON a surface: a black hole opens there instead of a bubble; the trail fades
            s.Drawing = false;
            s.LastPointing = -1f;
            s.FadeAt = now;
            s.FadeS = 0.3f;
            return;
        }
        Basis(eye, c, out Vector3 fwd, out Vector3 right, out Vector3 up);
        poly.Clear();
        for (int j = from; j < n; j++) poly.Add(Proj(s.P[j], eye, fwd, right, up));
        inside.Clear();
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Trapped || g.Entombed || g.Burrowing) continue;
            if (g.Smug)
            {
                g.Rebuff(); // brief 29: the spell slides off a smug ghost
                continue;
            }
            Vector3 vc = g.VisualBounds.center; // brief 36: the centre of what you circled, not of a constant height
            if (Vector3.Dot(vc - eye, fwd) <= 0.05f) continue;
            if (InPoly(poly, Proj(vc, eye, fwd, right, up))) inside.Add(g);
        }
        float rmax = 0f;
        for (int j = from; j < n; j++) rmax = Mathf.Max(rmax, Vector3.Distance(s.P[j], c));
        bool playing = game != null && game.IsPlaying;
        if (!playing && inside.Count > 0 && game != null)
        {
            // Brief 48: a sealed circle round ghosts before the first grab starts play (never a dead gesture)
            game.OnTrapStart();
            playing = game.IsPlaying;
        }
        bool fizzle = inside.Count == 0 || !playing;
        if (!fizzle) Seals++;
        var names = new System.Text.StringBuilder();
        for (int i = 0; i < inside.Count; i++) names.Append(i == 0 ? "" : ", ").Append(inside[i].name);
        Debug.Log($"[GOLIATH trap] t={now:F2}: {s.Hand.Side} LOOP CLOSED: {rmax * 200f:F0} cm across, {n - from} samples over " +
                  $"{s.T[n - 1] - s.T[from]:F2} s, {inside.Count} ghost(s) inside{(inside.Count > 0 ? ": " + names : "")}" +
                  (fizzle ? (!playing ? " - not playing: the seal fizzles" : " - nothing inside: the seal fizzles") : " - SEALED"));
        var seal = new Seal
        {
            Fizzle = fizzle,
            Ghosts = fizzle ? null : new List<Ghost>(inside),
            C = c,
        };
        // the ring's plane: Newell's normal of the loop
        Vector3 nrm = Vector3.zero;
        for (int j = from; j < n; j++)
        {
            Vector3 a = s.P[j] - c, b = s.P[j + 1 < n ? j + 1 : from] - c;
            nrm += Vector3.Cross(a, b);
        }
        seal.N = nrm.sqrMagnitude > 1e-10f ? nrm.normalized : -fwd;
        seal.U = Vector3.ProjectOnPlane(right, seal.N).normalized;
        seal.V = Vector3.Cross(seal.N, seal.U);
        float rs = 0f;
        for (int j = from; j < n; j++) rs += Vector3.ProjectOnPlane(s.P[j] - c, seal.N).magnitude;
        seal.R = rs / (n - from);
        const int k = 64;
        seal.From = new Vector3[k];
        seal.To = new Vector3[k];
        seal.Now = new Vector3[k];
        float total = 0f;
        for (int j = from + 1; j < n; j++) total += Vector3.Distance(s.P[j], s.P[j - 1]);
        int at = from;
        float acc = 0f;
        for (int q = 0; q < k; q++)
        {
            float want = total * q / k;
            while (at < n - 2 && acc + Vector3.Distance(s.P[at + 1], s.P[at]) < want)
            {
                acc += Vector3.Distance(s.P[at + 1], s.P[at]);
                at++;
            }
            float seg = Vector3.Distance(s.P[at + 1], s.P[at]);
            Vector3 p = Vector3.Lerp(s.P[at], s.P[at + 1], seg > 1e-6f ? (want - acc) / seg : 0f);
            seal.From[q] = p;
            Vector3 pl = Vector3.ProjectOnPlane(p - c, seal.N);
            seal.To[q] = c + (pl.sqrMagnitude > 1e-10f ? pl.normalized : seal.U) * seal.R;
        }
        seal.CoreMat = Arcane.Make(factory.UnlitMaterial, Arcane.PaleGold, Arcane.Band, false, 4);
        seal.HaloMat = Arcane.Make(factory.UnlitMaterial, new Color(1f, 0.8f, 0.4f, 0.6f), Arcane.Band, false, 3);
        seal.Core = Line("Seal Core", seal.CoreMat, true);
        seal.Halo = Line("Seal Halo", seal.HaloMat, true);
        seal.Core.positionCount = seal.Halo.positionCount = k;
        seal.Core.enabled = seal.Halo.enabled = true;
        if (!fizzle)
        {
            Vector3 t = Vector3.zero;
            for (int i = 0; i < inside.Count; i++) t += inside[i].Centre;
            seal.Target = t / inside.Count;
            if (voices != null) voices.Play(Sfx.Chime, c, 0.9f);
            for (int i = 0; i < 36; i++)
            {
                float a = i / 36f * Mathf.PI * 2f;
                Vector3 dir = seal.U * Mathf.Cos(a) + seal.V * Mathf.Sin(a);
                motes.Emit(c + dir * seal.R, dir * Random.Range(0.08f, 0.2f) + seal.N * Random.Range(-0.02f, 0.02f),
                           Random.value < 0.5f ? Color.white : Arcane.Gold, Random.Range(0.004f, 0.008f), Random.Range(0.35f, 0.6f), 0f, 2.5f);
            }
        }
        else if (voices != null) voices.Play(Sfx.Chime, c, 0.25f, 0.62f); // a dull, wrong chime: nothing caught
        seals.Add(seal);
        // the drawn trail hands over to the seal at once
        s.Drawing = false;
        s.LastPointing = -1f;
        s.FadeAt = -1f;
        s.Core.enabled = s.Halo.enabled = false;
        s.P.Clear();
        s.T.Clear();
    }

    /// <summary>Brief 51, the drawn black hole: a closed loop lying flat (Newell's normal within 53 deg of vertical) with at
    /// least 70% of its samples within -3..+8 cm of the surface under them (a table top, the floor, any walkable top) is a
    /// circle drawn ON that surface: Grave.OpenDrawn opens a hole of the loop's size there. True when it did.</summary>
    public bool SurfaceHole(List<Vector3> pts, int from, int n, string who, float now)
    {
        Grave grave = factory.Grave;
        int count = n - from;
        if (grave == null || count < 8) return false;
        Vector3 c = Vector3.zero;
        for (int j = from; j < n; j++) c += pts[j];
        c /= count;
        Vector3 nrm = Vector3.zero;
        for (int j = from; j < n; j++) nrm += Vector3.Cross(pts[j] - c, pts[j + 1 < n ? j + 1 : from] - c);
        if (nrm.sqrMagnitude < 1e-12f) return false;
        float flatK = Mathf.Abs(nrm.normalized.y);
        int on = 0;
        float sumY = 0f, sumR = 0f;
        for (int j = from; j < n; j++)
        {
            Vector3 p = pts[j];
            float gy = factory.GroundBelow(p + Vector3.up * 0.03f);
            float h = p.y - gy;
            if (h > -0.03f && h < 0.08f)
            {
                on++;
                sumY += gy;
            }
            sumR += new Vector2(p.x - c.x, p.z - c.z).magnitude;
        }
        float share = on / (float)count;
        if (flatK < 0.6f || share < 0.7f)
        {
            if (share >= 0.3f)
                Debug.Log($"[GOLIATH trap] t={now:F2}: {who} loop near a surface but not ON it ({share * 100f:F0}% of {count} samples within 8 cm, " +
                          $"flatness {flatK:F2}; need 70% and 0.60): the bubble rules apply");
            return false;
        }
        float y = sumY / on;
        float r = sumR / count;
        float up = y - factory.FloorY;
        string onWhat = up < 0.1f ? "on the floor" : $"on a top {up:F2} m up";
        Debug.Log($"[GOLIATH trap] t={now:F2}: {who} SURFACE LOOP CLOSED {onWhat}: {r * 200f:F0} cm across, {share * 100f:F0}% of {count} samples on the surface, " +
                  $"flatness {flatK:F2}: a black hole opens there");
        grave.OpenDrawn(new Vector3(c.x, y + 0.002f, c.z), r, onWhat);
        return true;
    }

    /// <summary>The seal's beat: snap to the ring with a chase light, hold and brighten, then fly to the
    /// ghosts and bloom the bubble (or, fizzling, flash dim and crumble). False when it is over.</summary>
    bool Animate(Seal s, float dt)
    {
        s.T += dt;
        int k = s.Now.Length;
        float morph = Mathf.Clamp01(s.T / chaseS);
        float e = 1f - (1f - morph) * (1f - morph);
        for (int q = 0; q < k; q++) s.Now[q] = Vector3.Lerp(s.From[q], s.To[q], e);
        float bloomAt = chaseS + holdS;
        float end = bloomAt + flyS;
        if (s.Fizzle)
        {
            float fk = Mathf.Clamp01(s.T / 0.45f);
            for (int q = 0; q < k; q++) s.Now[q] += Random.insideUnitSphere * 0.004f * fk;
            if (Random.value < 0.6f)
            {
                int q = Random.Range(0, k);
                motes.Emit(s.Now[q], Vector3.down * 0.05f + Random.insideUnitSphere * 0.02f, new Color(0.7f, 0.62f, 0.5f, 0.6f), 0.004f, 0.5f, 0.3f, 1f);
            }
            SealPaint(s, 0.5f * (1f - fk), 0.6f, -1f);
            if (fk >= 1f)
            {
                Kill(s);
                return false;
            }
            return true;
        }
        // the chase light: a white head sweeping the full circumference in chaseS
        float chase = s.T < chaseS ? s.T / chaseS : -1f;
        float bright = s.T < chaseS ? 1f : s.T < bloomAt ? 1f + 0.6f * Mathf.Sin(Mathf.PI * (s.T - chaseS) / holdS) : 1f;
        float alpha = s.T < bloomAt ? 1f : 1f - Mathf.Clamp01((s.T - bloomAt) / flyS);
        float width = s.T < chaseS ? 1f : s.T < bloomAt ? 1.5f : 1.5f - 0.8f * (s.T - bloomAt) / flyS;
        SealPaint(s, alpha * Mathf.Min(bright, 1.2f), width, chase);
        if (s.T >= chaseS && s.T < bloomAt)
        {
            // motes orbit the held seal
            for (int i = 0; i < 2; i++)
            {
                float a = (s.T * 4f + i * Mathf.PI) % (Mathf.PI * 2f);
                Vector3 dir = s.U * Mathf.Cos(a) + s.V * Mathf.Sin(a);
                motes.Emit(s.C + dir * s.R * 1.02f, Vector3.Cross(s.N, dir) * 0.05f, Color.white, 0.006f, 0.4f, 0f, 2f);
            }
        }
        if (s.T >= bloomAt && s.Bubble == null)
        {
            s.Bubble = TrapBubble.Create(this, s.Ghosts, s.T - bloomAt);
            if (s.Bubble != null) Track(s.Bubble);
        }
        if (s.T >= bloomAt && s.T < end)
        {
            // the spell flies down to them
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = s.Now[Random.Range(0, k)];
                motes.Emit(p, (s.Target - p) / flyS, Random.value < 0.5f ? Color.white : Arcane.Gold, 0.006f, flyS * 1.05f, 0f, 0f);
            }
        }
        if (s.T >= end)
        {
            Kill(s);
            return false;
        }
        return true;
    }

    void SealPaint(Seal s, float alpha, float width, float chase)
    {
        int k = s.Now.Length;
        for (int q = 0; q < k; q++)
        {
            s.Core.SetPosition(q, s.Now[q]);
            s.Halo.SetPosition(q, s.Now[q]);
        }
        s.Core.widthMultiplier = coreWidthM * 1.6f * width;
        s.Halo.widthMultiplier = haloWidthM * 1.2f * width;
        if (chase >= 0f)
        {
            // a bright head at chase, a short tail behind it, the rest gold
            float h = Mathf.Clamp(chase, 0.02f, 0.98f);
            ck[0] = new GradientColorKey(Arcane.Gold, 0f);
            ck[1] = new GradientColorKey(Arcane.Gold, Mathf.Max(0.01f, h - 0.18f));
            ck[2] = new GradientColorKey(Color.white, h);
            ck[3] = new GradientColorKey(Arcane.PaleGold, Mathf.Min(0.99f, h + 0.015f));
            ck[4] = new GradientColorKey(Arcane.Gold, 1f);
        }
        else
        {
            for (int i = 0; i < 5; i++) ck[i] = new GradientColorKey(Color.Lerp(Arcane.PaleGold, Color.white, 0.5f), i / 4f);
        }
        ak[0] = new GradientAlphaKey(1f, 0f);
        ak[1] = new GradientAlphaKey(1f, 0.5f);
        ak[2] = new GradientAlphaKey(1f, 1f);
        grad.SetKeys(ck, ak);
        s.Core.colorGradient = grad;
        s.Halo.colorGradient = grad;
        Color c = Arcane.PaleGold;
        c.a = Mathf.Clamp01(alpha);
        s.CoreMat.SetColor("_BaseColor", c);
        s.HaloMat.SetColor("_BaseColor", new Color(1f, 0.8f, 0.4f, Mathf.Clamp01(0.6f * alpha)));
    }

    void Kill(Seal s)
    {
        Destroy(s.Core.gameObject);
        Destroy(s.Halo.gameObject);
        Destroy(s.CoreMat);
        Destroy(s.HaloMat);
    }

    // ------------------------------------------------------------------ the off-head soak

    /// <summary>Brief 27 soak: a synthetic pointing hand draws a 12 cm circle 40 cm in front of the eye
    /// around the free ghost nearest the view centre; the bubble must seal, rise and pop at the ceiling.
    /// Then a second circle, and the hand swishes the rising bubble: it must pop early.</summary>
    public IEnumerator Soak()
    {
        for (int round = 0; round < 2; round++)
        {
            Ghost g = SoakPick();
            if (g == null)
            {
                Debug.Log("[GOLIATH trap] SOAK FAILED: no free ghost in view to circle");
                yield break;
            }
            int before = popped;
            HandPose.Hand h = pose.AddSynthetic("SoakHand");
            Vector3 eye = factory.HeadWorld;
            Vector3 fwd = (g.Centre - eye).normalized;
            Basis(eye, eye + fwd, out _, out Vector3 right, out Vector3 up);
            Vector3 c = eye + fwd * 0.4f;
            Debug.Log($"[GOLIATH trap] SOAK {(round == 0 ? "ceiling" : "swish")}: drawing a circle round {g.name} ({g.Where}, " +
                      $"{Vector3.Distance(eye, g.Centre):F2} m)");
            float t0 = Time.unscaledTime;
            const float drawS = 1.1f;
            while (Time.unscaledTime - t0 < drawS + 0.3f && popped == before && seals.Count == 0)
            {
                float k = (Time.unscaledTime - t0) / drawS;
                float a = k * (Mathf.PI * 2f + 0.35f);
                if (g != null && g.Alive)
                {
                    // brief 48: the circle follows its target (a crawler walked out of a fixed ring on the first batch soak)
                    fwd = (g.Centre - eye).normalized;
                    Basis(eye, eye + fwd, out _, out right, out up);
                    c = eye + fwd * 0.4f;
                }
                h.Tracked = true;
                h.Pointing = true;
                Vector3 tip = c + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * 0.06f;
                h.TipVel = (tip - h.Tip) / Mathf.Max(Time.deltaTime, 1e-3f);
                h.Tip = tip;
                h.Palm = tip - fwd * 0.12f;
                h.PalmVel = Vector3.zero;
                yield return null;
            }
            h.Pointing = false;
            h.Palm = eye - Vector3.up; // out of the way
            yield return new WaitForSeconds(0.2f);
            if (seals.Count == 0 && bubbles.Count == 0)
            {
                Debug.Log("[GOLIATH trap] SOAK FAILED: the drawn circle did not seal");
                pose.Remove(h);
                yield break;
            }
            float w0 = Time.unscaledTime;
            while (bubbles.Count == 0 && Time.unscaledTime - w0 < 2f) yield return null;
            TrapBubble b = bubbles.Count > 0 ? bubbles[bubbles.Count - 1] : null;
            if (round == 1 && b != null)
            {
                // wait for it to rise, then swipe the palm through it at 2.5 m/s
                while (b != null && !b.Rising && Time.unscaledTime - w0 < 5f) yield return null;
                yield return new WaitForSeconds(0.4f);
                if (b != null)
                {
                    Vector3 bc = b.Centre;
                    Vector3 side = Vector3.Cross(Vector3.up, (bc - eye).normalized).normalized;
                    float s0 = Time.unscaledTime;
                    while (b != null && Time.unscaledTime - s0 < 0.4f)
                    {
                        float k = (Time.unscaledTime - s0) / 0.4f;
                        h.Tracked = true;
                        h.Palm = b.Centre + side * Mathf.Lerp(-0.5f, 0.5f, k);
                        h.PalmVel = side * 2.5f;
                        h.Tip = h.Palm + side * 0.08f;
                        h.TipVel = h.PalmVel;
                        yield return null;
                    }
                    h.Tracked = false;
                }
            }
            while (popped == before && Time.unscaledTime - w0 < 16f) yield return null;
            pose.Remove(h);
            Debug.Log(popped > before
                ? $"[GOLIATH trap] SOAK {(round == 0 ? "ceiling" : "swish")} PASSED: sealed, bubbled, popped ({poppedKills} trap kills so far)"
                : $"[GOLIATH trap] SOAK {(round == 0 ? "ceiling" : "swish")} FAILED: the bubble never popped");
            yield return new WaitForSeconds(1.5f);
        }
    }

    /// <summary>
    /// Brief 57, the bubble always draws: n synthetic circles (1.1 s each, 6 cm radius, 40 cm from the eye, following their
    /// ghost) round the nearest free ghost in view. Each must COMMIT mid-circle (the grab suppressed on its hand) and SEAL.
    /// Then n fast straight jabs of a pointing finger (0.12 s, 2 m/s): none may commit or cast (a fast pinch is never a draw).
    /// </summary>
    public IEnumerator SoakCircles(int n)
    {
        int sealedOk = 0, committedOk = 0, tried = 0;
        float t0 = Time.unscaledTime;
        HandPose.Hand h = pose.AddSynthetic("SoakCircle");
        while (tried < n && Time.unscaledTime - t0 < 240f)
        {
            Ghost g = SoakPick();
            if (g == null) { yield return new WaitForSecondsRealtime(0.5f); continue; }
            tried++;
            int seals0 = Seals, casts0 = Casts;
            bool committedMid = false;
            Vector3 eye = factory.HeadWorld;
            float s0 = Time.unscaledTime;
            const float drawS = 1.1f;
            while (Time.unscaledTime - s0 < drawS + 0.3f && Casts == casts0)
            {
                float k = (Time.unscaledTime - s0) / drawS;
                float a = k * (Mathf.PI * 2f + 0.35f);
                if (g != null && g.Alive) eye = factory.HeadWorld;
                Vector3 fwd = g != null && g.Alive ? (g.Centre - eye).normalized : (recognizer != null ? recognizer.Head.forward : Vector3.forward);
                Basis(eye, eye + fwd, out _, out Vector3 right, out Vector3 up);
                Vector3 c = eye + fwd * 0.4f;
                h.Tracked = true;
                h.Pointing = true;
                Vector3 tip = c + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * 0.06f;
                h.TipVel = (tip - h.Tip) / Mathf.Max(Time.deltaTime, 1e-3f);
                h.Tip = tip;
                h.Palm = tip - fwd * 0.12f;
                h.PalmVel = Vector3.zero;
                if (k > 0.5f && k < 0.9f && Committed(h)) committedMid = true;
                yield return null;
            }
            h.Pointing = false;
            yield return new WaitForSecondsRealtime(0.25f);
            bool sealedNow = Seals > seals0;
            if (sealedNow) sealedOk++;
            if (committedMid) committedOk++;
            Debug.Log($"[GOLIATH trap] SOAK circle {tried}/{n} round {(g != null ? g.name : "a ghost")}: {(committedMid ? "committed mid-circle (grab suppressed)" : "NOT committed")}, " +
                      $"{(sealedNow ? "SEALED" : Casts > casts0 ? "closed but FIZZLED" : "did NOT close")}");
            h.Tracked = false;
            yield return new WaitForSecondsRealtime(0.6f);
        }
        // the converse: fast straight jabs never become a draw
        int jabCasts = 0, jabCommits = 0;
        for (int j = 0; j < n; j++)
        {
            int casts0 = Casts;
            bool committed = false;
            Vector3 eye = factory.HeadWorld;
            Vector3 fwd = recognizer != null ? recognizer.Head.forward : Vector3.forward;
            Basis(eye, eye + fwd, out _, out Vector3 right, out Vector3 up);
            float s0 = Time.unscaledTime;
            while (Time.unscaledTime - s0 < 0.12f)
            {
                float k = (Time.unscaledTime - s0) / 0.12f;
                h.Tracked = true;
                h.Pointing = true;
                Vector3 tip = eye + fwd * Mathf.Lerp(0.25f, 0.49f, k) + right * 0.05f * (j % 2 == 0 ? 1f : -1f);
                h.TipVel = (tip - h.Tip) / Mathf.Max(Time.deltaTime, 1e-3f);
                h.Tip = tip;
                h.Palm = tip - fwd * 0.12f;
                if (Committed(h)) committed = true;
                yield return null;
            }
            h.Pointing = false;
            yield return null; yield return null;
            h.Tracked = false;
            if (Casts > casts0) jabCasts++;
            if (committed) jabCommits++;
            yield return new WaitForSecondsRealtime(0.35f);
        }
        pose.Remove(h);
        bool pass = sealedOk == n && committedOk == n && jabCasts == 0 && jabCommits == 0;
        Debug.Log($"[GOLIATH trap] SOAK bubble {(pass ? "PASSED" : "FAILED")}: {sealedOk}/{n} circles SEALED, {committedOk}/{n} committed mid-circle " +
                  $"(the grab suppressed); fast jabs: {jabCommits}/{n} committed, {jabCasts}/{n} cast (both must be 0); " +
                  $"{GrabsSuppressed} real grabs suppressed by a drawing hand since launch");
    }

    Ghost SoakPick()
    {
        Transform head = recognizer != null ? recognizer.Head : null;
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = head != null ? head.forward : Vector3.forward;
        Ghost best = null;
        float bestDot = 0.5f;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Trapped || g.Entombed || g.Burrowing) continue;
            Vector3 d = g.Centre - eye;
            float m = d.magnitude;
            if (m < 0.5f || m > 10f) continue; // brief 57: 10 m (brief 48: the Director's ghosts stalk at ~4 m and enter 3-6 m out
            float dot = Vector3.Dot(d / m, fwd);
            if (dot > bestDot)
            {
                bestDot = dot;
                best = g;
            }
        }
        return best;
    }
}
