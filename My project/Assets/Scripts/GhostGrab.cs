using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The lift, on the real hand (brief 19; brief 26 rules). Per tracked hand, from the OVRSkeleton tips:
/// - pinch point = the thumb and index tips' midpoint;
/// - pinch closed (brief 26): the headset's index pinch strength over grabStrength (0.8) OR the tips
///   closer than proximityPinchM (2 cm) with a ghost in grab radius (tracking reads a low strength at close
///   range and odd angles). Open again: strength under releaseStrength AND the tips over
///   proximityReleaseM apart AND the hand is not closing into a fist round the ghost. Both signals are
///   logged on every edge;
/// - grab: a pinch closed within grabReachM of a live ghost's visual bounds (brief 36: Ghost.VisualBounds,
///   what the eye sees, not a radius round its axis) -> the nearest TO THE PINCH POINT is held.
///   Brief 31, the magnetic assist: for assistWindowS after the pinch closes, a free ghost whose bounds are
///   within its visual width + assistPadM snaps to the pinch point (the grab always lands under tracking jitter).
///   The winner and the runner-up distance are logged. The first grab starts the game, a grab after
///   game over restarts it (GameManager.OnGrab);
/// - a grab never kills (brief 26). Holding, carrying and a plain release (under throwSpeedMps) are all
///   harmless; a release over throwSpeedMps is a throw: 1 damage on landing (GhostFactory.Landed);
/// - squish: held at least squishMinHoldS, then the hand crushes it for squishHoldS: the fingers close
///   into a fist round it (the mean middle/ring/little tip-to-wrist distance under squishCurlM and
///   squishCurlDropM tighter than at the grab) AND they got there fast (brief 31: at least
///   squishRateM of closure within squishRateS). Brief 31: the pinch-squeeze path is gone. A relaxed
///   pinch drifts under 1 cm within seconds of holding an 11 cm ghost, and that drift squished held
///   ghosts after 4-5 s. A stable or settling hold never squishes: only a deliberate, fast fist does;
/// - pull apart: the other hand PINCHES the same held ghost (its pinch closed, its pinch point in that
///   ghost's plain grab radius, no assist; a hand merely nearby never arms the tear). Both holding, it hangs between them and stretches with the separation; past
///   max(pullApartK x its height, the separation at the second grab + half its height) it tears;
/// - indicator: a free hand's pinch point in range of a ghost makes it pulse (Ghost.MarkGrabbable);
/// - hold: the ghost dangles at the pinch point and struggles; a bubble above it says a "lifted"
///   grumble, then a new "held" one every lineEveryS;
/// - the gear (GhostGear) owns a pinch near its controls: no grab there.
/// Squish and pull-apart are instant kills through GameManager.InstantKills. Logged as "[GOLIATH grab]".
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(KillJuice))]
public class GhostGrab : MonoBehaviour
{
    [Header("Pinch (brief 24: the headset's own pinch; brief 26: or the tips' own gap)")]
    [Tooltip("OVRHand index pinch strength that closes the grab.")]
    [SerializeField] float grabStrength = 0.8f;
    [Tooltip("Strength under which it opens again (hysteresis).")]
    [SerializeField] float releaseStrength = 0.4f;
    [Tooltip("Brief 26: thumb-index tip gap under which it is a pinch whatever the strength reads (with a ghost in range).")]
    [SerializeField] float proximityPinchM = 0.02f;
    [Tooltip("Brief 26: the tips must also be this far apart before a pinch opens.")]
    [SerializeField] float proximityReleaseM = 0.035f;
    [Tooltip("Brief 36: a pinch takes a ghost when the pinch point is within this of its visual bounds (Ghost.VisualBounds), not of its axis.")]
    [SerializeField] float grabReachM = 0.03f;
    [Tooltip("Brief 36, the magnetic assist: a fresh pinch snaps a free ghost whose visual bounds are within half its visual width + assistPadM " +
             "(an 11 cm ghost ~6 cm wide snaps from 6 cm off its surface, a 16 cm-wide crawler from 11 cm).")]
    [SerializeField] float assistPadM = 0.03f;
    [Tooltip("Brief 70 (the founder: \"i can't grasp some ghosts\"): however slim a ghost is, the assist never shrinks under this.")]
    [SerializeField] float assistFloorM = 0.05f;
    [Tooltip("Brief 31: the assist only works this long after the pinch closes (a held-shut pinch drifting past a ghost uses the plain radius).")]
    [SerializeField] float assistWindowS = 0.25f;

    [Header("Brief 40: the lenient grasp (the founder: see a ghost, reach, pinch: it is in your grasp)")]
    [Tooltip("A fresh pinch with nothing in the assist radius takes the ghost nearest a ray (palm through the pinch, the reach's travel, " +
             "the eye through the pinch) when its visual bounds are within this of the ray...")]
    [SerializeField] float coneM = 0.30f;
    [Tooltip("...or within this for a slow, careful reach (under slowReachMps).")]
    [SerializeField] float coneSlowM = 0.40f;
    [SerializeField] float slowReachMps = 0.35f;
    [Tooltip("Candidates no farther than this from the pinch point (a reach, not a telekinesis).")]
    [SerializeField] float lenientMaxM = 0.6f;
    [Tooltip("The reach vector: the pinch point's travel over this window.")]
    [SerializeField] float reachWindowS = 0.3f;
    [Tooltip("The promise: a ghost taken beyond the plain grab radius flies into the grip in at most this.")]
    [SerializeField] float snapMaxS = 0.12f;
    [Tooltip("A fresh pinch that takes nothing while a free ghost is within this of it is logged as [GOLIATH miss] with its geometry.")]
    [SerializeField] float fairMissM = 0.6f;
    [Header("Brief 48: the magnet grasp (full arm reach)")]
    [SerializeField] float magnetExtraM = 0.15f;
    [SerializeField] float magnetConeDeg = 40f;
    [SerializeField] float magnetNearM = 0.15f;
    [SerializeField] float magnetSnapMaxS = 0.45f;
    [Header("Brief 43: the grasp at the face (the founder: \"i cant grasp it, recalculate grasp ability\")")]
    [Tooltip("A ghost this close to the eye is taken when the pinch covers it AS SEEN: the angle between it and the pinch point " +
             "from the eye, less its own angular radius, under sightConeDeg, whatever the depth of the fingers (short of it, past it, beside it).")]
    [SerializeField] float sightZoneM = 0.55f;
    [SerializeField] float sightConeDeg = 14f;
    [Tooltip("Brief 40, the glass peel: the pinch must drag this far from where it took hold to peel a ghost off the lens.")]
    [SerializeField] float peelM = 0.07f;

    [Header("Flick vs grab (brief 24; brief 26: the flick no longer kills, this only quiets the trail)")]
    [SerializeField] float flickGraceS = 0.5f;

    [Header("Squish (brief 26)")]
    [SerializeField] float squishMinHoldS = 0.3f;
    [Tooltip("The crush must last this long.")]
    [SerializeField] float squishHoldS = 0.1f;
    [Tooltip("Fist crush: mean middle/ring/little tip-to-wrist distance under this (an open hand is ~17 cm)...")]
    [SerializeField] float squishCurlM = 0.10f;
    [Tooltip("...and this much tighter than at the grab.")]
    [SerializeField] float squishCurlDropM = 0.025f;
    [Tooltip("Brief 31: ...and the curl closed at least this much within squishRateS (a crush, not a settling grip).")]
    [SerializeField] float squishRateM = 0.02f;
    [SerializeField] float squishRateS = 0.25f;
    [Tooltip("Brief 34, 60: a pinch-squeeze squishes when the gap closes at least this share of the hold's own baseline...")]
    [SerializeField] float squeezeCloseK = 0.65f;
    [Tooltip("...within this window (the 60 s soak's drift is an order of magnitude slower)...")]
    [SerializeField] float squeezeWindowS = 0.4f;
    [Tooltip("...landing near full contact: under max(this, 30% of the baseline), for two frames running.")]
    [SerializeField] float squeezeContactM = 0.005f;
    [Tooltip("While the hand closes this much tighter than at the grab, the pinch never opens (a fist on the way).")]
    [SerializeField] float closingCurlM = 0.015f;

    [Header("Brief 39: the handful")]
    [Tooltip("A fresh grab also takes up to this many more free ghosts...")]
    [SerializeField] int handfulMore = 2;
    [Tooltip("...whose visual bounds are within this of the pinch point (a cluster under the fingers).")]
    [SerializeField] float handfulReachM = 0.07f;
    [Tooltip("A thrown handful scatters: each one's heading turned up to this many degrees off the throw.")]
    [SerializeField] float handfulScatterDeg = 22f;

    [Header("Pull apart (brief 26)")]
    [Tooltip("Tears once the hands are this many ghost heights apart (and half a height past where they took hold).")]
    [SerializeField] float pullApartK = 1.5f;

    [Header("Debug (brief 23)")]
    [SerializeField] bool logPinches = true;
    [SerializeField] float logTipsForS = 5f;
    [Tooltip("While held: gap, curl and strength every this many seconds (squish tuning).")]
    [SerializeField] float logHoldEveryS = 0.5f;

    [Header("Release")]
    [Tooltip("Brief 26: 0.8 (0.5): a let-go while the hand drifts is a drop, harmless; a throw is deliberate.")]
    [SerializeField] float throwSpeedMps = 0.8f;
    [SerializeField] float velocityWindowS = 0.06f;

    [Header("Speech bubble")]
    [SerializeField] float lineEveryS = 1.5f;
    [Tooltip("Text height in virtual web-screen px at its distance (KillJuice.FontSizeFor): constant angular size, so it reads at 30-40 cm.")]
    [SerializeField] float bubblePx = 32f;
    [Tooltip("Brief 26: gap above the crown, metres at the 11 cm reference (brief 24: 0.10 at 45 cm).")]
    [SerializeField] float bubbleGapAtRef = 0.025f;
    [SerializeField] Color bubbleColor = new Color32(0xe6, 0xff, 0xf0, 0xff); // the HUD message colour

    struct Sample
    {
        public Vector3 Pos;
        public float T;
    }

    struct CurlSample
    {
        public float Curl;
        public float T;
    }

    class HandState
    {
        public float LastTrackedAt = -100f;
        public OVRHand Hand;
        public OVRSkeleton Skeleton;
        public Transform Thumb;
        public Transform Index;
        public Transform Wrist;
        public readonly Transform[] Curl = new Transform[3];
        public Ghost Held;
        /// <summary>Brief 39: the rest of the handful (packed at the grip: one beside, one on top).</summary>
        public readonly List<Ghost> Handful = new List<Ghost>();
        public Ward Prop; // brief 27: garlic or the cross in the fingers
        public float HeldSince;
        public Vector3 Mid;
        public float Gap;
        public float CurlNow;
        public float CurlAtGrab;
        public float GapSum;
        public int GapN;
        public float SquishSince = -1f;
        public float PullSep0;
        public float NextHoldLog;
        public TextMeshPro Bubble;
        public List<string> Lines;
        public int Line;
        public float NextLineAt;
        public bool Pinching;
        public float PinchedAt = -1f;
        public float GapMin;
        public float GapMax;
        public readonly List<CurlSample> CurlHist = new List<CurlSample>();
        public float TrackedSince = -1f;
        // brief 29/34: the squeeze
        public float GapAtGrab;
        public readonly List<CurlSample> GapHist = new List<CurlSample>();
        public int ContactFrames;
        public float PeakP;
        public Vector3 Axis = Vector3.up;
        public Arrows.Arrow ArrowHeld;
        public Ghost Whiffed;
        public bool DrawWait; // brief 57: this pinch attempt was refused while the hand drew a circle
        public float NextTipLog;
        public bool BonesLogged;
        public float NextMissingLog;
        public readonly List<Sample> Samples = new List<Sample>();
        // brief 40: the reach vector, the pinch's fate (the miss log), the glass peel
        public readonly List<Sample> Reach = new List<Sample>();
        public float MissAt;
        public bool Took;
        public bool Peeling;
        public Vector3 PeelFrom;
        // brief 43: the felt squeeze's baseline: it follows a slow pinch drift (so a relaxed hold never deforms), jumps up on an opening
        public float GapBase = -1f;
    }

    /// <summary>Brief 40: the lenient grasp's pick and its geometry (logged with every pinch, grab and miss).</summary>
    struct RayHit
    {
        public Ghost G;
        public string Ray;
        public float Off;    // metres from the ray to its visual bounds
        public float Beyond; // metres along the ray past the pinch point (negative: short of it)
        public float Cone;
        public float Speed;
        public Vector3 Travel;
        public float PalmOff, ReachOff, EyeOff; // this ghost's offset from each ray (-1: that ray not cast)
        public float SightDeg;                  // brief 43: the sight rule's angle (degrees past the ghost's own edge)
    }

    /// <summary>Brief 40: pinches that missed a fair attempt since launch (the founder's next session must log 0).</summary>
    public static int Misses;
    public static int LenientTakes;
    /// <summary>Brief 48: captures by the magnet (nothing on the rays, pulled in from arm reach).</summary>
    public static int MagnetTakes;

    readonly List<HandState> hands = new List<HandState>();
    readonly List<Ghost> killBuf = new List<Ghost>();
    GhostFactory factory;
    KillJuice juice;
    FlickRecognizer recognizer;
    GameManager game;
    /// <summary>Brief 70: the smug-hint telegraph is throttled (it explains WHY the grab whiffed).</summary>
    float nextSmugHintAt = -1f;
    GhostGear gear;
    TrapCircle trap; // brief 57: a committed circle on a hand suppresses its grab
    Wards wards;
    GhostArgue argue; // brief 28: while the local AI argues, it owns the held ghost's bubble
    float nextDiscovery;

    float GrabRadiusM => grabReachM;
    /// <summary>Brief 36: the assist reach from this ghost's visual bounds: half its visual width + assistPadM.</summary>
    float AssistM(Ghost g) => Mathf.Max(g.VisualHalfWidth + assistPadM, assistFloorM); // brief 70: every ghost grabbable

    void Awake()
    {
        grabStrength = Mathf.Min(grabStrength, 0.65f);
        proximityPinchM = Mathf.Max(proximityPinchM, 0.028f);
        grabReachM = Mathf.Max(grabReachM, 0.05f);
        assistWindowS = Mathf.Max(assistWindowS, 0.6f);
        factory = GetComponent<GhostFactory>();
        juice = GetComponent<KillJuice>();
        recognizer = GetComponent<FlickRecognizer>();
        game = GetComponent<GameManager>();
        gear = GetComponent<GhostGear>();
        trap = GetComponent<TrapCircle>();
        wards = GetComponent<Wards>();
        argue = GetComponent<GhostArgue>();
    }

    // ---------------------------------------------------------------- brief 28: the argument's view of the hands

