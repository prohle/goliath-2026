using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 24: the close-range kills, measured at the palm centre (wrist to middle knuckle, halfway).
/// - Fist smash (product.md's verb): the hand is a fist (index, middle, ring and little tips all within
///   fistCurlM of the wrist), driven down faster than downSpeedMps, and the palm comes within fistGroundM
///   of the ground under it (the floor or a table top, by raycast): every live free ghost standing on that
///   ground within the fist radius dies, the big shake plays, then fistCooldownS (3 s).
/// - Slap (brief 35, replacing brief 31's strike arc, which made the founder's deliberate slaps bounce
///   off): either hand, open (not a fist, not pinching, carrying nothing), moving down faster than
///   slapDownMps (1.5 m/s, the peak descent over the last slapWindowS) while the hand is INSIDE an upright
///   ghost's visual bounds (brief 36: Ghost.VisualBounds + contactSlackM, the hand's heel, palm, knuckle and
///   fingers each with handSkinM of skin; a slap on the head counts as much as one on the belly): dead,
///   whatever its hp. No pre-arc over the crown. Speed + contact = kill; the reach, the hover, the grab,
///   the carry and the slow pat stay safe (slow, or shaped as a pinch, or holding).
/// - Clap (brief 35, the founder: "squash them in my palms"): both hands touching the ghost's visual bounds
///   (a held one's grown by its struggle wiggle), on opposite sides of its centre, both
///   having closed on it (each at least clapApproachM nearer than clapWindowS ago, the gap between the
///   palms clapCloseM smaller): squashed between the hands. A two-hand hold (both hands pinching) never
///   claps; the pull-apart is the palms moving apart, never together.
/// Brief 36: every miss-with-contact (a hand within missLogM of a ghost's bounds that does not kill it) is
/// logged as "[GOLIATH miss]" with the geometry, so the founder's own hands tune what is left.
/// Refusals of a fast open hand near a ghost, and of palms closing near one, are logged with the measured
/// speed and geometry (once a second per hand) so the founder's next session tunes misses from data.
/// Scored through GameManager.InstantKills. Logged as "[GOLIATH smash]".
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(GameManager))]
public class HandSmash : MonoBehaviour
{
    [Header("The push (both)")]
    [SerializeField] float downSpeedMps = 2f;
    [SerializeField] float velocityWindowS = 0.06f;

    [Header("Slap (brief 35; brief 36: contact = the hand inside the ghost's visual bounds)")]
    [Tooltip("Peak downward palm speed over slapWindowS, m/s.")]
    [SerializeField] float slapDownMps = 1.5f;
    [SerializeField] float slapWindowS = 0.12f;
    [Tooltip("Brief 36: the ghost's visual bounds (Ghost.VisualBounds) grow by this much for every hand contact.")]
    [SerializeField] float contactSlackM = 0.01f;
    [Tooltip("Brief 36: the hand's own half-thickness: its sample points (palm centre, knuckle, fingers) count as touching this far out.")]
    [SerializeField] float handSkinM = 0.012f;
    [Tooltip("Brief 36: a hand within this of contact is logged as a [GOLIATH miss] when it does not kill.")]
    [SerializeField] float missLogM = 0.02f;
    [Tooltip("Open hand: index/middle/ring/little tips at least this far from the wrist on average (a fist is under 11 cm, open ~17 cm).")]
    [SerializeField] float slapOpenM = 0.12f;
    [Tooltip("...and the index pinch strength under this (not shaping a pinch).")]
    [SerializeField] float slapMaxPinch = 0.5f;
    [SerializeField] float slapCooldownS = 0.25f;
    [Header("Brief 48: the mosquito slap (any direction, any ghost, the palm's sweep through its visual bounds)")]
    [Tooltip("An open hand moving this fast in ANY direction through a ghost kills it (a swat sideways, up, at a climber).")]
    [SerializeField] float slapAnyMps = 1.2f;
    [Tooltip("...or this fast downward (the classic mosquito squash).")]
    [SerializeField] float slapDownAnyMps = 1.0f;

    [Header("Clap (brief 35; brief 36: both hands touching the visual bounds)")]
    [SerializeField] float clapWindowS = 0.2f;
    [SerializeField] float clapApproachM = 0.02f;
    [SerializeField] float clapCloseM = 0.05f;
    [Tooltip("The two palms' directions from the ghost's centre: their dot under this (opposite sides).")]
    [SerializeField] float clapOppositeDot = -0.3f;
    [SerializeField] float clapCooldownS = 0.3f;
    [SerializeField] float arcHistoryS = 0.6f;

