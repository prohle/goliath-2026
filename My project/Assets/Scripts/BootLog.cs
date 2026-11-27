using UnityEngine;

/// <summary>
/// Brief 54: the boot is loud. The engine logs "[GOLIATH boot]" before its first scene loads, again when the scene is
/// live, and on every pause / focus change, so a stalled boot (a process stopped before its scene, behind a system
/// dialog or a sleeping headset) shows in logcat instead of as silence. Self-registering: no scene wiring.
/// </summary>
public static class BootLog
{
    static float sceneAt = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void BeforeScene()
    {
        Debug.Log($"[GOLIATH boot] engine up at t={Time.realtimeSinceStartup:F2} s: loading the scene " +
                  $"(focused {Application.isFocused}, {SystemInfo.processorCount} cores, {SystemInfo.systemMemorySize} MB)");
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AfterScene()
    {
        sceneAt = Time.realtimeSinceStartup;
        Debug.Log($"[GOLIATH boot] scene live at t={sceneAt:F2} s: " +
                  $"{UnityEngine.SceneManagement.SceneManager.GetActiveScene().name}, focused {Application.isFocused}");
        var go = new GameObject("GOLIATH boot watch") { hideFlags = HideFlags.HideInHierarchy };
        Object.DontDestroyOnLoad(go);
        go.AddComponent<BootWatch>();
    }

    sealed class BootWatch : MonoBehaviour
    {
        bool firstFrame;

        void Update()
        {
            if (firstFrame) return;
            firstFrame = true;
            Debug.Log($"[GOLIATH boot] first frame at t={Time.realtimeSinceStartup:F2} s ({Time.realtimeSinceStartup - sceneAt:F2} s after the scene)");
        }

        void OnApplicationPause(bool paused) =>
            Debug.Log($"[GOLIATH boot] {(paused ? "PAUSED" : "resumed")} at t={Time.realtimeSinceStartup:F2} s");

        void OnApplicationFocus(bool focus) =>
            Debug.Log($"[GOLIATH boot] focus {(focus ? "gained" : "LOST")} at t={Time.realtimeSinceStartup:F2} s");
    }
}
