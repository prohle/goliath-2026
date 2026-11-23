using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// The lift, on the real hand (brief 19). Per tracked hand, from the OVRSkeleton thumb and index tips:
/// - pinch distance = |thumbTip - indexTip|; pinch point = their midpoint;
/// - grab: distance under pinchCloseM (2 cm) and a live, free ghost's centre within grabRadiusM (3 cm)
///   of the pinch point -> that ghost (the nearest) is held;
/// - hold: the ghost dangles at the pinch point and struggles (Ghost.Struggle); a TextMeshPro bubble
///   above it, facing the eye, says a "lifted" grumble, then a new "held" one every lineEveryS;
/// - release: distance over pinchOpenM (3 cm), or tracking lost. The pinch point's speed over the
///   last velocityWindowS decides: over throwSpeedMps (0.5 m/s) it is thrown with that velocity, else
///   dropped. Either way it takes 1 damage when it lands; a thrown one also damages each ghost it
///   passes within 3 cm (GhostFactory.ThrowSweep).
/// Hands are discovered like FlickRecognizer's: any OVRSkeleton with an OVRHand on the same object.
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(KillJuice))]
public class GhostGrab : MonoBehaviour
{
    [Header("Pinch (metres)")]
    [SerializeField] float pinchCloseM = 0.02f;
    [SerializeField] float pinchOpenM = 0.03f;
    [SerializeField] float grabRadiusM = 0.03f;

    [Header("Release")]
    [SerializeField] float throwSpeedMps = 0.5f;
    [SerializeField] float velocityWindowS = 0.06f;

    [Header("Speech bubble")]
    [SerializeField] float lineEveryS = 1.5f;
    [Tooltip("Text height in virtual web-screen px at its distance (KillJuice.FontSizeFor).")]
    [SerializeField] float bubblePx = 22f;
    [SerializeField] float bubbleGapM = 0.012f;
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
        public TextMeshPro Bubble;
        public List<string> Lines;
        public int Line;
        public float NextLineAt;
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
        }
    }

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

        if (h.Held != null)
        {
            if (pinch > pinchOpenM)
            {
                Let(h, Velocity(h));
                return;
            }
            h.Held.HoldAt(mid);
            Speak(h);
            return;
        }
        if (pinch >= pinchCloseM) return;
        Ghost g = Nearest(mid);
        if (g == null) return;
        g.Grab(mid);
        h.Held = g;
        h.Lines = Grumbles.For(g.GrumbleBody, "held");
        h.Line = h.Lines.Count > 0 ? UnityEngine.Random.Range(0, h.Lines.Count) : 0;
        h.NextLineAt = now + lineEveryS;
        ShowBubble(h, Grumbles.Pick(g.GrumbleBody, "lifted", UnityEngine.Random.value));
        Speak(h);
    }

    /// <summary>The nearest live ghost not already held or flying, centre within grabRadiusM.</summary>
    Ghost Nearest(Vector3 p)
    {
        Ghost best = null;
        float bestD2 = grabRadiusM * grabRadiusM;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Flying) continue;
            float d2 = (g.Centre - p).sqrMagnitude;
            if (d2 > bestD2) continue;
            bestD2 = d2;
            best = g;
        }
        return best;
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
        g.Drop(velocity, isThrow);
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
