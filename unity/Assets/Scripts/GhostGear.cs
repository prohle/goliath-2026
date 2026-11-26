using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Brief 26, the founder's live tuning tool, MR-native: a small bone-white cog, turning and pulsing. Pinch it: two
/// sliders open in the air beside it, world-locked and facing you. Pinch a knob (or the track) and drag:
/// - SIZE: the size-1 ghost height, 5-45 cm (default 11); every ghost eases to it (GhostFactory.SetTargetHeight);
/// - SPEED: the ghosts' march and attack rate, 0-2x (default 1; GhostFactory.SpeedMul);
/// - SCAN ROOM: the system Space Setup.
/// Pinch the cog again, or leave it alone closeAfterS, and the sliders fold away.
/// Brief 44 (the founder: "i cant touch any menu"): what you see is what you touch.
/// - The cog moved OFF the left wrist (brief 43's two-hand spells put both palms where the wrist cog sat, and a
///   cog riding the very hand you aim with is a moving target): it is world-anchored low and to the left in front
///   of you, and glides back into view when you turn away. Either hand pinches it.
/// - Every control takes the ghost grasp's lenient capture: the pinch within captureM of what is drawn, or, seen
///   from the eye, within captureConeDeg of its drawn edge at any depth short of it (a pinch that looks on it is on it).
///   A slider follows the eye ray onto the panel's plane, not the raw fingertip depth.
/// - Every press flashes (white, a swell, a soft pop) so the touch reads.
/// A pinch on any control belongs to the gear (Hot): GhostGrab grabs nothing there. Logged as "[GOLIATH gear]".
/// The pinch rule is GhostGrab's: strength over 0.8 or the tips under 2 cm; open under 0.4 and over 3.5 cm.
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(KillJuice))]
public class GhostGear : MonoBehaviour
{
    [Header("Cog")]
    [SerializeField] float cogRadiusM = 0.014f;
    [SerializeField] float cogSpinDegPerS = 40f;
    [SerializeField] Color cogColor = new Color(0.92f, 0.86f, 0.72f, 1f);
    [Tooltip("Brief 44: the world anchor, from the eye: ahead (flat gaze), left, down (metres).")]
    [SerializeField] Vector3 cogAnchor = new Vector3(0.42f, 0.2f, 0.3f);
    [Tooltip("Brief 44: the cog glides back in front when it is this far off the gaze (deg) or this far away (m).")]
    [SerializeField] float cogRecallDeg = 70f;
    [SerializeField] float cogRecallM = 1.0f;

    [Header("Sliders")]
    [SerializeField] float trackLengthM = 0.14f;
    [SerializeField] float rowGapM = 0.045f;
    [SerializeField] float knobRadiusM = 0.009f;
    [SerializeField] float labelPx = 15f;
    [SerializeField] float closeAfterS = 12f;
    [SerializeField] Color trackColor = new Color(0.85f, 1f, 0.92f, 0.55f);
    [SerializeField] Color knobColor = new Color(1f, 0.95f, 0.6f, 1f);
    [SerializeField] float maxSpeedMul = 2f;

