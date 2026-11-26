using System.IO;
using UnityEngine;

/// <summary>
/// Brief 36, "the founder hears nothing": the ear. Sits on the AudioListener, so OnAudioFilterRead sees the
/// app's final mix - every voice after its volume, its distance rolloff and its pan - exactly what goes to
/// the headset's speakers (before the system volume). Keeps a ring of per-buffer peaks stamped in output
/// frames, so GhostVoices can ask "how loud was the ear while that moan played" and log it in dB.
/// -e goliath_rec N (FrameStats) records the mix for N seconds to a 16-bit WAV in persistentDataPath, so a
/// human can hear the ghosts off-device (adb pull). Allocation-free on the audio thread.
/// </summary>
public class EarProbe : MonoBehaviour
{
    const int Ring = 2048;
    readonly float[] blockPeak = new float[Ring];
    readonly long[] blockEnd = new long[Ring];
    int head;
    long frames;
    int channels = 2;

    static float pendingRecS;
    float[] rec;
    int recPos;
    volatile bool recFull;
    bool recWritten;

    public static EarProbe Instance { get; private set; }
    public int Rate { get; private set; }
    /// <summary>Output frames mixed so far (the audio thread's clock).</summary>
    public long Frames => System.Threading.Interlocked.Read(ref frames);

    /// <summary>FrameStats: record the mix for seconds (starts as soon as the probe exists).</summary>
    public static void RecordFor(float seconds)
    {
        pendingRecS = Mathf.Clamp(seconds, 1f, 120f);
        if (Instance != null) Instance.StartRecording();
    }

    void Awake()
    {
        Instance = this;
        Rate = AudioSettings.outputSampleRate;
        AudioConfiguration cfg = AudioSettings.GetConfiguration();
        channels = cfg.speakerMode == AudioSpeakerMode.Mono ? 1 : 2;
        Debug.Log($"[GOLIATH voice] ear probe on the listener '{name}' at {transform.position.ToString("F2")}: " +
                  $"{Rate} Hz, dsp buffer {cfg.dspBufferSize}, {cfg.speakerMode}, AudioListener.volume {AudioListener.volume:F2}, paused {AudioListener.pause}");
        if (pendingRecS > 0f) StartRecording();
    }

    void StartRecording()
    {
        if (rec != null) return;
        recFull = false;   // brief 43: a second recording in one launch (the soak's conversation)
        recWritten = false;
        rec = new float[(int)(pendingRecS * Rate) * channels];
        recPos = 0;
        Debug.Log($"[GOLIATH voice] recording the app's mix for {pendingRecS:F0} s ({rec.Length / channels} frames)");
    }

    void OnAudioFilterRead(float[] data, int ch)
    {
        float p = 0f;
        double sq = 0;
        for (int i = 0; i < data.Length; i++)
        {
            float a = data[i] < 0f ? -data[i] : data[i];
            if (a > p) p = a;
            sq += data[i] * data[i];
        }
        if (p > secPeak) secPeak = p;
        secSq += sq;
        secN += data.Length;
        long end = frames + data.Length / Mathf.Max(ch, 1);
        int h = (head + 1) % Ring;
        blockPeak[h] = p;
        blockEnd[h] = end;
        head = h;
        System.Threading.Interlocked.Exchange(ref frames, end);
        float[] r = rec;
        if (r != null && !recFull)
        {
            channels = ch;
            int n = Mathf.Min(data.Length, r.Length - recPos);
            System.Array.Copy(data, 0, r, recPos, n);
            recPos += n;
            if (recPos >= r.Length) recFull = true;
        }
    }

    /// <summary>The loudest sample the ear heard between output frames from and to (0 when not yet mixed).</summary>
    public float PeakBetween(long from, long to)
    {
        float m = 0f;
        int h = head;
        for (int k = 0; k < Ring; k++)
        {
            int i = (h - k + Ring) % Ring;
            long e = blockEnd[i];
            if (e == 0 || e < from) break;
            if (e <= to + 2048 && blockPeak[i] > m) m = blockPeak[i];
        }
        return m;
    }

    public static string Db(float peak) => peak <= 1e-6f ? "-inf dB (SILENT)" : $"{20f * Mathf.Log10(peak):F1} dB";

    // ---------------------------------------------------------------- brief 43: the mix meter

