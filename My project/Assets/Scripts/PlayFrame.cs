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
            float eyeY = Origin.y;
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

    [System.Serializable]
    sealed class SavedEquipment { public Vector3 position; public Vector3 forward; }
    static bool equipmentReady, startupRecenterPending;
    static Vector3 equipmentOrigin, equipmentForward;
    public static Vector3 EquipmentForward => equipmentReady ? equipmentForward : Forward;

    public static bool TryEquipmentAt(float ahead, float side, float up, out Vector3 point)
    {
        point = default;
        if (!Valid || startupRecenterPending || StoryMode.Opening) return false;
        if (!equipmentReady) {
            var room = Object.FindFirstObjectByType<RoomScene>();
            if (room != null && !room.Resolved) return false;
            equipmentOrigin = At(0f, 0f);
            equipmentForward = Forward;
            if (room != null && room.TryEquipmentRoomReference(out string id, out Pose reference)) {
                string key = "goliath_equipment_room_v2_" + id;
                if (PlayerPrefs.HasKey(key)) {
                    try {
                        var saved = JsonUtility.FromJson<SavedEquipment>(PlayerPrefs.GetString(key));
                        if (saved != null && saved.forward.sqrMagnitude > 0.5f) {
                            Vector3 restoredOrigin = reference.position + reference.rotation * saved.position;
                            Vector3 restoredForward = Vector3.ProjectOnPlane(reference.rotation * saved.forward, Vector3.up);
                            // A recognized room can relocalize its floor frame or be entered from another seat.
                            // Never restore equipment outside the current seated play area.
                            Vector3 offset = restoredOrigin - equipmentOrigin;
                            bool reachable = Vector3.ProjectOnPlane(offset, Vector3.up).sqrMagnitude <= 0.35f * 0.35f
                                && Mathf.Abs(offset.y) <= 0.20f
                                && restoredForward.sqrMagnitude > 0.5f
                                && Vector3.Angle(restoredForward, equipmentForward) <= 30f;
                            if (reachable) {
                                equipmentOrigin = restoredOrigin;
                                equipmentForward = restoredForward.normalized;
                                Debug.Log("[GOLIATH layout] restored equipment from saved room " + id);
                            } else {
                                Debug.Log("[GOLIATH layout] saved room placement is outside seated reach; replacing it with the current stable play frame");
                            }
                        }
                    } catch (System.Exception e) { Debug.LogWarning("[GOLIATH layout] invalid saved layout: " + e.Message); }
                }
                Quaternion inverse = Quaternion.Inverse(reference.rotation);
                var state = new SavedEquipment {
                    position = inverse * (equipmentOrigin - reference.position),
                    forward = inverse * equipmentForward
                };
                PlayerPrefs.SetString(key, JsonUtility.ToJson(state));
                PlayerPrefs.Save();
            }
            equipmentForward.y = 0f;
            equipmentForward.Normalize();
            equipmentReady = true;
            Debug.Log($"[GOLIATH layout] fixed shared equipment origin {equipmentOrigin:F3}, forward {equipmentForward:F3}");
        }
        point = equipmentOrigin + equipmentForward * ahead
            + Vector3.Cross(Vector3.up, equipmentForward) * side + Vector3.up * up;
        return true;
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
        float goodSince = -1f, bootAt, lastRecenterAt = -100f;
        bool hooked, recenterPending, wasOff;

        void Start() => bootAt = Time.realtimeSinceStartup;

        void OnRecentered()
        {
            if (equipmentReady) return;
            recenterPending = true;
            startupRecenterPending = true;
            lastRecenterAt = Time.realtimeSinceStartup;
            goodSince = -1f;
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
            if (Valid && !startupRecenterPending) return;
            var rig = Object.FindFirstObjectByType<OVRCameraRig>();
            Transform head = rig != null ? rig.centerEyeAnchor : Camera.main != null ? Camera.main.transform : null;
            if (head == null) return;
            float now = Time.realtimeSinceStartup;
            bool tracked = OVRPlugin.GetNodePositionTracked(OVRPlugin.Node.Head) && OVRPlugin.GetNodeOrientationTracked(OVRPlugin.Node.Head);
            bool present = OVRManager.instance == null || OVRManager.instance.isUserPresent;
            Transform s = TS;
            float eyeY = s != null ? s.InverseTransformPoint(head.position).y : head.position.y;
            OVRManager m = OVRManager.instance;
            bool floorLevel = m == null || m.trackingOriginType != OVRManager.TrackingOrigin.EyeLevel;
            bool good = now - lastRecenterAt >= 2f && tracked && present && Application.isFocused && (!floorLevel || eyeY >= MinEyeOverFloorM);
            if (!good) { goodSince = -1f; }
            else if (goodSince < 0f) goodSince = now;
            if (good && now - goodSince >= SettleS)
            {
                Derive(head, recenterPending ? "an OS recenter" : $"the first trustworthy head pose ({now - bootAt:F1} s after boot)");
                recenterPending = false;
                startupRecenterPending = false;
            }
            // Never lock a seated layout from an unworn or untracked headset, even after a long launch.

        }
    }
}
