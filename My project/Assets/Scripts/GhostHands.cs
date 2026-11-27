using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 30, the founder: "bring back the transparent ghost hand with boundary". The Meta hand mesh
/// (OVRHandPrefab's skinned hand) is drawn again, with M_GhostHand (GOLIATH/Ghost Hand): a cold pale
/// glove at about half opacity, so the real hand shows through passthrough, and a bright edge on the
/// silhouette so the hand shape reads at a glance. The brief 24 wrist and fingertip rings are gone.
/// Why this works where brief 23's material did not: OVRMeshRenderer restores its own captured material
/// every frame, and on device it initialises only in Start (the editor retries each frame), so a hand
/// that was not tracked yet at Start never got its mesh. Here, once per second until both hands are
/// bound: ForceRebind when the mesh and skeleton are ready but the renderer is not, then SetMaterial
/// (the material OVRMeshRenderer restores) and the skin's own material. OVRMeshRenderer keeps toggling
/// the skin on the tracking confidence. Per frame: nothing (no allocations, no bone work of ours).
/// Visual only: OVRHand and OVRSkeleton, which the grab, the gear and the smash read, are untouched.
/// </summary>
public class GhostHands : MonoBehaviour
{
    [Tooltip("M_GhostHand (GOLIATH/Ghost Hand). Set by the assembly.")]
    [SerializeField] Material handMaterial;

    class HandState
    {
        public OVRSkeleton Skeleton;
        public OVRMesh Mesh;
        public OVRMeshRenderer MeshRenderer;
        public SkinnedMeshRenderer Skin;
        public bool Bound;
    }

    readonly List<HandState> hands = new List<HandState>();
    float nextDiscovery;
    int bound;

    void Awake()
    {
        if (handMaterial == null)
        {
            Shader s = Shader.Find("GOLIATH/Ghost Hand");
            if (s != null) handMaterial = new Material(s) { renderQueue = 3100 };
            Debug.LogError("GhostHands: M_GhostHand is not assigned" + (s != null ? "; using the shader directly." : " and the shader is missing: no hand."));
        }
        Glove = handMaterial;
    }

    /// <summary>Brief 38: the glove material, for the off-head soak's finger proxy.</summary>
    public static Material Glove { get; private set; }

    void Update()
    {
        // Brief 48: RealHands owns the look (REAL / GHOST / OFF). While it is not GHOST this glove stays out of the way
        // (it would bind its material over the real skin); RealHands binds the glove itself when GHOST comes back.
        // The glove is drawn One Zero over the eye buffer (it REPLACES what is behind it), never an alpha blend over
        // a ghost: brief 38/39's compositing notes above and in GhostHand.shader still hold.
        if (RealHands.Look != HandLook.Ghost) return;
        if (bound >= 2 || Time.unscaledTime < nextDiscovery) return;
        nextDiscovery = Time.unscaledTime + 1f;
        foreach (OVRSkeleton skel in FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None))
        {
            HandState h = hands.Find(x => x.Skeleton == skel);
            if (h == null)
            {
                if (skel.GetComponent<OVRHand>() == null) continue;
                h = new HandState
                {
                    Skeleton = skel,
                    Mesh = skel.GetComponent<OVRMesh>(),
                    MeshRenderer = skel.GetComponent<OVRMeshRenderer>(),
                    Skin = skel.GetComponent<SkinnedMeshRenderer>(),
                };
                hands.Add(h);
            }
            if (!h.Bound) Bind(h);
        }
    }

    void Bind(HandState h)
    {
        if (h.MeshRenderer == null || h.Mesh == null || handMaterial == null) return;
        if (!h.Mesh.IsInitialized || !h.Skeleton.IsInitialized) return; // not tracked yet: next second
        if (!h.MeshRenderer.enabled) h.MeshRenderer.enabled = true;
        if (!h.MeshRenderer.IsInitialized) h.MeshRenderer.ForceRebind();
        if (h.Skin == null) h.Skin = h.Skeleton.GetComponent<SkinnedMeshRenderer>();
        if (h.Skin == null) return;
        h.MeshRenderer.SetMaterial(handMaterial);
        h.Skin.sharedMaterial = handMaterial;
        h.Skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        h.Skin.receiveShadows = false;
        h.Skin.skinnedMotionVectors = false;
        h.Bound = true;
        bound++;
        Mesh m = h.Skin.sharedMesh;
        Debug.Log($"[GOLIATH hand] {h.Skeleton.GetSkeletonType()}: ghost hand on ({handMaterial.shader.name}, " +
                  $"{(m != null ? m.triangles.Length / 3 : 0)} triangles, {h.Skin.bones.Length} bones), rings gone");
    }
}
