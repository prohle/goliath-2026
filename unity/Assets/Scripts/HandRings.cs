using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 24, "the hand is not transparent": the Meta hand mesh is never drawn. Passthrough already
/// shows the real hand; this draws only its boundary as two thin translucent rings per hand, one round
/// the wrist and one round the index fingertip (the flick finger). 8 x 3 torus segments: 48 triangles
/// a ring, 192 for both hands, unlit at 50% alpha.
/// Why not a material: OVRMeshRenderer owns the hand's SkinnedMeshRenderer at runtime (it re-enables
/// it every frame from the tracking confidence and swaps materials on the system gesture), so a
/// transparent material assigned in the editor did not survive on the device. Here, every LateUpdate,
/// OVRMeshRenderer is disabled and the SkinnedMeshRenderer is switched off; the assembly also saves
/// both disabled in the scene. OVRSkeleton and OVRHand keep running: the flick, grab and smash read them.
/// </summary>
[RequireComponent(typeof(GhostFactory))]
public class HandRings : MonoBehaviour
{
    [Header("Rings (metres)")]
    [SerializeField] float wristRadiusM = 0.045f;
    [SerializeField] float wristTubeM = 0.003f;
    [Tooltip("Round the index finger, a little looser than the finger (about 8 mm radius).")]
    [SerializeField] float tipRadiusM = 0.011f;
    [SerializeField] float tipTubeM = 0.002f;
    [Tooltip("Where the tip ring sits from the last joint (0) to the tip (1).")]
    [SerializeField] float tipRingAt = 0.55f;
    [SerializeField] int segments = 8;
    [SerializeField] int sides = 3;
    [SerializeField] Color ringColor = new Color(0.85f, 1f, 0.92f, 0.5f);

    class HandState
    {
        public OVRHand Hand;
        public OVRSkeleton Skeleton;
        public SkinnedMeshRenderer Skin;
        public OVRMeshRenderer MeshRenderer;
        public Transform Wrist, WristAim, Distal, Tip;
        public Transform WristRing, TipRing;
    }

    readonly List<HandState> hands = new List<HandState>();
    Mesh wristMesh;
    Mesh tipMesh;
    Material ringMat;
    float nextDiscovery;

    public static int TriangleCount { get; private set; }

    void Start()
    {
        wristMesh = Torus("WristRing", wristRadiusM, wristTubeM);
        tipMesh = Torus("TipRing", tipRadiusM, tipTubeM);
        GhostFactory factory = GetComponent<GhostFactory>();
        ringMat = new Material(factory.UnlitMaterial) { renderQueue = 3100 }; // after the ghosts
        ringMat.SetColor("_BaseColor", ringColor);
        TriangleCount = 2 * (wristMesh.triangles.Length + tipMesh.triangles.Length) / 3;
    }

    void Update()
    {
        if (Time.unscaledTime < nextDiscovery) return;
        nextDiscovery = Time.unscaledTime + 1f;
        foreach (OVRSkeleton skel in FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None))
        {
            HandState h = hands.Find(x => x.Skeleton == skel);
            if (h == null)
            {
                OVRHand hand = skel.GetComponent<OVRHand>();
                if (hand == null) continue;
                h = new HandState
                {
                    Hand = hand,
                    Skeleton = skel,
                    Skin = skel.GetComponent<SkinnedMeshRenderer>(),
                    MeshRenderer = skel.GetComponent<OVRMeshRenderer>(),
                    WristRing = Ring("Wrist Ring", wristMesh),
                    TipRing = Ring("Tip Ring", tipMesh),
                };
                hands.Add(h);
                Debug.Log($"[GOLIATH hand] {skel.GetSkeletonType()}: hand mesh off (skin {(h.Skin != null)}, " +
                          $"OVRMeshRenderer {(h.MeshRenderer != null)}), rings on, {TriangleCount} triangles both hands");
            }
            if (h.Wrist == null) h.Wrist = HandBones.Wrist(skel);
            if (h.WristAim == null) h.WristAim = HandBones.MiddleBase(skel);
            if (h.Distal == null) h.Distal = HandBones.IndexDistal(skel);
            if (h.Tip == null) h.Tip = HandBones.IndexTip(skel);
        }
    }

    void LateUpdate()
    {
        for (int i = 0; i < hands.Count; i++)
        {
            HandState h = hands[i];
            if (h.MeshRenderer != null && h.MeshRenderer.enabled) h.MeshRenderer.enabled = false;
            if (h.Skin != null && h.Skin.enabled) h.Skin.enabled = false;
            bool tracked = h.Hand != null && h.Hand.IsTracked;
            Place(h.WristRing, tracked, h.Wrist, h.WristAim, 0f);
            Place(h.TipRing, tracked, h.Distal, h.Tip, tipRingAt);
        }
    }

    /// <summary>The ring round the bone from a to b, at share t along it, its axis along the bone.</summary>
    static void Place(Transform ring, bool tracked, Transform a, Transform b, float t)
    {
        bool on = tracked && a != null && b != null;
        if (ring.gameObject.activeSelf != on) ring.gameObject.SetActive(on);
        if (!on) return;
        Vector3 axis = b.position - a.position;
        if (axis.sqrMagnitude < 1e-8f) return;
        ring.SetPositionAndRotation(Vector3.Lerp(a.position, b.position, t), Quaternion.FromToRotation(Vector3.up, axis));
    }

    Transform Ring(string name, Mesh mesh)
    {
        var go = new GameObject(name);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = ringMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        go.SetActive(false);
        return go.transform;
    }

    /// <summary>A torus round the Y axis: segments round the ring, sides round the tube.</summary>
    Mesh Torus(string name, float radius, float tube)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i < segments; i++)
        {
            float a = i / (float)segments * Mathf.PI * 2f;
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            for (int j = 0; j < sides; j++)
            {
                float b = j / (float)sides * Mathf.PI * 2f;
                verts.Add(dir * (radius + tube * Mathf.Cos(b)) + Vector3.up * (tube * Mathf.Sin(b)));
            }
        }
        for (int i = 0; i < segments; i++)
        {
            int i1 = (i + 1) % segments;
            for (int j = 0; j < sides; j++)
            {
                int j1 = (j + 1) % sides;
                int a = i * sides + j, b = i1 * sides + j, c = i1 * sides + j1, d = i * sides + j1;
                tris.Add(a); tris.Add(d); tris.Add(c);
                tris.Add(a); tris.Add(c); tris.Add(b);
            }
        }
        var m = new Mesh { name = name };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
