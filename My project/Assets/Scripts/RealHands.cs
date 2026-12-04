using System.Collections.Generic;
using UnityEngine;

/// <summary>How the player's hands are drawn.</summary>
public enum HandLook { Real, Ghost, Off }

/// <summary>
/// Brief 48 (brief 45's "a real pair of hands"): the system hand mesh (OVRMesh over the OVRSkeleton, the very skin the
/// tracking drives 1:1, so the fingers curl to the tracked pose) drawn as an opaque, matte, lit-looking skin
/// (GOLIATH/World mode 4: one key light, a cold rim). One look toggle for the gear:
/// - REAL: the skin above. Opaque, depth-writing: the hand correctly hides a ghost behind it and never
///   alpha-blends over one in front. The skin yields (a hard clip, the GhostHand shader's own rule) within 2 cm of a
///   held ghost, so the hold is never covered by fingers (brief 39's lesson).
/// - GHOST: the existing white-rimmed glove (GhostHands, GOLIATH/Ghost Hand), unchanged.
/// - OFF: no hand drawn (the tracking still drives the game).
/// Default: GHOST in the passthrough room, REAL in the ghost world, unless the player chose a look (SetLook).
/// Visual only: OVRHand, OVRSkeleton, the grab, slap and spells never read this. Brief 70 (the founder: "the hands
/// are disappearing sometimes especially when hold on to a ghost, make the hand appears at all time"): BOTH drawn
/// looks take the OVRMeshRenderer off its own loop (its confidence toggle hid the skin mid-hold) and drive the
/// skin's visibility from OVRHand.IsDataValid here — valid pose is drawn, high confidence is not required.
/// Add to the Goliath root next to GhostHands.
/// </summary>
public class RealHands : MonoBehaviour
{
    public static RealHands Instance;
    /// <summary>The look in force (static so GhostHands and the gear can read it without a reference).</summary>
    public static HandLook Look = HandLook.Ghost;

    class H
    {
        public OVRSkeleton Skeleton;
        public OVRMesh Mesh;
        public OVRMeshRenderer MeshRenderer;
        public OVRHand Hand;
        public SkinnedMeshRenderer Skin;
        public bool HaveApplied;
        public HandLook Applied;
        public float LastValid = -1e9f;
    }

    readonly List<H> hands = new List<H>();
    Material realMat;
    bool playerChose;
    float nextDiscovery;
    /// <summary>Brief 81: seconds of tracking dropout the skin rides through before it is hidden.</summary>
    const float HideGraceS = 1.6f;

