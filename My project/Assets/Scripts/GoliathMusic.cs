using UnityEngine;

/// <summary>
/// Brief 57, the background music and the boot sting, synthesised on the audio thread (OnAudioFilterRead: no clip in
/// memory, nothing loaded, no hitch, never the same bar twice).
/// - The horror bed (the founder: "no background music"): wind (two band-passed noise lines, one per ear, swept by slow
///   gusts), a distant drone (harmonics a Quest speaker can carry: no sub-bass the speakers drop) and sparse chimes through
///   a short stereo echo. Distinct per mode: the ROOM bed is a thin draught, an A-minor drone and music-box chimes; the
///   CATHEDRAL bed is deeper, a D-minor organ drone and slow church bells. The two crossfade over ~2 s on a mode change.
///   Gain = GoliathAudio's MUSIC slider x a duck under the voices (main thread, smoothed here).
/// - The boot sting: one deep church-bell toll (hum 98 Hz, nominal 392 Hz, eight partials, a 20 ms strike), at about
///   -1 dBFS before the listener's master: loud and unmissable, never under the MUSIC slider.
/// Allocation-free on the audio thread. GoliathAudio owns the AudioSource this sits on.
/// </summary>
public class GoliathMusic : MonoBehaviour
{
    const int Table = 4096;
    static float[] sine;

    float rate = 48000f;
    // main thread -> audio thread
    volatile float gainTarget;
    volatile float presenceTarget = 1f;
    float presence = 1f;
    volatile float modeTarget; // 0 room, 1 cathedral
    volatile int stingRequests;
    int stingsDone;
    // audio thread -> main thread
    public float LastPeak { get; private set; }
    public long Blocks { get; private set; }

    float gain, mode;
    uint rng = 0x9E3779B9u;
    double t;

    // wind: two Chamberlin state-variable band-passes (left, right)
    float lowL, bandL, lowR, bandR, fWind = 0.05f, qWind = 0.6f;
    int coefIn;

    // drone voices: room (A minor) and cathedral (D minor), each with three harmonics
    static readonly float[] RoomHz = { 110f, 164.81f, 220.4f };
    static readonly float[] HallHz = { 73.42f, 110f, 146.83f, 174.61f };
    readonly float[] roomPh = new float[3 * 3];
    readonly float[] hallPh = new float[4 * 3];

    // chimes
    struct Chime { public float F, Amp, Tau, Age, Pan; public bool On; public bool Bell; }
    readonly Chime[] chimes = new Chime[4];
    readonly float[] chimePh = new float[4 * 5];
    float nextChime = 3f;
    static readonly float[] RoomChimeHz = { 880f, 1046.5f, 1174.66f, 1318.51f, 1567.98f };
    static readonly float[] HallChimeHz = { 220f, 261.63f, 293.66f, 329.63f, 392f };
    static readonly float[] BoxRatio = { 1f, 2f, 2.76f, 5.4f, 8.9f };
    static readonly float[] BoxAmp = { 1f, 0.45f, 0.3f, 0.12f, 0.05f };
    static readonly float[] BellRatio = { 0.5f, 1f, 1.19f, 1.5f, 2f };
    static readonly float[] BellAmp = { 0.6f, 1f, 0.55f, 0.35f, 0.5f };

    // echo on the chimes
    float[] dl, dr;
    int di;

    // the sting: a deep bell toll
    static readonly float[] StingRatio = { 0.5f, 1f, 1.19f, 1.5f, 2f, 2.5f, 3f, 4.2f };
    static readonly float[] StingAmp = { 0.55f, 0.9f, 0.6f, 0.35f, 0.75f, 0.25f, 0.2f, 0.12f };
    static readonly float[] StingTau = { 7f, 5f, 3.5f, 3f, 2.6f, 1.6f, 1.2f, 0.8f };
    const float StingHz = 196f;
    readonly float[] stingPh = new float[8];
    float stingAge = -1f;

    /// <summary>Main thread: the bed's gain (the MUSIC slider x the voice duck), 0..1.</summary>
    public void SetGain(float g) => gainTarget = Mathf.Clamp01(g);
    /// <summary>Main thread: 0 the room's bed, 1 the cathedral's.</summary>
    public void SetGameplayPresence(bool playing) => presenceTarget = playing ? 2f : 1f;
    public void SetMode(bool cathedral) => modeTarget = cathedral ? 1f : 0f;
    /// <summary>Main thread: ring the toll now.</summary>
    public void Sting() => stingRequests++;

    void Awake()
    {
        rate = Mathf.Max(8000, AudioSettings.outputSampleRate);
        if (sine == null)
        {
            var s = new float[Table + 1];
            for (int i = 0; i <= Table; i++) s[i] = Mathf.Sin(i * 2f * Mathf.PI / Table);
            sine = s;
        }
        int n = Mathf.CeilToInt(0.4f * rate);
        dl = new float[n];
        dr = new float[n];
        mode = modeTarget;
    }

