using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Brief 26, the founder's live tuning tool, MR-native: a small bone-white cog floats over the left
/// wrist, turning and pulsing (it is there from the first second the hand is tracked). Pinch it with the
/// other hand: two sliders open in the air beside it, world-locked and facing you. Pinch a knob and drag:
/// - SIZE: the size-1 ghost height, 5-45 cm (default 11); every ghost eases to it (GhostFactory.SetTargetHeight);
/// - SPEED: the ghosts' march and attack rate, 0-2x (default 1; GhostFactory.SpeedMul).
/// Pinch the cog again, or leave it alone closeAfterS, and the sliders fold away. A pinch near any
/// control belongs to the gear (Hot): GhostGrab grabs nothing there. Logged as "[GOLIATH gear]".
/// The pinch rule is GhostGrab's: strength over 0.8 or the tips under 2 cm; open under 0.4 and over 3.5 cm.
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(KillJuice))]
public class GhostGear : MonoBehaviour
{
    [Header("Cog")]
    [SerializeField] float cogRadiusM = 0.014f;
    [Tooltip("Above the left wrist, world up, metres.")]
    [SerializeField] float cogLiftM = 0.05f;
    [SerializeField] float cogHitM = 0.035f;
    [SerializeField] float cogSpinDegPerS = 40f;
    [SerializeField] Color cogColor = new Color(0.92f, 0.86f, 0.72f, 1f);

    [Header("Sliders")]
    [SerializeField] float trackLengthM = 0.14f;
    [SerializeField] float rowGapM = 0.045f;
    [SerializeField] float knobRadiusM = 0.009f;
    [SerializeField] float knobHitM = 0.03f;
    [Tooltip("A pinch this close to a track jumps the knob there.")]
    [SerializeField] float trackHitM = 0.02f;
    [SerializeField] float labelPx = 15f;
    [SerializeField] float closeAfterS = 12f;
    [SerializeField] Color trackColor = new Color(0.85f, 1f, 0.92f, 0.55f);
    [SerializeField] Color knobColor = new Color(1f, 0.95f, 0.6f, 1f);
    [SerializeField] float maxSpeedMul = 2f;

    [Header("Pinch (GhostGrab's rule)")]
    [SerializeField] float grabStrength = 0.8f;
    [SerializeField] float releaseStrength = 0.4f;
    [SerializeField] float proximityPinchM = 0.02f;
    [SerializeField] float proximityReleaseM = 0.035f;

    class HandState
    {
        public OVRHand Hand;
        public OVRSkeleton Skeleton;
        public Transform Thumb, Index, Wrist;
        public bool Left;
        public bool Pinching;
        public Vector3 Mid;
        public bool Tracked;
    }

    class Slider
    {
        public Transform Track, Knob;
        public TextMeshPro Label;
        public float T;
        public HandState Dragger;
    }

