using UnityEngine;

/// <summary>
/// Brief 58, orientation pinning: the game's reference frame. Its forward and its origin are stored in TRACKING-SPACE
/// coordinates (the OVRCameraRig's trackingSpace), taken once from the first trustworthy head pose (tracked, the user
/// present, the eye at least 0.9 m over a floor-level origin, held 0.5 s), so a take-off / turn / re-don never moves it:
/// only an OS recenter (OVRManager.display.RecenteredPose) re-derives it, and then everything anchored to it is carried
/// across (Carry) so the layout keeps its place round the player. Every derivation logs "[GOLIATH recenter]".
///
/// The hand-level layout (brief 58 §1) reads from here: the gear and the garlic rack on the LEFT, the cross rack and the
/// black hole on the RIGHT, all at hand height (HandY: 0.45 m under the eyes, never under 0.7 m over the floor) and
/// within arm's reach (At). Self-registering, like BootLog: no scene wiring.
/// </summary>
public static class PlayFrame
{
    /// <summary>Eye-to-hand drop for the anchors (the cog was 45 cm under the eyes in brief 51: kept).</summary>
    public const float HandDropM = 0.45f;
    const float MinHandOverFloorM = 0.7f, MinEyeOverFloorM = 0.9f, SettleS = 0.5f, GiveUpS = 12f;

    public static bool Valid { get; private set; }
    public static int Derivations { get; private set; }
    public static string LastWhy { get; private set; } = "";
    /// <summary>Raised after every derivation but the first (an OS recenter): anchored things call Carry.</summary>
    public static event System.Action Rederived;

    static Vector3 fwdTs = Vector3.forward, eyeTs = new Vector3(0f, 1.6f, 0f);
    static Vector3 oldO, oldF = Vector3.forward;
    static float oldHandY;
    static bool floorOrigin = true;
    static Transform ts;

    static Transform TS
    {
        get
        {
            if (ts != null) return ts;
            OVRCameraRig rig = Object.FindFirstObjectByType<OVRCameraRig>();
            ts = rig != null && rig.trackingSpace != null ? rig.trackingSpace : null;
            return ts;
        }
    }

    /// <summary>The reference forward, flat, world.</summary>
    public static Vector3 Forward
    {
        get
        {
            Vector3 f = TS != null ? TS.TransformDirection(fwdTs) : fwdTs;
            f.y = 0f;
            return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
        }
    }

    public static Vector3 Right => Vector3.Cross(Vector3.up, Forward);
    /// <summary>The eye where the frame was derived, world.</summary>
    public static Vector3 Origin => TS != null ? TS.TransformPoint(eyeTs) : eyeTs;
    public static float FloorY => TS != null ? TS.position.y : 0f;

    /// <summary>Hand height, world y: 0.45 m under the CURRENT eye (tracking the player's pose), never lower than 0.7 m over a floor-level origin.</summary>
    public static float HandY
    {
        get
        {
            // Brief 60: use the CURRENT head height for seated/standing flexibility, not the cached eyeTs
            Transform head = TS != null ? TS.Find("CenterEyeAnchor") : null;
            if (head == null)
            {
                var cam = Camera.main;
                head = cam != null ? cam.transform : null;
            }
            float eyeY = head != null ? head.position.y : Origin.y;
            float y = eyeY - HandDropM;
            return floorOrigin ? Mathf.Max(y, FloorY + MinHandOverFloorM) : y;
        }
    }

    /// <summary>A world point at hand height: ahead (m) along Forward, side (m) to the right (negative: left), up (m).</summary>
    public static Vector3 At(float ahead, float side, float up = 0f)
    {
        Vector3 o = Origin;
        o.y = HandY + up;
        return o + Forward * ahead + Right * side;
    }

    /// <summary>After a re-derivation: a world point placed against the previous frame, put at the same place in the new one.</summary>
    public static Vector3 Carry(Vector3 p)
    {
        Vector3 oldR = Vector3.Cross(Vector3.up, oldF);
        Vector3 d = p - oldO;
        float ahead = Vector3.Dot(d, oldF), side = Vector3.Dot(d, oldR), up = p.y - oldHandY;
        return At(ahead, side, up);
    }

    /// <summary>The yaw change of the last re-derivation (degrees), for carrying a facing.</summary>
    public static float CarryYawDeg => Vector3.SignedAngle(oldF, Forward, Vector3.up);