    /// <summary>Brief 57: after AudioSettings.Reset the output rate may differ; the echo lines are rebuilt for it.</summary>
    public void Rebuild()
    {
        float r = Mathf.Max(8000, AudioSettings.outputSampleRate);
        if (Mathf.Abs(r - rate) < 1f) return;
        int n = Mathf.CeilToInt(0.4f * r);
        var a = new float[n];
        var b = new float[n];
        dl = a;
        dr = b;
        di = 0;
        rate = r;
    }

    static float Sin(float phase01)
    {
        float x = phase01 - Mathf.Floor(phase01);
        float p = x * Table;
        int i = (int)p;
        float f = p - i;
        return sine[i] + (sine[i + 1] - sine[i]) * f;
    }

    float Noise()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 8388608f - 1f;
    }

    float Rand01()
    {
        rng ^= rng << 13;
        rng ^= rng >> 17;
        rng ^= rng << 5;
        return (rng & 0xFFFFFF) / 16777216f;
    }

    void StartChime()
    {
        for (int c = 0; c < chimes.Length; c++)
        {
            if (chimes[c].On) continue;
            bool bell = mode > 0.5f;
            float[] set = bell ? HallChimeHz : RoomChimeHz;
            chimes[c] = new Chime
            {
                On = true,
                Bell = bell,
                F = set[(int)(Rand01() * set.Length) % set.Length] * (Rand01() < 0.25f ? 0.5f : 1f),
                Amp = bell ? 0.11f : 0.07f,
                Tau = bell ? 3.2f : 1.1f,
                Age = 0f,
                Pan = Rand01() * 1.6f - 0.8f,
            };
            for (int k = 0; k < 5; k++) chimePh[c * 5 + k] = Rand01();
            return;
        }
    }

    void OnAudioFilterRead(float[] data, int ch)
    {
        if (sine == null || dl == null) return;
        if (stingRequests != stingsDone)
        {
            stingsDone = stingRequests;
            stingAge = 0f;
            for (int k = 0; k < stingPh.Length; k++) stingPh[k] = 0f;
        }
        int n = data.Length / Mathf.Max(ch, 1);
        float dt = 1f / rate;
        float gk = 1f - Mathf.Exp(-dt / 0.08f);
        float mk = 1f - Mathf.Exp(-dt / 0.9f);
        float peak = 0f;
        float[] eL = dl, eR = dr; // Rebuild (main thread) may swap the lines mid-block: one consistent pair per block
        int dlen = Mathf.Min(eL.Length, eR.Length);
        if (di >= dlen) di = 0;
        int tapL = Mathf.Min(dlen - 1, (int)(0.29f * rate)), tapR = Mathf.Min(dlen - 1, (int)(0.37f * rate));
        for (int i = 0; i < n; i++)
        {
            gain += (gainTarget - gain) * gk;
            presence += (presenceTarget - presence) * gk;
            mode += (modeTarget - mode) * mk;
            float tt = (float)t;
            // ---- wind: gusts sweep the band and the level
            if (--coefIn <= 0)
            {
                coefIn = 64;
                float sweep = 0.5f + 0.5f * Mathf.Sin(tt * 0.31f) * Mathf.Sin(tt * 0.173f + 1.3f);
                float fc = Mathf.Lerp(Mathf.Lerp(420f, 260f, mode), Mathf.Lerp(1100f, 640f, mode), sweep);
                fWind = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(fc, rate * 0.2f) / rate);
                qWind = Mathf.Lerp(0.9f, 0.45f, sweep); // the gust whistles (a narrower band) as it rises
            }
            float gust = 0.35f + 0.65f * Mathf.Clamp01(0.5f + 0.5f * Mathf.Sin(tt * 0.27f) * Mathf.Sin(tt * 0.113f + 0.7f) + 0.25f * Mathf.Sin(tt * 0.71f));
            float nl = Noise(), nr = Noise();
            lowL += fWind * bandL; float hiL = nl - lowL - qWind * bandL; bandL += fWind * hiL;
            lowR += fWind * bandR; float hiR = nr - lowR - qWind * bandR; bandR += fWind * hiR;
            float windAmp = Mathf.Lerp(0.16f, 0.2f, mode) * gust;
            float wl = bandL * windAmp, wr = bandR * windAmp;

            // ---- the drone: slow breathing, three harmonics per voice
            float breath = 0.6f + 0.4f * Mathf.Sin(tt * 0.44f);
            float drone = 0f;
            float roomW = 1f - mode, hallW = mode;
            if (roomW > 0.001f)
                for (int v = 0; v < RoomHz.Length; v++)
                {
                    float f = RoomHz[v] * (1f + 0.002f * Mathf.Sin(tt * (0.21f + 0.07f * v)));
                    float s = 0f;
                    for (int h = 0; h < 3; h++)
                    {
                        int idx = v * 3 + h;
                        roomPh[idx] += f * (h + 1) * dt;
                        if (roomPh[idx] > 1f) roomPh[idx] -= 1f;
                        s += Sin(roomPh[idx]) * (h == 0 ? 1f : h == 1 ? 0.45f : 0.22f);
                    }
                    drone += s * roomW * (v == 0 ? 0.03f : 0.022f);
                }
            if (hallW > 0.001f)
                for (int v = 0; v < HallHz.Length; v++)
                {
                    float f = HallHz[v] * (1f + 0.0015f * Mathf.Sin(tt * (0.17f + 0.05f * v)));
                    float s = 0f;
                    for (int h = 0; h < 3; h++)
                    {
                        int idx = v * 3 + h;
                        hallPh[idx] += f * (h + 1) * dt;
                        if (hallPh[idx] > 1f) hallPh[idx] -= 1f;
                        s += Sin(hallPh[idx]) * (h == 0 ? 0.8f : h == 1 ? 0.6f : 0.35f);
                    }
                    // the minor third (F) swells in and out: the gothic colour
                    float w = v == 3 ? 0.5f + 0.5f * Mathf.Sin(tt * 0.09f) : 1f;
                    drone += s * hallW * w * 0.026f;
                }
            drone *= breath;

            // ---- chimes, sparse, through the echo
            nextChime -= dt;
            if (nextChime <= 0f)
            {
                StartChime();
                nextChime = mode > 0.5f ? 7f + 8f * Rand01() : 5f + 7f * Rand01();
            }
            float cl = 0f, cr = 0f;
            for (int c = 0; c < chimes.Length; c++)
            {
                if (!chimes[c].On) continue;
                Chime k = chimes[c];
                k.Age += dt;
                float env = Mathf.Exp(-k.Age / k.Tau) * Mathf.Min(1f, k.Age * 400f);
                if (env < 0.0005f) { k.On = false; chimes[c] = k; continue; }
                float[] ratio = k.Bell ? BellRatio : BoxRatio;
                float[] amp = k.Bell ? BellAmp : BoxAmp;
                float s = 0f;
                for (int p = 0; p < 5; p++)
                {
                    int idx = c * 5 + p;
                    chimePh[idx] += k.F * ratio[p] * dt;
                    if (chimePh[idx] > 1f) chimePh[idx] -= 1f;
                    float pe = p >= 3 ? Mathf.Exp(-k.Age * 3f) : 1f; // the upper partials die first
                    s += Sin(chimePh[idx]) * amp[p] * pe;
                }
                s *= env * k.Amp;
                cl += s * (1f - k.Pan) * 0.5f;
                cr += s * (1f + k.Pan) * 0.5f;
                chimes[c] = k;
            }
            int rl = di - tapL; if (rl < 0) rl += dlen;
            int rr = di - tapR; if (rr < 0) rr += dlen;
            float el = eL[rl], er = eR[rr];
            eL[di] = cl + er * 0.42f; // cross-fed: the echo walks across the head
            eR[di] = cr + el * 0.42f;
            if (++di >= dlen) di = 0;
            float bedL = (wl + drone + cl + el * 0.55f) * gain;
            float bedR = (wr + drone + cr + er * 0.55f) * gain;

            // ---- the sting (not under the MUSIC slider)
            float st = 0f;
            if (stingAge >= 0f)
            {
                for (int p = 0; p < 8; p++)
                {
                    stingPh[p] += StingHz * StingRatio[p] * dt;
                    if (stingPh[p] > 1f) stingPh[p] -= 1f;
                    st += Sin(stingPh[p]) * StingAmp[p] * Mathf.Exp(-stingAge / StingTau[p]);
                }
                st *= 0.24f * Mathf.Min(1f, stingAge * 600f); // brief 58: tamed 3.5 dB (57's peaked 0 dBFS over the first narration)
                if (stingAge < 0.02f) st += Noise() * 0.24f * (1f - stingAge / 0.02f); // the clapper's strike
                stingAge += dt;
                if (stingAge > 9f) stingAge = -1f;
            }
            float L = bedL * presence + st, R = bedR * presence + st;
            L = L > 0.98f ? 0.98f : L < -0.98f ? -0.98f : L;
            R = R > 0.98f ? 0.98f : R < -0.98f ? -0.98f : R;
            if (ch >= 2)
            {
                data[i * ch] += L;
                data[i * ch + 1] += R;
                for (int c = 2; c < ch; c++) data[i * ch + c] += 0.5f * (L + R);
            }
            else data[i] += 0.5f * (L + R);
            float a = L < 0f ? -L : L;
            if (a > peak) peak = a;
            t += dt;
        }
        LastPeak = Mathf.Max(peak, LastPeak * 0.9f);
        Blocks++;
    }
}
