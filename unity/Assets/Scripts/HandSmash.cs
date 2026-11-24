using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 24: the two close-range kills, both a hand driven downward faster than downSpeedMps (2 m/s),
/// measured at the palm centre (wrist to middle knuckle, halfway) over velocityWindowS.
/// - Fist smash (product.md's verb): the hand is a fist (index, middle, ring and little tips all within
///   fistCurlM of the wrist) and the palm comes within fistGroundM of the ground under it (the floor or a
///   table top, by raycast): every live free ghost standing on that ground within fistRadiusM (0.6 m)
///   dies, the big shake plays, then fistCooldownS (3 s). A fist also pauses its hand's flicks.
/// - Squash: any hand, not a fist pound: the palm comes down onto a ghost (inside its body radius plus
///   squashSlackM, between its feet and squashAboveM over its crown): that ghost dies whatever its hp.
/// A hand that only hovers or touches does nothing here: both need the 2 m/s downward push.
/// Brief 26: the squash needs a flat hand (fingers out, the pinch open): a hand reaching down to pick a
/// floor ghost up is shaping a pinch and never squashes it. Radii for 11 cm ghosts: the fist's reach is
/// fistBaseM + fistPerHeight x the live height (0.26 m at 11 cm, 0.6 m at 45 cm).
/// Brief 31, the strike arc ("a hand that is not deliberately killing must never kill"): the founder's
/// hand near the floor mob popped ghosts like popcorn. A squash now needs the palm tracked ABOVE that
/// ghost's crown (and over it) for at least arcAboveS, then driven down faster than squashDownMps
/// THROUGH its height band within arcGapS, the hand flat. A horizontal sweep, a reach, a hover, a pat
/// never qualify. Only upright ghosts (not on a wall, the ceiling or the player's leg) can be squashed.
/// Every trigger is logged with the arc it measured; refusals of a fast flat hand in a band, once a second.
/// Scored through GameManager.InstantKills. Logged as "[GOLIATH smash]".
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(GameManager))]
public class HandSmash : MonoBehaviour
{
    [Header("The push (both)")]
    [SerializeField] float downSpeedMps = 2f;
    [SerializeField] float velocityWindowS = 0.06f;

