using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 27: one read of each tracked hand per frame for the spell, the bubble and the grave: the palm
/// (wrist to middle knuckle, halfway), the index tip, their velocities over velocityWindowS, and two
/// shapes: Pointing (the index out, the other three curled: the spell-drawing hand) and Flat (all fingers
/// out, no pinch forming: the burying palm). Runs before the systems that read it. A synthetic hand (the
/// off-head soaks) is driven by its owner and never overwritten here.
/// </summary>
[DefaultExecutionOrder(-50)]
public class HandPose : MonoBehaviour
{
    [Tooltip("Pointing: the index tip this much farther from the wrist than the mean of the other three...")]
    [SerializeField] float pointLeadM = 0.04f;
    [Tooltip("...the other three curled under this (an open hand is ~17 cm)...")]
    [SerializeField] float pointCurlM = 0.135f;
    [Tooltip("...and not shaping a pinch.")]
    [SerializeField] float pointMaxPinch = 0.5f;
    [Tooltip("Flat: every fingertip at least this far from the wrist on average, the pinch open.")]
    [SerializeField] float flatM = 0.135f;
    [SerializeField] float flatMaxPinch = 0.3f;
    [SerializeField] float velocityWindowS = 0.06f;

    public class Hand
    {
        public OVRHand Ovr;
        public OVRSkeleton Skeleton;
        public Transform Wrist, Knuckle, Index, Thumb;
        public readonly Transform[] Curl = new Transform[3];
        public bool Synthetic;
        public bool Tracked;
        public Vector3 Palm, PalmVel, Tip, TipVel;
        public bool Pointing, Flat;
        public string Side = "hand";
        internal readonly List<(Vector3 palm, Vector3 tip, float t)> Hist = new List<(Vector3, Vector3, float)>();
    }

    readonly List<Hand> hands = new List<Hand>();
    float nextDiscovery;

    public IReadOnlyList<Hand> Hands => hands;

    /// <summary>A hand the caller drives (soaks): set Tracked, Palm, Tip, the velocities and the shapes yourself.</summary>
    public Hand AddSynthetic(string side)
    {
        var h = new Hand { Synthetic = true, Side = side };
        hands.Add(h);
        return h;
    }

    public void Remove(Hand h) => hands.Remove(h);

    void Update()
    {
        if (Time.unscaledTime >= nextDiscovery)
        {
            Discover();
            nextDiscovery = Time.unscaledTime + 1f;
        }
        float now = Time.unscaledTime;
        for (int i = 0; i < hands.Count; i++)
        {
            Hand h = hands[i];
            if (!h.Synthetic) Read(h, now);
        }
    }

    void Discover()
    {
        foreach (OVRSkeleton skel in FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None))
        {
            Hand h = hands.Find(x => x.Skeleton == skel);
            if (h == null)
            {
                OVRHand ovr = skel.GetComponent<OVRHand>();
                if (ovr == null) continue;
                h = new Hand { Ovr = ovr, Skeleton = skel, Side = skel.GetSkeletonType().ToString() };
                hands.Add(h);
            }
            if (h.Wrist == null) h.Wrist = HandBones.Wrist(skel);
            if (h.Knuckle == null) h.Knuckle = HandBones.MiddleBase(skel);
            if (h.Index == null) h.Index = HandBones.IndexTip(skel);
            if (h.Thumb == null) h.Thumb = HandBones.Find(skel, "ThumbTip");
            if (h.Curl[0] == null) h.Curl[0] = HandBones.MiddleTip(skel);
            if (h.Curl[1] == null) h.Curl[1] = HandBones.RingTip(skel);
            if (h.Curl[2] == null) h.Curl[2] = HandBones.LittleTip(skel);
        }
    }

    void Read(Hand h, float now)
    {
        h.Tracked = h.Ovr != null && h.Ovr.IsTracked && h.Wrist != null && h.Knuckle != null && h.Index != null;
        if (!h.Tracked)
        {
            h.Pointing = h.Flat = false;
            h.Hist.Clear();
            h.PalmVel = h.TipVel = Vector3.zero;
            return;
        }
        Vector3 w = h.Wrist.position;
        h.Palm = Vector3.Lerp(w, h.Knuckle.position, 0.5f);
        h.Tip = h.Index.position;
        h.Hist.Add((h.Palm, h.Tip, now));
        while (h.Hist.Count > 2 && now - h.Hist[0].t > velocityWindowS) h.Hist.RemoveAt(0);
        var a = h.Hist[0];
        var b = h.Hist[h.Hist.Count - 1];
        float dt = b.t - a.t;
        h.PalmVel = dt > 1e-4f ? (b.palm - a.palm) / dt : Vector3.zero;
        h.TipVel = dt > 1e-4f ? (b.tip - a.tip) / dt : Vector3.zero;

        float sum = 0f;
        int n = 0;
        for (int i = 0; i < h.Curl.Length; i++)
        {
            if (h.Curl[i] == null) continue;
            sum += Vector3.Distance(h.Curl[i].position, w);
            n++;
        }
        float curl = n >= 2 ? sum / n : 1f;
        float reach = Vector3.Distance(h.Tip, w);
        float pinch = h.Ovr.GetFingerPinchStrength(OVRHand.HandFinger.Index);
        h.Pointing = n >= 2 && reach - curl > pointLeadM && curl < pointCurlM && pinch < pointMaxPinch;
        h.Flat = n >= 2 && curl > flatM && reach > flatM && pinch < flatMaxPinch;
    }
}