    [Header("Brief 44: the lenient capture (the ghost grasp's rule)")]
    [Tooltip("A pinch this near a control's drawn surface takes it.")]
    [SerializeField] float captureM = 0.04f;
    [Tooltip("Seen from the eye, a pinch this many degrees off a control's drawn edge takes it (at any depth short of it).")]
    [SerializeField] float captureConeDeg = 6f;
    [SerializeField] float pressFlashS = 0.22f;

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
        public bool Synthetic;
    }

    class Slider
    {
        public Transform Track, Knob;
        public TextMeshPro Label;
        public float T;
        public HandState Dragger;
    }

    public enum Control { None, Cog, Size, Speed, Scan }

    readonly List<HandState> hands = new List<HandState>();
    GhostFactory factory;
    KillJuice juice;
    FlickRecognizer recognizer;
    Transform cog;
    Material cogMat, knobMat;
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
    bool placed;
    Vector3 cogAt, cogTo;
    float glideT = -1f;
    Transform flashT;
    float flashAt = -1e9f;
    Vector3 flashScale;
    int presses;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        juice = GetComponent<KillJuice>();
        recognizer = GetComponent<FlickRecognizer>();
    }

    /// <summary>True when p (a pinch point, eye the head) is on one of the gear's controls by the lenient rule: no grab there.</summary>
    public bool Hot(Vector3 p, Vector3 eye) => built && Resolve(p, eye, out _, out _) != Control.None;

    /// <summary>The control a pinch at p takes, seen from eye: in reach of its drawn surface first, else by the sight
    /// cone; the nearest wins. how: "reach" or "sight"; off: centimetres (reach) or degrees (sight) past its edge.</summary>
    public Control Resolve(Vector3 p, Vector3 eye, out string how, out float off)
    {
        how = "";
        off = 0f;
        if (!built) return Control.None;
        Control best = Control.None;
        float bestReach = float.MaxValue, bestDeg = float.MaxValue;
        Control sightBest = Control.None;
        void Try(Control c, Vector3 at, float r)
        {
            float d = Vector3.Distance(p, at) - r;
            if (d <= captureM && d < bestReach)
            {
                bestReach = d;
                best = c;
            }
            Vector3 toC = at - eye, toP = p - eye;
            float dc = toC.magnitude;
            if (dc < 1e-4f || toP.magnitude > dc + 0.12f) return;
            float deg = Vector3.Angle(toC, toP) - Mathf.Atan2(r, dc) * Mathf.Rad2Deg;
            if (deg <= captureConeDeg && deg < bestDeg)
            {
                bestDeg = deg;
                sightBest = c;
            }
        }
        if (cog.gameObject.activeSelf) Try(Control.Cog, cog.position, cogRadiusM);
        if (open)
        {
            Try(Control.Size, NearestOnTrack(size, p, eye), knobRadiusM);
            Try(Control.Speed, NearestOnTrack(speed, p, eye), knobRadiusM);
            Try(Control.Scan, scanBtn.position, knobRadiusM * 1.2f);
        }
        if (best != Control.None)
        {
            how = "reach";
            off = Mathf.Max(bestReach, 0f) * 100f;
            return best;
        }
        if (sightBest != Control.None)
        {
            how = "sight";
            off = Mathf.Max(bestDeg, 0f);
        }
        return sightBest;
    }

    /// <summary>The point of a slider's track (knob ends included) nearest the eye ray through p, on the panel's plane.</summary>
    Vector3 NearestOnTrack(Slider s, Vector3 p, Vector3 eye)
    {
        Vector3 q = OnPanel(p, eye);
        Vector3 a = TrackStart(s);
        float t = Mathf.Clamp(Vector3.Dot(q - a, panel.right), 0f, trackLengthM);
        return a + panel.right * t;
    }

    /// <summary>Where the eye ray through p meets the panel's plane (p itself when the ray runs along it).</summary>
    Vector3 OnPanel(Vector3 p, Vector3 eye)
    {
        Vector3 n = panel.forward;
        Vector3 dir = p - eye;
        float den = Vector3.Dot(dir, n);
        if (Mathf.Abs(den) < 1e-5f) return p;
        float t = Vector3.Dot(panel.position - eye, n) / den;
        return t > 0f && t < 4f ? eye + dir * t : p;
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
        knobMat = new Material(unlit) { renderQueue = 3101 };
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

    /// <summary>Brief 44: the cog's world anchor for the head now: low, left, ahead of the flat gaze.</summary>
    Vector3 AnchorFor(Transform head)
    {
        Vector3 fwd = head.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        return head.position + fwd * cogAnchor.x - right * cogAnchor.y + Vector3.down * cogAnchor.z;
    }

    void PlaceCog(Transform head, float now)
    {
        if (!placed)
        {
            placed = true;
            cogAt = AnchorFor(head);
            Debug.Log($"[GOLIATH gear] the cog is MOVED off the left wrist to a world-anchored spot in front of you (brief 44: 43's two-hand " +
                      $"spells put both palms where the wrist cog sat, and the founder could not touch it): {cogAnchor.x * 100f:F0} cm ahead, " +
                      $"{cogAnchor.y * 100f:F0} cm left, {cogAnchor.z * 100f:F0} cm under the eyes, at {cogAt.ToString("F2")}; either hand pinches it");
        }
        Vector3 to = cogAt - head.position;
        Vector3 flat = new Vector3(to.x, 0f, to.z);
        Vector3 gaze = new Vector3(head.forward.x, 0f, head.forward.z);
        bool lost = to.magnitude > cogRecallM || (gaze.sqrMagnitude > 1e-6f && Vector3.Angle(gaze, flat) > cogRecallDeg);
        if (glideT < 0f && lost && !open)
        {
            glideT = 0f;
            cogTo = AnchorFor(head);
        }
        if (glideT >= 0f)
        {
            glideT += Time.unscaledDeltaTime / 0.4f;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(glideT));
            Vector3 p = Vector3.Lerp(cogAt, cogTo, k);
            if (glideT >= 1f)
            {
                cogAt = cogTo;
                glideT = -1f;
                p = cogAt;
            }
            cog.position = p;
        }
        else cog.position = cogAt;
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
        bool anyTracked = false;
        for (int i = 0; i < hands.Count; i++)
        {
            Read(hands[i]);
            if (hands[i].Tracked) anyTracked = true;
        }

        // The cog: world-anchored in front of you (brief 44), facing the eye, turning and breathing.
        bool cogOn = anyTracked || placed;
        if (cog.gameObject.activeSelf != cogOn) cog.gameObject.SetActive(cogOn);
        if (cogOn)
        {
            PlaceCog(head, now);
            Vector3 at = cog.position;
            spin += cogSpinDegPerS * Time.unscaledDeltaTime * (open ? 3f : 1f);
            Vector3 look = at - head.position;
            if (look.sqrMagnitude > 1e-6f) cog.rotation = Quaternion.LookRotation(look, Vector3.up) * Quaternion.Euler(0f, 0f, spin);
            bool hover = false;
            for (int i = 0; i < hands.Count; i++)
                if (hands[i].Tracked && Resolve(hands[i].Mid, head.position, out _, out _) == Control.Cog) hover = true;
            float pulse = 0.65f + 0.35f * Mathf.Sin(now * (hover ? 9f : 3f));
            Color c = cogColor;
            c.a = open ? 1f : pulse;
            cogMat.SetColor("_BaseColor", c);
            cog.localScale = Vector3.one * (cogRadiusM * (hover ? 1.25f : 1f));
        }

        for (int i = 0; i < hands.Count; i++) Edges(hands[i], now);
        Flash(now);
        if (!open) return;
        Drag(size, true);
        Drag(speed, false);
        if (size.Dragger != null || speed.Dragger != null) lastTouch = now;
        if (now - lastTouch > closeAfterS) SetOpen(false, head);
    }

    void Read(HandState h)
    {
        if (h.Synthetic) return;
        h.Tracked = h.Hand != null && h.Hand.IsTracked && h.Thumb != null && h.Index != null;
        if (!h.Tracked)
        {
            h.Pinching = false;
            return;
        }
        h.Mid = 0.5f * (h.Thumb.position + h.Index.position);
    }

    /// <summary>Pinch edges: a pinch starting on a control (by the lenient rule) presses it.</summary>
    void Edges(HandState h, float now)
    {
        if (!h.Tracked || h.Synthetic) return;
        float strength = h.Hand.GetFingerPinchStrength(OVRHand.HandFinger.Index);
        float gap = Vector3.Distance(h.Thumb.position, h.Index.position);
        bool was = h.Pinching;
        if (!was && (strength > grabStrength || gap < proximityPinchM)) h.Pinching = true;
        else if (was && strength < releaseStrength && gap > proximityReleaseM) h.Pinching = false;
        if (!was && h.Pinching) Press(h, h.Mid, now, h.Left ? "left pinch" : "right pinch");
        if (was && !h.Pinching) Release(h);
    }

    /// <summary>One pinch onto the gear: the lenient resolve, the flash, the control's action. False: nothing there.
    /// dryRun: resolve and flash only (the soak's SCAN ROOM: a real press would open the system Space Setup).</summary>
    bool Press(HandState h, Vector3 p, float now, string who, bool dryRun = false)
    {
        Transform head = recognizer.Head;
        Control c = Resolve(p, head.position, out string how, out float off);
        if (c == Control.None) return false;
        presses++;
        Debug.Log($"[GOLIATH gear] t={now:F2}: {who} PRESSES {c.ToString().ToUpperInvariant()} by {how} ({off:F1} {(how == "reach" ? "cm" : "deg")} off its drawn edge)" +
                  $"{(dryRun ? " (dry run)" : "")}");
        StartFlash(c == Control.Cog ? cog : c == Control.Size ? size.Knob : c == Control.Speed ? speed.Knob : scanBtn);
        if (factory.Voices != null) factory.Voices.Play(Sfx.Pop, p, 0.35f, 1.6f);
        if (dryRun && c == Control.Scan) return true;
        switch (c)
        {
            case Control.Cog:
                if (offer == null) offer = GetComponent<ScanOffer>();
                if (offer != null && offer.Open && !dryRun) offer.Choose("pinched the cog");
                else SetOpen(!open, head);
                break;
            case Control.Scan:
                if (offer == null) offer = GetComponent<ScanOffer>();
                SetOpen(false, head);
                if (offer != null) offer.Choose("the gear's SCAN ROOM");
                else if (GetComponent<RoomScene>() is RoomScene rs) rs.RequestScan("the gear's SCAN ROOM");
                break;
            case Control.Size:
                if (size.Dragger == null) Begin(size, h, now);
                break;
            case Control.Speed:
                if (speed.Dragger == null) Begin(speed, h, now);
                break;
        }
        return true;
    }

    void Release(HandState h)
    {
        if (size.Dragger == h) End(size, "size", $"{factory.TargetHeightM * 100f:F1} cm");
        if (speed.Dragger == h) End(speed, "speed", $"{factory.SpeedMul:F2}x");
    }

    void StartFlash(Transform t)
    {
        if (flashT != null && flashAt > Time.unscaledTime - pressFlashS) flashT.localScale = flashScale;
        flashT = t;
        flashScale = t.localScale;
        flashAt = Time.unscaledTime;
    }

    /// <summary>The press flash: the pressed control swells 1.5x and burns white, then settles back.</summary>
    void Flash(float now)
    {
        if (flashT == null) return;
        float k = 1f - Mathf.Clamp01((now - flashAt) / pressFlashS);
        Material m = flashT == cog ? cogMat : knobMat;
        if (k <= 0f)
        {
            if (flashT != cog) flashT.localScale = flashScale;
            m.SetColor("_BaseColor", flashT == cog ? cogColor : knobColor);
            flashT = null;
            return;
        }
        if (flashT != cog) flashT.localScale = flashScale * (1f + 0.5f * k);
        else flashT.localScale = Vector3.one * (cogRadiusM * (1f + 0.5f * k));
        m.SetColor("_BaseColor", Color.Lerp(flashT == cog ? cogColor : knobColor, Color.white, k));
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
            // brief 44: the knob goes where the pinch LOOKS on the track (the eye ray onto the panel), not the raw depth
            Vector3 q = OnPanel(s.Dragger.Mid, recognizer.Head.position);
            s.T = Mathf.Clamp01(Vector3.Dot(q - TrackStart(s), panel.right) / trackLengthM);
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
            // World-locked beside the cog, facing the eye; brief 44: to its right (toward the middle of the view)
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
            Drag(size, true);
            Drag(speed, false);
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

    // ---------------------------------------------------------------- brief 44: the soak

    /// <summary>
    /// Brief 44, every menu control, pinched synthetically 2 cm off what is drawn (beside it, in the panel's plane)
    /// through the same Press the hands use: the cog opens the panel, the SIZE and SPEED knobs take the drag (the knob
    /// moves to the pinch), SCAN ROOM resolves (a dry run: a real press opens the system Space Setup). Then the cog,
    /// pinched 2 cm off again, closes the panel. Logged as "[GOLIATH b44] SOAK menu".
    /// </summary>
    public IEnumerator Soak44()
    {
        float t0 = Time.unscaledTime;
        while ((!built || !placed) && Time.unscaledTime - t0 < 10f)
        {
            if (built && !placed && recognizer.Head != null)
            {
                cog.gameObject.SetActive(true);
                PlaceCog(recognizer.Head, Time.unscaledTime);
            }
            yield return null;
        }
        if (!built) { Debug.Log("[GOLIATH b44] SOAK menu FAILED: the gear was never built"); yield break; }
        Transform head = recognizer.Head;
        var h = new HandState { Synthetic = true, Tracked = true };
        int pass = 0, total = 0;
        // 2 cm beyond the cog's drawn edge, beside it, square to the eye ray
        Vector3 Side(Vector3 at) => at + Vector3.Cross(at - head.position, Vector3.up).normalized * (cogRadiusM + 0.02f);
        // 1: the cog opens the panel
        total++;
        Vector3 pc = Side(cog.position);
        bool ok = Press(h, pc, Time.unscaledTime, "the soak's synthetic pinch 2 cm off the COG") && open;
        Debug.Log($"[GOLIATH b44] SOAK menu SHOT panel now: the gear open at {panel.position.ToString("F2")}, the cog at {cog.position.ToString("F2")}");
        if (ok) pass++;
        Debug.Log($"[GOLIATH b44] SOAK menu cog: pinch {(Vector3.Distance(pc, cog.position) - cogRadiusM) * 100f:F1} cm off its drawn edge -> {(ok ? "PASSED (the panel opened)" : "FAILED")}");
        yield return new WaitForSecondsRealtime(0.8f);
        // 2, 3: each slider: pinch 2 cm off the knob (above it, in the panel plane), drag 4 cm along, let go
        foreach (Slider s in new[] { size, speed })
        {
            total++;
            string nm = s == size ? "SIZE" : "SPEED";
            float before = s.T;
            // 2 cm short of the knob's drawn surface toward the eye (the near-field depth misjudge) and 1 cm high
            Vector3 pk = s.Knob.position - panel.forward * (knobRadiusM + 0.02f) + panel.up * 0.01f;
            h.Mid = pk;
            bool took = Press(h, pk, Time.unscaledTime, $"the soak's synthetic pinch 2 cm off the {nm} knob") && s.Dragger == h;
            float u0 = Time.unscaledTime;
            while (took && Time.unscaledTime - u0 < 0.5f)
            {
                h.Mid = pk + panel.right * (0.04f * (Time.unscaledTime - u0) / 0.5f) * (s.T > 0.7f ? -1f : 1f);
                yield return null;
            }
            if (took) Release(h);
            bool moved = Mathf.Abs(s.T - before) > 0.1f;
            if (took && moved) pass++;
            Debug.Log($"[GOLIATH b44] SOAK menu {nm}: pinch {(Vector3.Distance(pk, s.Knob.position) - knobRadiusM) * 100f:F1} cm off the knob's surface -> " +
                      $"{(took ? "took the drag" : "MISSED")}, knob {before:F2} -> {s.T:F2} ({(took && moved ? "PASSED" : "FAILED")})");
            // put it back where it was
            s.T = before;
            if (s == size) factory.SetTargetHeight(Mathf.Lerp(factory.MinHeightM, factory.MaxHeightM, before));
            else factory.SpeedMul = before * maxSpeedMul;
            yield return new WaitForSecondsRealtime(0.5f);
        }
        // 4: SCAN ROOM (a dry run)
        total++;
        Vector3 ps = scanBtn.position - panel.right * (knobRadiusM * 1.2f + 0.02f); // 2 cm beyond its left edge
        ok = Press(h, ps, Time.unscaledTime, "the soak's synthetic pinch 2 cm off SCAN ROOM", true);
        if (ok) pass++;
        Debug.Log($"[GOLIATH b44] SOAK menu scan: pinch 2 cm off the SCAN ROOM button -> {(ok ? "PASSED (resolved and flashed; not pressed: it would open Space Setup)" : "FAILED")}");
        yield return new WaitForSecondsRealtime(0.5f);
        // 5: the cog again closes it
        total++;
        pc = Side(cog.position);
        ok = Press(h, pc, Time.unscaledTime, "the soak's synthetic pinch 2 cm off the COG (close)") && !open;
        if (ok) pass++;
        Debug.Log($"[GOLIATH b44] SOAK menu cog close: {(ok ? "PASSED" : "FAILED")}");
        Debug.Log($"[GOLIATH b44] SOAK menu {(pass == total ? "PASSED" : "FAILED")}: {pass}/{total} controls activated by a pinch 2 cm off them " +
                  $"(the lenient capture: {captureM * 100f:F0} cm reach, {captureConeDeg:F0} deg sight cone); the RESTART button is gone with game over (brief 44)");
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