    [Header("Squash")]
    [Tooltip("Added to the ghost's body radius (GhostFactory.bodyRadiusK x its height), metres: about half a palm. Brief 26: 0.035.")]
    [SerializeField] float squashSlackM = 0.035f;
    [Tooltip("Brief 26: 0.04 (0.05).")]
    [SerializeField] float squashAboveM = 0.04f;
    [Tooltip("Brief 26: a squash needs a flat hand: index/middle/ring/little tips at least this far from the wrist on average.")]
    [SerializeField] float flatHandM = 0.135f;
    [Tooltip("Brief 26: ...and the index pinch strength under this (not shaping a pinch).")]
    [SerializeField] float flatMaxPinch = 0.3f;
    [SerializeField] float squashCooldownS = 0.3f;
    [Tooltip("Brief 31: the squash's own downward speed (the fist keeps downSpeedMps).")]
    [SerializeField] float squashDownMps = 2.5f;
    [Tooltip("Brief 31: the palm must have been over the ghost's crown for at least this long...")]
    [SerializeField] float arcAboveS = 0.15f;
    [Tooltip("...ending at most this long before it is in the ghost's band (the strike itself).")]
    [SerializeField] float arcGapS = 0.25f;
    [Tooltip("...and over the ghost: within this many of its squash radii, horizontally.")]
    [SerializeField] float arcOverK = 2f;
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
        public readonly List<Sample> Samples = new List<Sample>();
        public readonly List<Sample> Arc = new List<Sample>();
    }

    readonly List<HandState> hands = new List<HandState>();
    readonly List<Ghost> hits = new List<Ghost>();
    GhostFactory factory;
    GameManager game;
    FlickRecognizer recognizer;
    float fistReadyAt;
    float nextDiscovery;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
        recognizer = GetComponent<FlickRecognizer>();
    }

    void Update()
    {
        if (Time.unscaledTime >= nextDiscovery)
        {
            Discover();
            nextDiscovery = Time.unscaledTime + 1f;
        }
        for (int i = 0; i < hands.Count; i++) Track(hands[i]);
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
        bool ok = h.Hand != null && h.Hand.IsTracked && h.Wrist != null && h.Knuckle != null;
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

        bool fist = IsFist(h);
        if (fist && recognizer != null) recognizer.Pause(h.Hand, now + fistFlickPauseS);
        if (game == null || !game.IsPlaying || DownSpeed(h) < downSpeedMps) return;

        if (fist && now >= fistReadyAt)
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
        float down = DownSpeed(h);
        if (now < h.SquashReadyAt || down < squashDownMps || !IsFlat(h)) return;
        hits.Clear();
        string arcs = "";
        Ghost refused = null;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || !g.Upright) continue;
            Vector3 feet = g.transform.position;
            float r = factory.BodyRadiusK * g.HeightM + squashSlackM;
            if (Flat(palm - feet) > r) continue;
            if (palm.y < feet.y - 0.02f || palm.y > feet.y + g.HeightM + squashAboveM) continue;
            if (!StrikeArc(h, feet, g.HeightM, r, now, out float aboveS, out float fromCm))
            {
                refused = g;
                continue;
            }
            hits.Add(g);
            arcs += $"{(arcs.Length > 0 ? "; " : "")}{g.name}: over the crown {aboveS:F2} s from +{fromCm:F1} cm";
        }
        if (hits.Count == 0)
        {
            if (refused != null && now >= h.RefuseLogAt)
            {
                h.RefuseLogAt = now + 1f;
                Debug.Log($"[GOLIATH smash] t={now:F2}: no squash on {refused.name}: a flat hand {down:F2} m/s down in its band " +
                          $"without a strike arc (needs {arcAboveS:F2} s over the crown first): a sweep, a reach or a pat");
            }
            return;
        }
        h.SquashReadyAt = now + squashCooldownS;
        Debug.Log($"[GOLIATH smash] t={now:F2}: SQUASH {hits.Count} at {down:F2} m/s down (needs {squashDownMps:F1}), arc: {arcs}");
        game.InstantKills(hits, false);
    }

    /// <summary>Brief 31: the palm history holds a run of at least arcAboveS over the ghost's crown (and
    /// within arcOverK of its radius horizontally), ending no more than arcGapS ago. aboveS: the run's
    /// length; fromCm: how high over the crown it started.</summary>
    bool StrikeArc(HandState h, Vector3 feet, float height, float r, float now, out float aboveS, out float fromCm)
    {
        aboveS = 0f;
        fromCm = 0f;
        float crown = feet.y + height + 0.005f;
        float over = r * arcOverK;
        List<Sample> a = h.Arc;
        int j = a.Count - 1;
        while (j >= 0 && !(a[j].Pos.y > crown && Flat(a[j].Pos - feet) <= over)) j--;
        if (j < 0 || now - a[j].T > arcGapS) return false;
        int k = j;
        float hi = a[j].Pos.y;
        while (k > 0 && a[k - 1].Pos.y > crown && Flat(a[k - 1].Pos - feet) <= over)
        {
            k--;
            hi = Mathf.Max(hi, a[k].Pos.y);
        }
        aboveS = a[j].T - a[k].T;
        fromCm = (hi - crown) * 100f;
        return aboveS >= arcAboveS;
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

    /// <summary>Brief 26: fingers out and no pinch forming.</summary>
    bool IsFlat(HandState h)
    {
        if (h.Hand.GetFingerPinchStrength(OVRHand.HandFinger.Index) > flatMaxPinch) return false;
        float sum = 0f;
        int n = 0;
        foreach (Transform t in h.Tips)
        {
            if (t == null) continue;
            sum += Vector3.Distance(t.position, h.Wrist.position);
            n++;
        }
        return n >= 3 && sum / n > flatHandM;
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