    void Awake()
    {
        Instance = this;
        Look = HandLook.Ghost;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Set how the hands look. Logs "[GOLIATH hands] ...". A call from outside is the player's choice and
    /// stops the world mode's automatic default.</summary>
    public void SetLook(HandLook look, string why)
    {
        playerChose = true;
        Apply(look, why);
    }

    /// <summary>WorldMode: ON gives REAL hands, OFF gives the glove back, unless the player chose a look.</summary>
    public void OnWorldChanged(bool on)
    {
        if (playerChose)
        {
            Debug.Log($"[GOLIATH hands] world {(on ? "on" : "off")}: the player's choice ({Look}) stays");
            return;
        }
        Apply(on ? HandLook.Real : HandLook.Ghost, "default for the " + (on ? "ghost world" : "room"));
    }

    void Apply(HandLook look, string why)
    {
        HandLook was = Look;
        Look = look;
        int n = 0;
        foreach (H h in hands)
            if (Bind(h)) n++;
        Debug.Log($"[GOLIATH hands] look {look.ToString().ToUpperInvariant()} ({why}); was {was}; {n}/{hands.Count} hands bound " +
                  $"({(look == HandLook.Real ? "system hand mesh skinned 1:1, opaque " + (realMat != null ? realMat.shader.name : "no material") : look == HandLook.Ghost ? "the white-rim glove" : "nothing drawn")})");
    }

    Material RealMaterial()
    {
        if (realMat != null) return realMat;
        Shader sh = Shader.Find("GOLIATH/World");
        if (sh != null)
        {
            realMat = new Material(sh) { name = "GOLIATH Real Hand" };
            realMat.SetFloat("_Mode", 4f);
        }
        else
        {
            sh = Shader.Find("Universal Render Pipeline/Lit");
            Debug.LogError("[GOLIATH hands] shader GOLIATH/World is missing: REAL hands fall back to URP/Lit (no hold clip)");
            if (sh == null) return null;
            realMat = new Material(sh) { name = "GOLIATH Real Hand (fallback)" };
            realMat.SetColor("_BaseColor", new Color(0.74f, 0.52f, 0.43f));
            realMat.SetFloat("_Smoothness", 0.15f);
        }
        return realMat;
    }

    /// <summary>Puts one hand in the current look. False while its mesh or skeleton is not tracked yet.</summary>
    bool Bind(H h)
    {
        if (h.MeshRenderer == null || h.Mesh == null || h.Skeleton == null) return false;
        if (!h.Mesh.IsInitialized || !h.Skeleton.IsInitialized) return false;
        if (h.Skin == null) h.Skin = h.Skeleton.GetComponent<SkinnedMeshRenderer>();
        if (h.Skin == null) return false;
        if (!h.MeshRenderer.IsInitialized)
        {
            h.MeshRenderer.enabled = true;
            h.MeshRenderer.ForceRebind();
        }
        h.Skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        h.Skin.receiveShadows = false;
        h.Skin.skinnedMotionVectors = false;
        switch (Look)
        {
            case HandLook.Ghost:
            {
                Material g = GhostHands.Glove;
                // brief 70 (the founder: "the hands are disappearing sometimes especially when hold on to a ghost,
                // make the hand appears at all time"): the OVRMeshRenderer's own loop hid the skin whenever the
                // tracking confidence dipped (fingers wrapped round a ghost occlude themselves). It is off its
                // own loop now, like REAL; Update below shows the skin whenever the pose is valid at all.
                h.MeshRenderer.enabled = false;
                if (g != null)
                {
                    h.MeshRenderer.SetMaterial(g);
                    h.Skin.sharedMaterial = g;
                }
                break;
            }
            case HandLook.Real:
            {
                Material m = RealMaterial();
                h.MeshRenderer.enabled = false; // no glove swap behind our back; Update drives the skin's visibility
                if (m != null) h.Skin.sharedMaterial = m;
                break;
            }
            default:
                h.MeshRenderer.enabled = false;
                h.Skin.enabled = false;
                break;
        }
        h.HaveApplied = true;
        h.Applied = Look;
        return true;
    }

    void Update()
    {
        if (Time.unscaledTime >= nextDiscovery)
        {
            // until every hand has the current look: find the hands (once tracked) and bind them, once a second
            bool pending = hands.Count < 2;
            foreach (H h in hands)
                if (!h.HaveApplied || h.Applied != Look) pending = true;
            if (pending)
            {
                nextDiscovery = Time.unscaledTime + 1f;
                Discover();
            }
        }
        if (Look == HandLook.Off) return;
        foreach (H h in hands)
        {
            // brief 70: the hand is drawn whenever the pose is valid (low confidence still tracks — the old
            // high-confidence gate is what made hands vanish mid-hold), in every drawn look.
            // brief 81 (the founder: "the hand still disappeared"): IsDataValid itself drops out whenever the
            // fingers occlude each other mid-hold (a wrap around a ghost hides markers). A lost frame is NOT a
            // lost hand: the skin stays drawn through dropouts up to the grace below (the pose freezes at the
            // last valid frame, which is exactly right for a held grip). Only a genuinely lost hand
            // (hand behind the back, headset off) is hidden after the grace.
            if (!h.HaveApplied || h.Applied != Look || h.Skin == null || h.Hand == null) continue;
            if (h.Hand.IsDataValid || h.Hand.IsTracked) h.LastValid = Time.unscaledTime;
            bool show = Time.unscaledTime - h.LastValid < HideGraceS;
            if (h.Skin.enabled != show) h.Skin.enabled = show;
        }
    }

    void Discover()
    {
        foreach (OVRSkeleton skel in FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None))
        {
            H h = hands.Find(x => x.Skeleton == skel);
            if (h == null)
            {
                OVRHand oh = skel.GetComponent<OVRHand>();
                if (oh == null) continue;
                h = new H
                {
                    Skeleton = skel,
                    Hand = oh,
                    Mesh = skel.GetComponent<OVRMesh>(),
                    MeshRenderer = skel.GetComponent<OVRMeshRenderer>(),
                    Skin = skel.GetComponent<SkinnedMeshRenderer>(),
                };
                hands.Add(h);
            }
            if (!h.HaveApplied || h.Applied != Look)
            {
                // GHOST on a hand GhostHands has not bound yet is GhostHands' job (it binds at its own pace)
                if (Bind(h)) Debug.Log($"[GOLIATH hands] {h.Skeleton.GetSkeletonType()}: {Look.ToString().ToUpperInvariant()} bound");
            }
        }
    }
}