    static void Derive(Transform head, string why)
    {
        Transform s = TS;
        bool first = !Valid;
        if (!first)
        {
            oldO = Origin; // Carry measures flat offsets (Forward and Right are flat), so the height here is never read
            oldF = Forward;
            oldHandY = HandY;
        }
        Vector3 f = s != null ? s.InverseTransformDirection(head.forward) : head.forward;
        f.y = 0f;
        if (f.sqrMagnitude < 0.05f)
        {
            f = s != null ? s.InverseTransformDirection(head.up) : head.up; // looking straight down: the top of the head
            f.y = 0f;
        }
        fwdTs = f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
        eyeTs = s != null ? s.InverseTransformPoint(head.position) : head.position;
        OVRManager m = OVRManager.instance;
        floorOrigin = m == null || m.trackingOriginType != OVRManager.TrackingOrigin.EyeLevel;
        Valid = true;
        Derivations++;
        LastWhy = why;
        Debug.Log($"[GOLIATH recenter] derivation {Derivations} ({why}) at t={Time.realtimeSinceStartup:F2} s: reference forward " +
                  $"{Mathf.Atan2(fwdTs.x, fwdTs.z) * Mathf.Rad2Deg:F0} deg in the tracking space (world {Forward.ToString("F2")}), " +
                  $"eye {eyeTs.ToString("F2")} tracking-space, {(eyeTs.y):F2} m over the {(floorOrigin ? "floor-level" : "eye-level")} origin, " +
                  $"hand height y {HandY:F2}; left anchor {At(0.36f, -0.30f).ToString("F2")}, right anchor {At(0.36f, 0.30f).ToString("F2")}" +
                  (first ? "" : $"; the layout is carried {CarryYawDeg:F0} deg"));
        if (!first) Rederived?.Invoke();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        var go = new GameObject("GOLIATH play frame") { hideFlags = HideFlags.HideInHierarchy };
        Object.DontDestroyOnLoad(go);
        go.AddComponent<Watch>();
    }

    sealed class Watch : MonoBehaviour
    {
        float goodSince = -1f, bootAt, driftSince = -1f;
        bool hooked, recenterPending, wasOff;

        void Start() => bootAt = Time.realtimeSinceStartup;

        void OnRecentered()
        {
            recenterPending = true;
            Debug.Log($"[GOLIATH recenter] t={Time.realtimeSinceStartup:F2} s: the OS RECENTERED the tracking space: re-deriving");
        }

        void OnDestroy()
        {
            if (hooked && OVRManager.display != null) OVRManager.display.RecenteredPose -= OnRecentered;
        }

        void Update()
        {
            if (!hooked && OVRManager.display != null)
            {
                OVRManager.display.RecenteredPose += OnRecentered;
                hooked = true;
            }
            Camera cam = Camera.main;
            if (cam == null) return;
            Transform head = cam.transform;
            float now = Time.realtimeSinceStartup;
            if (Valid && !recenterPending)
            {
                // Brief 60 (the founder, seated: "too high off the floor ... the garlic is not on my left"): the frame was
                // derived once, at boot, from whatever pose the head had then. It now follows the player's ACTUAL pose:
                // the headset put back on, the head settled 25 cm higher or lower (sat down / stood up) for 3 s, or
                // facing 55 deg away from the reference for 6 s re-derive it, and the layout is carried with it.
                bool worn = OVRManager.instance == null || OVRManager.instance.isUserPresent;
                if (!worn) { wasOff = true; driftSince = -1f; return; }
                Transform ts = TS;
                Vector3 e = ts != null ? ts.InverseTransformPoint(head.position) : head.position;
                Vector3 hf = ts != null ? ts.InverseTransformDirection(head.forward) : head.forward;
                hf.y = 0f;
                float yaw = hf.sqrMagnitude > 0.05f ? Vector3.Angle(hf, fwdTs) : 0f;
                string why = wasOff ? "the headset was put back on" : null;
                if (why == null && Mathf.Abs(e.y - eyeTs.y) > 0.25f) why = $"the head settled {(e.y - eyeTs.y) * 100f:+0;-0} cm (sat down or stood up)";
                if (why == null && yaw > 55f) why = $"the player faces {yaw:F0} deg from the layout";
                if (why == null) { driftSince = -1f; return; }
                if (driftSince < 0f) driftSince = now;
                if (now - driftSince >= (wasOff ? 1.5f : why.StartsWith("the head") ? 3f : 6f))
                {
                    driftSince = -1f;
                    wasOff = false;
                    Derive(head, why);
                }
                return;
            }
            bool tracked = OVRPlugin.GetNodePositionTracked(OVRPlugin.Node.Head) && OVRPlugin.GetNodeOrientationTracked(OVRPlugin.Node.Head);
            bool present = OVRManager.instance == null || OVRManager.instance.isUserPresent;
            Transform s = TS;
            float eyeY = s != null ? s.InverseTransformPoint(head.position).y : head.position.y;
            OVRManager m = OVRManager.instance;
            bool floorLevel = m == null || m.trackingOriginType != OVRManager.TrackingOrigin.EyeLevel;
            bool good = tracked && present && Application.isFocused && (!floorLevel || eyeY >= MinEyeOverFloorM);
            if (!good) { goodSince = -1f; }
            else if (goodSince < 0f) goodSince = now;
            if (good && now - goodSince >= SettleS)
            {
                Derive(head, recenterPending ? "an OS recenter" : $"the first trustworthy head pose ({now - bootAt:F1} s after boot)");
                recenterPending = false;
            }
            else if (!Valid && now - bootAt > GiveUpS)
                Derive(head, $"no trustworthy pose in {GiveUpS:F0} s (tracked {tracked}, present {present}, focused {Application.isFocused}, " +
                             $"eye {eyeY:F2} m): the pose as it is, hand height floored");
        }
    }
}