    /// <summary>Brief 28: the ghost each hand holds (the first of a handful; the synthetic hold too), once each.</summary>
    public void HeldGhosts(List<Ghost> into)
    {
        into.Clear();
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Held != null && hands[i].Held.Alive && !into.Contains(hands[i].Held)) into.Add(hands[i].Held);
        if (soakHand != null && soakHand.Held != null && soakHand.Held.Alive && !into.Contains(soakHand.Held)) into.Add(soakHand.Held);
    }

    /// <summary>Brief 28: put line in the bubble over held ghost g (every hand holding it). False if no hand holds it.</summary>
    public bool SayLine(Ghost g, string line)
    {
        bool any = false;
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Held == g) { ShowBubble(hands[i], line); any = true; }
        if (soakHand != null && soakHand.Held == g) { ShowBubble(soakHand, line); any = true; }
        return any;
    }

    /// <summary>Brief 28: the pinch point holding g (the hand, not the ghost's own struggle). False when none.</summary>
    public bool HoldPoint(Ghost g, out Vector3 p)
    {
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Held == g) { p = hands[i].Mid; return true; }
        if (soakHand != null && soakHand.Held == g) { p = soakHand.Mid; return true; }
        p = Vector3.zero;
        return false;
    }

    /// <summary>Brief 28: the line in g's bubble now ("" when none). Brief 71: the bubble never draws, so
    /// activeSelf no longer gates the read — the line lives in the text field for the voice to speak.</summary>
    public string BubbleText(Ghost g)
    {
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Held == g && hands[i].Bubble != null) return hands[i].Bubble.text;
        return "";
    }

    /// <summary>Brief 28, "dangle it upside down": how far the holding hand's palm faces UP (1 = rolled right
    /// over, -1 = palm down, the plain pinch from above), from the wrist, index tip and thumb tip.
    /// 0 when no tracked hand holds g. The palm normal is (index - wrist) x (thumb - wrist): down for a right
    /// hand palm-down, so the left hand flips the sign.</summary>
    public float PalmUp(Ghost g)
    {
        // Brief 48: the held ghost really turns with the hand and hangs from the seized part, so "upside down" is the
        // body's own orientation (a leg grab dangles it head-down; turning the pinch over turns it over).
        if (g != null && g.Held) return g.Inverted;
        for (int i = 0; i < hands.Count; i++)
        {
            HandState h = hands[i];
            if (h.Held != g || h.Wrist == null || h.Index == null || h.Thumb == null) continue;
            Vector3 w = h.Wrist.position;
            Vector3 n = Vector3.Cross(h.Index.position - w, h.Thumb.position - w);
            if (n.sqrMagnitude < 1e-8f) return 0f;
            OVRSkeleton.SkeletonType st = h.Skeleton != null ? h.Skeleton.GetSkeletonType() : OVRSkeleton.SkeletonType.None;
            bool left = st == OVRSkeleton.SkeletonType.HandLeft || st == OVRSkeleton.SkeletonType.XRHandLeft;
            float up = Vector3.Dot(n.normalized, Vector3.up);
            return left ? up : -up;
        }
        return 0f;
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
            HandState h = null;
            for (int i = 0; i < hands.Count; i++)
                if (hands[i].Skeleton == skel) h = hands[i];
            if (h == null)
            {
                OVRHand hand = skel.GetComponent<OVRHand>();
                if (hand == null) continue;
                h = new HandState { Hand = hand, Skeleton = skel };
                hands.Add(h);
            }
            if (h.Thumb == null) h.Thumb = HandBones.Find(skel, "ThumbTip");
            if (h.Index == null) h.Index = HandBones.IndexTip(skel);
            if (h.Wrist == null) h.Wrist = HandBones.Wrist(skel);
            if (h.Curl[0] == null) h.Curl[0] = HandBones.MiddleTip(skel);
            if (h.Curl[1] == null) h.Curl[1] = HandBones.RingTip(skel);
            if (h.Curl[2] == null) h.Curl[2] = HandBones.LittleTip(skel);
            if (!logPinches) continue;
            if (h.Thumb != null && h.Index != null && !h.BonesLogged)
            {
                h.BonesLogged = true;
                Debug.Log($"[GOLIATH grab] {Side(h)}: fingertip bones found: {h.Thumb.name}, {h.Index.name}, wrist {(h.Wrist != null)}");
            }
            else if ((h.Thumb == null || h.Index == null) && Time.unscaledTime >= h.NextMissingLog)
            {
                h.NextMissingLog = Time.unscaledTime + 5f;
                Debug.LogWarning($"[GOLIATH grab] {Side(h)}: fingertip bones missing (skeleton initialised {skel.IsInitialized}, " +
                                 $"bones {(skel.Bones != null ? skel.Bones.Count : 0)}, thumb {(h.Thumb != null)}, index {(h.Index != null)})");
            }
        }
    }

    static string Side(HandState h) => h.Skeleton != null ? h.Skeleton.GetSkeletonType().ToString() : "hand";

    /// <summary>Mean middle/ring/little tip-to-wrist distance (an open hand ~17 cm, a fist ~8 cm).
    /// Large when the bones are missing, so a missing bone never reads as a fist.</summary>
    static float CurlOf(HandState h)
    {
        if (h.Wrist == null) return 1f;
        float sum = 0f;
        int n = 0;
        for (int i = 0; i < h.Curl.Length; i++)
        {
            if (h.Curl[i] == null) continue;
            sum += Vector3.Distance(h.Curl[i].position, h.Wrist.position);
            n++;
        }
        return n >= 2 ? sum / n : 1f;
    }

    /// <summary>Brief 35, HandSmash: this hand is holding a ghost or a ward (a carry never slaps).</summary>
    public float AttackFloor {
        get {
            float level = factory.HeadWorld.y - 0.45f;
            foreach (var h in hands)
                if (h.Hand != null && h.Hand.IsTracked && h.Index != null) level = Mathf.Max(level, h.Index.position.y);
            return level;
        }
    }
    public bool Holding(OVRHand hand)
    {
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Hand == hand) return hands[i].Held != null || hands[i].Prop != null || hands[i].Pinching;
        return false;
    }

    /// <summary>The other hand holding the same ghost, if any.</summary>
    HandState Partner(HandState h)
    {
        if (h.Held == null) return null;
        for (int i = 0; i < hands.Count; i++)
            if (hands[i] != h && hands[i].Held == h.Held) return hands[i];
        return null;
    }

    void Track(HandState h)
    {
        bool ok = h.Thumb != null && h.Index != null && h.Hand != null && h.Hand.IsTracked && !GoliathSettings.SoakIsolate;
        if (h.Held != null && !h.Held.Alive) Detach(h);
        if (ok) h.LastTrackedAt = Time.unscaledTime;
        if (!ok && h.Held != null && !GameManager.Paused && Time.unscaledTime - h.LastTrackedAt < 1.6f) return;
        if (!ok)
        {
            if (h.Held != null) Let(h, Vector3.zero); // tracking lost: it drops, unhurt
            if (h.Prop != null)
            {
                wards.Let(h.Prop, Vector3.zero);
                h.Prop = null;
            }
            if (h.Pinching && logPinches) Debug.Log($"[GOLIATH grab] {Side(h)} t={Time.unscaledTime:F2}: tracking lost while pinched");
            h.Pinching = false;
            h.TrackedSince = -1f;
            h.Samples.Clear();
            return;
        }
        Vector3 thumb = h.Thumb.position;
        Vector3 index = h.Index.position;
        float gap = Vector3.Distance(thumb, index);
        Vector3 mid = 0.5f * (thumb + index);
        h.Mid = mid;
        h.Gap = gap;
        h.Axis = index - thumb;
        h.CurlNow = CurlOf(h);
        float now = Time.unscaledTime;
        h.Samples.Add(new Sample { Pos = mid, T = now });
        while (h.Samples.Count > 2 && now - h.Samples[0].T > velocityWindowS) h.Samples.RemoveAt(0);
        h.Reach.Add(new Sample { Pos = mid, T = now });
        while (h.Reach.Count > 2 && now - h.Reach[0].T > reachWindowS) h.Reach.RemoveAt(0);
        if (h.MissAt > 0f && now >= h.MissAt)
        {
            h.MissAt = 0f;
            if (!h.Took && h.Held == null && h.Prop == null && h.ArrowHeld == null) LogMiss(h, mid, now);
        }
        h.CurlHist.Add(new CurlSample { Curl = h.CurlNow, T = now });
        while (h.CurlHist.Count > 2 && now - h.CurlHist[0].T > squishRateS) h.CurlHist.RemoveAt(0);

        float strength = h.Hand.GetFingerPinchStrength(OVRHand.HandFinger.Index);
        if (logPinches) LogTips(h, thumb, index, gap, now);
        // Brief 57: the bubble always draws. While this hand draws a committed circle (curved, slow, closing) the grasp takes
        // nothing with it: no pinch opens, no magnet fires, until the loop closes or the stroke ends.
        if (h.Held == null && h.Prop == null && h.ArrowHeld == null && trap != null && trap.Committed(h.Hand))
        {
            bool wouldPinch = strength > grabStrength || gap < proximityPinchM;
            if (wouldPinch && !h.DrawWait)
            {
                h.DrawWait = true;
                TrapCircle.GrabsSuppressed++;
                Debug.Log($"[GOLIATH grab] {Side(h)} t={now:F2}: a pinch ({strength:F2} strength, {gap * 100f:F1} cm gap) while this hand draws a circle: " +
                          $"NO GRAB (the stroke outranks the grasp; {TrapCircle.GrabsSuppressed} suppressed so far)");
            }
            h.Pinching = false;
            h.MissAt = 0f;
            return;
        }
        if (h.DrawWait && !(strength > grabStrength || gap < proximityPinchM)) h.DrawWait = false;
        if (h.DrawWait) { h.Pinching = false; return; } // the refused pinch must open before it can grab (no grab on the loop's last frame)
        // Brief 44: no game over, no RESTART button. The gear's controls own a pinch on them (the lenient capture).
        bool gearHot = gear != null && h.Held == null && gear.Hot(mid, factory.HeadWorld);
        float gd = float.PositiveInfinity, runnerUp = float.PositiveInfinity;
        // Brief 31: offer anything within the assist radius; whether it may be taken depends on the pinch age.
        Ghost smugNear = null;
        Ghost g = gearHot ? null : Nearest(h, mid, out gd, out runnerUp, out smugNear);
        // Brief 34: an archer's arrow under the pinch (flying or fallen), when no ghost is nearer.
        Arrows arrows = factory.Arrows;
        float ad = float.PositiveInfinity;
        Arrows.Arrow arrow = h.Held == null && h.Prop == null && h.ArrowHeld == null && !gearHot && arrows != null ? arrows.Nearest(mid, out ad) : null;
        if (arrow != null && (ad > 0.05f || g != null && gd < ad)) arrow = null;
        // Brief 27: a ward (garlic, the cross) under the pinch, when no ghost is nearer.
        float wd = float.PositiveInfinity;
        Ward w = h.Held == null && h.Prop == null && !gearHot && wards != null ? wards.Nearest(mid, out wd) : null;
        if (w != null && g != null && gd < wd) w = null;

        bool byStrength = strength > grabStrength;
        bool byGap = gap < proximityPinchM && (h.Held != null || g != null || w != null || h.Prop != null || arrow != null ||
                                               h.ArrowHeld != null || smugNear != null || gearHot);
        bool closing = h.Held != null && h.CurlNow < squishCurlM + 0.02f && h.CurlNow < h.CurlAtGrab - closingCurlM;
        if (!h.Pinching && (byStrength || byGap))
        {
            h.Pinching = true;
            h.PinchedAt = now;
            h.Whiffed = null;
            h.Took = h.Held != null || h.Prop != null || h.ArrowHeld != null;
            h.MissAt = h.Took || gearHot ? 0f : now + assistWindowS + 0.02f;
            if (logPinches) LogPinch(h, "start", gap, strength, mid, now, byStrength, byGap);
            // Brief 29: a fresh pinch on a smug ghost (and nothing takeable nearer) goes straight through it.
            if (g == null && smugNear != null && h.Held == null && h.Prop == null && h.ArrowHeld == null)
            {
                smugNear.Rebuff();
                if (factory.Roast != null) factory.Roast.Taunt(smugNear);
                h.Whiffed = smugNear;
                // brief 70 (the founder: "i can't grasp/ squish some ghosts"): the whiff explains WHY, throttled
                if (Time.unscaledTime >= nextSmugHintAt && game != null)
                {
                    nextSmugHintAt = Time.unscaledTime + 15f;
                    game.Telegraph("SMUG — your hands pass through it. STARE it down or SHOUT, then grab it fast.", 4f);
                    Debug.Log($"[GOLIATH grab] t={Time.unscaledTime:F2}: smug hint shown (whiff on {smugNear.name})");
                }
            }
        }
        else if (h.Pinching && strength < releaseStrength && gap > proximityReleaseM && !closing)
        {
            h.Pinching = false;
            if (logPinches) LogPinch(h, "end", gap, strength, mid, now, byStrength, byGap);
        }

        if (h.ArrowHeld != null)
        {
            Grace(h, now);
            if (!h.Pinching)
            {
                arrows.Let(h.ArrowHeld, Velocity(h));
                h.ArrowHeld = null;
            }
            else arrows.HoldAt(h.ArrowHeld, mid, h.Axis.sqrMagnitude > 1e-8f ? Vector3.Cross(h.Axis, Vector3.up) : Vector3.forward);
            return;
        }
        if (arrow != null)
        {
            Grace(h, now);
            if (h.Pinching && now - h.PinchedAt <= assistWindowS)
            {
                h.Took = true;
                h.ArrowHeld = arrow;
                arrows.Take(arrow, Side(h));
            }
            return;
        }
        if (h.Prop != null)
        {
            Grace(h, now);
            if (!h.Pinching)
            {
                wards.Let(h.Prop, Velocity(h));
                h.Prop = null;
            }
            else wards.HoldAt(h.Prop, mid, h.Wrist);
            return;
        }
        if (w != null)
        {
            // A ward does not struggle, grumble or die: a fresh pinch on it simply picks it up.
            Grace(h, now);
            w.Hover();
            if (h.Pinching && now - h.PinchedAt <= assistWindowS)
            {
                h.Took = true;
                h.Prop = w;
                wards.Take(w, Side(h));
            }
            return;
        }
        if (h.Held != null)
        {
            Grace(h, now);
            if (!h.Pinching)
            {
                Let(h, Velocity(h));
                return;
            }
            Hold(h, now, strength);
            return;
        }
        // Brief 40, the lenient grasp: a fresh pinch with nothing in the assist radius takes the ghost nearest the
        // reach's rays (palm through the pinch, the travel, the eye through the pinch) inside the cone.
        bool fresh = h.Pinching && now - h.PinchedAt <= assistWindowS;
        RayHit rh = default;
        if (g == null && fresh && !gearHot && smugNear == null && h.Whiffed == null)
        {
            g = RayPick(PalmOf(h, mid), mid, Travel(h, out float spd), spd, factory.HeadWorld, out rh);
            // Brief 48, the magnet (absolute): nothing on the rays, but a graspable ghost within full arm reach that
            // the pinch points toward is captured and lerps into the hand.
            if (g == null) g = MagnetPick(PalmOf(h, mid), mid, Travel(h, out float spd2), factory.HeadWorld, out rh);
            if (g != null) gd = g.DistanceTo(mid);
        }
        if (g == null)
        {
            if (h.Pinching) Grace(h, now);
            return;
        }
        // Brief 31: a fresh pinch takes anything in the assist radius (the snap); an older one, or a second
        // hand on a held ghost (the pull-apart), only the plain grab radius.
        bool inReach = gd <= GrabRadiusM;
        bool takeable = g.Held ? inReach : inReach || fresh || !h.Pinching;
        if (!takeable)
        {
            if (h.Pinching) Grace(h, now);
            return;
        }
        if (!g.Held) g.MarkGrabbable(); // the pulse: a pinch now would take it
        // Brief 24: close and slow (reaching, hovering, pinching) quiets the flick trail.
        if (h.Pinching || Velocity(h).magnitude < (recognizer != null ? recognizer.MinSpeedMps : 1.5f)) Grace(h, now);
        if (!h.Pinching) return;
        Take(h, g, gd, runnerUp, !inReach, strength, byStrength, byGap, now, rh);
    }

    void Take(HandState h, Ghost g, float gd, float runnerUp, bool assisted, float strength, bool byStrength, bool byGap, float now,
              RayHit rh = default)
    {
        h.Took = true;
        if (g.OnGlass)
        {
            // Brief 40, the peel: a pinch on a ghost stuck to the lens takes hold; dragging peelM pulls it off
            h.Held = g;
            h.Peeling = true;
            h.PeelFrom = h.Mid;
            h.HeldSince = now;
            if (factory.Voices != null) factory.Voices.Play(Sfx.Squelch, g.Centre, 0.6f, 1.4f);
            Debug.Log($"[GOLIATH glass] {Side(h)} t={now:F2}: PINCH on {g.name} {g.Where} at {gd * 100f:F1} cm from its visual bounds" +
                      $"{(rh.G == g ? $" (lenient, {rh.Ray} ray {rh.Off * 100f:F1} cm off)" : "")}: peeling (drag {peelM * 100f:F0} cm to pull it off)");
            return;
        }
        bool second = g.Held; // Nearest only offers a held ghost when the other hand holds it
        if (g.Smug)
        {
            // Brief 29: caught in the flinch: the armour cracks, it deflates to bite size in your fingers
            g.CrackSmug("grabbed while it flinched");
            if (factory.Roast != null) factory.Roast.CalledOut(g);
        }
        h.Held = g;
        h.GapAtGrab = h.Gap;
        h.GapBase = -1f;
        h.GapHist.Clear();
        h.ContactFrames = 0;
        h.PeakP = 0f;
        h.HeldSince = now;
        h.CurlAtGrab = h.CurlNow;
        h.GapSum = 0f;
        h.GapN = 0;
        h.GapMin = h.Gap;
        h.GapMax = h.Gap;
        h.SquishSince = -1f;
        h.NextHoldLog = now + logHoldEveryS;
        string by = byStrength && byGap ? "strength+gap" : byStrength ? "strength" : "gap";
        if (second)
        {
            HandState o = Partner(h);
            h.PullSep0 = o != null ? Vector3.Distance(h.Mid, o.Mid) : 0f;
            if (logPinches) Debug.Log($"[GOLIATH grab] {Side(h)} t={now:F2}: SECOND HAND on {g.name} at {gd * 100f:F1} cm " +
                                      $"(by {by}, strength {strength:F2}, gap {h.Gap * 100f:F1} cm), hands {h.PullSep0 * 100f:F1} cm apart, " +
                                      $"tears at {PopSep(g, h.PullSep0) * 100f:F1} cm");
            return;
        }
        bool lenient = rh.G == g;
        if (lenient) LenientTakes++;
        bool magnet = lenient && rh.Ray == "magnet";
        if (magnet) MagnetTakes++;
        // brief 40: the promise, <= 120 ms; brief 48: the magnet's longer pull is still a visible flight (<= 260 ms)
        float snapS = assisted ? (magnet ? Mathf.Clamp(0.08f + 0.3f * gd, 0.1f, magnetSnapMaxS) : Mathf.Clamp(0.05f + 0.5f * gd, 0.05f, snapMaxS)) : 0f;
        if (logPinches) Debug.Log($"[GOLIATH grab] {Side(h)} t={now:F2}: GRAB {g.name} at {gd * 100f:F1} cm from its visual bounds " +
                                  $"(reach {GrabRadiusM * 100f:F1} cm, assist {AssistM(g) * 100f:F1} cm, " +
                                  $"{(lenient ? $"LENIENT: nearest the {rh.Ray} ray, {rh.Off * 100f:F1} cm off it (cone {rh.Cone * 100f:F0} cm), {rh.Beyond * 100f:F1} cm beyond the fingers, reach {rh.Speed:F2} m/s" : assisted ? "SNAPPED by the assist" : "in reach")}" +
                                  $"{(snapS > 0f ? $"; flies into the grip in {snapS * 1000f:F0} ms" : "")}), " +
                                  $"runner-up {(float.IsInfinity(runnerUp) ? "none" : (runnerUp * 100f).ToString("F1") + " cm")}, " +
                                  $"{g.Where}, by {by}, strength {strength:F2}, gap {h.Gap * 100f:F1} cm, curl {h.CurlNow * 100f:F1} cm");
        Hold0(h, g, now, snapS);
    }

    /// <summary>The held ghost's start (a fresh grab, or the end of a peel): it follows the hand from here.</summary>
    void Hold0(HandState h, Ghost g, float now, float snapS)
    {
        g.Grab(h.Mid, snapS, h.Wrist != null ? h.Wrist.rotation : Quaternion.identity, h.Wrist != null); // brief 48: hang point + twist
        TakeHandful(h, g, now);
        factory.GuardOpaque(g, "grab"); // brief 38: the founder sees it ON LIFT: the paint state at the grab
        factory.DumpPaint(g, "grab");
        h.Lines = GhostArgue.FreshPool(g.SaidLines, g.GrumbleBody, "held"); // brief 69: only the lines it has not said yet
        h.Line = h.Lines.Count > 0 ? UnityEngine.Random.Range(0, h.Lines.Count) : 0;
        h.NextLineAt = now + lineEveryS;
        ShowBubble(h, GhostArgue.Fresh(g.SaidLines, g.GrumbleBody, "lifted", UnityEngine.Random.value));
        Speak(h);
        if (game != null) game.OnGrab(g);
    }

    // Brief 60 (the founder: "while i grasp it and not doing anything, the ghost still got pop"): the second hand's
    // approach tore an 11 cm ghost after 1.5 cm of drift (tears at sep0 + half of a 3 cm body). A tear now needs the
    // hands pulled at least pullApartMinM further apart than where the second one took hold: a deliberate pull.
    const float pullApartMinM = 0.15f;
    float PopSep(Ghost g, float sep0) => Mathf.Max(pullApartK * g.HeightM, sep0 + Mathf.Max(0.5f * g.HeightM, pullApartMinM));

    /// <summary>Every held frame: follow the hand (or both hands), watch for the squish and the tear.</summary>
    void Hold(HandState h, float now, float strength)
    {
        Ghost g = h.Held;
        if (h.Peeling)
        {
            Peel(h, g, now);
            return;
        }
        float heldFor = now - h.HeldSince;
        if (heldFor >= 0.1f && heldFor <= 0.4f)
        {
            h.GapSum += h.Gap;
            h.GapN++;
        }
        h.GapMin = Mathf.Min(h.GapMin, h.Gap);
        h.GapMax = Mathf.Max(h.GapMax, h.Gap);
        float closing = CurlClosing(h);
        // Brief 29/34: the squeeze. Pressure = how far the pinch has closed from the hold's own baseline toward
        // contact (0..1): the body flattens and bulges, the squeak rises. The POP needs a deliberate squeeze:
        // squeezeCloseK of the baseline closed within squeezeWindowS, landing at contact (two frames running).
        float baseGap = h.GapN > 0 ? h.GapSum / h.GapN : h.GapAtGrab;
        h.GapHist.Add(new CurlSample { Curl = h.Gap, T = now });
        while (h.GapHist.Count > 2 && now - h.GapHist[0].T > squeezeWindowS) h.GapHist.RemoveAt(0);
        float hiGap = h.Gap;
        for (int i = 0; i < h.GapHist.Count; i++) hiGap = Mathf.Max(hiGap, h.GapHist[i].Curl);
        float closedK = baseGap > 1e-4f ? (hiGap - h.Gap) / baseGap : 0f;
        float contact = Mathf.Max(squeezeContactM, 0.3f * baseGap);
        float pressure = Mathf.Clamp01((baseGap - h.Gap) / Mathf.Max(baseGap - 0.003f, 1e-3f));
        h.PeakP = Mathf.Max(h.PeakP, pressure);
        // Brief 43 ("its size can't be deform"): what the ghost FEELS is the squeeze against a baseline that follows a
        // slow drift (1.5 s), so a relaxed pinch settling by a centimetre never flattens it or panics it; a deliberate
        // close (faster than the baseline) does, and opening the fingers resets it at once.
        if (h.GapBase < 0f || h.Gap > h.GapBase) h.GapBase = h.Gap;
        else h.GapBase = Mathf.Lerp(h.GapBase, h.Gap, 1f - Mathf.Exp(-Mathf.Max(Time.unscaledDeltaTime, 1e-4f) / 1.5f));
        float felt = Mathf.Clamp01((h.GapBase - h.Gap) / Mathf.Max(h.GapBase - 0.003f, 1e-3f));
        long sq0 = System.Diagnostics.Stopwatch.GetTimestamp();
        g.Squeeze(felt, h.Axis);
        if (factory.Voices != null)
            factory.Voices.SqueezeTone(Mathf.Max(hands.IndexOf(h), 0), g.Centre, // brief 43: only a deliberate squeeze sings (the deformation's dead zone)
                                       Mathf.Clamp01((felt - Ghost.SqueezeDeadK) / (1f - Ghost.SqueezeDeadK)), Mathf.Clamp(0.11f / Mathf.Max(g.HeightM, 0.03f), 0.7f, 1.6f));
        FrameCost.Add(FrameCost.Squeeze, System.Diagnostics.Stopwatch.GetTimestamp() - sq0);
        h.ContactFrames = h.Gap <= contact ? h.ContactFrames + 1 : 0;
        if (logPinches && now >= h.NextHoldLog)
        {
            h.NextHoldLog = now + logHoldEveryS;
            Debug.Log($"[GOLIATH grab] {Side(h)} t={now:F2}: holding {g.name} {heldFor:F1} s, gap {h.Gap * 100f:F1} cm " +
                      $"(baseline {baseGap * 100f:F1}, drift {h.GapMin * 100f:F1}-{h.GapMax * 100f:F1}, closed {closedK * 100f:F0}% of it in {squeezeWindowS:F1} s; " +
                      $"pops at {squeezeCloseK * 100f:F0}% fast to {contact * 100f:F1} cm), pressure {pressure:F2} (peak {h.PeakP:F2}, felt {felt:F2}, panic {g.PanicK:F2}, swing {g.SwingDeg:F0} deg), " +
                      $"curl {h.CurlNow * 100f:F1} cm (at grab {h.CurlAtGrab * 100f:F1}; a fist under {(squishCurlM + 0.5f * g.HeightM) * 100f:F0} and -{Mathf.Max(squishCurlDropM, 0.12f * h.CurlAtGrab) * 100f:F1} squishes at any speed), " +
                      $"strength {strength:F2}, tension {g.Tension:F2}");
            factory.GuardOpaque(g, "hold");
            factory.DumpPaint(g, $"hold {heldFor:F1} s"); // brief 38: alongside the hold telemetry
        }

        HandState o = Partner(h);
        if (o != null)
        {
            // The hand that took hold first drives the pair; the other's pinch point is last frame's or this one's.
            HandState first = h.HeldSince <= o.HeldSince ? h : o;
            HandState second = first == h ? o : h;
            if (first == h)
            {
                float sep = Vector3.Distance(h.Mid, o.Mid);
                float sep0 = second.PullSep0;
                float pop = PopSep(g, sep0);
                float tension = Mathf.Clamp01((sep - sep0) / Mathf.Max(pop - sep0, 1e-3f));
                g.StretchAt(0.5f * (h.Mid + o.Mid), o.Mid - h.Mid, tension);
                if (sep >= pop)
                {
                    Debug.Log($"[GOLIATH grab] t={now:F2}: PULL APART {g.name}: hands {sep * 100f:F1} cm apart " +
                              $"(took hold {sep0 * 100f:F1}, tears at {pop * 100f:F1})");
                    KillHeld(g);
                    return;
                }
            }
        }
        else if (h.Wrist != null) g.HoldAt(h.Mid, h.Wrist.rotation); // brief 48: it turns with the hand
        else g.HoldAt(h.Mid);
        HoldHandful(h, felt);

        if (heldFor >= squishMinHoldS && o == null)
        {
            // Brief 34 (the founder: "i squish them in one hand... nothing happen"): RATE gating, not state gating.
            // A fist closed round the held ghost squishes at ANY speed (closing the whole hand is intent); held
            // squishHoldS so a passing curl reading cannot. A pinch-squeeze squishes when it closes fast and deep.
            // Brief 70 (the founder: "i can't squish some ghosts"): a fat body FILLS the fist — the fingers cannot
            // reach the open-hand bar round a big one. The bar scales with the body now, and the intent drop with
            // the grab baseline, so a small ghost squishes as before and a big one squishes at last.
            float fistCurlM = squishCurlM + 0.5f * g.HeightM;
            float fistDropM = Mathf.Max(squishCurlDropM, 0.12f * h.CurlAtGrab);
            bool fist = h.CurlNow < fistCurlM && h.CurlNow < h.CurlAtGrab - fistDropM;
            if (!fist) h.SquishSince = -1f;
            else if (h.SquishSince < 0f) h.SquishSince = now;
            if (fist && now - h.SquishSince >= squishHoldS)
            {
                Debug.Log($"[GOLIATH squeeze] {Side(h)} t={now:F2}: SQUISH {g.name} by FIST after {heldFor:F1} s held: " +
                          $"curl {h.CurlNow * 100f:F1} cm (at grab {h.CurlAtGrab * 100f:F1}, bar {fistCurlM * 100f:F1} cm for its height, closed {closing * 100f:F1} cm in the last {squishRateS:F2} s), " +
                          $"gap {h.Gap * 100f:F1} cm, peak pressure {h.PeakP:F2}");
                KillHeld(g, true);
                return;
            }
            // Brief 60: the PINCH-SQUEEZE kill is gone. The founder's calm hold of Saint Lazarus Mags died after 5.3 s on
            // "closed 43% (0.5 cm)": 5 mm of fingertip jitter on a 1.3 cm pinch. A pinch cannot squeeze deeper than its
            // own jitter, so the squish is the fist (closing the whole hand round it) and nothing else: a calm hold never kills.
            bool squeeze = false && h.GapN > 0 && baseGap >= 0.006f && closedK >= squeezeCloseK && h.ContactFrames >= 2;
            if (squeeze)
            {
                Debug.Log($"[GOLIATH squeeze] {Side(h)} t={now:F2}: SQUISH {g.name} by PINCH-SQUEEZE after {heldFor:F1} s held: " +
                          $"baseline {baseGap * 100f:F1} cm, closed {closedK * 100f:F0}% ({(hiGap - h.Gap) * 100f:F1} cm) within {squeezeWindowS:F1} s " +
                          $"to {h.Gap * 100f:F1} cm (contact {contact * 100f:F1}), pressure {pressure:F2}: POP");
                KillHeld(g, true);
                return;
            }
        }
        if (h.Bubble != null) Speak(h);
    }

    /// <summary>
    /// Brief 31, the off-head hold soak (adb extra goliath_hold N): a synthetic hand takes the ghost
    /// nearest a point 35 cm ahead of the eye and runs the real Hold() for N seconds while carrying it in
    /// a slow 40 cm circle, its pinch gap drifting from 2 cm down to 3 mm (the drift that squished held
    /// ghosts after 4-5 s) and its curl sinking slowly from 16 cm to 8.5 cm (a fist reached slowly) with
    /// 3 mm jitter. It must live. Then a second ghost is held 2 s and crushed fast (16 to 7 cm in 0.15 s):
    /// that one must SQUISH. Both outcomes are logged as "[GOLIATH grab] SOAK ...".
    /// </summary>
    /// <summary>Brief 35: when set, the synthetic hold keeps the ghost this far straight ahead of the eye (the close-up check).</summary>
    public static float SoakNearM;
    /// <summary>Brief 39: the hold soak stops after the hold (the brief 39 soak runs its own sequence next).</summary>
    public static bool SoakHoldOnly;

    public void SoakHold(float seconds)
    {
        StartCoroutine(SyntheticHold(seconds));
    }

    IEnumerator SyntheticHold(float seconds)
    {
        yield return new WaitForSeconds(6f);
        Ghost g = SoakPick(out Vector3 at);
        if (g == null)
        {
            Debug.Log("[GOLIATH grab] SOAK hold: no free ghost to hold");
            yield break;
        }
        var h = new HandState();
        SoakTake(h, g, at);
        Debug.Log($"[GOLIATH grab] SOAK hold: synthetic hand takes {g.name} for {seconds:F0} s (gap drifts 2.1 -> 0.2 cm over the hold, curl 16 -> 12.5 cm, never a fist)");
        // Brief 38: off-head there is no real hand, so the glove never crossed a held ghost in the proof.
        // A glove-material finger lies across the held ghost's left half, nearer the eye, so the capture
        // shows what the founder sees: the real (here: the room) behind the finger, the ghost solid around it.
        // Brief 39: two glove fingers, 12 cm long: one BEHIND the held ghost (its body must cover it: depth), one
        // across its front at the bounds (it must yield: gone within 2 cm of the body, back by 4.5 cm).
        GameObject finger = null, front = null;
        if (SoakNearM > 0f && GhostHands.Glove != null)
        {
            finger = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            finger.name = "Soak finger (behind)";
            Destroy(finger.GetComponent<Collider>());
            finger.GetComponent<Renderer>().sharedMaterial = GhostHands.Glove;
            finger.transform.localScale = new Vector3(0.018f, 0.06f, 0.018f);
            front = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            front.name = "Soak finger (front, yielding)";
            Destroy(front.GetComponent<Collider>());
            front.GetComponent<Renderer>().sharedMaterial = GhostHands.Glove;
            front.transform.localScale = new Vector3(0.018f, 0.06f, 0.018f);
        }
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < seconds)
        {
            float t = Time.unscaledTime - t0;
            float a = t / 20f * Mathf.PI * 2f;
            Transform head = recognizer != null ? recognizer.Head : null;
            Vector3 c = head != null ? head.position + Flat(head.forward) * 0.45f - Vector3.up * 0.15f : at;
            h.Mid = c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.2f;
            if (SoakNearM > 0f && head != null) h.Mid = head.position + head.forward * SoakNearM + head.right * 0.01f * Mathf.Sin(a * 3f);
            if (finger != null && head != null)
            {
                float depth = g.BodyRenderer != null ? Vector3.Dot(g.BodyRenderer.bounds.extents, new Vector3(Mathf.Abs(head.forward.x), Mathf.Abs(head.forward.y), Mathf.Abs(head.forward.z))) : 0.05f;
                finger.transform.SetPositionAndRotation(g.Centre + head.forward * (depth + 0.015f) - head.right * 0.02f,
                                                        head.rotation * Quaternion.Euler(0f, 0f, 35f));
                front.transform.SetPositionAndRotation(g.Centre - head.forward * (depth + 0.01f) + head.right * 0.03f - head.up * 0.01f,
                                                       head.rotation * Quaternion.Euler(0f, 0f, -50f));
            }
            // Brief 34: the founder's slow drift, 2.1 -> 0.2 cm over the whole hold (an order of magnitude slower
            // than a deliberate squeeze), with 1 mm tracking jitter; the curl settles but never makes a fist.
            h.Gap = Mathf.Lerp(0.021f, 0.002f, Mathf.Clamp01(t / seconds)) + UnityEngine.Random.Range(-0.001f, 0.001f);
            h.CurlNow = Mathf.Lerp(0.16f, 0.125f, Mathf.Clamp01(t / seconds)) + UnityEngine.Random.Range(-0.003f, 0.003f);
            SoakStep(h);
            if (!g.Alive || h.Held == null)
            {
                Debug.Log($"[GOLIATH grab] SOAK hold FAILED: {g.name} died after {t:F1} s of a plain hold");
                if (finger != null) Destroy(finger);
                if (front != null) Destroy(front);
                yield break;
            }
            yield return null;
        }
        if (finger != null) Destroy(finger);
        if (front != null) Destroy(front);
        Debug.Log($"[GOLIATH grab] SOAK hold PASSED: {g.name} held {seconds:F0} s, carried, gap drift {h.GapMin * 100f:F1}-{h.GapMax * 100f:F1} cm, " +
                  $"curl down to {h.CurlNow * 100f:F1} cm slowly: no squish (peak pressure {h.PeakP:F2}: it was squeezed flat and sang, and lived); set down unhurt");
        Detach(h);
        soakHand = null;
        g.Drop(Vector3.zero, false);
        factory.DumpPaint(g, "release (drop)");
        if (SoakHoldOnly) yield break;

        // Brief 34, the deliberate one-hand squeeze: held 1 s at 2.0 cm, eased to 1.2 cm and held there (the
        // ghost squeezed mid-deformation, squeaking: the screenshot), then closed fast to 0.25 cm in 0.2 s: it POPS.
        yield return new WaitForSeconds(2f);
        Ghost k = SoakPick(out at);
        if (k == null) yield break;
        var q = new HandState();
        if (SoakNearM > 0f && recognizer != null && recognizer.Head != null) at = recognizer.Head.position + recognizer.Head.forward * Mathf.Max(SoakNearM, 0.25f);
        SoakTake(q, k, at);
        float s0 = Time.unscaledTime;
        bool midLogged = false;
        float popAt = -1f;
        while (k.Alive && Time.unscaledTime - s0 < 7f)
        {
            float t = Time.unscaledTime - s0;
            q.Mid = at;
            q.Axis = Vector3.up;
            q.CurlNow = 0.16f;
            q.Gap = t < 1f ? 0.02f : t < 2f ? Mathf.Lerp(0.02f, 0.012f, t - 1f) : t < 4.5f ? 0.012f : popAt < 0f ? Mathf.Lerp(0.012f, 0.0025f, Mathf.Clamp01((t - 4.5f) / 0.2f)) : 0.0025f;
            if (t >= 3f && !midLogged)
            {
                midLogged = true;
                Debug.Log($"[GOLIATH squeeze] SOAK squeeze: {k.name} MID-SQUEEZE at pressure {k.Squeezed:F2} (flattened, bulging, squeaking), alive");
            }
            if (t >= 4.5f && popAt < 0f) popAt = Time.unscaledTime;
            SoakStep(q);
            yield return null;
        }
        Debug.Log(k.Alive ? $"[GOLIATH squeeze] SOAK squeeze FAILED: a deliberate fast squeeze did not pop {k.name}"
                          : $"[GOLIATH squeeze] SOAK squeeze PASSED: {k.name} popped {(Time.unscaledTime - popAt) * 1000f:F0} ms after the fast close began (contact reached ~200 ms in)");
        if (k.Alive)
        {
            Detach(q);
            k.Drop(Vector3.zero, false);
        }

        // Brief 34: a fist closed slowly (16 -> 7.5 cm over 3 s) round a held ghost: the fist squishes at any speed.
        yield return new WaitForSeconds(2f);
        Ghost fk = SoakPick(out at);
        if (fk == null) yield break;
        var fh = new HandState();
        SoakTake(fh, fk, at);
        s0 = Time.unscaledTime;
        while (fk.Alive && Time.unscaledTime - s0 < 5f)
        {
            float t = Time.unscaledTime - s0;
            fh.Mid = at;
            fh.Gap = 0.015f;
            fh.CurlNow = t < 1f ? 0.16f : Mathf.Lerp(0.16f, 0.075f, Mathf.Clamp01((t - 1f) / 3f));
            SoakStep(fh);
            yield return null;
        }
        Debug.Log(fk.Alive ? $"[GOLIATH squeeze] SOAK slow fist FAILED: a fist closed slowly did not squish {fk.name}"
                           : $"[GOLIATH squeeze] SOAK slow fist PASSED: a fist closed over 3 s squished {fk.name} after {Time.unscaledTime - s0:F2} s");
        if (fk.Alive)
        {
            Detach(fh);
            fk.Drop(Vector3.zero, false);
        }
    }

    /// <summary>Brief 29, off-head: a synthetic pinch closes on a smug ghost three times (it whiffs, wobbles,
    /// taunts its excuse), then it is made to flinch and the pinch takes it: it cracks to bite size.</summary>
    public IEnumerator SoakSmug(Ghost g)
    {
        if (g == null) yield break;
        for (int i = 0; i < 3 && g != null && g.Alive; i++)
        {
            g.Rebuff();
            if (factory.Roast != null) factory.Roast.Taunt(g);
            yield return new WaitForSeconds(1.2f);
        }
        if (g == null || !g.Alive) yield break;
        Debug.Log($"[GOLIATH smug] SOAK: {g.name} whiffed 3 times (smug {g.Smug}), now the shout");
        g.Flicker(2f, "the soak's synthetic shout");
        yield return new WaitForSeconds(0.4f);
        if (g == null || !g.Alive) yield break;
        var h = new HandState();
        Vector3 at = g.Centre;
        if (g.Smug)
        {
            g.CrackSmug("grabbed while it flinched (soak)");
            if (factory.Roast != null) factory.Roast.CalledOut(g);
        }
        SoakTake(h, g, at + Vector3.up * 0.15f);
        float t0 = Time.unscaledTime;
        while (g != null && g.Alive && Time.unscaledTime - t0 < 3f)
        {
            h.Mid = at + Vector3.up * 0.15f;
            h.Gap = 0.015f;
            h.CurlNow = 0.16f;
            SoakStep(h);
            yield return null;
        }
        Debug.Log($"[GOLIATH smug] SOAK {(g != null && g.Cracked ? "PASSED" : "FAILED")}: the flinching ghost was grabbed and cracked (cracked {(g != null && g.Cracked)})");
        if (g != null && g.Alive)
        {
            Detach(h);
            g.Drop(Vector3.zero, false);
        }
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
    }

    Ghost SoakPick(out Vector3 at)
    {
        Transform head = recognizer != null ? recognizer.Head : null;
        at = head != null ? head.position + Flat(head.forward) * 0.35f - Vector3.up * 0.15f : new Vector3(0f, 1.2f, 0.35f);
        float best = float.PositiveInfinity;
        Ghost pick = null;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Flying || g.Burrowing || g.Trapped || g.Entombed || g.Smug || g.OnGlass || g.Latched) continue;
            float d = g.DistanceTo(at);
            if (d < best)
            {
                best = d;
                pick = g;
            }
        }
        return pick;
    }

    void SoakTake(HandState h, Ghost g, Vector3 at)
    {
        h.Mid = at;
        h.Gap = 0.02f;
        h.CurlNow = 0.16f;
        h.Held = g;
        h.HeldSince = Time.unscaledTime;
        h.CurlAtGrab = h.CurlNow;
        h.GapMin = h.GapMax = h.Gap;
        h.GapAtGrab = h.Gap;
        h.GapBase = -1f;
        h.GapSum = 0f;
        h.GapN = 0;
        h.GapHist.Clear();
        h.ContactFrames = 0;
        h.PeakP = 0f;
        h.SquishSince = -1f;
        h.NextHoldLog = Time.unscaledTime + logHoldEveryS;
        g.Grab(at);
        soakHand = h; // brief 39: the glove yields to the synthetic hold too (the proof)
        factory.GuardOpaque(g, "grab");
        factory.DumpPaint(g, "grab");
    }

    // ---------------------------------------------------------------- brief 39: the handful

    HandState soakHand;

    /// <summary>The free ghosts whose visual bounds lie within handfulReachM of the pinch come along, nearest
    /// first, up to handfulMore: "i shoul be able to grasp them, whole a bunch of the on my hands".</summary>
    void TakeHandful(HandState h, Ghost main, float now)
    {
        h.Handful.Clear();
        if (handfulMore <= 0) return;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int n = 0; n < handfulMore; n++)
        {
            Ghost best = null;
            float bd = handfulReachM;
            for (int i = 0; i < live.Count; i++)
            {
                Ghost c = live[i];
                if (c == main || !c.Alive || c.Held || c.Flying || c.Trapped || c.Entombed || c.Burrowing || c.OnGlass || (c.Smug && !c.Flickering)) continue;
                if (h.Handful.Contains(c)) continue;
                if ((c.transform.position - h.Mid).sqrMagnitude > 0.25f) continue;
                float d = c.DistanceTo(h.Mid);
                if (d >= bd) continue;
                bd = d;
                best = c;
            }
            if (best == null) break;
            best.Grab(HandfulSlot(h, main, best, h.Handful.Count));
            h.Handful.Add(best);
        }
        if (h.Handful.Count == 0) return;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < h.Handful.Count; i++) sb.Append(", ").Append(h.Handful[i].name);
        Debug.Log($"[GOLIATH palm] {Side(h)} t={now:F2}: MULTI-GRAB {h.Handful.Count + 1} in one pinch: {main.name}{sb} " +
                  $"(within {handfulReachM * 100f:F0} cm of the pinch), packed at the grip: one beside, one on top");
    }

    /// <summary>Where handful member i rides: slot 0 beside the main one (away from the eye's line), slot 1 on top.</summary>
    Vector3 HandfulSlot(HandState h, Ghost main, Ghost c, int i)
    {
        Vector3 eye = factory.HeadWorld;
        Vector3 v = h.Mid - eye;
        v.y = 0f;
        Vector3 right = v.sqrMagnitude > 1e-6f ? Vector3.Cross(Vector3.up, v.normalized) : Vector3.right;
        float side = 0.85f * (main.VisualHalfWidth + c.VisualHalfWidth);
        float up = 0.45f * (main.HeightM + c.HeightM);
        return i == 0 ? h.Mid + right * side - Vector3.up * 0.15f * main.HeightM
             : i == 1 ? h.Mid + Vector3.up * up
             : h.Mid - right * side;
    }

    /// <summary>Every held frame: the handful packed at the grip, squeezed with the main one.</summary>
    void HoldHandful(HandState h, float pressure)
    {
        for (int i = h.Handful.Count - 1; i >= 0; i--)
        {
            Ghost c = h.Handful[i];
            if (c == null || !c.Alive || !c.Held) h.Handful.RemoveAt(i);
        }
        for (int i = 0; i < h.Handful.Count; i++)
        {
            Ghost c = h.Handful[i];
            c.HoldAt(HandfulSlot(h, h.Held, c, i));
            c.Squeeze(pressure, h.Axis);
        }
    }

    void CollectHandful(HandState h, List<Ghost> into)
    {
        for (int i = 0; i < h.Handful.Count; i++)
            if (h.Handful[i] != null && h.Handful[i].Alive && !into.Contains(h.Handful[i])) into.Add(h.Handful[i]);
        h.Handful.Clear();
    }

    /// <summary>The handful leaves with the main one: a throw scatters them in an arc (each turned off the
    /// throw's heading, a little faster or slower, 1 damage on landing like any throw); a drop tumbles, unhurt.</summary>
    void LetHandful(HandState h, Vector3 velocity, bool isThrow)
    {
        int n = 0;
        for (int i = 0; i < h.Handful.Count; i++)
        {
            Ghost c = h.Handful[i];
            if (c == null || !c.Alive || !c.Held) continue;
            Vector3 v = Vector3.zero;
            if (isThrow)
            {
                float k = h.Handful.Count > 1 ? (i / (float)(h.Handful.Count - 1)) * 2f - 1f : (i % 2 == 0 ? 1f : -1f);
                v = Quaternion.AngleAxis(k * handfulScatterDeg, Vector3.up) * velocity * UnityEngine.Random.Range(0.85f, 1.1f) + Vector3.up * 0.4f;
            }
            c.Drop(v, isThrow);
            n++;
        }
        h.Handful.Clear();
        if (n > 0)
            Debug.Log($"[GOLIATH palm] {Side(h)} t={Time.unscaledTime:F2}: the handful {(isThrow ? $"SCATTERS in an arc at {velocity.magnitude:F2} m/s (+-{handfulScatterDeg:F0} deg)" : "tumbles out")}: {n + 1} ghosts");
    }

    /// <summary>Brief 39, HandTouch: the ghosts this hand holds (main + handful), to spare from its own dents.</summary>
    public bool HeldBy(OVRHand hand, Ghost g)
    {
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Hand == hand) return hands[i].Held == g || hands[i].Handful.Contains(g);
        return false;
    }

    static readonly int[] HoldMinIds = { Shader.PropertyToID("_GoliathHoldMin0"), Shader.PropertyToID("_GoliathHoldMin1") };
    static readonly int[] HoldMaxIds = { Shader.PropertyToID("_GoliathHoldMax0"), Shader.PropertyToID("_GoliathHoldMax1") };
    int yieldLogged;

    /// <summary>Brief 39: the glove yields to what each hand holds. After every ghost moved this frame, each
    /// holding hand's box (the held body and its handful, the renderers' own bounds) goes to the glove shader.</summary>
    void LateUpdate()
    {
        int slot = 0;
        for (int i = 0; i < hands.Count && slot < 2; i++)
            if (HoldBox(hands[i], slot)) slot++;
        if (slot < 2 && soakHand != null && HoldBox(soakHand, slot)) slot++;
        for (int k = slot; k < 2; k++) Shader.SetGlobalVector(HoldMinIds[k], Vector4.zero);
    }

    bool HoldBox(HandState h, int slot)
    {
        Ghost g = h.Held;
        if (g == null || !g.Alive || g.BodyRenderer == null) return false;
        // Brief 79 (the founder, 3 Dec: "when the ghost in hands, the hand are disappearing"): the yield box was
        // the held ghost's WHOLE renderer bounds (+ the handful) — a ghost half a hand's size put the entire glove
        // within the no-glove zone and the hand vanished at the hold. The glove only needs to yield where the
        // fingers actually close on the body. Brief 80 tightens it further: the ghost dangles BELOW the pinch, so
        // only a 7 cm box at the pinch midpoint yields — the hand is drawn whole at every hold.
        Vector3 c = h.Mid;
        if (c.sqrMagnitude < 1e-8f) c = g.Centre;
        const float e = 0.035f; // ±3.5 cm: where the pinch closes on the seized point, not the ghost's bulk
        Vector3 lo = c - Vector3.one * e, hi = c + Vector3.one * e;
        Shader.SetGlobalVector(HoldMinIds[slot], new Vector4(lo.x, lo.y, lo.z, 1f));
        Shader.SetGlobalVector(HoldMaxIds[slot], new Vector4(hi.x, hi.y, hi.z, 0f));
        if (yieldLogged < 6 && Time.frameCount % 45 == 0)
        {
            yieldLogged++;
            Debug.Log($"[GOLIATH glove] {Side(h)} t={Time.unscaledTime:F2}: the glove yields round the grip on {g.name}{(h.Handful.Count > 0 ? " + " + h.Handful.Count : "")}: " +
                      $"a 7 cm box at the pinch with a tight lip (brief 80: the hand stays drawn whole, the ghost dangles below it)");
        }
        return true;
    }

    /// <summary>Brief 39, the soak: a synthetic pinch at the nearest of a cluster takes the handful, carries it
    /// 1.5 s at 35 cm, then throws it at 2.2 m/s: it must scatter.</summary>
    public IEnumerator SoakHandful(Vector3 at)
    {
        Ghost g = SoakPick(out _);
        if (g == null) { Debug.Log("[GOLIATH palm] SOAK handful: no free ghost"); yield break; }
        var h = new HandState { Mid = at, Gap = 0.015f, CurlNow = 0.16f };
        SoakTake(h, g, at);
        TakeHandful(h, g, Time.unscaledTime);
        int n = h.Handful.Count + 1;
        float t0 = Time.unscaledTime;
        while (Time.unscaledTime - t0 < 1.5f && h.Held != null)
        {
            h.Mid = at;
            h.Gap = 0.015f;
            h.CurlNow = 0.16f;
            SoakStep(h);
            yield return null;
        }
        Transform head = recognizer != null ? recognizer.Head : null;
        Vector3 v = (head != null ? Flat(head.forward) : Vector3.forward) * 2.2f + Vector3.up * 1.2f;
        Debug.Log($"[GOLIATH palm] SOAK handful: {n} held 1.5 s, now thrown at {v.magnitude:F1} m/s");
        Let(h, v);
        soakHand = null;
        Debug.Log($"[GOLIATH palm] SOAK handful {(n >= 2 ? "PASSED" : "FAILED")}: {n} ghosts in one pinch, thrown as one, scattered");
    }

    void SoakStep(HandState h)
    {
        float now = Time.unscaledTime;
        h.CurlHist.Add(new CurlSample { Curl = h.CurlNow, T = now });
        while (h.CurlHist.Count > 2 && now - h.CurlHist[0].T > squishRateS) h.CurlHist.RemoveAt(0);
        Hold(h, now, 0.9f);
    }

    /// <summary>Brief 31: how far the curl closed over the last squishRateS (the highest curl in the window
    /// less the current one), metres. Positive = closing.</summary>
    static float CurlClosing(HandState h)
    {
        float hi = h.CurlNow;
        for (int i = 0; i < h.CurlHist.Count; i++) hi = Mathf.Max(hi, h.CurlHist[i].Curl);
        return hi - h.CurlNow;
    }

    /// <summary>Squish or tear: every hand lets go, the ghost dies whatever its hp, scored and juiced. Brief 29:
    /// the squish is the POP: a spatial pop, the burst and the big room shake, this frame.</summary>
    void KillHeld(Ghost g, bool pop = false)
    {
        if (GhostArgue.Protects(g)) return;
        killBuf.Clear();
        killBuf.Add(g);
        for (int i = 0; i < hands.Count; i++)
        {
            if (hands[i].Held != g) continue;
            CollectHandful(hands[i], killBuf);
            Detach(hands[i]);
        }
        if (soakHand != null && soakHand.Held == g)
        {
            CollectHandful(soakHand, killBuf);
            Detach(soakHand);
        }
        if (killBuf.Count > 1)
            Debug.Log($"[GOLIATH palm] t={Time.unscaledTime:F2}: the whole handful dies with {g.name}: {killBuf.Count} ghosts, one burst");
        if (factory.Voices != null)
        {
            factory.Voices.Silence(g);
            for (int i = 1; i < killBuf.Count; i++) factory.Voices.Silence(killBuf[i]);
            factory.Voices.Play(pop ? Sfx.Pop : Sfx.Tear, g.Centre, 1f, Mathf.Clamp(0.11f / Mathf.Max(g.HeightM, 0.03f), 0.7f, 1.5f));
        }
        if (game != null) game.InstantKills(killBuf, pop);
        else for (int i = 0; i < killBuf.Count; i++) killBuf[i].Kill();
    }

    /// <summary>
    /// Brief 36: the live ghost whose visual bounds are nearest the pinch point p, among those within their own
    /// assist reach (AssistM): a free one, or the one the other hand holds (the second hand of a pull-apart).
    /// Never one in flight. runnerUp: the second nearest candidate's distance (brief 31: logged with every grab).
    /// </summary>
    Ghost Nearest(HandState h, Vector3 p, out float dist, out float runnerUp, out Ghost smugNear)
    {
        Ghost best = null;
        smugNear = null;
        float smugD = float.PositiveInfinity;
        dist = float.PositiveInfinity;
        runnerUp = float.PositiveInfinity;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Flying || g.Trapped || g.Entombed || g == h.Held) continue;
            if (g.Held && !HeldByOther(h, g)) continue;
            float reach = 0.35f + g.HeightM;
            if ((g.transform.position - p).sqrMagnitude > reach * reach) continue;
            float d = g.DistanceTo(p);
            if (d > AssistM(g)) continue;
            if (g.Smug && !g.Flickering && d > grabReachM)
            {
                // brief 29: intangible: never taken, only whiffed through
                if (d <= GrabRadiusM + 0.01f && d < smugD)
                {
                    smugD = d;
                    smugNear = g;
                }
                continue;
            }
            if (d >= dist)
            {
                if (d < runnerUp) runnerUp = d;
                continue;
            }
            runnerUp = dist;
            dist = d;
            best = g;
        }
        return best;
    }

    bool HeldByOther(HandState h, Ghost g)
    {
        for (int i = 0; i < hands.Count; i++)
            if (hands[i] != h && hands[i].Held == g) return true;
        return false;
    }

    /// <summary>The nearest free live ghost at any distance (the log reports the misses too).</summary>
    Ghost NearestAny(Vector3 p, out float dist)
    {
        Ghost best = null;
        dist = float.PositiveInfinity;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Flying || g.Trapped || g.Entombed) continue;
            float d = g.DistanceTo(p);
            if (d >= dist) continue;
            dist = d;
            best = g;
        }
        return best;
    }

    void Grace(HandState h, float now)
    {
        if (recognizer != null) recognizer.Pause(h.Hand, now + flickGraceS);
    }

    void LogPinch(HandState h, string edge, float gap, float strength, Vector3 mid, float now, bool byStrength, bool byGap)
    {
        Ghost g = NearestAny(mid, out float d);
        string near = g != null ? $"{g.name} at {d * 100f:F1} cm (grab radius {GrabRadiusM * 100f:F1} cm)" : "no free ghost";
        if (edge == "start")
        {
            // brief 40: what the lenient rule would take from this pinch, and how far off its ray
            Ghost rg = RayPick(PalmOf(h, mid), mid, Travel(h, out float spd), spd, factory.HeadWorld, out RayHit rh);
            near += rg != null ? $"; ray candidate {rg.name} {rh.Off * 100f:F1} cm off the {rh.Ray} ray (cone {rh.Cone * 100f:F0} cm, " +
                                 $"{rh.Beyond * 100f:F1} cm beyond the fingers, reach {rh.Speed:F2} m/s along {rh.Travel.ToString("F2")})"
                               : $"; no ray candidate within {coneM * 100f:F0}-{coneSlowM * 100f:F0} cm of the reach's rays";
        }
        Debug.Log($"[GOLIATH grab] {Side(h)} t={now:F2}: pinch {edge}, strength {strength:F2} (grab {grabStrength:F2}, " +
                  $"release {releaseStrength:F2}, closed {byStrength}), gap {gap * 100f:F1} cm (proximity {proximityPinchM * 100f:F1}, " +
                  $"closed {byGap}), curl {h.CurlNow * 100f:F1} cm, nearest {near}, " +
                  $"holding {(h.Held != null ? h.Held.name : "nothing")}, live {factory.Live.Count}");
    }

    /// <summary>The fingertips once a second for the first logTipsForS of each tracking stretch.</summary>
    void LogTips(HandState h, Vector3 thumb, Vector3 index, float gap, float now)
    {
        if (h.TrackedSince < 0f)
        {
            h.TrackedSince = now;
            h.NextTipLog = now;
        }
        if (now - h.TrackedSince > logTipsForS || now < h.NextTipLog) return;
        h.NextTipLog = now + 1f;
        Debug.Log($"[GOLIATH grab] {Side(h)} t={now:F2}: thumb tip {thumb.ToString("F3")}, index tip {index.ToString("F3")}, " +
                  $"gap {gap * 100f:F1} cm, curl {h.CurlNow * 100f:F1} cm");
    }

    Vector3 Velocity(HandState h)
    {
        List<Sample> s = h.Samples;
        if (s.Count < 2) return Vector3.zero;
        float dt = s[s.Count - 1].T - s[0].T;
        return dt > 1e-4f ? (s[s.Count - 1].Pos - s[0].Pos) / dt : Vector3.zero;
    }

    /// <summary>Brief 27: this hand is holding a ghost or a ward, or pinching (the spell never draws then).</summary>
    public bool Busy(OVRHand hand)
    {
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Hand == hand) return hands[i].Held != null || hands[i].Prop != null || hands[i].Pinching;
        return false;
    }

    /// <summary>Brief 48, the bubble regression: this hand really carries something (a ghost, a ward, an arrow). Unlike
    /// Busy, a sticky or misread pinch flag alone does not count (it was eating the trap circle's drawing stroke).</summary>
    public bool Carrying(OVRHand hand)
    {
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Hand == hand) return hands[i].Held != null || hands[i].Prop != null || hands[i].ArrowHeld != null;
        return false;
    }

    /// <summary>Forget the ghost without dropping it (it died, or another hand keeps it).</summary>
    void Detach(HandState h)
    {
        // Brief 39: the main one died or left: the rest of the handful tumbles, unhurt
        for (int i = 0; i < h.Handful.Count; i++)
            if (h.Handful[i] != null && h.Handful[i].Alive && h.Handful[i].Held) h.Handful[i].Drop(Vector3.zero, false);
        h.Handful.Clear();
        h.Held = null;
        h.Peeling = false;
        h.SquishSince = -1f;
        if (h.Bubble != null) h.Bubble.gameObject.SetActive(false);
    }

    /// <summary>Open the pinch. If the other hand still holds it, it stays held there; else a throw over
    /// throwSpeedMps (1 damage on landing) or a drop (harmless).</summary>
    /// <summary>Brief 51, "anything dragged in goes": the hand holding g lets it go, a plain release (the black hole then
    /// takes it under its own capture rule). True when a hand held it.</summary>
    public bool LetGoOf(Ghost g, string why)
    {
        if (g == null) return false;
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Held == g)
            {
                Debug.Log($"[GOLIATH grab] t={Time.unscaledTime:F2}: {g.name} is let go: {why}");
                Let(hands[i], Vector3.zero);
                return true;
            }
        if (soakHand != null && soakHand.Held == g)
        {
            Debug.Log($"[GOLIATH grab] t={Time.unscaledTime:F2}: {g.name} is let go (the soak's hand): {why}");
            Let(soakHand, Vector3.zero);
            return true;
        }
        return false;
    }

    void Let(HandState h, Vector3 velocity)
    {
        Ghost g = h.Held;
        if (h.Peeling)
        {
            if (g != null && g.Alive) g.PeelRelease();
            h.Peeling = false;
            h.Held = null;
            return;
        }
        bool talking = h.Bubble != null && h.Bubble.gameObject.activeSelf;
        bool isThrow0 = velocity.magnitude > throwSpeedMps;
        LetHandful(h, velocity, isThrow0); // brief 39: handful in, handful out
        Detach(h);
        if (g == null || !g.Alive) return;
        for (int i = 0; i < hands.Count; i++)
        {
            HandState o = hands[i];
            if (o == h || o.Held != g) continue;
            o.PullSep0 = 0f;
            if (talking) ShowBubble(o, h.Lines != null && h.Lines.Count > 0 ? h.Lines[h.Line % h.Lines.Count] : "");
            o.Lines = h.Lines;
            o.Line = h.Line;
            o.NextLineAt = h.NextLineAt;
            return; // the other hand has it now
        }
        bool isThrow = velocity.magnitude > throwSpeedMps;
        if (logPinches) Debug.Log($"[GOLIATH grab] {Side(h)} t={Time.unscaledTime:F2}: {(isThrow ? "THROW" : "drop")} {g.name} " +
                                  $"at {velocity.magnitude:F2} m/s (throw over {throwSpeedMps:F2}){(isThrow ? ", 1 damage on landing" : ", unhurt")}");
        g.Drop(velocity, isThrow);
        factory.GuardOpaque(g, "release");
        factory.DumpPaint(g, isThrow ? "release (throw)" : "release (drop)");
    }

    // ---------------------------------------------------------------- brief 40: the lenient grasp

    /// <summary>The palm: 40% of the way from the wrist to the pinch point (the pinch point itself without a wrist).</summary>
    static Vector3 PalmOf(HandState h, Vector3 mid) => h.Wrist != null ? Vector3.Lerp(h.Wrist.position, mid, 0.4f) : mid;

    /// <summary>The reach vector: the pinch point's travel over reachWindowS, and its speed.</summary>
    static Vector3 Travel(HandState h, out float speed)
    {
        speed = 0f;
        if (h.Reach.Count < 2) return Vector3.zero;
        Sample a = h.Reach[0], b = h.Reach[h.Reach.Count - 1];
        float dt = b.T - a.T;
        Vector3 v = b.Pos - a.Pos;
        speed = dt > 1e-4f ? v.magnitude / dt : 0f;
        return v;
    }

    static float RayOff(Vector3 o, Vector3 dir, Vector3 c, float r, Vector3 mid, out float beyond)
    {
        float t = Vector3.Dot(c - o, dir);
        beyond = t - Vector3.Dot(mid - o, dir);
        return Mathf.Max(0f, (c - (o + dir * t)).magnitude - r);
    }

    /// <summary>
    /// Brief 40, reach intent: the free ghost nearest any of the reach's rays - the palm through the pinch point,
    /// the pinch point along its travel (when it moved over 3 cm in reachWindowS), the eye through the pinch point
    /// (what the player sees under their fingers) - whose visual bounds lie within the cone of the ray (coneM,
    /// coneSlowM for a slow careful reach), ahead of the fingers or at most 12 cm short of them, and within
    /// lenientMaxM of the pinch. Never a smug (intangible), held, flying, trapped or buried one.
    /// </summary>
    Ghost RayPick(Vector3 palm, Vector3 mid, Vector3 travel, float speed, Vector3 eye, out RayHit hit)
    {
        hit = default;
        float cone = speed < slowReachMps ? coneSlowM : coneM;
        hit.Cone = cone;
        hit.Speed = speed;
        hit.Travel = travel;
        Vector3 pd = mid - palm, ed = mid - eye;
        bool hasPalm = pd.sqrMagnitude > 1e-6f, hasReach = travel.sqrMagnitude > 0.03f * 0.03f, hasEye = ed.sqrMagnitude > 1e-6f;
        if (hasPalm) pd.Normalize();
        if (hasEye) ed.Normalize();
        Vector3 td = hasReach ? travel.normalized : Vector3.zero;
        float best = float.PositiveInfinity;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Flying || g.Trapped || g.Entombed || (g.Smug && !g.Flickering)) continue;
            Vector3 c = g.Centre;
            if ((c - mid).sqrMagnitude > lenientMaxM * lenientMaxM) continue;
            float r = 0.5f * g.HeightM < g.VisualHalfWidth ? 0.5f * g.HeightM : g.VisualHalfWidth;
            float po = -1f, ro = -1f, eo = -1f, pb = 0f, rb = 0f, eb = 0f;
            if (hasPalm) po = RayOff(palm, pd, c, r, mid, out pb);
            if (hasReach) ro = RayOff(mid, td, c, r, mid, out rb);
            if (hasEye) eo = RayOff(eye, ed, c, r, mid, out eb);
            // Brief 43, the root cause of "a ghost in front of my face, i cant grasp it": near the eye the metre cones are
            // the wrong shape. A face-height ghost 10-30 cm away is reached by fingers that land short of it (between
            // the eye and it: the eye ray rejected anything over 12 cm short of the fingers, so a ghost on the glass at
            // 10 cm with the pinch at 25 cm was never a candidate), past it (near-field depth is misjudged), or beside
            // it at the same depth (the palm ray then runs parallel to it). The sight rule takes what the fingers
            // cover as seen from the eye, at any depth.
            float ec = (c - eye).magnitude;
            if (hasEye && ec > 0.04f && ec < sightZoneM && (mid - eye).magnitude < sightZoneM + 0.25f)
            {
                float sa = Vector3.Angle(c - eye, ed) - Mathf.Atan2(r, ec) * Mathf.Rad2Deg;
                if (sa <= sightConeDeg)
                {
                    float so = ec * Mathf.Tan(Mathf.Max(sa, 0f) * Mathf.Deg2Rad);
                    if (so < best)
                    {
                        best = so;
                        hit.G = g;
                        hit.Ray = "sight";
                        hit.Off = so;
                        hit.Beyond = Vector3.Dot(c - mid, ed);
                        hit.PalmOff = po;
                        hit.ReachOff = ro;
                        hit.EyeOff = eo;
                        hit.SightDeg = sa;
                    }
                }
            }
            for (int k = 0; k < 3; k++)
            {
                float off = k == 0 ? po : k == 1 ? ro : eo;
                float bey = k == 0 ? pb : k == 1 ? rb : eb;
                if (off < 0f || off > cone || bey < -0.12f) continue;
                float score = off + 0.2f * Mathf.Abs(bey); // nearest the ray first, then nearest the fingers along it
                if (score >= best) continue;
                best = score;
                hit.G = g;
                hit.Ray = k == 0 ? "palm" : k == 1 ? "reach" : "eye";
                hit.Off = off;
                hit.Beyond = bey;
                hit.PalmOff = po;
                hit.ReachOff = ro;
                hit.EyeOff = eo;
            }
        }
        return hit.G;
    }

    /// <summary>
    /// Brief 48, the magnet grasp (the founder: "as long as user has grasp with all their reach the ghosts should be
    /// graspable (like magnetized)"). After the plain radius, the assist and the brief-40 rays found nothing: any
    /// graspable ghost within FULL ARM REACH (its centre within the head's arm-reach envelope + magnetExtraM
    /// horizontally, or within fairMissM of the pinch) that the pinch points toward (the eye-through-fingers, palm or
    /// reach direction within magnetConeDeg of it, its own angular size allowed) is captured; within magnetNearM of the
    /// pinch, any direction counts. Lowest angle + distance wins. Never a smug (intangible), held, flying, trapped or
    /// buried one.
    /// </summary>
    Ghost MagnetPick(Vector3 palm, Vector3 mid, Vector3 travel, Vector3 eye, out RayHit hit)
    {
        hit = default;
        Vector3 pd = mid - palm, ed = mid - eye;
        bool hasPalm = pd.sqrMagnitude > 1e-6f, hasReach = travel.sqrMagnitude > 0.03f * 0.03f, hasEye = ed.sqrMagnitude > 1e-6f;
        float envelope = factory.ArmReachM + magnetExtraM;
        float best = float.PositiveInfinity;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Flying || g.Trapped || g.Entombed || (g.Smug && !g.Flickering)) continue;
            Vector3 c = g.Centre;
            Vector3 fh = c - eye;
            fh.y = 0f;
            float dPinch = g.DistanceTo(mid);
            bool inEnvelope = fh.magnitude <= envelope + g.VisualHalfWidth && c.y <= eye.y + 0.6f;
            if (!inEnvelope && dPinch > fairMissM) continue;
            float r = Mathf.Max(Mathf.Min(0.5f * g.HeightM, g.VisualHalfWidth), 0.01f);
            float ang = 180f;
            string ray = "near";
            if (hasEye)
            {
                float ec = Mathf.Max((c - eye).magnitude, 0.02f);
                float a = Vector3.Angle(c - eye, ed) - Mathf.Atan2(r, ec) * Mathf.Rad2Deg;
                if (a < ang) { ang = a; ray = "eye"; }
            }
            Vector3 toC = c - mid;
            float mc = Mathf.Max(toC.magnitude, 0.02f);
            float own = Mathf.Atan2(r, mc) * Mathf.Rad2Deg;
            if (hasPalm)
            {
                float a = Vector3.Angle(toC, pd) - own;
                if (a < ang) { ang = a; ray = "palm"; }
            }
            if (hasReach)
            {
                float a = Vector3.Angle(toC, travel) - own;
                if (a < ang) { ang = a; ray = "reach"; }
            }
            ang = Mathf.Max(ang, 0f);
            bool toward = ang <= magnetConeDeg || dPinch <= magnetNearM;
            if (!toward) continue;
            float score = ang + 40f * dPinch;
            if (score >= best) continue;
            best = score;
            hit.G = g;
            hit.Ray = "magnet";
            hit.Off = dPinch;
            hit.Beyond = Vector3.Dot(toC, hasEye ? ed.normalized : Vector3.forward);
            hit.Cone = magnetConeDeg;
            hit.SightDeg = ang;
            hit.Travel = travel;
            magnetWhy = $"{ray} {ang:F0} deg, {(inEnvelope ? "in the arm envelope" : "near the pinch")}";
        }
        if (hit.G != null)
            Debug.Log($"[GOLIATH magnet] t={Time.unscaledTime:F2}: pinch at {mid.ToString("F3")} MAGNETS {hit.G.name} ({hit.G.Where}) " +
                      $"{hit.Off * 100f:F1} cm away ({magnetWhy}; envelope {envelope:F2} m from the head, cone {magnetConeDeg:F0} deg)");
        return hit.G;
    }

    string magnetWhy = "";

    /// <summary>A fresh pinch took nothing while a free ghost was within fairMissM: every number needed to tune the cone.</summary>
    void LogMiss(HandState h, Vector3 mid, float now)
    {
        Ghost g = NearestAny(mid, out float d);
        if (g == null || d > fairMissM) return;
        bool fair = !(g.Smug && !g.Flickering); // brief 48: a smug ghost is intangible by design, not a missed fair pinch
        if (fair) Misses++;
        Vector3 palm = PalmOf(h, mid);
        Vector3 travel = Travel(h, out float spd);
        Vector3 eye = factory.HeadWorld;
        Vector3 c = g.Centre;
        float r = Mathf.Min(0.5f * g.HeightM, g.VisualHalfWidth);
        float po = (mid - palm).sqrMagnitude > 1e-6f ? RayOff(palm, (mid - palm).normalized, c, r, mid, out float pb) : -1f;
        float ro = travel.sqrMagnitude > 9e-4f ? RayOff(mid, travel.normalized, c, r, mid, out float rb) : -1f;
        float eo = RayOff(eye, (mid - eye).normalized, c, r, mid, out float eb);
        float ecm = Mathf.Max((c - eye).magnitude, 1e-3f);
        float sightA = Vector3.Angle(c - eye, mid - eye) - Mathf.Atan2(r, ecm) * Mathf.Rad2Deg;
        string why = g.Smug && !g.Flickering ? "smug (intangible by design)" : g.Latched ? "climbing the player" : g.OnGlass ? "on the glass" : "outside every ray's cone";
        Debug.Log($"[GOLIATH miss] {Side(h)} t={now:F2}: pinch at {mid.ToString("F3")} took nothing; nearest {g.name} centre {c.ToString("F3")} " +
                  $"{d * 100f:F1} cm from its visual bounds (half-width {r * 100f:F1} cm), {g.Where}; palm {palm.ToString("F3")}, eye {eye.ToString("F3")}, " +
                  $"reach {travel.ToString("F3")} at {spd:F2} m/s; off the palm ray {po * 100f:F1} cm, reach ray {ro * 100f:F1} cm, eye ray {eo * 100f:F1} cm (beyond the fingers {eb * 100f:F1} cm), " +
                  $"sight {sightA:F1} deg at {ecm * 100f:F0} cm from the eye (rule: under {sightConeDeg:F0} deg within {sightZoneM * 100f:F0} cm) " +
                  $"(cone {(spd < slowReachMps ? coneSlowM : coneM) * 100f:F0} cm); why: {why}; {Misses} misses this session");
    }

    /// <summary>Brief 40, the peel: the pinch drags; the ghost stretches off the lens toward it, tacky; past peelM
    /// it comes free with a squelch and is a held ghost like any other.</summary>
    void Peel(HandState h, Ghost g, float now)
    {
        if (g == null || !g.Alive || !g.OnGlass)
        {
            Detach(h);
            return;
        }
        float k = Vector3.Distance(h.Mid, h.PeelFrom) / Mathf.Max(peelM, 1e-3f);
        g.PeelPull(h.Mid, k);
        if (logPinches && now >= h.NextHoldLog)
        {
            h.NextHoldLog = now + logHoldEveryS;
            Debug.Log($"[GOLIATH glass] {Side(h)} t={now:F2}: peeling {g.name}: {k * 100f:F0}% ({Vector3.Distance(h.Mid, h.PeelFrom) * 100f:F1} of {peelM * 100f:F0} cm)");
        }
        if (k < 1f) return;
        h.Peeling = false;
        h.GapAtGrab = h.Gap;
        h.GapBase = -1f;
        h.GapHist.Clear();
        h.ContactFrames = 0;
        h.PeakP = 0f;
        h.HeldSince = now;
        h.CurlAtGrab = h.CurlNow;
        h.GapSum = 0f;
        h.GapN = 0;
        h.GapMin = h.Gap;
        h.GapMax = h.Gap;
        h.SquishSince = -1f;
        h.NextHoldLog = now + logHoldEveryS;
        Debug.Log($"[GOLIATH glass] {Side(h)} t={now:F2}: {g.name} comes OFF the glass after {now - h.HeldSince:F1} s of peel: held");
        Hold0(h, g, now, 0.08f);
    }

    // ---------------------------------------------------------------- brief 48: the magnet soak (adb extra goliath_b48)

    /// <summary>
    /// Brief 48, the magnet grasp: 20 reaches at a ghost pinned anywhere in the arm's reach (30-80 cm out horizontally,
    /// 50 deg either side of the gaze, from knee height to the eye), the pinch landing 10-45 cm SHORT of it with up to
    /// 25 deg of aim error, the wrist behind the fingers: the real chain (plain radius and assist, the brief-40 rays and
    /// the sight rule, then the magnet) must capture the target and fly it into the grip. Every fourth capture is then
    /// turned over by the wrist (180 deg roll in 0.6 s): it must end upside down. Logged "[GOLIATH b48] SOAK magnet".
    /// </summary>
    public IEnumerator Soak48Magnet()
    {
        var rnd = new System.Random(48);
        int captured = 0, byMagnet = 0, turned = 0, turnTries = 0;
        float worstLand = 0f;
        var h = new HandState();
        var wristGo = new GameObject("Soak48 wrist");
        h.Wrist = wristGo.transform;
        Transform head = recognizer != null ? recognizer.Head : null;
        for (int i = 0; i < 20; i++)
        {
            Ghost g = null;
            for (int tries = 0; tries < 60 && g == null; tries++)
            {
                g = SoakPick(out _);
                if (g == null) yield return new WaitForSeconds(0.25f);
            }
            if (g == null) { Debug.Log($"[GOLIATH b48] SOAK magnet {i + 1}/20: no free ghost"); continue; }
            Vector3 eye = factory.HeadWorld;
            Vector3 fwd = head != null ? Flat(head.forward) : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            float horiz = 0.3f + 0.5f * (float)rnd.NextDouble();
            float az = ((float)rnd.NextDouble() * 2f - 1f) * 50f;
            float floor = factory.FloorY;
            float y = Mathf.Lerp(Mathf.Max(floor + 0.45f, eye.y - 1.1f), eye.y - 0.05f, (float)rnd.NextDouble());
            Vector3 centreAt = eye + Quaternion.AngleAxis(az, Vector3.up) * fwd * horiz;
            centreAt.y = y;
            g.SoakPin(centreAt - Vector3.up * (0.5f * g.HeightM));
            yield return null;
            yield return null;
            Vector3 c = g.Centre;
            Vector3 shoulder = eye + Vector3.down * 0.2f + right * (az < 0f ? -0.18f : 0.18f);
            Vector3 dir = (c - shoulder).normalized;
            float err = 25f * (float)rnd.NextDouble() * Mathf.Deg2Rad;
            Vector3 lat = Vector3.Cross(dir, (float)rnd.NextDouble() < 0.5 ? Vector3.up : right).normalized;
            Vector3 aim = (dir * Mathf.Cos(err) + lat * Mathf.Sin(err)).normalized;
            float shortBy = 0.1f + 0.35f * (float)rnd.NextDouble();
            float reach = Mathf.Max(0.15f, (c - shoulder).magnitude - shortBy);
            Vector3 p = shoulder + aim * reach;
            Vector3 palm = p - aim * 0.07f;
            Vector3 travel = aim * 0.6f * reachWindowS;
            h.Mid = p;
            h.Gap = 0.015f;
            h.CurlNow = 0.16f;
            h.Wrist.SetPositionAndRotation(p - aim * 0.12f, Quaternion.LookRotation(aim, Vector3.up));
            Ghost pick = Nearest(h, p, out float gd, out float ru, out Ghost smug);
            RayHit rh = default;
            if (pick == null && smug == null) pick = RayPick(palm, p, travel, 0.6f, eye, out rh);
            if (pick == null && smug == null) pick = MagnetPick(palm, p, travel, eye, out rh);
            float off = g.DistanceTo(p);
            string geo = $"{g.name} {horiz * 100f:F0} cm out, {az:F0} deg, {y - floor:F2} m up; pinch {off * 100f:F1} cm short of its bounds, aim error {err * Mathf.Rad2Deg:F0} deg";
            if (pick == null)
            {
                g.SoakUnpin();
                Debug.Log($"[GOLIATH b48] SOAK magnet {i + 1}/20: {geo} -> MISSED (geometry: pinch {p.ToString("F3")}, palm {palm.ToString("F3")}, eye {eye.ToString("F3")}, centre {c.ToString("F3")})");
                continue;
            }
            gd = pick.DistanceTo(p);
            float t0 = Time.unscaledTime;
            Take(h, pick, gd, ru, gd > GrabRadiusM, 0.9f, true, false, t0, rh);
            soakHand = h;
            float landed = -1f;
            bool turn = i % 4 == 3 && pick == g;
            Quaternion w0 = h.Wrist.rotation;
            float inv = 0f;
            while (Time.unscaledTime - t0 < (turn ? 1.6f : 0.5f) && h.Held == pick && pick.Alive)
            {
                h.Mid = p;
                float tt = Time.unscaledTime - t0;
                if (turn && tt > 0.4f) h.Wrist.rotation = w0 * Quaternion.AngleAxis(180f * Mathf.Clamp01((tt - 0.4f) / 0.6f), Vector3.forward);
                SoakStep(h);
                yield return null;
                if (landed < 0f && !pick.Snapping) landed = Time.unscaledTime - t0;
                inv = pick.Inverted;
            }
            bool ok = pick == g && landed >= 0f;
            if (ok) captured++;
            if (rh.G == pick && rh.Ray == "magnet") byMagnet++;
            if (turn) { turnTries++; if (inv > 0.5f) turned++; }
            worstLand = Mathf.Max(worstLand, landed);
            Debug.Log($"[GOLIATH b48] SOAK magnet {i + 1}/20: {geo} -> {(pick == g ? "CAPTURED" : "took " + pick.name + " instead")} " +
                      $"{(rh.G == pick ? $"by the {rh.Ray}" : gd <= GrabRadiusM ? "in reach" : "by the assist")}, in the grip after " +
                      $"{(landed >= 0f ? (landed * 1000f).ToString("F0") + " ms" : "NEVER")}{(turn ? $"; wrist rolled 180 deg: inverted {inv:F2}" : "")}");
            if (g != pick) g.SoakUnpin();
            if (h.Held != null) Let(h, Vector3.zero);
            soakHand = null;
            yield return new WaitForSeconds(0.5f);
        }
        Destroy(wristGo);
        Debug.Log($"[GOLIATH b48] SOAK magnet {(captured == 20 ? "PASSED" : "FAILED")}: {captured}/20 captured from arm's reach ({byMagnet} by the magnet), " +
                  $"slowest into the grip {worstLand * 1000f:F0} ms; turned over by the wrist {turned}/{turnTries}");
    }

    // ---------------------------------------------------------------- brief 43: the soak (adb extra goliath_b43)

    /// <summary>
    /// Brief 43, the face: 20 reaches at a ghost held still at eye height 15-30 cm from the head, up to 25 degrees
    /// either side of the gaze, the pinch landing as a player's does in the near field: short of it (between the eye
    /// and it), past it, beside it at the same depth, or on it with a few degrees of aim error, fast or slow, the
    /// wrist below and nearer the body. The real capture rule (plain radius and assist, then the rays and the
    /// sight rule) must take the target every time. Logged as "[GOLIATH b43] SOAK face reach".
    /// </summary>
    public IEnumerator Soak43Reaches()
    {
        var rnd = new System.Random(43);
        int captured = 0, bySight = 0;
        float worstSnap = 0f;
        var h = new HandState();
        Transform head = recognizer != null ? recognizer.Head : null;
        string[] kinds = { "short of it", "past it", "beside it", "on it" };
        for (int i = 0; i < 20; i++)
        {
            Ghost g = null;
            for (int tries = 0; tries < 40 && g == null; tries++)
            {
                g = SoakPick(out _);
                if (g == null) yield return new WaitForSeconds(0.25f);
            }
            if (g == null) { Debug.Log($"[GOLIATH b43] SOAK face reach {i + 1}/20: no free ghost"); continue; }
            Vector3 eye = factory.HeadWorld;
            Vector3 fwd = head != null ? Flat(head.forward) : Vector3.forward;
            float dist = 0.15f + 0.15f * (float)rnd.NextDouble();
            float az = ((float)rnd.NextDouble() * 2f - 1f) * 25f;
            float el = ((float)rnd.NextDouble() * 2f - 1f) * 6f;
            Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
            Vector3 dir0 = Quaternion.AngleAxis(az, Vector3.up) * Quaternion.AngleAxis(-el, right) * fwd;
            Vector3 centreAt = eye + dir0 * dist;
            g.SoakPin(centreAt - Vector3.up * (0.5f * g.HeightM));
            yield return null;
            yield return null;
            Vector3 c = g.Centre;
            float ec = (c - eye).magnitude;
            Vector3 dir = (c - eye) / ec;
            float r = Mathf.Min(0.5f * g.HeightM, g.VisualHalfWidth);
            int kind = i % 4;
            Vector3 side = Vector3.Cross(dir, Vector3.up).normalized;
            Vector3 upv = Vector3.Cross(side, dir);
            float roll = (float)(rnd.NextDouble() * Mathf.PI * 2.0);
            Vector3 lat = side * Mathf.Cos(roll) + upv * Mathf.Sin(roll);
            float aimErr = (kind == 3 ? 3f + 5f * (float)rnd.NextDouble() : 6f * (float)rnd.NextDouble()) * Mathf.Deg2Rad;
            Vector3 aim = (dir * Mathf.Cos(aimErr) + lat * Mathf.Sin(aimErr)).normalized;
            Vector3 p;
            if (kind == 0) p = eye + aim * Mathf.Max(0.1f, ec - 0.06f - 0.06f * (float)rnd.NextDouble());
            else if (kind == 1) p = eye + aim * (ec + 0.05f + 0.1f * (float)rnd.NextDouble());
            else if (kind == 2) p = c + side * ((rnd.NextDouble() < 0.5 ? -1f : 1f) * (r + 0.06f + 0.04f * (float)rnd.NextDouble()));
            else p = eye + aim * ec;
            bool slow = i % 2 == 1;
            float spd = slow ? 0.25f : 0.9f;
            Vector3 chest = eye + Vector3.down * 0.35f + fwd * 0.1f;
            Vector3 travel = (p - chest).normalized * spd * reachWindowS;
            Vector3 palm = p + Vector3.down * 0.06f + (chest - p).normalized * 0.05f;
            h.Mid = p;
            h.Gap = 0.015f;
            h.CurlNow = 0.16f;
            Ghost pick = Nearest(h, p, out float gd, out float ru, out Ghost smug);
            RayHit rh = default;
            if (pick == null && smug == null) pick = RayPick(palm, p, travel, spd, eye, out rh);
            float off = g.DistanceTo(p);
            float seenDeg = Vector3.Angle(c - eye, p - eye);
            string geo = $"{g.name} at {ec * 100f:F0} cm from the eye ({az:F0} deg {(az < 0 ? "left" : "right")}), pinch {kinds[kind]}: " +
                         $"{off * 100f:F1} cm off its bounds, {(p - eye).magnitude * 100f:F0} cm from the eye, {seenDeg:F1} deg off it as seen, {(slow ? "slow" : "fast")}";
            if (pick == null)
            {
                g.SoakUnpin();
                Debug.Log($"[GOLIATH b43] SOAK face reach {i + 1}/20: {geo} -> MISSED (nothing in any cone)");
                continue;
            }
            gd = pick.DistanceTo(p);
            float t0 = Time.unscaledTime;
            Take(h, pick, gd, ru, gd > GrabRadiusM, 0.9f, true, false, t0, rh);
            soakHand = h;
            float landed = -1f;
            while (Time.unscaledTime - t0 < 0.4f && h.Held == pick && pick.Alive)
            {
                h.Mid = p;
                SoakStep(h);
                yield return null;
                if (landed < 0f && !pick.Snapping && (pick.Centre - p).magnitude < 0.02f + 0.15f * pick.HeightM) landed = Time.unscaledTime - t0;
            }
            bool ok = pick == g && landed >= 0f;
            if (ok) captured++;
            if (rh.G == pick && rh.Ray == "sight") bySight++;
            worstSnap = Mathf.Max(worstSnap, landed);
            Debug.Log($"[GOLIATH b43] SOAK face reach {i + 1}/20: {geo} -> {(pick == g ? "CAPTURED" : "took " + pick.name + " instead")} " +
                      $"{(rh.G == pick ? $"by the {rh.Ray} {(rh.Ray == "sight" ? $"rule ({rh.SightDeg:F1} deg past its edge, cone {sightConeDeg:F0})" : $"ray ({rh.Off * 100f:F1} cm off it)")}" : gd <= GrabRadiusM ? "in reach" : "by the assist")}, " +
                      $"in the grip after {(landed >= 0f ? (landed * 1000f).ToString("F0") + " ms" : "NEVER")}");
            if (g != pick) g.SoakUnpin();
            if (h.Held != null) Let(h, Vector3.zero);
            soakHand = null;
            yield return new WaitForSeconds(0.4f);
        }
        Debug.Log($"[GOLIATH b43] SOAK face reaches {(captured == 20 ? "PASSED" : "FAILED")}: {captured}/20 face-height ghosts 15-30 cm from the head captured " +
                  $"first try ({bySight} by the sight rule), slowest into the grip {worstSnap * 1000f:F0} ms");
    }

    /// <summary>
    /// Brief 43, "a cat grasped at the neck": a synthetic hand takes a ghost 35 cm ahead of the eye and holds it still
    /// (tracking jitter 0.5 mm) for 4 s, carries it 16 cm sideways in 0.45 s and stops (it swings, then settles), lets
    /// it talk, then squeezes toward the squish (it panics) and relaxes (it goes limp again). Measured per frame: the
    /// root's rotation step and the body's scale against its rest. "SHOT" lines mark the screenshots.
    /// </summary>
    public IEnumerator Soak43Hold()
    {
        Ghost g = SoakPick(out _);
        if (g == null) { Debug.Log("[GOLIATH b43] SOAK hold: no free ghost"); yield break; }
        Transform head = recognizer != null ? recognizer.Head : null;
        Vector3 Ahead(float side) => head != null ? head.position + Flat(head.forward) * 0.35f + Vector3.down * 0.06f + Vector3.Cross(Vector3.up, Flat(head.forward)) * side
                                                  : new Vector3(side, 1.3f, 0.35f);
        var h = new HandState();
        Vector3 at = Ahead(-0.08f);
        SoakTake(h, g, at);
        h.Gap = 0.015f;
        Transform body = g.BodyRenderer != null ? g.BodyRenderer.transform : g.transform;
        Debug.Log($"[GOLIATH b43] SOAK hold: {g.name} ({g.HeightM * 100f:F0} cm) taken 35 cm ahead of the eye");
        float t0 = Time.unscaledTime;
        Quaternion lastRot = g.transform.rotation;
        Vector3 rest = Vector3.zero;
        float stillStep = 0f, scaleDev = 0f, calmPanic = 0f, swingPeak = 0f, settled = -1f, panicPeak = 0f, startle = 0f;
        bool shotLimp = false, shotSway = false, shotTalk = false, shotPanic = false;
        string phase = "";
        while (Time.unscaledTime - t0 < 15f && g.Alive && h.Held == g)
        {
            float t = Time.unscaledTime - t0;
            Vector3 jitter = new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-1f, 1f)) * 0.0005f;
            if (t < 4f) { phase = "still"; h.Mid = at + jitter; h.Gap = 0.015f + jitter.x; }
            else if (t < 4.45f)
            {
                phase = "carry";
                float u = (t - 4f) / 0.45f;
                h.Mid = Vector3.Lerp(Ahead(-0.08f), Ahead(0.08f), u * u * (3f - 2f * u)) + jitter;
            }
            else if (t < 8.5f) { phase = "settle"; h.Mid = Ahead(0.08f) + jitter; }
            else if (t < 11f)
            {
                phase = "talk";
                h.Mid = Ahead(0.08f) + jitter;
                if (g.TalkUntil < Time.unscaledTime + 0.2f) g.TalkUntil = Time.unscaledTime + 1.5f;
                if (t > 9.5f && t < 9.55f) g.Gesture(Ghost.HeldGesture.HeadShake);
            }
            else if (t < 13f)
            {
                phase = "squeeze";
                h.Mid = Ahead(0.08f) + jitter;
                h.Gap = Mathf.Lerp(0.015f, 0.0065f, Mathf.Clamp01((t - 11f) / 0.25f)); // toward the squish, short of the pop's contact
            }
            else { phase = "relax"; h.Mid = Ahead(0.08f) + jitter; h.Gap = 0.015f; }
            SoakStep(h);
            yield return null;
            if (!g.Alive || h.Held != g) break;
            float step = Quaternion.Angle(lastRot, g.transform.rotation);
            lastRot = g.transform.rotation;
            if (t < 0.2f) startle = Mathf.Max(startle, step);
            if (t > 0.6f && t < 1f && rest == Vector3.zero) rest = body.lossyScale;
            if (rest != Vector3.zero && phase != "squeeze" && phase != "relax")
                scaleDev = Mathf.Max(scaleDev, (body.lossyScale - rest).magnitude / rest.magnitude);
            if (phase == "still" && t > 0.6f) stillStep = Mathf.Max(stillStep, step);
            if (phase != "squeeze" && phase != "relax" && t > 0.6f) calmPanic = Mathf.Max(calmPanic, g.PanicK);
            if (phase == "settle")
            {
                swingPeak = Mathf.Max(swingPeak, g.SwingDeg);
                if (settled < 0f && t > 5f && g.SwingDeg < 2f) settled = t - 4.45f;
            }
            if (phase == "squeeze") panicPeak = Mathf.Max(panicPeak, g.PanicK);
            if (!shotLimp && t > 3f) { shotLimp = true; Debug.Log($"[GOLIATH b43] SOAK hold SHOT limp now: {g.name} hanging still, swing {g.SwingDeg:F1} deg, panic {g.PanicK:F2}"); }
            if (!shotSway && phase == "settle" && t > 4.7f) { shotSway = true; Debug.Log($"[GOLIATH b43] SOAK hold SHOT sway now: {g.name} mid-sway {g.SwingDeg:F1} deg after the carry"); }
            if (!shotTalk && phase == "talk" && t > 9.6f) { shotTalk = true; Debug.Log($"[GOLIATH b43] SOAK hold SHOT talk now: {g.name} arguing from the limp hold (head turn, hand lifts, a head shake)"); }
            if (!shotPanic && phase == "squeeze" && t > 12f) { shotPanic = true; Debug.Log($"[GOLIATH b43] SOAK hold SHOT panic now: {g.name} squeezed toward the squish, panic {g.PanicK:F2}, felt {g.Squeezed:F2}"); }
        }
        float endPanic = g.Alive ? g.PanicK : -1f;
        bool pass = g.Alive && stillStep < 1.5f && scaleDev < 0.01f && calmPanic < 0.05f && swingPeak >= 5f && settled >= 0f && settled < 4f && panicPeak > 0.6f;
        Debug.Log($"[GOLIATH b43] SOAK hold {(pass ? "PASSED" : "FAILED")}: {g.name} alive {g.Alive}; startle step {startle:F1} deg/frame (one beat); held still: " +
                  $"largest rotation step {stillStep:F2} deg/frame (no flick under 1.5), scale off its rest by {scaleDev * 100f:F2}% (size true under 1%); " +
                  $"calm panic {calmPanic:F2} (never escalates: under 0.05); the carry's swing {swingPeak:F1} deg, settled under 2 deg {(settled >= 0f ? settled.ToString("F1") + " s" : "NEVER")} after it stopped; " +
                  $"squeezed toward the squish: panic {panicPeak:F2} (earned: over 0.6), relaxed again {endPanic:F2}");
        if (h.Held != null) Let(h, Vector3.zero);
        soakHand = null;
    }

    // ---------------------------------------------------------------- brief 40: the soak (adb extra goliath_b40)

    HandState reachHand;

    /// <summary>Brief 40, off-head: 20 synthetic reaches (8-15 cm off the ghost's visual bounds, in its direction),
    /// the floor-clamp audit, the glass crawl, the pause on proximity, the peel. Logged "[GOLIATH b40] SOAK ...".</summary>
    public IEnumerator Soak40()
    {
        yield return new WaitForSeconds(5f); // the room is read and the head is tracked
        if (game != null) game.Soak(3);
        yield return new WaitForSeconds(10f);
        factory.LogStandoff("soak start");
        yield return SoakReaches();
        yield return SoakClamp();
        yield return SoakGlass();
        factory.LogStandoff("soak end");
        Debug.Log($"[GOLIATH b40] SOAK done: {Misses} misses, {LenientTakes} lenient takes, {Ghost.ClampsTotal} floor clamps since launch");
    }

    IEnumerator SoakReaches()
    {
        var rnd = new System.Random(40);
        int captured = 0, lenient = 0;
        float worstSnap = 0f;
        reachHand = reachHand ?? new HandState();
        HandState h = reachHand;
        Transform head = recognizer != null ? recognizer.Head : null;
        for (int i = 0; i < 20; i++)
        {
            Ghost g = null;
            for (int tries = 0; tries < 40 && g == null; tries++)
            {
                g = SoakPick(out _);
                if (g == null) yield return new WaitForSeconds(0.25f);
            }
            if (g == null) { Debug.Log($"[GOLIATH b40] SOAK reach {i + 1}/20: no free ghost"); continue; }
            Vector3 eye = factory.HeadWorld;
            Vector3 c = g.Centre;
            // the hand comes from the chest toward the ghost; it closes 8-15 cm off the ghost's visual bounds, short of
            // it or beside it (up to 60 degrees off the reach line), the reach fast or slow and careful
            Vector3 start = eye + Vector3.down * 0.35f + (head != null ? Flat(head.forward) : Vector3.forward) * 0.15f;
            Vector3 d = c - start;
            if (d.sqrMagnitude < 1e-4f) d = Vector3.forward;
            d.Normalize();
            Vector3 side = Vector3.Cross(d, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();
            Vector3 up = Vector3.Cross(side, d);
            float ang = (float)(rnd.NextDouble() * 2.0 - 1.0) * 60f * Mathf.Deg2Rad;
            float roll = (float)(rnd.NextDouble() * Mathf.PI * 2.0);
            Vector3 lateral = side * Mathf.Cos(roll) + up * Mathf.Sin(roll);
            Vector3 u = (-d * Mathf.Cos(ang) + lateral * Mathf.Sin(ang)).normalized;
            float want = 0.08f + 0.07f * (float)rnd.NextDouble();
            Vector3 p = c + u * (want + 0.02f);
            for (int it = 0; it < 12; it++) p += u * (want - g.DistanceTo(p)); // settle on exactly `want` off the bounds
            float off = g.DistanceTo(p);
            bool slow = i % 2 == 1;
            float spd = slow ? 0.25f : 0.9f;
            Vector3 travel = d * spd * reachWindowS;
            Vector3 palm = p - d * 0.08f;
            h.Mid = p;
            h.Gap = 0.015f;
            h.CurlNow = 0.16f;
            // the real capture rule: the plain radius and the assist first, then the lenient rays
            Ghost pick = Nearest(h, p, out float gd, out float ru, out Ghost smug);
            RayHit rh = default;
            if (pick == null && smug == null) pick = RayPick(palm, p, travel, spd, eye, out rh);
            if (pick == null)
            {
                Debug.Log($"[GOLIATH b40] SOAK reach {i + 1}/20: {g.name} MISSED: pinch {off * 100f:F1} cm off its bounds, {ang * Mathf.Rad2Deg:F0} deg off the reach line, nothing in any cone");
                continue;
            }
            gd = pick.DistanceTo(p);
            float t0 = Time.unscaledTime;
            Take(h, pick, gd, ru, gd > GrabRadiusM, 0.9f, true, false, t0, rh);
            soakHand = h;
            float landed = -1f;
            while (Time.unscaledTime - t0 < 0.4f && h.Held == pick && pick.Alive)
            {
                h.Mid = p;
                SoakStep(h);
                yield return null;
                if (landed < 0f && !pick.Snapping && (pick.Centre - p).magnitude < 0.02f + 0.15f * pick.HeightM) landed = Time.unscaledTime - t0; // brief 43: it hangs just under the pinch
            }
            bool ok = pick == g && landed >= 0f;
            if (ok) captured++;
            if (rh.G == pick) lenient++;
            worstSnap = Mathf.Max(worstSnap, landed);
            Debug.Log($"[GOLIATH b40] SOAK reach {i + 1}/20 ({(slow ? "slow" : "fast")}): {g.name} pinched {off * 100f:F1} cm off its visual bounds, " +
                      $"{ang * Mathf.Rad2Deg:F0} deg off the reach line -> {(pick == g ? "CAPTURED" : "took " + pick.name + " instead")} " +
                      $"{(rh.G == pick ? $"by the lenient {rh.Ray} ray ({rh.Off * 100f:F1} cm off it, cone {rh.Cone * 100f:F0})" : gd <= GrabRadiusM ? "in reach" : "by the assist")}, " +
                      $"in the grip after {(landed >= 0f ? (landed * 1000f).ToString("F0") + " ms" : "NEVER")}");
            if (h.Held != null) Let(h, Vector3.zero); // a plain drop: unhurt
            soakHand = null;
            yield return new WaitForSeconds(0.5f);
        }
        Debug.Log($"[GOLIATH b40] SOAK reaches {(captured == 20 ? "PASSED" : "FAILED")}: {captured}/20 captured ({lenient} by the lenient rays), " +
                  $"slowest into the grip {worstSnap * 1000f:F0} ms (promise {snapMaxS * 1000f:F0} ms + a frame)");
    }

    /// <summary>The floor audit: 10 s of every floor-bound ghost's feet against the floor plane, frame by frame, with
    /// a throw landing in the middle; repeated clamps are logged by the ghosts themselves.</summary>
    IEnumerator SoakClamp()
    {
        int clamps0 = Ghost.ClampsTotal, frames = 0, samples = 0, under = 0;
        float lowest = float.PositiveInfinity;
        string lowestWho = "";
        float t0 = Time.unscaledTime;
        bool thrown = false;
        Ghost flung = null;
        while (Time.unscaledTime - t0 < 10f)
        {
            if (!thrown && Time.unscaledTime - t0 > 2f)
            {
                thrown = true;
                flung = SoakPick(out Vector3 at);
                if (flung != null)
                {
                    var h = new HandState();
                    SoakTake(h, flung, at + Vector3.up * 0.3f);
                    Let(h, Vector3.zero); // dropped from head height (unhurt): it must land ON the floor, not in it
                    soakHand = null;
                    Debug.Log($"[GOLIATH b40] SOAK clamp: {flung.name} dropped from {at.y + 0.3f - factory.FloorY:F2} m");
                }
            }
            IReadOnlyList<Ghost> live = factory.Live;
            for (int i = 0; i < live.Count; i++)
            {
                Ghost g = live[i];
                if (!g.FloorBound) continue;
                float f = g.FeetAboveFloor;
                samples++;
                if (f < -0.001f) under++;
                if (f < lowest) { lowest = f; lowestWho = g.name + " " + g.Where; }
            }
            frames++;
            yield return null;
        }
        string landed = flung != null && flung.Alive ? $"; the slammed one stands {flung.FeetAboveFloor * 1000f:F1} mm above the floor ({flung.Where})" : "";
        Debug.Log($"[GOLIATH b40] SOAK clamp {(under == 0 ? "PASSED" : "FAILED")}: {samples} feet samples over {frames} frames, {under} under the floor plane " +
                  $"{factory.FloorY:F3}; lowest {lowest * 1000f:F1} mm ({lowestWho}); {Ghost.ClampsTotal - clamps0} clamps fired{landed}");
    }

    /// <summary>A climber tops out onto the glass (SHOT), the headset comes off (it freezes mid-crawl, the horde
    /// with it, nothing spawns), goes back on, and a synthetic pinch peels it off (SHOT mid-peel).</summary>
    IEnumerator SoakGlass()
    {
        Ghost g = null;
        for (int tries = 0; tries < 40 && g == null; tries++)
        {
            g = SoakPick(out _);
            if (g != null && (g.Locomotion != Ghost.Loco.Walk || g.Archer)) g = null;
            if (g == null) yield return new WaitForSeconds(0.25f);
        }
        if (g == null) { Debug.Log("[GOLIATH b40] SOAK glass: no walker to climb"); yield break; }
        g.SoakGlassClimb();
        Debug.Log($"[GOLIATH b40] SOAK glass: {g.name} latched onto the player at bite height with a glass slot: climbing to the top");
        float t0 = Time.unscaledTime;
        while (g != null && g.Alive && !g.OnGlass && Time.unscaledTime - t0 < 20f) yield return null;
        if (g == null || !g.Alive || !g.OnGlass) { Debug.Log("[GOLIATH b40] SOAK glass FAILED: it never reached the glass"); yield break; }
        Debug.Log($"[GOLIATH b40] SOAK glass: {g.name} on the glass after {Time.unscaledTime - t0:F1} s: SHOT glass now");
        yield return new WaitForSecondsRealtime(4f);

        // the pause: proximity off
        IReadOnlyList<Ghost> live = factory.Live;
        var before = new List<Vector3>();
        var who = new List<Ghost>();
        for (int i = 0; i < live.Count; i++) { who.Add(live[i]); before.Add(live[i].transform.localPosition); }
        Vector2 uv0 = g.GlassUV;
        int n0 = live.Count;
        if (game != null) game.SoakProximity("soak: proximity off (headset off)");
        yield return new WaitForSecondsRealtime(0.1f);
        Vector2 uv1 = g.GlassUV;
        for (int i = 0; i < who.Count; i++) before[i] = who[i] != null ? who[i].transform.localPosition : before[i];
        int lives0 = game != null ? game.Attacks : 0;
        yield return new WaitForSecondsRealtime(4f);
        float moved = 0f;
        for (int i = 0; i < who.Count; i++)
            if (who[i] != null && who[i].Alive) moved = Mathf.Max(moved, (who[i].transform.localPosition - before[i]).magnitude);
        float uvMoved = (g.GlassUV - uv1).magnitude;
        bool frozen = moved < 1e-4f && uvMoved < 1e-5f && factory.Live.Count == n0 && GameManager.Paused && AudioListener.pause;
        Debug.Log($"[GOLIATH b40] SOAK pause {(frozen ? "PASSED" : "FAILED")}: 4 s off-head: {who.Count} ghosts moved at most {moved * 1000f:F2} mm, " +
                  $"the glass crawler {uvMoved * 1000f:F3} mm on the lens (crawled {(uv1 - uv0).magnitude * 1000f:F1} mm before), live {n0} -> {factory.Live.Count} (no spawn), " +
                  $"lives {lives0} -> {(game != null ? game.Attacks : 0)}, paused {GameManager.Paused}, audio paused {AudioListener.pause}");
        if (game != null) game.SoakProximity(null);
        yield return new WaitForSecondsRealtime(1.5f);
        Debug.Log($"[GOLIATH b40] SOAK resume: the glass crawler moved {(g.GlassUV - uv1).magnitude * 1000f:F1} mm on the lens in 1.5 s after wear; paused {GameManager.Paused}");

        // the peel
        if (!g.Alive || !g.OnGlass) { Debug.Log("[GOLIATH b40] SOAK peel FAILED: the crawler left the glass first"); yield break; }
        Transform head = recognizer != null ? recognizer.Head : null;
        var hp = new HandState { Mid = g.Centre, Gap = 0.015f, CurlNow = 0.16f };
        Take(hp, g, g.DistanceTo(hp.Mid), float.PositiveInfinity, false, 0.9f, true, false, Time.unscaledTime);
        soakHand = hp;
        Vector3 from = hp.Mid;
        Vector3 pull = head != null ? (head.forward * 0.6f - head.up * 0.8f).normalized : Vector3.down;
        float p0 = Time.unscaledTime;
        bool shot = false;
        while (hp.Peeling && g.Alive && Time.unscaledTime - p0 < 12f)
        {
            float t = Time.unscaledTime - p0;
            // drag 60% of the peel in 0.6 s, hold there 4 s (the mid-peel shot), then finish it
            float dist = t < 0.6f ? peelM * 0.6f * (t / 0.6f) : t < 4.6f ? peelM * 0.6f : peelM * (0.6f + (t - 4.6f) * 1.2f);
            hp.Mid = from + pull * dist;
            if (!shot && t >= 0.9f)
            {
                shot = true;
                Debug.Log($"[GOLIATH b40] SOAK peel: {g.name} stretched 60% off the glass: SHOT mid-peel now");
            }
            SoakStep(hp);
            yield return null;
        }
        bool peeled = g.Alive && g.Held && hp.Held == g && !g.OnGlass;
        for (int i = 0; i < 30 && peeled; i++) { SoakStep(hp); yield return null; }
        Debug.Log($"[GOLIATH b40] SOAK peel {(peeled ? "PASSED" : "FAILED")}: {g.name} {(peeled ? "peeled off the glass into the hand" : "still " + g.Where)}");
        if (hp.Held != null) Let(hp, Vector3.zero);
        soakHand = null;
    }

    void ShowBubble(HandState h, string line)
    {
        if (h.Bubble == null)
        {
            h.Bubble = juice.MakeText("Grumble", null, bubbleColor, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f));
            h.Bubble.fontStyle = FontStyles.Bold | FontStyles.Italic;
            h.Bubble.outlineWidth = 0.25f;
            h.Bubble.outlineColor = new Color32(0, 0, 0, 255);
        }
        h.Bubble.text = line;
        // Captions and spoken dialogue share the same text; visibility never gates the voice pipeline.
        h.Bubble.gameObject.SetActive(GoliathSettings.GhostCaptions);
        Speak(h);
    }

    /// <summary>Keep the bubble over the held ghost, facing the eye; the next "held" line every lineEveryS.</summary>
    void Speak(HandState h)
    {
        if (h.Bubble == null || h.Held == null) return;
        h.Bubble.gameObject.SetActive(GoliathSettings.GhostCaptions);
        float now = Time.unscaledTime;
        float talk = GoliathSettings.Talkative; // brief 48: the gear's HOW TALKATIVE (0 silent .. 2 chatty)
        bool aiOwns = argue != null && argue.Owns(h.Held);
        if (talk <= 0.01f && !aiOwns)
        {
            if (h.Bubble.gameObject.activeSelf) h.Bubble.gameObject.SetActive(false);
            return;
        }
        if (now >= h.NextLineAt && !aiOwns)
        {
            // brief 69: one pass through the fresh lines, then a refill of lines it has not said yet
            if (h.Lines == null || h.Lines.Count == 0 || h.Line >= h.Lines.Count)
            {
                h.Lines = GhostArgue.FreshPool(h.Held.SaidLines, h.Held.GrumbleBody, "held");
                h.Line = 0;
            }
            if (h.Lines.Count > 0)
            {
                string line = h.Lines[h.Line];
                h.Held.SaidLines.Add(line);
                h.Bubble.text = line;
                h.Line++;
                h.NextLineAt = now + lineEveryS / Mathf.Max(talk, 0.1f);
            }
        }
        Transform head = recognizer != null ? recognizer.Head : null;
        Vector3 at = h.Held.Centre + Vector3.up * (h.Held.HeightM * 0.5f + bubbleGapAtRef * factory.SizeK);
        if (head == null)
        {
            h.Bubble.transform.position = at;
            return;
        }
        float depth = Mathf.Max(Vector3.Distance(head.position, at), 0.1f);
        h.Bubble.fontSize = juice.FontSizeFor(bubblePx, depth);
        h.Bubble.transform.SetPositionAndRotation(at, head.rotation);
    }
}
