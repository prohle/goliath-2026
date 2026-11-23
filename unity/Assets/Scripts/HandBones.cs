using System;
using UnityEngine;

/// <summary>
/// Bone lookup on an OVRSkeleton by label. The OVR skeleton names its bone objects Hand_WristRoot,
/// Hand_Middle1, Hand_Index3, Hand_IndexTip, Hand_PinkyTip; the OpenXR one XRHand_Wrist,
/// XRHand_MiddleProximal, XRHand_IndexDistal, XRHand_IndexTip, XRHand_LittleTip. Pass both labels.
/// </summary>
public static class HandBones
{
    /// <summary>The first bone whose name contains any of the labels (in label order), or null while
    /// the skeleton is not initialised.</summary>
    public static Transform Find(OVRSkeleton skel, params string[] labels)
    {
        if (skel == null || !skel.IsInitialized || skel.Bones == null) return null;
        foreach (string label in labels)
        {
            foreach (OVRBone bone in skel.Bones)
            {
                if (bone == null || bone.Transform == null) continue;
                if (bone.Transform.name.IndexOf(label, StringComparison.OrdinalIgnoreCase) >= 0) return bone.Transform;
            }
        }
        return null;
    }

    public static Transform Wrist(OVRSkeleton s) => Find(s, "WristRoot", "XRHand_Wrist", "Wrist");
    public static Transform MiddleBase(OVRSkeleton s) => Find(s, "MiddleProximal", "Middle1");
    public static Transform IndexDistal(OVRSkeleton s) => Find(s, "IndexDistal", "Index3");
    public static Transform IndexTip(OVRSkeleton s) => Find(s, "IndexTip");
    public static Transform MiddleTip(OVRSkeleton s) => Find(s, "MiddleTip");
    public static Transform RingTip(OVRSkeleton s) => Find(s, "RingTip");
    public static Transform LittleTip(OVRSkeleton s) => Find(s, "LittleTip", "PinkyTip");
}