    readonly List<HandState> hands = new List<HandState>();
    GhostFactory factory;
    KillJuice juice;
    FlickRecognizer recognizer;
    Transform cog;
    Material cogMat;
    Transform panel;
    Slider size;
    Slider speed;
    bool open;
    float lastTouch;
    // brief 34: the scan, chosen by pinching the cog while the offer shows, or the panel's SCAN button
    ScanOffer offer;
    Transform scanBtn;
    TextMeshPro scanLabel;
    float nextDiscovery;
    float spin;
    bool built;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        juice = GetComponent<KillJuice>();
        recognizer = GetComponent<FlickRecognizer>();
    }

    /// <summary>True when p (a pinch point) is on one of the gear's controls: no grab there.</summary>
    public bool Hot(Vector3 p)
    {
        if (!built) return false;
        if (cog.gameObject.activeSelf && (p - cog.position).sqrMagnitude < cogHitM * cogHitM) return true;
        if (!open) return false;
        return NearSlider(size, p) || NearSlider(speed, p) || (p - scanBtn.position).sqrMagnitude < knobHitM * knobHitM;
    }

    bool NearSlider(Slider s, Vector3 p)
    {
        if ((p - s.Knob.position).sqrMagnitude < knobHitM * knobHitM) return true;
        Vector3 a = TrackStart(s);
        Vector3 axis = panel.right;
        float t = Vector3.Dot(p - a, axis);
        if (t < -trackHitM || t > trackLengthM + trackHitM) return false;
        return Vector3.Distance(p, a + axis * Mathf.Clamp(t, 0f, trackLengthM)) < trackHitM;
    }

    Vector3 TrackStart(Slider s) => s.Track.position - panel.right * (trackLengthM * 0.5f);

    void Build()
    {
        Material unlit = factory.UnlitMaterial;
        cogMat = new Material(unlit) { renderQueue = 3100 };
        cogMat.SetColor("_BaseColor", cogColor);
        var cg = new GameObject("Gear Cog");
        cg.AddComponent<MeshFilter>().sharedMesh = CogMesh();
        var mr = cg.AddComponent<MeshRenderer>();
        mr.sharedMaterial = cogMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        cog = cg.transform;
        cog.localScale = Vector3.one * cogRadiusM;
        cg.SetActive(false);

        panel = new GameObject("Gear Panel").transform;
        var trackMat = new Material(unlit) { renderQueue = 3100 };
        trackMat.SetColor("_BaseColor", trackColor);
        var knobMat = new Material(unlit) { renderQueue = 3101 };
        knobMat.SetColor("_BaseColor", knobColor);
        size = MakeSlider("Size", 0f, trackMat, knobMat);
        speed = MakeSlider("Speed", -rowGapM, trackMat, knobMat);
        size.T = Mathf.InverseLerp(factory.MinHeightM, factory.MaxHeightM, factory.TargetHeightM);
        speed.T = Mathf.Clamp01(factory.SpeedMul / maxSpeedMul);
        // Brief 34: SCAN ROOM, a third row: one knob to pinch (the system Space Setup, then straight back to play)
        GameObject sb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(sb.GetComponent<Collider>());
        sb.name = "Gear Scan Button";
        sb.transform.SetParent(panel, false);
        sb.transform.localPosition = new Vector3(-trackLengthM * 0.5f + knobRadiusM, -2f * rowGapM, 0f);
        sb.transform.localScale = Vector3.one * (knobRadiusM * 2.4f);
        Renderer sr = sb.GetComponent<Renderer>();
        sr.sharedMaterial = knobMat;
        sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        scanBtn = sb.transform;
        TextMeshPro sl = juice.MakeText("Gear Scan", panel, trackColor, TextAlignmentOptions.Left, new Vector2(0f, 0.5f));
        sl.color = new Color(0.9f, 1f, 0.94f, 1f);
        sl.transform.localPosition = new Vector3(-trackLengthM * 0.5f + knobRadiusM * 3f, -2f * rowGapM, 0f);
        sl.text = "SCAN ROOM";
        scanLabel = sl;
        panel.gameObject.SetActive(false);
        built = true;
    }

    Slider MakeSlider(string name, float y, Material trackMat, Material knobMat)
    {
        var s = new Slider();
        GameObject tr = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(tr.GetComponent<Collider>());
        tr.name = name + " Track";
        tr.transform.SetParent(panel, false);
        tr.transform.localPosition = new Vector3(0f, y, 0f);
        tr.transform.localScale = new Vector3(trackLengthM, 0.003f, 0.003f);
        Renderer r = tr.GetComponent<Renderer>();
        r.sharedMaterial = trackMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        s.Track = tr.transform;
        GameObject kn = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(kn.GetComponent<Collider>());
        kn.name = name + " Knob";
        kn.transform.SetParent(panel, false);
        kn.transform.localScale = Vector3.one * (knobRadiusM * 2f);
        r = kn.GetComponent<Renderer>();
        r.sharedMaterial = knobMat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        s.Knob = kn.transform;
        s.Label = juice.MakeText("Gear " + name, panel, trackColor, TextAlignmentOptions.BottomLeft, new Vector2(0f, 0f));
        s.Label.color = new Color(0.9f, 1f, 0.94f, 1f);
        s.Label.transform.localPosition = new Vector3(-trackLengthM * 0.5f, y + 0.008f, 0f);
        return s;
    }

    void Update()
    {
        if (!built)
        {
            if (factory.UnlitMaterial == null || recognizer == null || recognizer.Head == null) return;
            Build();
        }
        if (Time.unscaledTime >= nextDiscovery)
        {
            Discover();
            nextDiscovery = Time.unscaledTime + 1f;
        }
        float now = Time.unscaledTime;
        Transform head = recognizer.Head;
        HandState left = null;
        for (int i = 0; i < hands.Count; i++)
        {
            HandState h = hands[i];
            Read(h);
            if (h.Left) left = h;
        }

        // The cog: over the left wrist, facing the eye, turning and breathing.
        bool cogOn = left != null && left.Tracked && left.Wrist != null;
        if (cog.gameObject.activeSelf != cogOn) cog.gameObject.SetActive(cogOn);
        if (cogOn)
        {
            Vector3 at = left.Wrist.position + Vector3.up * cogLiftM;
            spin += cogSpinDegPerS * Time.unscaledDeltaTime * (open ? 3f : 1f);
            Vector3 look = at - head.position;
            if (look.sqrMagnitude > 1e-6f) cog.SetPositionAndRotation(at, Quaternion.LookRotation(look, Vector3.up) * Quaternion.Euler(0f, 0f, spin));
            bool hover = false;
            for (int i = 0; i < hands.Count; i++)
                if (!hands[i].Left && hands[i].Tracked && (hands[i].Mid - at).sqrMagnitude < 0.0144f) hover = true; // 12 cm
            float pulse = 0.65f + 0.35f * Mathf.Sin(now * (hover ? 9f : 3f));
            Color c = cogColor;
            c.a = open ? 1f : pulse;
            cogMat.SetColor("_BaseColor", c);
            cog.localScale = Vector3.one * (cogRadiusM * (hover ? 1.25f : 1f));
        }

        for (int i = 0; i < hands.Count; i++) Edges(hands[i], left, now);
        if (!open) return;
        Drag(size, true);
        Drag(speed, false);
        if (size.Dragger != null || speed.Dragger != null) lastTouch = now;
        if (now - lastTouch > closeAfterS) SetOpen(false, head);
    }

    void Read(HandState h)
    {
        h.Tracked = h.Hand != null && h.Hand.IsTracked && h.Thumb != null && h.Index != null;
        if (!h.Tracked)
        {
            h.Pinching = false;
            return;
        }
        h.Mid = 0.5f * (h.Thumb.position + h.Index.position);
    }

    /// <summary>Pinch edges: a pinch starting on the cog toggles the panel; on a knob or track, a drag.</summary>
    void Edges(HandState h, HandState left, float now)
    {
        if (!h.Tracked) return;
        float strength = h.Hand.GetFingerPinchStrength(OVRHand.HandFinger.Index);
        float gap = Vector3.Distance(h.Thumb.position, h.Index.position);
        bool was = h.Pinching;
        if (!was && (strength > grabStrength || gap < proximityPinchM)) h.Pinching = true;
        else if (was && strength < releaseStrength && gap > proximityReleaseM) h.Pinching = false;
        if (!was && h.Pinching)
        {
            if (h != left && cog.gameObject.activeSelf && (h.Mid - cog.position).sqrMagnitude < cogHitM * cogHitM)
            {
                if (offer == null) offer = GetComponent<ScanOffer>();
                if (offer != null && offer.Open)
                {
                    offer.Choose("pinched the cog");
                    return;
                }
                SetOpen(!open, recognizer.Head);
                return;
            }
            if (open && (h.Mid - scanBtn.position).sqrMagnitude < knobHitM * knobHitM)
            {
                if (offer == null) offer = GetComponent<ScanOffer>();
                SetOpen(false, recognizer.Head);
                if (offer != null) offer.Choose("the gear's SCAN ROOM");
                else if (GetComponent<RoomScene>() is RoomScene rs) rs.RequestScan("the gear's SCAN ROOM");
                return;
            }
            if (open && size.Dragger == null && NearSlider(size, h.Mid)) Begin(size, h, now);
            else if (open && speed.Dragger == null && NearSlider(speed, h.Mid)) Begin(speed, h, now);
        }
        if (was && !h.Pinching)
        {
            if (size.Dragger == h) End(size, "size", $"{factory.TargetHeightM * 100f:F1} cm");
            if (speed.Dragger == h) End(speed, "speed", $"{factory.SpeedMul:F2}x");
        }
    }

    void Begin(Slider s, HandState h, float now)
    {
        s.Dragger = h;
        lastTouch = now;
    }

    void End(Slider s, string what, string value)
    {
        s.Dragger = null;
        Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: {what} set to {value}");
    }

    void Drag(Slider s, bool isSize)
    {
        if (s.Dragger != null && s.Dragger.Tracked)
        {
            s.T = Mathf.Clamp01(Vector3.Dot(s.Dragger.Mid - TrackStart(s), panel.right) / trackLengthM);
            if (isSize) factory.SetTargetHeight(Mathf.Lerp(factory.MinHeightM, factory.MaxHeightM, s.T));
            else factory.SpeedMul = s.T * maxSpeedMul;
        }
        else if (s.Dragger != null) s.Dragger = null; // tracking lost mid-drag
        s.Knob.localPosition = s.Track.localPosition + Vector3.right * (trackLengthM * (s.T - 0.5f));
        if (isSize) s.Label.SetText("SIZE {0:0} cm", factory.TargetHeightM * 100f);
        else s.Label.SetText("SPEED {0:1}x", factory.SpeedMul);
    }

    void SetOpen(bool on, Transform head)
    {
        open = on;
        lastTouch = Time.unscaledTime;
        if (on)
        {
            // World-locked beside the cog, facing the eye, so the left hand can drop while the right drags.
            Vector3 right = head.right;
            right.y = 0f;
            right = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
            Vector3 at = cog.position + right * (trackLengthM * 0.5f + 0.04f) + Vector3.up * 0.03f;
            panel.SetPositionAndRotation(at, Quaternion.LookRotation(at - head.position, Vector3.up));
            float depth = Mathf.Max(Vector3.Distance(head.position, at), 0.1f);
            size.Label.fontSize = juice.FontSizeFor(labelPx, depth);
            speed.Label.fontSize = juice.FontSizeFor(labelPx, depth);
            scanLabel.fontSize = juice.FontSizeFor(labelPx, depth);
            size.T = Mathf.InverseLerp(factory.MinHeightM, factory.MaxHeightM, factory.TargetHeightM);
            speed.T = Mathf.Clamp01(factory.SpeedMul / maxSpeedMul);
        }
        else
        {
            size.Dragger = null;
            speed.Dragger = null;
        }
        panel.gameObject.SetActive(on);
        Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: {(on ? "open" : "closed")}, size {factory.TargetHeightM * 100f:F1} cm, " +
                  $"speed {factory.SpeedMul:F2}x");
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
                h = new HandState
                {
                    Hand = hand,
                    Skeleton = skel,
                    Left = skel.GetSkeletonType().ToString().IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0,
                };
                hands.Add(h);
            }
            if (h.Thumb == null) h.Thumb = HandBones.Find(skel, "ThumbTip");
            if (h.Index == null) h.Index = HandBones.IndexTip(skel);
            if (h.Wrist == null) h.Wrist = HandBones.Wrist(skel);
        }
    }

    /// <summary>A flat ten-toothed cog, radius 1, 0.25 thick, facing -Z/+Z: 160 triangles.</summary>
    static Mesh CogMesh()
    {
        const int teeth = 10;
        const int n = teeth * 4;
        var outline = new Vector2[n];
        for (int i = 0; i < teeth; i++)
        {
            float a0 = i / (float)teeth * Mathf.PI * 2f;
            float w = Mathf.PI * 2f / teeth;
            float[] at = { 0f, 0.18f, 0.5f, 0.68f };
            float[] r = { 0.74f, 1f, 1f, 0.74f };
            for (int k = 0; k < 4; k++)
            {
                float a = a0 + at[k] * w;
                outline[i * 4 + k] = new Vector2(Mathf.Cos(a) * r[k], Mathf.Sin(a) * r[k]);
            }
        }
        const float hz = 0.125f;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        verts.Add(new Vector3(0f, 0f, -hz)); // 0 front centre
        verts.Add(new Vector3(0f, 0f, hz));  // 1 back centre
        for (int i = 0; i < n; i++) verts.Add(new Vector3(outline[i].x, outline[i].y, -hz)); // 2..
        for (int i = 0; i < n; i++) verts.Add(new Vector3(outline[i].x, outline[i].y, hz));  // 2+n..
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            tris.Add(0); tris.Add(2 + j); tris.Add(2 + i);                 // front (faces -Z)
            tris.Add(1); tris.Add(2 + n + i); tris.Add(2 + n + j);         // back
            tris.Add(2 + i); tris.Add(2 + j); tris.Add(2 + n + j);         // side
            tris.Add(2 + i); tris.Add(2 + n + j); tris.Add(2 + n + i);
        }
        var m = new Mesh { name = "GearCog" };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