    [Header("Fist smash")]
    [Tooltip("Mean fingertip-to-wrist distance under which the hand is a fist (an open hand is ~17 cm).")]
    [SerializeField] float fistCurlM = 0.11f;
    [Tooltip("Brief 36: a ghost dies when the fist lands within this horizontal distance of its visual bounds.")]
    [SerializeField] float fistReachM = 0.2f;
    [Tooltip("The palm must come this close to the ground under it: a pound, not a punch in the air.")]
    [SerializeField] float fistGroundM = 0.2f;
    [Tooltip("A ghost counts as on the pounded ground when its feet are within this of it.")]
    [SerializeField] float fistGroundSlackM = 0.08f;
    [SerializeField] float fistCooldownS = 3f;
    [SerializeField] float fistFlickPauseS = 0.25f;

    struct Sample
    {
        public Vector3 Pos;
        public float T;
    }

    class HandState
    {
        public OVRHand Hand;
        public OVRSkeleton Skeleton;
        public Transform Wrist, Knuckle;
        public Transform[] Tips = new Transform[4];
        public float SquashReadyAt;
        public float RefuseLogAt;
        public float MissLogAt;
        public string PendingMiss;
        public float PendingAt;
        public bool WasNear;
        public float Down;
        public bool Tracked;
        public bool Synthetic; // brief 35: the off-head soak's hand
        // brief 48: last frame's hand, so the slap is a SWEEP (a fast palm never tunnels through an 11 cm ghost)
        public Vector3 PrevW, PrevK, PrevTip;
        public bool HasPrev;
        public readonly List<Sample> Samples = new List<Sample>();
        public readonly List<Sample> Arc = new List<Sample>();
    }

