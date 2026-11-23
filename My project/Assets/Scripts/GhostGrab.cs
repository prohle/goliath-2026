using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The lift, on the real hand (brief 19). Per tracked hand, from the OVRSkeleton thumb and index tips:
/// - pinch point = the thumb and index tips' midpoint;
/// - grab (brief 24): the headset's own index pinch strength over grabStrength (0.8), and a live,
///   free ghost's body axis within grabRadiusM (15 cm) of the pinch point -> that ghost (the nearest) is held;
/// - indicator: a free hand's pinch point in range of a ghost makes it pulse (Ghost.MarkGrabbable);
/// - flick vs grab (brief 24): a hand in range moving under the flick speed, pinching or holding pauses
///   its flicks for flickGraceS (0.5 s): close and slow is a grab, never a kill;
/// - hold: the ghost dangles at the pinch point and struggles (Ghost.Struggle); a TextMeshPro bubble
///   above it, facing the eye, says a "lifted" grumble, then a new "held" one every lineEveryS;
/// - release: strength under releaseStrength (0.4), or tracking lost. The pinch point's speed over the
///   last velocityWindowS decides: over throwSpeedMps (0.5 m/s) it is thrown with that velocity, else
///   dropped. It takes 1 damage when it lands if thrown or held at least minHoldForDamageS (a grab and
///   an instant let-go sets it down unhurt); a thrown one also damages each ghost it passes
///   (GhostFactory.ThrowSweep).
/// Hands are discovered like FlickRecognizer's: any OVRSkeleton with an OVRHand on the same object.
/// Every pinch start and end is logged with its strength ("[GOLIATH grab]" in logcat), and the fingertip
/// positions once a second for the first 5 s of tracking.
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(KillJuice))]
public class GhostGrab : MonoBehaviour
{
    [Header("Pinch (brief 24: the headset's own pinch, not ours)")]
    [Tooltip("OVRHand index pinch strength that closes the grab.")]
    [SerializeField] float grabStrength = 0.8f;
    [Tooltip("Strength under which it opens again (hysteresis).")]
    [SerializeField] float releaseStrength = 0.4f;
    [Tooltip("Pinch point to the ghost's body axis (ankle to crown), metres. Brief 24: 15 cm for 45 cm ghosts.")]
    [SerializeField] float grabRadiusM = 0.15f;

    [Header("Flick vs grab (brief 24)")]
    [Tooltip("A hand in grab range under the flick speed, pinching or holding pauses its flicks this long.")]
    [SerializeField] float flickGraceS = 0.5f;
    [Tooltip("A release sooner than this after the grab sets the ghost down unhurt: a grab alone does no damage.")]
    [SerializeField] float minHoldForDamageS = 0.35f;

    [Header("Debug (brief 23)")]
    [SerializeField] bool logPinches = true;
    [SerializeField] float logTipsForS = 5f;

    [Header("Release")]
    [SerializeField] float throwSpeedMps = 0.5f;
    [SerializeField] float velocityWindowS = 0.06f;

    [Header("Speech bubble")]
    [SerializeField] float lineEveryS = 1.5f;
    [Tooltip("Text height in virtual web-screen px at its distance (KillJuice.FontSizeFor). Brief 24: 22 -> 32.")]
    [SerializeField] float bubblePx = 32f;
    [SerializeField] float bubbleGapM = 0.10f;
    [SerializeField] Color bubbleColor = new Color32(0xe6, 0xff, 0xf0, 0xff); // the HUD message colour

    struct Sample
    {
        public Vector3 Pos;
        public float T;
    }

    class HandState
    {
        public OVRHand Hand;
        public OVRSkeleton Skeleton;
        public Transform Thumb;
        public Transform Index;
        public Ghost Held;
        public float HeldSince;
        public TextMeshPro Bubble;
        public List<string> Lines;
        public int Line;
        public float NextLineAt;
        public bool Pinching;
        public float TrackedSince = -1f;
        public float NextTipLog;
        public bool BonesLogged;
        public float NextMissingLog;
        public readonly List<Sample> Samples = new List<Sample>();
    }

