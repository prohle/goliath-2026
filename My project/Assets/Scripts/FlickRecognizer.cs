using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reads both tracked index fingertips (OVRHand + OVRSkeleton) and classifies flicks with the web
/// build's rule (web/src/flick.ts sampleStroke). The web thresholds are in screen px and ms, so every
/// fingertip sample is projected through the head onto a virtual web screen: the web camera's 55 deg
/// vertical FOV on a window referenceScreenHeightPx tall. All samples are projected with the current
/// head pose, so turning the head with a still finger never reads as a stroke.
/// Hands are discovered at runtime: any OVRSkeleton with an OVRHand on the same GameObject.
/// </summary>
public class FlickRecognizer : MonoBehaviour
{
    [Header("Classification (web flick.ts, screen px and ms)")]
    [SerializeField] float minSpeedPxPerMs = 1.2f; // web: flick.ts FLICK_MIN_SPEED
    [SerializeField] float maxLengthPx = 180f; // web: flick.ts FLICK_MAX_LEN
    [SerializeField] float minLengthPx = 30f; // web: flick.ts FLICK_MIN_LEN
    [SerializeField] int minSamples = 3; // web: flick.ts FLICK_MIN_SAMPLES
    [SerializeField] float windowMs = 100f; // web: flick.ts FLICK_WINDOW_MS
    [SerializeField] float minDepth = 0.1f; // web main.ts rebuildHash skips depth < 0.1

    [Header("Virtual web screen")]
    [SerializeField] float webFovDeg = 55f; // web: main.ts camera.fov
    [Tooltip("Unity-only. The web px thresholds are read as if on a window this tall.")]
    [SerializeField] float referenceScreenHeightPx = 1080f;
    [Tooltip("Unity-only. Used for the HUD corner position.")]
    [SerializeField] float referenceScreenWidthPx = 1920f;

    [Header("Tracking")]
    [SerializeField] bool requireHighConfidence = true;
    [Tooltip("Fallback if no camera is tagged MainCamera.")]
    [SerializeField] string headName = "CenterEyeAnchor";

    public event Action<Flick> OnFlick;

    public Transform Head { get; private set; }
    public float ReferenceScreenHeightPx => referenceScreenHeightPx;
    public float ReferenceScreenWidthPx => referenceScreenWidthPx;
    /// <summary>Web PX_PER_UNIT_AT_1: px per world unit at depth 1.</summary>
    public float PxPerUnitAt1 => referenceScreenHeightPx * 0.5f / Mathf.Tan(webFovDeg * 0.5f * Mathf.Deg2Rad);

    struct Sample
    {
        public Vector3 Pos;
        public double TMs;
    }

    class HandTrack
    {
        public OVRHand Hand;
        public OVRSkeleton Skeleton;
        public Transform Tip;
        public readonly List<Sample> Samples = new List<Sample>();
    }

    readonly List<HandTrack> hands = new List<HandTrack>();
    readonly List<Vector2> px = new List<Vector2>();
    float nextDiscovery;
    bool warnedNoTip;

    void Awake()
    {
        FindHead();
    }

    void FindHead()
    {
        if (Camera.main != null)
        {
            Head = Camera.main.transform;
            return;
        }
        GameObject go = GameObject.Find(headName);
        if (go != null) Head = go.transform;
    }

    void Update()
    {
        if (Head == null)
        {
            FindHead();
            if (Head == null) return;
        }
        if (Time.unscaledTime >= nextDiscovery)
        {
            Discover();
            nextDiscovery = Time.unscaledTime + 1f;
        }
        double now = Time.unscaledTimeAsDouble * 1000.0;
        for (int i = 0; i < hands.Count; i++) Track(hands[i], now);
    }

    void Discover()
    {
        OVRSkeleton[] skeletons = FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None);
        foreach (OVRSkeleton skel in skeletons)
        {
            HandTrack h = hands.Find(x => x.Skeleton == skel);
            if (h == null)
            {
                OVRHand hand = skel.GetComponent<OVRHand>();
                if (hand == null) continue;
                h = new HandTrack { Hand = hand, Skeleton = skel };
                hands.Add(h);
            }
            if (h.Tip == null) h.Tip = FindIndexTip(skel);
        }
        if (!warnedNoTip && Time.unscaledTime > 10f && hands.TrueForAll(x => x.Tip == null))
        {
            warnedNoTip = true;
            Debug.LogWarning("FlickRecognizer: no index fingertip found. Needs an OVRHand and OVRSkeleton " +
                             "(OVRHandPrefab) under each hand anchor, and hands tracked by the headset.");
        }
    }

    /// <summary>OVRSkeleton names bone objects by label (Hand_IndexTip, or XRHand_IndexTip on the OpenXR skeleton).</summary>
    static Transform FindIndexTip(OVRSkeleton skel)
    {
        if (!skel.IsInitialized || skel.Bones == null) return null;
        foreach (OVRBone bone in skel.Bones)
        {
            if (bone == null || bone.Transform == null) continue;
            if (bone.Transform.name.IndexOf("IndexTip", StringComparison.OrdinalIgnoreCase) >= 0) return bone.Transform;
        }
        return null;
    }

    void Track(HandTrack h, double now)
    {
        bool ok = h.Tip != null && h.Hand != null && h.Hand.IsTracked &&
                  (!requireHighConfidence || h.Hand.HandConfidence == OVRHand.TrackingConfidence.High);
        List<Sample> s = h.Samples;
        if (!ok)
        {
            s.Clear(); // a tracking gap ends the stroke
            return;
        }
        s.Add(new Sample { Pos = h.Tip.position, TMs = now });
        // web onMove: keep the last windowMs, never fewer than 2 samples
        while (s.Count > 2 && now - s[0].TMs > windowMs) s.RemoveAt(0);
        if (s.Count < 2) return;

        px.Clear();
        for (int i = 0; i < s.Count; i++)
        {
            if (!Project(s[i].Pos, out Vector2 p, out _)) return;
            px.Add(p);
        }
        float length = 0f;
        for (int i = 1; i < px.Count; i++) length += Vector2.Distance(px[i], px[i - 1]);
        float duration = (float)(now - s[0].TMs);
        float speed = duration > 0f ? length / duration : 0f;
        bool isFlick = px.Count >= minSamples &&
                       duration <= windowMs &&
                       speed > minSpeedPxPerMs &&
                       length >= minLengthPx &&
                       length < maxLengthPx;
        if (!isFlick) return;

        Flick flick = new Flick
        {
            StartWorld = s[0].Pos,
            EndWorld = s[s.Count - 1].Pos,
            StartPx = px[0],
            EndPx = px[px.Count - 1],
            LengthPx = length,
            SpeedPxPerMs = speed,
        };
        s.Clear(); // web: one flick, one sweep
        OnFlick?.Invoke(flick);
    }

    /// <summary>World point to virtual web screen px (origin at screen centre, y down). False if behind minDepth.</summary>
    public bool Project(Vector3 world, out Vector2 screenPx, out float depth)
    {
        Vector3 local = Head.InverseTransformPoint(world);
        depth = local.z;
        screenPx = Vector2.zero;
        if (depth < minDepth) return false;
        float k = PxPerUnitAt1;
        screenPx = new Vector2(local.x / depth * k, -local.y / depth * k);
        return true;
    }

    /// <summary>Virtual web screen px back to a world point at the given depth in front of the head.</summary>
    public Vector3 Unproject(Vector2 screenPx, float depth)
    {
        float k = PxPerUnitAt1;
        return Head.TransformPoint(new Vector3(screenPx.x / k * depth, -screenPx.y / k * depth, depth));
    }
}
