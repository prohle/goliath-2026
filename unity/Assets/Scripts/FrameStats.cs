using UnityEngine;

/// <summary>
/// Brief 26, "high frame rate 90 Hz real": every logEveryS a "[GOLIATH fps]" logcat line with the
/// measured frame times over that stretch (from Time.unscaledDeltaTime: mean, worst, frames over the
/// 90 Hz budget + 10%), the runtime's own numbers where it has them (OVRPlugin perf metrics: app CPU
/// and GPU time, GPU utilisation, compositor dropped frames, the app frame rate) and the load (live
/// ghosts). Allocation-free per frame; the log line itself allocates once per logEveryS.
/// </summary>
[RequireComponent(typeof(GhostFactory))]
public class FrameStats : MonoBehaviour
{
    [SerializeField] float logEveryS = 5f;
    [SerializeField] float targetHz = 90f;

    GhostFactory factory;
    float since;
    int frames;
    float sumMs;
    float worstMs;
    int slow;
    int lastDropped = -1;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
    }

    /// <summary>The soak: `adb shell am start -n ... -e goliath_soak 8` plays wave 8 with endless lives.</summary>
    void Start()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
            {
                string v = intent.Call<string>("getStringExtra", "goliath_soak");
                if (!string.IsNullOrEmpty(v) && int.TryParse(v, out int wave) && wave > 0)
                {
                    GameManager game = GetComponent<GameManager>();
                    if (game != null) game.Soak(wave);
                }
                // Brief 31: -e goliath_hold 60 (a synthetic hold soak), -e goliath_show 1 (habitat showcase in view)
                string hold = intent.Call<string>("getStringExtra", "goliath_hold");
                if (!string.IsNullOrEmpty(hold) && float.TryParse(hold, out float holdS) && holdS > 0f)
                {
                    GhostGrab grab = GetComponent<GhostGrab>();
                    if (grab != null) grab.SoakHold(holdS);
                }
                string show = intent.Call<string>("getStringExtra", "goliath_show");
                if (!string.IsNullOrEmpty(show)) StartCoroutine(Show());
            }
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[GOLIATH fps] soak extra unreadable: " + e.Message);
        }
#endif
    }

    System.Collections.IEnumerator Show()
    {
        yield return new WaitForSeconds(4f); // the room is read and the head is tracked
        WaveManager w = GetComponent<WaveManager>();
        if (w != null) w.Showcase();
    }

    void Update()
    {
        float ms = Time.unscaledDeltaTime * 1000f;
        frames++;
        sumMs += ms;
        if (ms > worstMs) worstMs = ms;
        if (ms > 1100f / targetHz) slow++;
        since += Time.unscaledDeltaTime;
        if (since < logEveryS) return;
        Log();
        since = 0f;
        frames = 0;
        sumMs = 0f;
        worstMs = 0f;
        slow = 0;
    }

    void Log()
    {
        float mean = frames > 0 ? sumMs / frames : 0f;
        string ovr = "";
#if UNITY_ANDROID && !UNITY_EDITOR
        float? cpu = OVRPlugin.GetPerfMetricsFloat(OVRPlugin.PerfMetrics.App_CpuTime_Float);
        float? gpu = OVRPlugin.GetPerfMetricsFloat(OVRPlugin.PerfMetrics.App_GpuTime_Float);
        float? util = OVRPlugin.GetPerfMetricsFloat(OVRPlugin.PerfMetrics.System_GpuUtilPercentage_Float);
        int? dropped = OVRPlugin.GetPerfMetricsInt(OVRPlugin.PerfMetrics.Compositor_DroppedFrameCount_Int);
        int droppedNow = dropped.HasValue && lastDropped >= 0 ? dropped.Value - lastDropped : -1;
        if (dropped.HasValue) lastDropped = dropped.Value;
        float appHz = OVRPlugin.GetAppFramerate();
        float displayHz = OVRManager.display != null ? OVRManager.display.displayFrequency : 0f;
        ovr = $", ovr app cpu {Ms(cpu)} gpu {Ms(gpu)} gpu util {(util.HasValue ? util.Value.ToString("F0") + "%" : "n/a")}, " +
              $"compositor dropped {(droppedNow >= 0 ? droppedNow.ToString() : "n/a")}, app {appHz:F1} fps, display {displayHz:F0} Hz, " +
              $"eye scale {UnityEngine.XR.XRSettings.eyeTextureResolutionScale:F2} " +
              $"({UnityEngine.XR.XRSettings.eyeTextureWidth}x{UnityEngine.XR.XRSettings.eyeTextureHeight})";
#endif
        Debug.Log($"[GOLIATH fps] {frames / Mathf.Max(since, 1e-3f):F1} fps over {since:F1} s: mean {mean:F2} ms, worst {worstMs:F2} ms, " +
                  $"{slow}/{frames} over {1100f / targetHz:F1} ms, live {factory.Live.Count}{ovr}");
    }

    /// <summary>OVR reports seconds on some runtimes and ms on others; show ms either way.</summary>
    static string Ms(float? v)
    {
        if (!v.HasValue) return "n/a";
        float x = v.Value;
        if (x > 0f && x < 1f) x *= 1000f;
        return x.ToString("F2") + " ms";
    }
}
