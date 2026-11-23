using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// On every Flick: capsule-test every live ghost against the stroke on the virtual web screen and
/// kill the hits in the same call (web flick.ts sweepCapsule, main.ts rebuildHash). Draws the arc
/// trail (web main.ts drawTrail) at the fingertip's depth.
/// </summary>
[RequireComponent(typeof(FlickRecognizer))]
public class FlickSweep : MonoBehaviour
{
    [Header("Capsule (web flick.ts / main.ts)")]
    [SerializeField] float marginPx = 24f; // web: flick.ts FLICK_MARGIN_PX
    [Tooltip("The capsule radius around a size-1 ghost's centre, metres: half the body width. Brief 24: a 45 cm soldier is 16 cm wide.")]
    [SerializeField] float hitRadiusM = 0.08f;
    [Tooltip("Hit centre height of a size-1 soldier (web main.ts rebuildHash: y = 1.1 * size); Ghost.HeightK scales it per model and size.")]
    [SerializeField] float hitCentreHeight = 1.1f;

    [Header("Arc trail (web main.ts drawTrail)")]
    [SerializeField] float trailMs = 80f; // web: flick.ts FLICK_TRAIL_MS
    [Tooltip("web drawTrail: ctx.lineWidth = 5")]
    [SerializeField] float trailWidthPx = 5f;
    [Tooltip("web drawTrail: control point = mid + perpendicular * 0.15")]
    [SerializeField] float trailBend = 0.15f;
    [Tooltip("web drawTrail: #e6fff0")]
    [SerializeField] Color trailColor = new Color32(0xe6, 0xff, 0xf0, 0xff);

    const int TrailPoints = 12;

    FlickRecognizer recognizer;
    GhostFactory factory;
    GameManager game;
    LineRenderer trail;
    Material trailMat;
    float trailAt = -1f;
    readonly List<Ghost> hits = new List<Ghost>();
    readonly Vector3[] trailPts = new Vector3[TrailPoints];

    public float HitCentreHeight => hitCentreHeight;

    void Awake()
    {
        recognizer = GetComponent<FlickRecognizer>();
        factory = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
    }

    void Start()
    {
        GameObject go = new GameObject("Flick Trail");
        trail = go.AddComponent<LineRenderer>();
        trailMat = new Material(factory.UnlitMaterial);
        trailMat.SetColor("_BaseColor", trailColor);
        trail.sharedMaterial = trailMat;
        trail.useWorldSpace = true;
        trail.positionCount = TrailPoints;
        trail.numCapVertices = 4; // web lineCap round
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.enabled = false;
    }

    void OnEnable()
    {
        recognizer.OnFlick += Sweep;
    }

    void OnDisable()
    {
        recognizer.OnFlick -= Sweep;
    }

    void Sweep(Flick f)
    {
        ShowTrail(f);
        if (game == null || !game.IsPlaying) return;
        hits.Clear();
        float k = recognizer.PxPerUnitAt1;
        float scale = factory.WorldScale;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive) continue;
            Vector3 centre = g.transform.position + Vector3.up * (hitCentreHeight * scale * g.HeightK);
            if (!recognizer.Project(centre, out Vector2 p, out float depth)) continue;
            float r = hitRadiusM * g.Size * k / depth; // radius per ghost size, as web main.ts
            if (DistToSegment(p, f.StartPx, f.EndPx) <= r + marginPx) hits.Add(g);
        }
        if (hits.Count > 0) game.FlickKills(hits); // same frame as classification
    }

    static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 d = b - a;
        float len2 = d.sqrMagnitude;
        float t = len2 > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / len2) : 0f;
        return Vector2.Distance(p, a + t * d);
    }

    void ShowTrail(Flick f)
    {
        if (trail == null) return;
        if (!recognizer.Project(f.StartWorld, out _, out float d0)) return;
        if (!recognizer.Project(f.EndWorld, out _, out float d1)) return;
        float depth = 0.5f * (d0 + d1);
        Vector2 a = f.StartPx;
        Vector2 b = f.EndPx;
        Vector2 c = 0.5f * (a + b) + new Vector2(a.y - b.y, b.x - a.x) * trailBend;
        for (int i = 0; i < TrailPoints; i++)
        {
            float t = i / (float)(TrailPoints - 1);
            Vector2 q = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b;
            trailPts[i] = recognizer.Unproject(q, depth);
        }
        trail.SetPositions(trailPts);
        trail.widthMultiplier = trailWidthPx * depth / recognizer.PxPerUnitAt1;
        trail.enabled = true;
        trailAt = Time.unscaledTime;
    }

    void Update()
    {
        if (trail == null || !trail.enabled) return;
        float age = (Time.unscaledTime - trailAt) * 1000f;
        if (age > trailMs)
        {
            trail.enabled = false;
            return;
        }
        Color c = trailColor;
        c.a = 1f - age / trailMs;
        trailMat.SetColor("_BaseColor", c);
    }
}
