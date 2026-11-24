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
        rec = new float[(int)(pendingRecS * Rate) * channels];
        recPos = 0;
        Debug.Log($"[GOLIATH voice] recording the app's mix for {pendingRecS:F0} s ({rec.Length / channels} frames)");
    }

    void OnAudioFilterRead(float[] data, int ch)
    {
        float p = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float a = data[i] < 0f ? -data[i] : data[i];
            if (a > p) p = a;
        }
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

    void Update()
    {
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
