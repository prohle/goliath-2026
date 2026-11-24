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
///   slapDownMps (1.5 m/s, the peak descent over the last slapWindowS) while the palm is INSIDE an upright
///   ghost's body (its radius plus slapSlackM, between its feet and slapAboveM over its crown): dead,
///   whatever its hp. No pre-arc over the crown. Speed + contact = kill; the reach, the hover, the grab,
///   the carry and the slow pat stay safe (slow, or shaped as a pinch, or holding).
/// - Clap (brief 35, the founder: "squash them in my palms"): both palms within clapZoneK x the ghost's
///   body radius (plus clapSlackM for the palm's thickness) of its centre, on opposite sides of it, both
///   having closed on it (each at least clapApproachM nearer than clapWindowS ago, the gap between the
///   palms clapCloseM smaller): squashed between the hands. A two-hand hold (both hands pinching) never
///   claps; the pull-apart is the palms moving apart, never together.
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

    [Header("Slap (brief 35)")]
    [Tooltip("Peak downward palm speed over slapWindowS, m/s.")]
    [SerializeField] float slapDownMps = 1.5f;
    [SerializeField] float slapWindowS = 0.12f;
    [Tooltip("Added to the ghost's body radius (GhostFactory.bodyRadiusK x its height): about half a palm.")]
    [SerializeField] float slapSlackM = 0.05f;
    [SerializeField] float slapAboveM = 0.05f;
    [Tooltip("Open hand: index/middle/ring/little tips at least this far from the wrist on average (a fist is under 11 cm, open ~17 cm).")]
    [SerializeField] float slapOpenM = 0.12f;
    [Tooltip("...and the index pinch strength under this (not shaping a pinch).")]
    [SerializeField] float slapMaxPinch = 0.5f;
    [SerializeField] float slapCooldownS = 0.25f;
    [Tooltip("Refusals are logged for hands moving down at least this fast near a ghost.")]
    [SerializeField] float refuseLogMps = 0.9f;

    [Header("Clap (brief 35)")]
    [SerializeField] float clapZoneK = 1.5f;
    [Tooltip("Palm centre to palm surface, metres: added to the clap zone.")]
    [SerializeField] float clapSlackM = 0.035f;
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
    [Tooltip("Brief 26: the fist's kill radius = fistBaseM + fistPerHeight x the live ghost height.")]
    [SerializeField] float fistBaseM = 0.15f;
    [SerializeField] float fistPerHeight = 1f;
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
        public float Down;
        public bool Tracked;
        public bool Synthetic; // brief 35: the off-head soak's hand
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
        Debug.Log($"[GOLIATH smash] gates: slap = open hand down over {slapDownMps:F1} m/s (peak over {slapWindowS * 1000f:F0} ms) inside the body " +
                  $"(+{slapSlackM * 100f:F0} cm), no pre-arc; clap = both palms within {clapZoneK:F1}x body radius +{clapSlackM * 100f:F1} cm, " +
                  $"opposite sides, closing {clapCloseM * 100f:F0} cm in {clapWindowS * 1000f:F0} ms; fist = fist down over {downSpeedMps:F1} m/s onto the ground");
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
        bool ok = (h.Synthetic || h.Hand != null && h.Hand.IsTracked) && h.Wrist != null && h.Knuckle != null;
        h.Tracked = ok;
        if (!ok)
        {
            h.Samples.Clear();
            h.Arc.Clear();
            return;
        }
        float now = Time.unscaledTime;
        Vector3 palm = Vector3.Lerp(h.Wrist.position, h.Knuckle.position, 0.5f);
        h.Samples.Add(new Sample { Pos = palm, T = now });
        while (h.Samples.Count > 2 && now - h.Samples[0].T > velocityWindowS) h.Samples.RemoveAt(0);
        h.Arc.Add(new Sample { Pos = palm, T = now });
        while (h.Arc.Count > 2 && now - h.Arc[0].T > arcHistoryS) h.Arc.RemoveAt(0);

        h.Down = PeakDown(h, now);
        bool fist = IsFist(h);
        if (fist && recognizer != null) recognizer.Pause(h.Hand, now + fistFlickPauseS);
        if (game == null || !game.IsPlaying) return;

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

    /// <summary>Brief 35: speed + contact = kill.</summary>
    void Slap(HandState h, Vector3 palm, float now, bool fist)
    {
        float down = h.Down;
        if (down < refuseLogMps || now < h.SquashReadyAt) return;
        hits.Clear();
        Ghost near = null;
        float nearD = 0f, nearR = 0f;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || !g.Upright) continue;
            Vector3 feet = g.transform.position;
            if (palm.y < feet.y - 0.03f || palm.y > feet.y + g.HeightM + slapAboveM) continue;
            float r = factory.BodyRadiusK * g.HeightM + slapSlackM;
            float d = Flat(palm - feet);
            if (d > r * 2f) continue;
            if (d <= r) hits.Add(g);
            else if (near == null || d - r < nearD - nearR) { near = g; nearD = d; nearR = r; }
        }
        if (hits.Count == 0 && near == null) return;
        float open = Spread(h);
        float pinch = h.Hand != null ? h.Hand.GetFingerPinchStrength(OVRHand.HandFinger.Index) : 0f;
        bool holding = h.Hand != null && grab != null && grab.Holding(h.Hand);
        string why = fist ? "a fist (the fist smash pounds the ground instead)"
            : holding ? "the hand is holding or pinching"
            : pinch > slapMaxPinch ? $"shaping a pinch ({pinch:F2} > {slapMaxPinch:F2})"
            : open < slapOpenM ? $"fingers curled ({open * 100f:F1} cm < {slapOpenM * 100f:F0} cm)"
            : down < slapDownMps ? $"too slow ({down:F2} < {slapDownMps:F1} m/s): a pat"
            : hits.Count == 0 ? $"missed {near.name} by {(nearD - nearR) * 100f:F1} cm (palm {nearD * 100f:F1} cm from its axis, reach {nearR * 100f:F1} cm)"
            : "";
        if (why.Length > 0)
        {
            if (now >= h.RefuseLogAt)
            {
                h.RefuseLogAt = now + 1f;
                Ghost g = hits.Count > 0 ? hits[0] : near;
                Debug.Log($"[GOLIATH smash] t={now:F2}: no slap on {g.name}: {why}; palm {down:F2} m/s down, " +
                          $"{(palm.y - g.transform.position.y) * 100f:F1} cm over its feet ({g.HeightM * 100f:F0} cm tall), open {open * 100f:F1} cm, pinch {pinch:F2}");
            }
            hits.Clear();
            return;
        }
        h.SquashReadyAt = now + slapCooldownS;
        Debug.Log($"[GOLIATH smash] t={now:F2}: SLAP {hits.Count} ({hits[0].name}{(hits.Count > 1 ? " +" + (hits.Count - 1) : "")}) " +
                  $"at {down:F2} m/s down (needs {slapDownMps:F1}), palm {(palm.y - hits[0].transform.position.y) * 100f:F1} cm over its feet, open {open * 100f:F1} cm");
        game.InstantKills(hits, false);
    }

    /// <summary>Brief 35: "squash them in my palms": both palms close on one ghost from opposite sides.</summary>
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
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Trapped || g.Entombed) continue;
            Vector3 c = g.Centre;
            float zone = clapZoneK * factory.BodyRadiusK * g.HeightM + clapSlackM;
            float da = Vector3.Distance(pa, c), db = Vector3.Distance(pb, c);
            if (da > zone * 2f || db > zone * 2f) continue;
            float dot = Vector3.Dot((pa - c).normalized, (pb - c).normalized);
            float inA = Vector3.Distance(pa0, c) - da, inB = Vector3.Distance(pb0, c) - db;
            string why = da > zone || db > zone ? $"palms {da * 100f:F1} / {db * 100f:F1} cm from its centre (zone {zone * 100f:F1} cm)"
                : dot > clapOppositeDot ? $"palms on the same side (dot {dot:F2} > {clapOppositeDot:F1})"
                : closed < clapCloseM ? $"the palms closed only {closed * 100f:F1} cm in {clapWindowS * 1000f:F0} ms (needs {clapCloseM * 100f:F0})"
                : inA < clapApproachM || inB < clapApproachM ? $"one hand still ({inA * 100f:F1} / {inB * 100f:F1} cm in, needs {clapApproachM * 100f:F0} each)"
                : "";
            if (why.Length == 0) hits.Add(g);
            else if (near == null) { near = g; nearWhy = why; }
        }
        if (hits.Count == 0)
        {
            if (near != null && now >= clapRefuseLogAt)
            {
                clapRefuseLogAt = now + 1f;
                Debug.Log($"[GOLIATH smash] t={now:F2}: no clap on {near.name}: {nearWhy}; palms {Vector3.Distance(pa, pb) * 100f:F1} cm apart, closed {closed * 100f:F1} cm");
            }
            return;
        }
        clapReadyAt = now + clapCooldownS;
        Debug.Log($"[GOLIATH smash] t={now:F2}: CLAP {hits.Count} ({hits[0].name}{(hits[0].Held ? ", held" : "")}): palms {Vector3.Distance(pa, pb) * 100f:F1} cm apart, " +
                  $"closed {closed * 100f:F1} cm in {clapWindowS * 1000f:F0} ms");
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

    /// <summary>The fist smash's victims: free live ghosts within the fist radius whose feet are on the pounded ground.</summary>
    void Collect(Vector3 palm, float ground)
    {
        hits.Clear();
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || !g.Upright) continue;
            Vector3 feet = g.transform.position;
            if (Flat(palm - feet) > fistBaseM + fistPerHeight * factory.GhostHeightM || Mathf.Abs(feet.y - ground) > fistGroundSlackM) continue;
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