    readonly List<HandState> hands = new List<HandState>();
    GhostFactory factory;
    KillJuice juice;
    FlickRecognizer recognizer;
    float nextDiscovery;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        juice = GetComponent<KillJuice>();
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
            if (h.Thumb == null) h.Thumb = Bone(skel, "ThumbTip");
            if (h.Index == null) h.Index = Bone(skel, "IndexTip");
            if (!logPinches) continue;
            if (h.Thumb != null && h.Index != null && !h.BonesLogged)
            {
                h.BonesLogged = true;
                Debug.Log($"[GOLIATH grab] {Side(h)}: fingertip bones found: {h.Thumb.name}, {h.Index.name}");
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

    /// <summary>OVRSkeleton names bone objects by label (Hand_ThumbTip / XRHand_ThumbTip, ...).</summary>
    static Transform Bone(OVRSkeleton skel, string label)
    {
        if (!skel.IsInitialized || skel.Bones == null) return null;
        foreach (OVRBone bone in skel.Bones)
        {
            if (bone == null || bone.Transform == null) continue;
            if (bone.Transform.name.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0) return bone.Transform;
        }
        return null;
    }

    void Track(HandState h)
    {
        bool ok = h.Thumb != null && h.Index != null && h.Hand != null && h.Hand.IsTracked;
        if (h.Held != null && !h.Held.Alive) Let(h, Vector3.zero);
        if (!ok)
        {
            if (h.Held != null) Let(h, Vector3.zero); // tracking lost: it drops
            if (h.Pinching && logPinches) Debug.Log($"[GOLIATH grab] {Side(h)} t={Time.unscaledTime:F2}: tracking lost while pinched");
            h.Pinching = false;
            h.TrackedSince = -1f;
            h.Samples.Clear();
            return;
        }
        Vector3 thumb = h.Thumb.position;
        Vector3 index = h.Index.position;
        float pinch = Vector3.Distance(thumb, index);
        Vector3 mid = 0.5f * (thumb + index);
        float now = Time.unscaledTime;
        h.Samples.Add(new Sample { Pos = mid, T = now });
        while (h.Samples.Count > 2 && now - h.Samples[0].T > velocityWindowS) h.Samples.RemoveAt(0);

        float strength = h.Hand.GetFingerPinchStrength(OVRHand.HandFinger.Index);
        bool closed = strength > grabStrength;
        bool open = strength < releaseStrength;
        if (logPinches) LogTips(h, thumb, index, pinch, now);

        if (!h.Pinching && closed)
        {
            h.Pinching = true;
            if (logPinches) LogPinch(h, "start", pinch, strength, mid, now);
        }
        else if (h.Pinching && open)
        {
            h.Pinching = false;
            if (logPinches) LogPinch(h, "end", pinch, strength, mid, now);
        }

        if (h.Held != null)
        {
            Grace(h, now);
            if (!h.Pinching)
            {
                Let(h, Velocity(h));
                return;
            }
            h.Held.HoldAt(mid);
            Speak(h);
            return;
        }
        Ghost g = Nearest(mid, out float gd);
        if (g == null)
        {
            if (h.Pinching) Grace(h, now);
            return;
        }
        g.MarkGrabbable(); // the pulse: it is in reach
        // Brief 24: close and slow (reaching, hovering, pinching) means grab, not flick.
        if (h.Pinching || Velocity(h).magnitude < (recognizer != null ? recognizer.MinSpeedMps : 1.5f)) Grace(h, now);
        if (!h.Pinching) return;
        if (logPinches) Debug.Log($"[GOLIATH grab] {Side(h)} t={now:F2}: GRAB {g.name} at {gd * 100f:F1} cm, strength {strength:F2}");
        g.Grab(mid);
        h.Held = g;
        h.HeldSince = now;
        h.Lines = Grumbles.For(g.GrumbleBody, "held");
        h.Line = h.Lines.Count > 0 ? UnityEngine.Random.Range(0, h.Lines.Count) : 0;
        h.NextLineAt = now + lineEveryS;
        ShowBubble(h, Grumbles.Pick(g.GrumbleBody, "lifted", UnityEngine.Random.value));
        Speak(h);
    }

    /// <summary>The nearest live ghost not already held or flying, body axis within grabRadiusM.</summary>
    Ghost Nearest(Vector3 p, out float dist)
    {
        Ghost best = NearestAny(p, out dist);
        return dist <= grabRadiusM ? best : null;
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
            if (!g.Alive || g.Held || g.Flying) continue;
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

    void LogPinch(HandState h, string edge, float gap, float strength, Vector3 mid, float now)
    {
        Ghost g = NearestAny(mid, out float d);
        string near = g != null ? $"{g.name} at {d * 100f:F1} cm (grab radius {grabRadiusM * 100f:F1} cm)" : "no free ghost";
        Debug.Log($"[GOLIATH grab] {Side(h)} t={now:F2}: pinch {edge}, strength {strength:F2} (grab {grabStrength:F2}, " +
                  $"release {releaseStrength:F2}), gap {gap * 100f:F1} cm, " +
                  $"nearest {near}, holding {(h.Held != null ? h.Held.name : "nothing")}, live {factory.Live.Count}");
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
        Debug.Log($"[GOLIATH grab] {Side(h)} t={now:F2}: thumb tip {thumb.ToString("F3")}, index tip {index.ToString("F3")}, gap {gap * 100f:F1} cm");
    }

    Vector3 Velocity(HandState h)
    {
        List<Sample> s = h.Samples;
        if (s.Count < 2) return Vector3.zero;
        float dt = s[s.Count - 1].T - s[0].T;
        return dt > 1e-4f ? (s[s.Count - 1].Pos - s[0].Pos) / dt : Vector3.zero;
    }

    /// <summary>Open the pinch: throw above throwSpeedMps, else drop. Hides the bubble.</summary>
    void Let(HandState h, Vector3 velocity)
    {
        Ghost g = h.Held;
        h.Held = null;
        if (h.Bubble != null) h.Bubble.gameObject.SetActive(false);
        if (g == null || !g.Alive) return;
        bool isThrow = velocity.magnitude > throwSpeedMps;
        bool hurts = isThrow || Time.unscaledTime - h.HeldSince >= minHoldForDamageS;
        g.Drop(velocity, isThrow, hurts);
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
        h.Bubble.gameObject.SetActive(true);
    }

    /// <summary>Keep the bubble over the held ghost, facing the eye; the next "held" line every lineEveryS.</summary>
    void Speak(HandState h)
    {
        if (h.Bubble == null || h.Held == null) return;
        float now = Time.unscaledTime;
        if (now >= h.NextLineAt && h.Lines != null && h.Lines.Count > 0)
        {
            h.Bubble.text = h.Lines[h.Line % h.Lines.Count];
            h.Line++;
            h.NextLineAt = now + lineEveryS;
        }
        Transform head = recognizer != null ? recognizer.Head : null;
        Vector3 at = h.Held.Centre + Vector3.up * (h.Held.HeightM * 0.5f + bubbleGapM);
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
