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
        // Brief 58: the "zero log lines" of the dead-black report were the 256 KiB logcat ring overflowing: every
        // Debug.Log carried a 5-line stack trace, so a session's boot lines were gone minutes later. Info lines carry
        // no trace now (warnings and errors keep theirs), and the boot is also written to a file the runner can pull.
        Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
        OpenFile();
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

    // ---- brief 58: the boot file (files/goliath-boot.log on the app's external storage: adb pull-able, no root) ----
    // Every line for the first 120 s, then only the [GOLIATH boot] / recenter / mode / objective / audio HEAL lines,
    // capped at 4 MB. The previous launch's file is kept as goliath-boot.prev.log.
    static System.IO.StreamWriter file;
    static readonly object fileLock = new object();
    static long written;
    static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    const float AllLinesS = 120f;
    const long CapBytes = 4L << 20;

    static void OpenFile()
    {
        try
        {
            string dir = Application.persistentDataPath;
            string path = System.IO.Path.Combine(dir, "goliath-boot.log");
            string prev = System.IO.Path.Combine(dir, "goliath-boot.prev.log");
            if (System.IO.File.Exists(path)) System.IO.File.Copy(path, prev, true);
            file = new System.IO.StreamWriter(path, false, System.Text.Encoding.UTF8) { AutoFlush = true };
            file.WriteLine($"GOLIATH boot log, {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}, {Application.version}, {SystemInfo.deviceModel}");
            Application.logMessageReceivedThreaded += OnLog;
        }
        catch (System.Exception e) { Debug.LogWarning($"[GOLIATH boot] no boot file: {e.Message}"); }
    }

    static void OnLog(string msg, string trace, LogType type)
    {
        if (file == null) return;
        float t = (float)clock.Elapsed.TotalSeconds; // thread-safe (Time.* is main-thread only)
        bool early = t < AllLinesS;
        bool key = msg.StartsWith("[GOLIATH boot]") || msg.StartsWith("[GOLIATH recenter]") || msg.StartsWith("[GOLIATH mode]") ||
                   msg.StartsWith("[GOLIATH objective]") || msg.Contains("HEAL #") || type == LogType.Exception || type == LogType.Error;
        if (!early && !key) return;
        lock (fileLock)
        {
            if (written > CapBytes) return;
            string line = $"{System.DateTime.Now:HH:mm:ss.fff} {type.ToString()[0]} {msg}";
            if (type == LogType.Exception || type == LogType.Error) line += "\n" + trace;
            try { file.WriteLine(line); written += line.Length + 1; } catch { }
        }
    }

    sealed class BootWatch : MonoBehaviour
    {
        bool firstFrame, hooked, seenFocus;
        float nextState;

        void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (!hooked)
            {
                hooked = true;
                OVRManager.TrackingLost += OnTrackingLost;
                OVRManager.TrackingAcquired += OnTrackingAcquired;
                OVRManager.HMDUnmounted += OnUnmounted;
                OVRManager.HMDMounted += OnMounted;
            }
            if (Application.isFocused) seenFocus = true;
            // brief 58: the state that decides whether the player sees anything, every 5 s for the first minute
            if (now >= nextState && now < 75f)
            {
                nextState = now + 5f;
                Camera cam = Camera.main;
                Debug.Log($"[GOLIATH boot] state t={now:F1} s: focused {Application.isFocused} (ever {seenFocus}), user present " +
                          $"{(OVRManager.instance != null && OVRManager.instance.isUserPresent)}, head tracked " +
                          $"{OVRPlugin.GetNodePositionTracked(OVRPlugin.Node.Head)}, play frame {(PlayFrame.Valid ? "derived" : "not yet")}, " +
                          $"world mode {WorldMode.On}, camera {(cam != null ? cam.clearFlags + " " + cam.backgroundColor.ToString("F2") : "NONE")}, " +
                          $"passthrough {(Object.FindFirstObjectByType<OVRPassthroughLayer>() is OVRPassthroughLayer pl ? (pl.enabled && pl.gameObject.activeInHierarchy ? "ON" : "off") : "none")}");
            }
            if (firstFrame) return;
            firstFrame = true;
            Debug.Log($"[GOLIATH boot] first frame at t={Time.realtimeSinceStartup:F2} s ({Time.realtimeSinceStartup - sceneAt:F2} s after the scene)");
        }

        void OnTrackingLost() => Debug.Log($"[GOLIATH boot] head TRACKING LOST at t={Time.realtimeSinceStartup:F2} s (the OS shows its 'Finding position' dialog; the game is behind it)");
        void OnTrackingAcquired() => Debug.Log($"[GOLIATH boot] head tracking back at t={Time.realtimeSinceStartup:F2} s");
        void OnUnmounted() => Debug.Log($"[GOLIATH boot] headset OFF the head at t={Time.realtimeSinceStartup:F2} s");
        void OnMounted() => Debug.Log($"[GOLIATH boot] headset ON the head at t={Time.realtimeSinceStartup:F2} s");

        void OnDestroy()
        {
            if (!hooked) return;
            OVRManager.TrackingLost -= OnTrackingLost;
            OVRManager.TrackingAcquired -= OnTrackingAcquired;
            OVRManager.HMDUnmounted -= OnUnmounted;
            OVRManager.HMDMounted -= OnMounted;
        }

        void OnApplicationPause(bool paused) =>
            Debug.Log($"[GOLIATH boot] {(paused ? "PAUSED" : "resumed")} at t={Time.realtimeSinceStartup:F2} s");

        void OnApplicationFocus(bool focus) =>
            Debug.Log($"[GOLIATH boot] focus {(focus ? "gained" : "LOST")} at t={Time.realtimeSinceStartup:F2} s");
    }
}
