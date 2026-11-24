using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Kill juice, ported from web juice.ts and main.ts scoreKills: 12 particles per ghost, the shake,
/// the generated thud (deeper on a multi-kill), the floating "+10" / "+30 BANISHED" label, and the
/// score-pop curve GameManager applies to the HUD.
/// Haptics: skipped. The build is hands-only, so there is no controller to vibrate; the squash,
/// particles, shake and thud carry the kill.
/// The shake rotates the Horde root about the head by the web's px amplitude converted to an angle;
/// the headset camera is never moved.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class KillJuice : MonoBehaviour
{
    [Header("Particles (web juice.ts ParticleSystem)")]
    [SerializeField] int particlesPerKill = 12; // web: juice.ts PARTICLES_PER_KILL
    [SerializeField] float particleLifeMs = 300f; // web: juice.ts PARTICLE_LIFE_MS
    [SerializeField] int particleCapacity = 512; // web: juice.ts PARTICLE_CAPACITY
    [Tooltip("web main.ts: PlaneGeometry(0.12, 0.12)")]
    [SerializeField] float particleSize = 0.12f;
    [Tooltip("web main.ts: 0xcfffe0, opacity 0.9")]
    [SerializeField] Color particleColor = new Color(0xcf / 255f, 1f, 0xe0 / 255f, 0.9f);
    [Tooltip("web ParticleSystem.spawn: outward 1.5 + rand * 2")]
    [SerializeField] float outwardMin = 1.5f;
    [SerializeField] float outwardRange = 2f;
    [Tooltip("web ParticleSystem.spawn: up 2 + rand * 3")]
    [SerializeField] float upMin = 2f;
    [SerializeField] float upRange = 3f;
    [Tooltip("web ParticleSystem.update: vy -= 9.8 * dt")]
    [SerializeField] float gravity = 9.8f;

    [Header("Shake (web juice.ts)")]
    [SerializeField] float shakeMs = 80f; // web: juice.ts SHAKE_MS
    [SerializeField] float shakePx = 2f; // web: juice.ts SHAKE_PX
    [SerializeField] float shakePxMulti = 4f; // web: juice.ts SHAKE_PX_MULTI

    [Header("Score (web juice.ts)")]
    [SerializeField] float popMs = 150f; // web: juice.ts POP_MS
    [SerializeField] float popPeak = 1.35f; // web: juice.ts POP_PEAK
    [SerializeField] int multiKill = 3; // web: juice.ts MULTI_KILL
    [SerializeField] int pointsPerKill = 10; // web: juice.ts POINTS_PER_KILL

    [Header("Floating label (web main.ts floatText)")]
    [SerializeField] float labelPx = 26f;
    [SerializeField] float labelPxMulti = 34f;
    [SerializeField] Color labelColor = new Color32(0xe6, 0xff, 0xf0, 0xff); // #e6fff0
    [SerializeField] Color labelColorMulti = new Color32(0xff, 0xe3, 0x6b, 0xff); // #ffe36b
    [SerializeField] float labelMs = 700f;
    [Tooltip("web floatText: translate -50% to -190% = 1.4 label heights")]
    [SerializeField] float labelRise = 1.4f;
    [Tooltip("Unity-only. World units per TextMeshPro point for 3D text.")]
    [SerializeField] float tmpUnitsPerPoint = 0.1f;

    [Header("Thud (web juice.ts playThud, pitched for a 5 cm ghost: a balloon pop, not a building)")]
    [Tooltip("web THUD_HZ is 70 for a 2 m ghost; brief 19 wants 200+ Hz for 5 cm.")]
    [SerializeField] float thudHz = 300f;
    [Tooltip("web THUD_HZ_MULTI = THUD_HZ * (2 / 3), a fifth lower: 200 Hz here")]
    [SerializeField] float thudMultiRatio = 2f / 3f;
    [SerializeField] float thudGain = 0.7f; // web: juice.ts THUD_GAIN
    [SerializeField] float thudGainMulti = 1.0f; // web: juice.ts THUD_GAIN_MULTI
    [Tooltip("web THUD_S 0.12; a small thing stops ringing sooner")]
    [SerializeField] float thudS = 0.05f;
    [Tooltip("web playThud: starts at 2.5x and drops to the base pitch (0.04 s on web, 0.015 s here); stops 0.02 s after the decay")]
    [SerializeField] float thudPitchStart = 2.5f;
    [SerializeField] float thudPitchDropS = 0.015f;
    [SerializeField] float thudTailS = 0.02f;
    [Tooltip("The pop's crack: a white-noise burst this long at the start, decaying to silence.")]
    [SerializeField] float popNoiseS = 0.008f;
    [SerializeField] float popNoiseGain = 0.5f;

    [Header("Bursts (brief 31: one chunky pop per burst, never a popcorn string)")]
    [Tooltip("Kills within this long of the last one join its burst: no new sound, the label counts them up.")]
    [SerializeField] float burstWindowS = 0.1f;
    [Tooltip("A burst never runs longer than this (then the next kill pops again).")]
    [SerializeField] float burstMaxS = 0.35f;
    [Tooltip("The pop's pitch drops this much per extra ghost in the call that opens the burst (a deeper, chunkier pop).")]
    [SerializeField] float burstPitchStep = 0.07f;
    [SerializeField] float burstPitchMin = 0.6f;

    [Header("The bite (brief 31: a climber reaches the torso)")]
    [SerializeField] float squealS = 0.2f;
    [SerializeField] float squealGain = 0.45f;

    class Label
    {
        public TextMeshPro Text;
        public Vector3 Origin;
        public float Height;
        public float At;
        public Color Color;
    }

    AudioSource source;
    AudioClip thud;
    AudioClip thudMulti;
    FlickRecognizer recognizer;
    GhostFactory factory;
    FlickSweep sweep;
    Material particleMat;
    Transform[] pTf;
    Vector3[] pVel;
    float[] pAge;
    float[] pScale;
    float shakeAt = -1e9f;
    bool shakeMulti;
    float shakeK = 1f;
    GhostVoices voices;
    readonly List<Label> labels = new List<Label>();
    AudioClip squeal;
    float burstStart = -1e9f;
    float burstLast = -1e9f;
    int burstCount;
    Label burstLabel;

    public int PointsPerKill => pointsPerKill;
    public int MultiKill => multiKill;

    void Awake()
    {
        source = GetComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        recognizer = GetComponent<FlickRecognizer>();
        factory = GetComponent<GhostFactory>();
        sweep = GetComponent<FlickSweep>();
        voices = GetComponent<GhostVoices>();
        thud = MakeThud("Thud", thudHz, thudGain);
        thudMulti = MakeThud("ThudMulti", thudHz * thudMultiRatio, thudGainMulti);
        squeal = MakeSqueal();
    }

    void Start()
    {
        particleMat = new Material(factory.UnlitMaterial);
        particleMat.SetColor("_BaseColor", particleColor);
        pTf = new Transform[particleCapacity];
        pVel = new Vector3[particleCapacity];
        pAge = new float[particleCapacity];
        pScale = new float[particleCapacity];
        Transform root = new GameObject("Particles").transform;
        for (int i = 0; i < particleCapacity; i++)
        {
            GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "Particle";
            q.transform.SetParent(root, false);
            MeshRenderer mr = q.GetComponent<MeshRenderer>();
            mr.sharedMaterial = particleMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            q.SetActive(false);
            pTf[i] = q.transform;
            pAge[i] = -1f;
        }
    }

    /// <summary>Juice for ghosts a flick just killed (web scoreKills with fistKill = false). big: the
    /// fist smash's shake (brief 24), the multi-kill amplitude whatever the count.</summary>
    public void Kill(IReadOnlyList<Ghost> killed, bool big = false, float shakeScale = 1f)
    {
        if (killed.Count == 0) return;
        if (voices != null) voices.Killed(killed); // brief 27: the burst and the death gurgle, in 3D
        bool multi = killed.Count >= multiKill;
        float s = factory.WorldScale;
        float h = sweep != null ? sweep.HitCentreHeight : 1.1f;
        for (int i = 0; i < killed.Count; i++)
            SpawnParticles(killed[i].transform.position + Vector3.up * (h * s * killed[i].HeightK), killed[i].Size);
        float now = Time.unscaledTime;
        shakeAt = now;
        shakeMulti = multi || big;
        shakeK = Mathf.Max(shakeScale, 0.1f);
        // Brief 31: a kill inside a running burst joins it: no second pop, the burst's label counts up.
        bool joins = now - burstLast <= burstWindowS && now - burstStart <= burstMaxS;
        burstLast = now;
        if (joins)
        {
            burstCount += killed.Count;
            bool bm = burstCount >= multiKill;
            if (burstLabel != null && burstLabel.Text != null)
            {
                int bp = burstCount * pointsPerKill;
                burstLabel.Text.text = bm ? $"+{bp} BANISHED" : $"+{bp}";
                burstLabel.Color = bm ? labelColorMulti : labelColor;
            }
            Debug.Log($"[GOLIATH juice] t={now:F2}: {killed.Count} kill(s) join the burst ({burstCount} in {(now - burstStart) * 1000f:F0} ms), one pop");
            return;
        }
        burstStart = now;
        burstCount = killed.Count;
        source.pitch = Mathf.Max(burstPitchMin, 1f - burstPitchStep * (killed.Count - 1));
        source.PlayOneShot(multi ? thudMulti : thud);
        int pts = killed.Count * pointsPerKill;
        string label = multi ? $"+{pts} BANISHED" : $"+{pts}";
        burstLabel = FloatLabel(label, killed[0].transform.position + Vector3.up * (h * s), multi);
    }

    /// <summary>Brief 31: the bite on a life lost: a short squeal (not a kill's pop, so attacks never read as popcorn).</summary>
    public void LifeLost()
    {
        source.pitch = 1f;
        source.PlayOneShot(squeal);
    }

    /// <summary>A squeal as PCM: a reedy tone sweeping up then down with a fast vibrato and a rasp of
    /// noise, squealS long. Seeded, no files.</summary>
    AudioClip MakeSqueal()
    {
        int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        int n = Mathf.CeilToInt(squealS * sr);
        float[] data = new float[n];
        double phase = 0.0;
        System.Random noise = new System.Random(31);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float k = t / squealS;
            float f = Mathf.Lerp(900f, 1700f, Mathf.Sin(Mathf.PI * Mathf.Min(k * 1.6f, 1f))) * (1f + 0.04f * Mathf.Sin(2f * Mathf.PI * 38f * t));
            phase += 2.0 * System.Math.PI * f / sr;
            float env = Mathf.Min(k / 0.08f, 1f) * Mathf.Pow(1f - k, 1.5f);
            float tone = (float)System.Math.Sin(phase) + 0.35f * (float)System.Math.Sin(2.0 * phase) + 0.15f * (float)System.Math.Sin(3.0 * phase);
            float rasp = ((float)noise.NextDouble() * 2f - 1f) * 0.25f;
            data[i] = Mathf.Clamp((tone * 0.6f + rasp) * env * squealGain, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("Squeal", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>web juice.ts popScale: 1 -> popPeak -> 1 over popMs.</summary>
    public float PopScale(float ms)
    {
        if (ms < 0f || ms >= popMs) return 1f;
        float k = ms / popMs;
        return 1f + (popPeak - 1f) * (k < 0.5f ? k * 2f : (1f - k) * 2f);
    }

    /// <summary>TextMeshPro font size that renders `px` virtual-web-screen pixels at `depth` metres.</summary>
    public float FontSizeFor(float px, float depth)
    {
        return px * depth / recognizer.PxPerUnitAt1 / tmpUnitsPerPoint;
    }

    public TextMeshPro MakeText(string name, Transform parent, Color color, TextAlignmentOptions align, Vector2 pivot)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        TextMeshPro t = go.AddComponent<TextMeshPro>();
        t.color = color;
        t.alignment = align;
        t.fontStyle = FontStyles.Bold;
        t.overflowMode = TextOverflowModes.Overflow;
        t.rectTransform.pivot = pivot;
        t.rectTransform.sizeDelta = new Vector2(1f, 0.25f);
        t.text = "";
        return t;
    }

    /// <summary>The burst at body scale (WorldScale follows ghostHeightM, so 45 cm ghosts get a 3x burst
    /// over brief 23's) times the record's size; size, speed and gravity scale together, so the arc keeps its shape.</summary>
    void SpawnParticles(Vector3 at, float sizeK)
    {
        float s = factory.WorldScale * sizeK;
        int made = 0;
        for (int i = 0; i < particleCapacity && made < particlesPerKill; i++)
        {
            if (pAge[i] >= 0f) continue;
            float a = Random.value * Mathf.PI * 2f;
            float outward = outwardMin + Random.value * outwardRange;
            pVel[i] = new Vector3(Mathf.Cos(a) * outward, upMin + Random.value * upRange, Mathf.Sin(a) * outward) * s;
            pTf[i].position = at;
            pScale[i] = s;
            pAge[i] = 0f;
            pTf[i].gameObject.SetActive(true);
            made++;
        }
    }

    Label FloatLabel(string text, Vector3 at, bool multi)
    {
        Transform head = recognizer.Head;
        if (head == null) return null;
        float depth = Mathf.Max(Vector3.Distance(head.position, at), 0.1f);
        float px = multi ? labelPxMulti : labelPx;
        TextMeshPro t = MakeText("Kill Label", null, multi ? labelColorMulti : labelColor,
                                 TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        t.fontSize = FontSizeFor(px, depth);
        t.text = text;
        t.transform.SetPositionAndRotation(at, head.rotation);
        var l = new Label
        {
            Text = t,
            Origin = at,
            Height = px * depth / recognizer.PxPerUnitAt1,
            At = Time.unscaledTime,
            Color = multi ? labelColorMulti : labelColor,
        };
        labels.Add(l);
        return l;
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        Transform head = recognizer.Head;
        Quaternion face = head != null ? head.rotation : Quaternion.identity;

        // particles: web ParticleSystem.update, shrink to fade
        if (pTf != null)
        {
            for (int i = 0; i < particleCapacity; i++)
            {
                if (pAge[i] < 0f) continue;
                pAge[i] += dt * 1000f;
                if (pAge[i] >= particleLifeMs)
                {
                    pAge[i] = -1f;
                    pTf[i].gameObject.SetActive(false);
                    continue;
                }
                pVel[i].y -= gravity * pScale[i] * dt;
                pTf[i].position += pVel[i] * dt;
                pTf[i].rotation = face;
                pTf[i].localScale = Vector3.one * (particleSize * pScale[i] * (1f - pAge[i] / particleLifeMs));
            }
        }

        // shake: web shakeAmplitude in px, as an angle about the head
        Transform horde = factory.Horde;
        if (horde != null && head != null)
        {
            float ms = (Time.unscaledTime - shakeAt) * 1000f;
            float len = shakeMs * Mathf.Max(1f, shakeK);
            if (ms >= 0f && ms < len)
            {
                float amp = (shakeMulti ? shakePxMulti : shakePx) * shakeK * (1f - ms / len);
                float deg = amp / recognizer.PxPerUnitAt1 * Mathf.Rad2Deg;
                Quaternion q = Quaternion.Euler(Random.Range(-deg, deg), Random.Range(-deg, deg), 0f);
                Vector3 pivot = head.position;
                horde.SetPositionAndRotation(pivot - q * pivot, q);
            }
            else if (horde.rotation != Quaternion.identity || horde.position != Vector3.zero)
            {
                horde.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
        }

        // labels: rise 1.4 heights over 700 ms, ease-out, fade
        for (int i = labels.Count - 1; i >= 0; i--)
        {
            Label l = labels[i];
            float k = (Time.unscaledTime - l.At) * 1000f / labelMs;
            if (k >= 1f || l.Text == null)
            {
                if (l.Text != null) Destroy(l.Text.gameObject);
                labels.RemoveAt(i);
                continue;
            }
            float e = 1f - (1f - k) * (1f - k);
            Vector3 up = head != null ? head.up : Vector3.up;
            l.Text.transform.SetPositionAndRotation(l.Origin + up * (l.Height * labelRise * e), face);
            Color c = l.Color;
            c.a = 1f - k;
            l.Text.color = c;
        }
    }

    /// <summary>web playThud as PCM: sine, exponential pitch drop, exponential decay to 0.001, plus a short
    /// decaying noise burst on top (the pop's crack). Seeded, so every pop is the same pop. No files.</summary>
    AudioClip MakeThud(string clipName, float freq, float gain)
    {
        int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        int n = Mathf.CeilToInt((thudS + thudTailS) * sr);
        float[] data = new float[n];
        float f0 = freq * thudPitchStart;
        double phase = 0.0;
        System.Random noise = new System.Random(19);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float f = t < thudPitchDropS ? f0 * Mathf.Pow(freq / f0, t / thudPitchDropS) : freq;
            float g = t < thudS ? gain * Mathf.Pow(0.001f / gain, t / thudS) : 0.001f;
            phase += 2.0 * System.Math.PI * f / sr;
            float s = (float)System.Math.Sin(phase) * g;
            if (t < popNoiseS) s += ((float)noise.NextDouble() * 2f - 1f) * popNoiseGain * (1f - t / popNoiseS);
            data[i] = Mathf.Clamp(s, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create(clipName, n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }
}