    readonly List<HandState> hands = new List<HandState>();
    readonly List<Ghost> hits = new List<Ghost>();
    GhostFactory factory;
    GameManager game;
    FlickRecognizer recognizer;
    GhostGrab grab;
    float fistReadyAt;
    float clapReadyAt;
    float clapRefuseLogAt;
    float nextDiscovery;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
        recognizer = GetComponent<FlickRecognizer>();
        grab = GetComponent<GhostGrab>();
        Debug.Log($"[GOLIATH smash] gates: slap = open hand down over {slapDownMps:F1} m/s (peak over {slapWindowS * 1000f:F0} ms) with the hand " +
                  $"(palm, knuckle, fingers +{handSkinM * 100f:F1} cm skin) inside the ghost's visual bounds +{contactSlackM * 100f:F0} cm, head to soles; " +
                  $"clap = both hands touching those bounds from opposite sides, closing {clapCloseM * 100f:F0} cm in {clapWindowS * 1000f:F0} ms; " +
                  $"fist = fist down over {downSpeedMps:F1} m/s onto the ground within {fistReachM * 100f:F0} cm of a ghost's bounds; misses within {missLogM * 100f:F0} cm log [GOLIATH miss]");
    }

    void Update()
    {
        if (Time.unscaledTime >= nextDiscovery)
        {
            Discover();
            nextDiscovery = Time.unscaledTime + 1f;
        }
        for (int i = 0; i < hands.Count; i++) Track(hands[i]);
        for (int i = 0; i < hands.Count; i++)
            for (int j = i + 1; j < hands.Count; j++)
                if (hands[i].Synthetic == hands[j].Synthetic) Clap(hands[i], hands[j]);
    }

    void Discover()
    {
        foreach (OVRSkeleton skel in FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None))
        {
            HandState h = hands.Find(x => x.Skeleton == skel);
            if (h == null)
            {
                OVRHand hand = skel.GetComponent<OVRHand>();
                if (hand == null) continue;
                h = new HandState { Hand = hand, Skeleton = skel };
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

    void Track(HandState h)
    {
        bool ok = (h.Synthetic || h.Hand != null && h.Hand.IsTracked && !GoliathSettings.SoakIsolate) && h.Wrist != null && h.Knuckle != null;
        h.Tracked = ok;
        if (!ok)
        {
            h.Samples.Clear();
            h.Arc.Clear();
            h.HasPrev = false;
            return;
        }
        TrackBody(h);
        h.PrevW = h.Wrist.position;
        h.PrevK = h.Knuckle.position;
        h.PrevTip = h.Tips[1] != null ? h.Tips[1].position : h.PrevK;
        h.HasPrev = true;
    }

    void TrackBody(HandState h)
    {
        float now = Time.unscaledTime;
        Vector3 palm = Vector3.Lerp(h.Wrist.position, h.Knuckle.position, 0.5f);
        h.Samples.Add(new Sample { Pos = palm, T = now });
        while (h.Samples.Count > 2 && now - h.Samples[0].T > velocityWindowS) h.Samples.RemoveAt(0);
        h.Arc.Add(new Sample { Pos = palm, T = now });
        while (h.Arc.Count > 2 && now - h.Arc[0].T > arcHistoryS) h.Arc.RemoveAt(0);

        h.Down = PeakDown(h, now);
        // Brief 32/34: a fast hand through a bat bursts it; through a flying arrow knocks it out of the air.
        Vector3 pv = HandVel(h);
        if (factory.Fx != null) factory.Fx.Swat(palm, pv.magnitude);
        if (factory.Arrows != null) factory.Arrows.Swat(palm, pv);
        if (h.PendingMiss != null && now - h.PendingAt > 0.15f)
        {
            Debug.Log(h.PendingMiss);
            h.PendingMiss = null;
            h.MissLogAt = now + 0.5f;
        }
        bool fist = IsFist(h);
        if (fist && recognizer != null) recognizer.Pause(h.Hand, now + fistFlickPauseS);
        if (game == null) return; // brief 48: a kill gesture starts play (GameManager.InstantKills), never a dead gesture

        if (fist && now >= fistReadyAt && DownSpeed(h) >= downSpeedMps)
        {
            float ground = factory.GroundBelow(palm + Vector3.up * fistGroundM); // from above: a palm sunk into the table top still finds it
            if (palm.y - ground <= fistGroundM)
            {
                fistReadyAt = now + fistCooldownS;
                Collect(palm, ground);
                Debug.Log($"[GOLIATH smash] t={now:F2}: FIST at {palm.ToString("F2")}, ground {ground:F2}, {hits.Count} killed");
                h.Samples.Clear();
                if (hits.Count > 0) game.InstantKills(hits, true);
                return;
            }
        }
        Slap(h, palm, now, fist);
    }

    /// <summary>Brief 35: speed + contact = kill. Brief 36: contact = the hand (palm, knuckle, fingers) inside the
    /// ghost's visual bounds, head to soles, not near a radius constant round its axis.</summary>
    void Slap(HandState h, Vector3 palm, float now, bool fist)
    {
        float down = h.Down;
        hits.Clear();
        Ghost near = null;
        float nearD = float.MaxValue;
        float contact = handSkinM + contactSlackM;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            // brief 48: ANY ghost (walking, climbing, latched on you, flying, on the glass), not only upright ones
            if (!g.Alive || g.Held || g.Trapped || g.Entombed) continue;
            float reach = 0.5f + g.HeightM;
            if ((g.transform.position - palm).sqrMagnitude > reach * reach) continue;
            float d = SweptDistance(h, g.VisualBounds);
            if (d <= contact) hits.Add(g);
            if (d < nearD) { nearD = d; near = g; }
        }
        bool isNear = near != null && nearD <= contact + missLogM;
        bool entered = isNear && !h.WasNear;
        h.WasNear = isNear;
        if (!isNear || now < h.SquashReadyAt) return;
        // Brief 48, the mosquito: a fast open hand in ANY direction (or a downward squash) through any ghost
        float spd = Mathf.Max(down, HandVel(h).magnitude);
        bool fast = down >= slapDownAnyMps || spd >= slapAnyMps;
        if (!fast && !entered) return; // a hand resting on or hovering by a ghost logs once, on the way in
        float open = Spread(h);
        float pinch = h.Hand != null ? h.Hand.GetFingerPinchStrength(OVRHand.HandFinger.Index) : 0f;
        bool holding = h.Hand != null && grab != null && grab.Holding(h.Hand);
        string why = fist ? "a fist (the fist smash pounds the ground instead)"
            : holding ? "the hand is holding or pinching"
            : pinch > slapMaxPinch ? $"shaping a pinch ({pinch:F2} > {slapMaxPinch:F2})"
            : open < slapOpenM ? $"fingers curled ({open * 100f:F1} cm < {slapOpenM * 100f:F0} cm)"
            : !fast ? $"too slow ({spd:F2} m/s, {down:F2} down; needs {slapAnyMps:F1} any way or {slapDownAnyMps:F1} down): a touch, not a slap"
            : hits.Count == 0 ? $"slap-speed but the hand stopped {(nearD - contact) * 100f:F1} cm short of its visual bounds"
            : "";
        if (why.Length > 0)
        {
            if (now >= h.MissLogAt && h.PendingMiss == null)
            {
                Ghost g = hits.Count > 0 ? hits[0] : near;
                Bounds b = g.VisualBounds;
                // held 150 ms: a fast hand 2 cm over the crown is usually one frame from landing (then it is no miss)
                h.PendingMiss = $"[GOLIATH miss] t={now:F2} {HandName(h)}: no slap on {g.name} ({g.Where}): {why}; hand {nearD * 100f:F1} cm from its visual bounds " +
                          $"(contact at {contact * 100f:F1}), palm {palm.ToString("F3")} {down:F2} m/s down, {(palm.y - b.min.y) * 100f:F1} cm over its soles " +
                          $"(visual {b.size.x * 100f:F1} x {b.size.y * 100f:F1} x {b.size.z * 100f:F1} cm, centre {b.center.ToString("F3")}), open {open * 100f:F1} cm, pinch {pinch:F2}";
                h.PendingAt = now;
            }
            hits.Clear();
            return;
        }
        h.PendingMiss = null;
        h.SquashReadyAt = now + slapCooldownS;
        Bounds hb = hits[0].VisualBounds;
        SlapKills++;
        Debug.Log($"[GOLIATH smash] t={now:F2} frame {Time.frameCount}: SLAP {hits.Count} ({hits[0].name}{(hits.Count > 1 ? " +" + (hits.Count - 1) : "")}, {hits[0].Where}) " +
                  $"MOSQUITO at {spd:F2} m/s ({down:F2} down), swept hand {SweptDistance(h, hb) * 100f:F1} cm from its visual bounds (inside at <= {contact * 100f:F1}), " +
                  $"palm {(palm.y - hb.min.y) * 100f:F1} cm over its soles of {hb.size.y * 100f:F1} cm, open {open * 100f:F1} cm" +
                  (hits[0].Airborne ? $" (slapped out of the air at {spd:F2} m/s)" : ""));
        // Brief 48 (the founder: "a full-hand slap at any ghost kills it instantly ... deliberate slaps never bounce"):
        // the smug split is gone from the slap; it dies like a mosquito with the fattest splat.
        if (hits.Count > 0) game.InstantKills(hits, false, 1.6f, true);
    }

    /// <summary>Brief 36: the hand's distance to box b, metres: the nearest of its sample points (heel, palm
    /// centre, knuckle, mid-finger, middle tip). Whatever part of the open hand lands, lands.</summary>
    float HandDistance(HandState h, in Bounds b)
    {
        Vector3 w = h.Wrist.position, k = h.Knuckle.position;
        Vector3 palm = Vector3.Lerp(w, k, 0.5f);
        float d = Mathf.Min(Ghost.BoxDistance(b, palm), Ghost.BoxDistance(b, k));
        d = Mathf.Min(d, Ghost.BoxDistance(b, Vector3.Lerp(w, palm, 0.5f)));
        Transform tip = h.Tips[1];
        if (tip != null)
        {
            d = Mathf.Min(d, Ghost.BoxDistance(b, Vector3.Lerp(k, tip.position, 0.5f)));
            d = Mathf.Min(d, Ghost.BoxDistance(b, tip.position));
        }
        return d;
    }

    /// <summary>Brief 48: the hand's distance to b over its sweep since last frame (five steps from last frame's
    /// heel/palm/knuckle/fingers to this frame's): a fast slap that crossed the ghost between two frames lands.</summary>
    float SweptDistance(HandState h, in Bounds b)
    {
        float d = HandDistance(h, b);
        if (!h.HasPrev) return d;
        Vector3 w = h.Wrist.position, k = h.Knuckle.position;
        Vector3 tip = h.Tips[1] != null ? h.Tips[1].position : k;
        for (int s = 1; s < 5; s++)
        {
            float u = s / 5f;
            Vector3 wu = Vector3.Lerp(h.PrevW, w, u), ku = Vector3.Lerp(h.PrevK, k, u), tu = Vector3.Lerp(h.PrevTip, tip, u);
            Vector3 pu = Vector3.Lerp(wu, ku, 0.5f);
            d = Mathf.Min(d, Ghost.BoxDistance(b, pu));
            d = Mathf.Min(d, Ghost.BoxDistance(b, ku));
            d = Mathf.Min(d, Ghost.BoxDistance(b, Vector3.Lerp(ku, tu, 0.5f)));
            d = Mathf.Min(d, Ghost.BoxDistance(b, tu));
        }
        return d;
    }

    /// <summary>Brief 48: mosquito slaps since launch (the soak counts its own).</summary>
    public static int SlapKills;

    static string HandName(HandState h) => h.Synthetic ? "soak hand" : h.Skeleton != null ? h.Skeleton.GetSkeletonType().ToString() : "hand";

    /// <summary>Brief 35: "squash them in my palms": both palms close on one ghost from opposite sides.
    /// Brief 36: both hands touch its visual bounds (a held one's grown by its struggle wiggle).</summary>
    void Clap(HandState a, HandState b)
    {
        float now = Time.unscaledTime;
        if (!a.Tracked || !b.Tracked || game == null || !game.IsPlaying || now < clapReadyAt) return;
        Vector3 pa = a.Arc[a.Arc.Count - 1].Pos, pb = b.Arc[b.Arc.Count - 1].Pos;
        if (!PalmAgo(a, now - clapWindowS, out Vector3 pa0) || !PalmAgo(b, now - clapWindowS, out Vector3 pb0)) return;
        float closed = Vector3.Distance(pa0, pb0) - Vector3.Distance(pa, pb);
        if (closed < clapCloseM * 0.6f) return; // the palms are not coming together: nothing to judge
        if (a.Hand != null && b.Hand != null && grab != null && grab.Holding(a.Hand) && grab.Holding(b.Hand)) return; // a two-hand hold
        hits.Clear();
        Ghost near = null;
        string nearWhy = "";
        float contact = handSkinM + contactSlackM;
        Vector3 mid = 0.5f * (pa + pb);
        float span = Vector3.Distance(pa, pb);
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Trapped || g.Entombed) continue;
            float reach = 0.3f + g.HeightM + span;
            if ((g.transform.position - mid).sqrMagnitude > reach * reach) continue;
            Bounds bb = g.VisualBounds;
            float da = HandDistance(a, bb), db = HandDistance(b, bb);
            if (da > contact + missLogM || db > contact + missLogM) continue;
            Vector3 c = bb.center;
            float dot = Vector3.Dot((pa - c).normalized, (pb - c).normalized);
            float inA = Vector3.Distance(pa0, c) - Vector3.Distance(pa, c), inB = Vector3.Distance(pb0, c) - Vector3.Distance(pb, c);
            string why = da > contact || db > contact ? $"a hand short of its visual bounds ({da * 100f:F1} / {db * 100f:F1} cm, contact at {contact * 100f:F1})"
                : dot > clapOppositeDot ? $"palms on the same side (dot {dot:F2} > {clapOppositeDot:F1})"
                : closed < clapCloseM ? $"the palms closed only {closed * 100f:F1} cm in {clapWindowS * 1000f:F0} ms (needs {clapCloseM * 100f:F0})"
                : inA < clapApproachM || inB < clapApproachM ? $"one hand still ({inA * 100f:F1} / {inB * 100f:F1} cm in, needs {clapApproachM * 100f:F0} each)"
                : "";
            if (why.Length == 0) hits.Add(g);
            else if (near == null)
            {
                near = g;
                nearWhy = $"{why}; visual {bb.size.x * 100f:F1} x {bb.size.y * 100f:F1} x {bb.size.z * 100f:F1} cm{(g.Held ? " (held, grown by its wiggle)" : "")}";
            }
        }
        if (hits.Count == 0)
        {
            if (near != null && now >= clapRefuseLogAt)
            {
                clapRefuseLogAt = now + 1f;
                Debug.Log($"[GOLIATH miss] t={now:F2}: no clap on {near.name}: {nearWhy}; palms {span * 100f:F1} cm apart, closed {closed * 100f:F1} cm");
            }
            return;
        }
        clapReadyAt = now + clapCooldownS;
        Debug.Log($"[GOLIATH smash] t={now:F2} frame {Time.frameCount}: CLAP {hits.Count} ({hits[0].name}{(hits[0].Held ? ", held" : "")}): palms {span * 100f:F1} cm apart, " +
                  $"closed {closed * 100f:F1} cm in {clapWindowS * 1000f:F0} ms, both on its visual bounds");
        game.InstantKills(hits, false, 1.4f);
    }

    // ------------------------------------------------------------------ brief 35: the off-head soak

    /// <summary>`-e goliath_smash 1`: a synthetic open hand pats a ghost (0.7 m/s: must live), slaps one
    /// (2 m/s: must die), then two synthetic palms clap one between them (must die). Logs PASSED/FAILED.</summary>
    public void SoakSmash() => StartCoroutine(SmashSoak());

    HandState MakeHand(string nm)
    {
        var root = new GameObject("Soak " + nm).transform;
        var h = new HandState { Synthetic = true, Wrist = new GameObject("wrist").transform, Knuckle = new GameObject("knuckle").transform };
        h.Wrist.SetParent(root);
        h.Knuckle.SetParent(root);
        for (int i = 0; i < 4; i++)
        {
            h.Tips[i] = new GameObject("tip").transform;
            h.Tips[i].SetParent(root);
        }
        hands.Add(h);
        return h;
    }

    static void PlaceHand(HandState h, Vector3 palm, Vector3 along)
    {
        along = along.normalized;
        h.Wrist.position = palm - along * 0.045f;
        h.Knuckle.position = palm + along * 0.045f;
        for (int i = 0; i < 4; i++) h.Tips[i].position = h.Wrist.position + along * 0.17f + Vector3.Cross(along, Vector3.up).normalized * (i - 1.5f) * 0.02f;
    }

    void DropHand(HandState h)
    {
        hands.Remove(h);
        if (h.Wrist != null) Destroy(h.Wrist.parent.gameObject);
    }

    Ghost SoakTarget(Ghost not)
    {
        IReadOnlyList<Ghost> live = factory.Live;
        Vector3 eye = factory.HeadWorld;
        Ghost best = null;
        float bestD = float.MaxValue;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (g == not || !g.Alive || g.Held || !g.Upright || g.Burrowing || g.Trapped || g.Entombed) continue;
            float d = Vector3.Distance(g.transform.position, eye);
            if (d < bestD) { bestD = d; best = g; }
        }
        return best;
    }

    System.Collections.IEnumerator SmashSoak()
    {
        yield return new WaitForSeconds(10f);
        // 1-2: the pat and the slap, from 15 cm over the crown down to the floor, following the ghost
        foreach (float mps in new[] { 0.7f, 2.0f })
        {
            Ghost g = null;
            for (int k = 0; k < 40 && g == null; k++)
            {
                g = SoakTarget(null);
                if (g == null) yield return new WaitForSeconds(0.25f);
            }
            if (g == null)
            {
                Debug.Log("[GOLIATH smash] SOAK FAILED: no free upright ghost to slap");
                yield break;
            }
            HandState h = MakeHand("slap");
            float top = g.HeightM + 0.15f;
            float y = top;
            Debug.Log($"[GOLIATH smash] SOAK {(mps < 1f ? "pat" : "slap")}: a synthetic open hand comes down on {g.name} at {mps:F1} m/s from {top * 100f:F0} cm");
            while (y > 0.02f && g.Alive)
            {
                PlaceHand(h, g.transform.position + Vector3.up * y, Flat3(factory.HeadForwardWorld));
                y -= mps * Time.deltaTime;
                yield return null;
            }
            yield return null;
            yield return null;
            bool dead = !g.Alive;
            DropHand(h);
            bool want = mps >= slapDownMps;
            Debug.Log(dead == want
                ? $"[GOLIATH smash] SOAK {(want ? "slap" : "pat")} PASSED: {g.name} {(dead ? "died" : "lived")} at {mps:F1} m/s"
                : $"[GOLIATH smash] SOAK {(want ? "slap" : "pat")} FAILED: {g.name} {(dead ? "died" : "lived")} at {mps:F1} m/s");
            yield return new WaitForSeconds(1.5f);
        }
        // 3: the clap, two palms 25 cm either side of a ghost's centre closing at 0.6 m/s each
        Ghost c = null;
        for (int k = 0; k < 40 && c == null; k++)
        {
            c = SoakTarget(null);
            if (c == null) yield return new WaitForSeconds(0.25f);
        }
        if (c == null)
        {
            Debug.Log("[GOLIATH smash] SOAK clap FAILED: no free ghost");
            yield break;
        }
        HandState l = MakeHand("clap left"), r = MakeHand("clap right");
        Vector3 side = Vector3.Cross(Vector3.up, Flat3(factory.HeadForwardWorld)).normalized;
        float off = 0.25f;
        Debug.Log($"[GOLIATH smash] SOAK clap: two synthetic palms close on {c.name} from {off * 100f:F0} cm either side at 0.6 m/s each");
        while (off > 0.025f && c.Alive)
        {
            Vector3 ctr = c.Centre;
            PlaceHand(l, ctr - side * off, Vector3.up);
            PlaceHand(r, ctr + side * off, Vector3.up);
            off -= 0.6f * Time.deltaTime;
            yield return null;
        }
        yield return null;
        yield return null;
        Debug.Log(!c.Alive ? $"[GOLIATH smash] SOAK clap PASSED: {c.name} squashed between the palms"
                           : $"[GOLIATH smash] SOAK clap FAILED: {c.name} lived");
        DropHand(l);
        DropHand(r);
    }

    // ------------------------------------------------------------------ brief 36: the exactness soak

    /// <summary>`-e goliath_sweep 20`: n scripted open-hand slaps, each through a fresh walking ghost's visual
    /// bounds, entering at a cycled height share (head 0.9, chest 0.65, belly 0.45, legs 0.25), 2.2 m/s down and
    /// 1.2 m/s across, the fingers pointing sideways so the palm (not a fingertip) crosses in. A visible palm
    /// (a flat disc) rides the hand and stays where the kill happened for the photo. Pass mark: 95%.</summary>
    public void SoakSweep(int n) => StartCoroutine(SweepSoak(n));
    /// <summary>Brief 48: the sweep soak as a step of a longer soak.</summary>
    public System.Collections.IEnumerator SweepRoutine(int n) => SweepSoak(n);
    /// <summary>Brief 48: set by the batch soak so the sweep starts at once (no 10 s settle).</summary>
    public static bool SweepNoWait;

    System.Collections.IEnumerator SweepSoak(int n)
    {
        yield return new WaitForSeconds(SweepNoWait ? 0.5f : 10f);
        float[] share = { 0.9f, 0.65f, 0.45f, 0.25f };
        string[] label = { "head", "chest", "belly", "legs" };
        var disc = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(disc.GetComponent<Collider>());
        disc.name = "Soak palm";
        Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
        if (sh != null) disc.GetComponent<Renderer>().sharedMaterial = new Material(sh) { color = new Color(1f, 0.85f, 0.7f, 1f) };
        disc.transform.localScale = new Vector3(0.085f, 0.02f, 0.1f);
        disc.SetActive(false);
        int kills = 0, runs = 0, voids = 0, shots = 0;
        float contact = handSkinM + contactSlackM;
        for (int k = 0; runs < n && k < 3 * n; k++)
        {
            Ghost g = null;
            for (int w = 0; w < 60 && g == null; w++)
            {
                g = SoakTarget(null);
                if (g != null && g.Lure) g = null;
                if (g == null) yield return new WaitForSeconds(0.25f);
            }
            if (g == null)
            {
                Debug.Log($"[GOLIATH sweep] {runs + 1}/{n} SKIPPED: no free upright ghost");
                continue;
            }
            int si = runs % share.Length;
            Bounds b0 = g.VisualBounds;
            Vector3 toEye = Flat3(factory.HeadWorld - b0.center);
            Vector3 side = Vector3.Cross(Vector3.up, toEye).normalized;
            float hw = Mathf.Max(b0.extents.x, b0.extents.z);
            // brief 48, the mosquito: every other run is a flat sideways swat (no descent at all), the rest the downward slap
            float vh = runs % 2 == 0 ? 1.2f : 1.8f, vd = runs % 2 == 0 ? 2.2f : 0f;
            float outM = hw + 0.07f; // the hand starts 7 cm off the body and is at slap speed before it lands
            float tFace = (outM - hw) / vh;
            float targetY = b0.min.y + share[si] * b0.size.y;
            if (vd <= 0f) tFace = (outM - hw) / vh;
            // start relative to the ghost's feet (the hand follows it as it walks, as an eye-hand would)
            Vector3 rel = new Vector3(b0.center.x, targetY + vd * tFace, b0.center.z) + toEye * outM - g.transform.position;
            HandState h = MakeHand("sweep");
            disc.SetActive(true);
            int contactFrame = -1;
            float entryOver = 0f;
            float t = 0f;
            bool left = false;
            while (t < 0.3f && g.Alive)
            {
                if (!g.Upright) left = true; // it leapt, fell or latched mid-sweep: not a walking ghost any more
                Vector3 palm = g.transform.position + rel - toEye * (vh * t) - Vector3.up * (vd * t);
                PlaceHand(h, palm, side);
                disc.transform.SetPositionAndRotation(palm, Quaternion.LookRotation(side, Vector3.up));
                if (contactFrame < 0 && HandDistance(h, g.VisualBounds) <= contact)
                {
                    contactFrame = Time.frameCount;
                    entryOver = palm.y - g.VisualBounds.min.y;
                }
                t += Time.deltaTime;
                yield return null;
            }
            if (!g.Alive && shots < 3)
            {
                // the kill frame, from inside the app: the palm disc in the ghost, the juice starting
                shots++;
                string shot = System.IO.Path.Combine(Application.persistentDataPath, $"b36-slap-{shots}-frame{Time.frameCount}.png");
                ScreenCapture.CaptureScreenshot(shot);
                Debug.Log($"[GOLIATH sweep] photo {shot} at frame {Time.frameCount}: {g.name} killed, the hand entered at frame {contactFrame}");
            }
            yield return null;
            bool dead = !g.Alive;
            if (!dead && left)
            {
                voids++;
                Debug.Log($"[GOLIATH sweep] VOID: {g.name} left the ground mid-sweep ({g.Where}): not counted, a fresh ghost is swept");
                DropHand(h);
                disc.SetActive(false);
                yield return new WaitForSeconds(0.3f);
                continue;
            }
            runs++;
            if (dead) kills++;
            Debug.Log($"[GOLIATH sweep] {runs}/{n} {(dead ? "PASSED" : "FAILED")}: {g.name} ({g.Where}), aimed at its {label[si]} " +
                      $"({share[si] * 100f:F0}% of {b0.size.y * 100f:F1} cm), visual {b0.size.x * 100f:F1} x {b0.size.z * 100f:F1} cm wide; " +
                      (contactFrame >= 0 ? $"the hand entered its bounds at frame {contactFrame}, {entryOver * 100f:F1} cm over its soles" : "the hand never entered its bounds") +
                      $"{(dead ? "" : $", lived (hand ended {HandDistance(h, g.VisualBounds) * 100f:F1} cm from it)")}");
            DropHand(h);
            yield return new WaitForSeconds(dead ? 1.5f : 0.6f); // the disc stays at the kill for the photo
            disc.SetActive(false);
            yield return new WaitForSeconds(0.3f);
        }
        float pct = runs > 0 ? 100f * kills / runs : 0f;
        Debug.Log($"[GOLIATH sweep] SOAK {(kills == runs && runs == n ? "PASSED" : "FAILED")}: {kills}/{runs} sweeps killed ({pct:F0}%, needs all {n}; brief 48: odd runs are flat sideways swats), {voids} void (the ghost left the ground mid-sweep)");
        Destroy(disc);
    }

    static Vector3 Flat3(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
    }

    /// <summary>The palm's position at time t from its history (the nearest sample at or before it).</summary>
    static bool PalmAgo(HandState h, float t, out Vector3 p)
    {
        p = default;
        List<Sample> a = h.Arc;
        if (a.Count < 2 || a[0].T > t) return false;
        for (int i = a.Count - 1; i >= 0; i--)
        {
            if (a[i].T > t) continue;
            p = a[i].Pos;
            return true;
        }
        return false;
    }

    /// <summary>Brief 35: the peak descent: the fastest average downward speed from any sample in the last
    /// slapWindowS (at least 25 ms back) to now, m/s. A hand that just stopped on the ghost still reads as the slap.</summary>
    float PeakDown(HandState h, float now)
    {
        List<Sample> a = h.Arc;
        if (a.Count < 2) return 0f;
        Vector3 p = a[a.Count - 1].Pos;
        float best = 0f;
        for (int i = a.Count - 2; i >= 0; i--)
        {
            float dt = now - a[i].T;
            if (dt > slapWindowS) break;
            if (dt < 0.025f) continue;
            best = Mathf.Max(best, (a[i].Pos.y - p.y) / dt);
        }
        return best;
    }

    /// <summary>The fist smash's victims: free live ghosts whose visual bounds are within fistReachM (horizontally)
    /// of the fist and whose soles are on the pounded ground (brief 36: the body's edge, not a radius round its feet).</summary>
    void Collect(Vector3 palm, float ground)
    {
        hits.Clear();
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || !g.Upright) continue;
            float reach = fistReachM + 0.3f + g.HeightM;
            if ((g.transform.position - palm).sqrMagnitude > reach * reach) continue;
            if (g.FlatDistanceTo(palm) > fistReachM || Mathf.Abs(g.VisualBounds.min.y - ground) > fistGroundSlackM) continue;
            hits.Add(g);
        }
    }

    /// <summary>Mean fingertip-to-wrist distance, metres (a fist ~9 cm, a flat hand ~17 cm).</summary>
    static float Spread(HandState h)
    {
        float sum = 0f;
        int n = 0;
        foreach (Transform t in h.Tips)
        {
            if (t == null) continue;
            sum += Vector3.Distance(t.position, h.Wrist.position);
            n++;
        }
        return n > 0 ? sum / n : 0f;
    }

    bool IsFist(HandState h)
    {
        float sum = 0f;
        int n = 0;
        foreach (Transform t in h.Tips)
        {
            if (t == null) continue;
            sum += Vector3.Distance(t.position, h.Wrist.position);
            n++;
        }
        return n >= 3 && sum / n < fistCurlM;
    }

    /// <summary>Brief 34: the palm's velocity over the window, m/s.</summary>
    static Vector3 HandVel(HandState h)
    {
        List<Sample> s = h.Samples;
        if (s.Count < 2) return Vector3.zero;
        float dt = s[s.Count - 1].T - s[0].T;
        return dt > 1e-4f ? (s[s.Count - 1].Pos - s[0].Pos) / dt : Vector3.zero;
    }

    /// <summary>Downward palm speed over the window, m/s (positive = down).</summary>
    static float DownSpeed(HandState h)
    {
        List<Sample> s = h.Samples;
        if (s.Count < 2) return 0f;
        float dt = s[s.Count - 1].T - s[0].T;
        return dt > 1e-4f ? (s[0].Pos.y - s[s.Count - 1].Pos.y) / dt : 0f;
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);
}
