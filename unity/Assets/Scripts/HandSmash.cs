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
/// Scored through GameManager.InstantKills. Logged as "[GOLIATH smash]".
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(GameManager))]
public class HandSmash : MonoBehaviour
{
    [Header("The push (both)")]
    [SerializeField] float downSpeedMps = 2f;
    [SerializeField] float velocityWindowS = 0.06f;

    [Header("Squash")]
    [Tooltip("Added to the ghost's body radius (GhostFactory.bodyRadiusK x its height), metres.")]
    [SerializeField] float squashSlackM = 0.04f;
    [SerializeField] float squashAboveM = 0.05f;
    [SerializeField] float squashCooldownS = 0.3f;

    [Header("Fist smash")]
    [Tooltip("Mean fingertip-to-wrist distance under which the hand is a fist (an open hand is ~17 cm).")]
    [SerializeField] float fistCurlM = 0.11f;
    [SerializeField] float fistRadiusM = 0.6f;
    [Tooltip("The palm must come this close to the ground under it: a pound, not a punch in the air.")]
    [SerializeField] float fistGroundM = 0.2f;
    [Tooltip("A ghost counts as on the pounded ground when its feet are within this of it.")]
    [SerializeField] float fistGroundSlackM = 0.15f;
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
        public readonly List<Sample> Samples = new List<Sample>();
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
            return;
        }
        float now = Time.unscaledTime;
        Vector3 palm = Vector3.Lerp(h.Wrist.position, h.Knuckle.position, 0.5f);
        h.Samples.Add(new Sample { Pos = palm, T = now });
        while (h.Samples.Count > 2 && now - h.Samples[0].T > velocityWindowS) h.Samples.RemoveAt(0);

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
        if (now < h.SquashReadyAt) return;
        hits.Clear();
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held) continue;
            Vector3 feet = g.transform.position;
            float r = factory.BodyRadiusK * g.HeightM + squashSlackM;
            if (Flat(palm - feet) > r) continue;
            if (palm.y < feet.y - 0.02f || palm.y > feet.y + g.HeightM + squashAboveM) continue;
            hits.Add(g);
        }
        if (hits.Count == 0) return;
        h.SquashReadyAt = now + squashCooldownS;
        Debug.Log($"[GOLIATH smash] t={now:F2}: SQUASH {hits[0].name}{(hits.Count > 1 ? $" +{hits.Count - 1}" : "")} at {DownSpeed(h):F2} m/s down");
        game.InstantKills(hits, false);
    }

    /// <summary>The fist smash's victims: free live ghosts within fistRadiusM whose feet are on the pounded ground.</summary>
    void Collect(Vector3 palm, float ground)
    {
        hits.Clear();
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held) continue;
            Vector3 feet = g.transform.position;
            if (Flat(palm - feet) > fistRadiusM || Mathf.Abs(feet.y - ground) > fistGroundSlackM) continue;
            hits.Add(g);
        }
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