    volatile float secPeak;
    double secSq;
    long secN;
    float nextMeter, winPeak, winMinPeak = float.MaxValue;
    long lastFrames = -1;
    int winSecs, deadSecs;

    /// <summary>Brief 43: log the final mix's peak every second (always for the first 120 s and while a soak asks).</summary>
    public static bool Verbose;

    /// <summary>Brief 43: every second, the final mix's peak and rms (the listener's OnAudioFilterRead: exactly what
    /// goes to the headset), the frames mixed, the voices sounding; a SILENT MIX while voices play is an alarm with the
    /// whole chain's state. After the first 120 s (unless Verbose) one line per 10 s: the window's loudest and quietest second.</summary>
    void Meter()
    {
        float now = Time.unscaledTime;
        if (now < nextMeter) return;
        nextMeter = now + 1f;
        float pk = secPeak;
        secPeak = 0f;
        double sq = secSq;
        long n = secN;
        secSq = 0;
        secN = 0;
        long fr = Frames;
        long dFrames = lastFrames < 0 ? fr : fr - lastFrames;
        lastFrames = fr;
        float rms = n > 0 ? (float)System.Math.Sqrt(sq / n) : 0f;
        GameManager gm = GetComponentInParent<GameManager>() ?? FindAnyObjectByType<GameManager>();
        GhostVoices gv = FindAnyObjectByType<GhostVoices>();
        int sounding = gv != null ? gv.Sounding : 0;
        deadSecs = dFrames <= 0 ? deadSecs + 1 : 0;
        if (deadSecs == 2)
            Debug.Log($"[GOLIATH audio] t={now:F1}: the mixer pulled NO frames for 2 s (the output stream stopped; app focus {Application.isFocused})");
        if (sounding > 0 && pk < 3e-4f && !AudioListener.pause && !GameManager.Paused)
            Debug.Log($"[GOLIATH audio] t={now:F1}: SILENT MIX while {sounding} voice(s) play: peak {Db(pk)}, " +
                      $"{(gm != null ? gm.AudioState() : "no game")}, listener enabled {(GetComponent<AudioListener>() != null && GetComponent<AudioListener>().enabled)}");
        bool loud = Verbose || now < 120f;
        winPeak = Mathf.Max(winPeak, pk);
        winMinPeak = Mathf.Min(winMinPeak, pk);
        winSecs++;
        if (loud || winSecs >= 10)
        {
            Debug.Log($"[GOLIATH audio] mix t={now:F1}: peak {Db(loud ? pk : winPeak)}{(loud ? "" : $" (quietest second {Db(winMinPeak)}, over {winSecs} s)")}, " +
                      $"rms {Db(rms)}, +{dFrames} frames, {sounding} voice(s) sounding, {(gm != null ? gm.AudioState() : "")}");
            winPeak = 0f;
            winMinPeak = float.MaxValue;
            winSecs = 0;
        }
    }

    void Update()
    {
        Meter();
        if (!recFull || recWritten) return;
        recWritten = true;
        string path = Path.Combine(Application.persistentDataPath, $"goliath-ear-{System.DateTime.Now:yyyyMMdd-HHmmss}.wav");
        try
        {
            WriteWav(path, rec, channels, Rate);
            float pk = 0f;
            double sq = 0;
            for (int i = 0; i < rec.Length; i++)
            {
                float a = Mathf.Abs(rec[i]);
                if (a > pk) pk = a;
                sq += rec[i] * rec[i];
            }
            Debug.Log($"[GOLIATH voice] RECORDED the app's mix: {path} ({rec.Length / channels / (float)Rate:F0} s, peak {Db(pk)}, " +
                      $"rms {Db((float)System.Math.Sqrt(sq / rec.Length))})");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[GOLIATH voice] recording failed: " + e.Message);
        }
        rec = null;
    }

    static void WriteWav(string path, float[] s, int ch, int rate)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = s.Length * 2;
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + bytes);
            w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16);
            w.Write((short)1);
            w.Write((short)ch);
            w.Write(rate);
            w.Write(rate * ch * 2);
            w.Write((short)(ch * 2));
            w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            w.Write(bytes);
            for (int i = 0; i < s.Length; i++) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s[i] * 32767f), -32768, 32767));
        }
    }
}
