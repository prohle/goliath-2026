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

    [Header("The bite flash (brief 67: every bite paints the view red for a beat — the drama, never a fail state (brief 44 stands))")]
    [Tooltip("The red shell around the eyes fades over this long (the founder, 2 Dec: bites should feel dangerous).")]
    [SerializeField] float biteFlashS = 0.5f;
    [SerializeField] float biteFlashAlpha = 0.45f;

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
    MeshRenderer biteShell; // brief 67: an inside-out red sphere around the head, flashed per bite
    Material biteMat;
    float biteT = -1f;
    float burstStart = -1e9f;
    float burstLast = -1e9f;
    int burstCount;
    Label burstLabel;

    // ---------------------------------------------------------------- brief 47/48: the gross juice
    // Goo (blood and ectoplasm), bone chips and a flame-soul wisp on every kill; the mosquito slap adds the fattest
    // splat: a flattened stain left where it died, a ring of goo, more bones. Pooled quads on four shared materials
    // (one SRP batch each), nothing allocated after Start.
    const int GoreCap = 256, SplatCap = 10;
    Transform[] gTf;
    Vector3[] gVel;
    float[] gAge, gLife, gScale;
    byte[] gKind; // 0 blood, 1 ectoplasm, 2 bone, 3 soul
    Transform[] sTf;
    float[] sAge, sScale;
    Material[] goreMats;
    Material splatMat;
    int gNext, sNext;
    static readonly Color[] GoreColors =
    {
        new Color(0.42f, 0.02f, 0.03f, 1f),  // old blood
        new Color(0.55f, 0.95f, 0.45f, 1f),  // ectoplasm
        new Color(0.93f, 0.89f, 0.78f, 1f),  // bone
        new Color(1.0f, 0.62f, 0.25f, 1f),   // the flame-soul
    };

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
        BuildGore(root);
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
        {
            SpawnParticles(killed[i].transform.position + Vector3.up * (h * s * killed[i].HeightK), killed[i].Size);
            Gore(killed[i].Centre, Mathf.Max(killed[i].HeightM, 0.04f), 8, 3, 1, 1f);
        }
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

    /// <summary>Brief 31: the bite on a life lost: a short squeal (not a kill's pop, so attacks never read as popcorn).
    /// Brief 67: plus a red flash around the eyes — the bite's drama; brief 44 stands (no lives, no game over).</summary>
    public void LifeLost()
    {
        source.pitch = 1f;
        source.PlayOneShot(squeal);
        BiteFlash();
    }

    /// <summary>Brief 67 (the founder, 2 Dec: "user should have blood pipe and life too… can they recover?"): the
    /// bite flashes red around the eyes for biteFlashS — feedback the bite landed, without lives or a fail state
    /// (the surge pipe drains instead, and kills pour it back). An inside-out sphere on the head, built lazily.</summary>
    void BiteFlash()
    {
        if (biteShell == null)
        {
            Transform head = factory != null ? factory.HeadTransform : null;
            if (head == null) return;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.name = "Bite Flash";
            // seen from inside: the winding flips so the shell's near half is drawn (unlit, so no normals to care about)
            Mesh inv = Instantiate(go.GetComponent<MeshFilter>().sharedMesh);
            int[] tri = inv.triangles;
            for (int i = 0; i < tri.Length; i += 3) { int t = tri[i]; tri[i] = tri[i + 2]; tri[i + 2] = t; }
            inv.triangles = tri;
            go.GetComponent<MeshFilter>().sharedMesh = inv;
            biteMat = new Material(factory.UnlitMaterial) { renderQueue = 3200 };
            biteShell = go.GetComponent<MeshRenderer>();
            biteShell.sharedMaterial = biteMat;
            biteShell.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            biteShell.receiveShadows = false;
            go.transform.SetParent(head, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one * 0.9f; // a ~45 cm shell around the eyes
            go.SetActive(false);
        }
        biteT = 0f;
        biteShell.gameObject.SetActive(true);
        biteMat.SetColor("_BaseColor", new Color(0.85f, 0.02f, 0.02f, biteFlashAlpha));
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

        // brief 67: the bite flash's fade (brief 44: drama, never a fail state)
        if (biteT >= 0f)
        {
            biteT += dt;
            float k = Mathf.Clamp01(biteT / biteFlashS);
            biteMat.SetColor("_BaseColor", new Color(0.85f, 0.02f, 0.02f, biteFlashAlpha * (1f - k)));
            if (k >= 1f) { biteT = -1f; biteShell.gameObject.SetActive(false); }
        }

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

        UpdateGore(dt, face);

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

    void BuildGore(Transform root)
    {
        goreMats = new Material[GoreColors.Length];
        for (int k = 0; k < goreMats.Length; k++)
        {
            goreMats[k] = new Material(factory.UnlitMaterial);
            goreMats[k].SetColor("_BaseColor", GoreColors[k]);
        }
        splatMat = new Material(factory.UnlitMaterial);
        splatMat.SetColor("_BaseColor", new Color(0.30f, 0.015f, 0.02f, 1f));
        gTf = new Transform[GoreCap];
        gVel = new Vector3[GoreCap];
        gAge = new float[GoreCap];
        gLife = new float[GoreCap];
        gScale = new float[GoreCap];
        gKind = new byte[GoreCap];
        for (int i = 0; i < GoreCap; i++)
        {
            GameObject q = GameObject.CreatePrimitive(i % 4 == 2 ? PrimitiveType.Cube : PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "Gore";
            q.transform.SetParent(root, false);
            MeshRenderer mr = q.GetComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            q.SetActive(false);
            gTf[i] = q.transform;
            gAge[i] = -1f;
        }
        sTf = new Transform[SplatCap];
        sAge = new float[SplatCap];
        sScale = new float[SplatCap];
        Mesh disc = SplatMesh();
        for (int i = 0; i < SplatCap; i++)
        {
            var go = new GameObject("Splat");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = disc;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = splatMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.SetActive(false);
            sTf[i] = go.transform;
            sAge[i] = -1f;
        }
    }

    /// <summary>A ragged splat: a disc with 9 uneven lobes and a few flung droplets, unit radius, facing +z.</summary>
    static Mesh SplatMesh()
    {
        var rnd = new System.Random(48);
        const int n = 36;
        var v = new List<Vector3> { Vector3.zero };
        var t = new List<int>();
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            float r = 0.62f + 0.38f * Mathf.Abs(Mathf.Sin(a * 4.5f + 0.7f)) * (0.6f + 0.4f * (float)rnd.NextDouble());
            v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
        }
        for (int i = 0; i < n; i++) { t.Add(0); t.Add(1 + (i + 1) % n); t.Add(1 + i); }
        for (int d = 0; d < 7; d++)
        {
            float a = (float)rnd.NextDouble() * Mathf.PI * 2f, r = 1.15f + 0.5f * (float)rnd.NextDouble(), s = 0.07f + 0.08f * (float)rnd.NextDouble();
            Vector3 c = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
            int b = v.Count;
            for (int k = 0; k < 6; k++) v.Add(c + new Vector3(Mathf.Cos(k * Mathf.PI / 3f) * s, Mathf.Sin(k * Mathf.PI / 3f) * s, 0f));
            for (int k = 1; k < 5; k++) { t.Add(b); t.Add(b + k + 1); t.Add(b + k); }
        }
        var m = new Mesh { name = "Splat" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    /// <summary>Brief 48, the mosquito slap: the fattest splat: a ragged stain where it died (flat on the ground
    /// under it, or facing the eye in the air), a ring of goo, bones, the soul, a wet squelch on top of the pop.</summary>
    public void Splat(IReadOnlyList<Ghost> killed)
    {
        if (sTf == null) return;
        Transform head = recognizer != null ? recognizer.Head : null;
        for (int i = 0; i < killed.Count; i++)
        {
            Ghost g = killed[i];
            float hgt = Mathf.Max(g.HeightM, 0.04f);
            Vector3 c = g.Centre;
            Gore(c, hgt, 30, 7, 2, 1.7f);
            float ground = factory.GroundBelow(c + Vector3.up * 0.02f);
            bool onGround = c.y - ground < hgt * 1.2f;
            int k = sNext;
            sNext = (sNext + 1) % SplatCap;
            Vector3 at = onGround ? new Vector3(c.x, ground + 0.002f, c.z) : c;
            Quaternion rot = onGround ? Quaternion.LookRotation(Vector3.down, Vector3.forward) * Quaternion.Euler(0f, 0f, Random.value * 360f)
                                      : (head != null ? Quaternion.LookRotation(head.position - c) : Quaternion.identity);
            sTf[k].SetPositionAndRotation(at, rot);
            sScale[k] = hgt * 0.9f;
            sAge[k] = 0f;
            sTf[k].localScale = Vector3.one * (sScale[k] * 0.3f);
            sTf[k].gameObject.SetActive(true);
            if (voices != null) voices.Play(Sfx.Squelch, c, 1f, 0.7f + 0.2f * Random.value);
        }
        Debug.Log($"[GOLIATH juice] t={Time.unscaledTime:F2}: SPLAT x{killed.Count} (the mosquito slap: stain, goo ring, bones, soul)");
    }

    /// <summary>goo blood/ectoplasm droplets, bone chips, flame-soul wisps from c, sized to a ghost of height hgt.</summary>
    void Gore(Vector3 c, float hgt, int goo, int bones, int souls, float force)
    {
        if (gTf == null) return;
        int total = goo + bones + souls;
        for (int n = 0; n < total; n++)
        {
            int i = gNext;
            gNext = (gNext + 1) % GoreCap;
            byte kind = n < goo ? (byte)(n % 3 == 0 ? 1 : 0) : n < goo + bones ? (byte)2 : (byte)3;
            Vector3 dir = Random.onUnitSphere;
            float sp = hgt * force * (kind == 3 ? 2f : 6f + 9f * Random.value);
            gVel[i] = kind == 3 ? Vector3.up * hgt * 6f + dir * hgt : new Vector3(dir.x * sp, Mathf.Abs(dir.y) * sp * 0.8f + hgt * 4f, dir.z * sp);
            gScale[i] = hgt * (kind == 2 ? 0.09f + 0.07f * Random.value : kind == 3 ? 0.35f : 0.07f + 0.1f * Random.value) * (force > 1f ? 1.3f : 1f);
            gLife[i] = kind == 3 ? 0.9f : kind == 2 ? 0.8f + 0.4f * Random.value : 0.45f + 0.35f * Random.value;
            gAge[i] = 0f;
            gKind[i] = kind;
            Transform t = gTf[i];
            t.position = c + dir * hgt * 0.15f;
            t.GetComponent<MeshRenderer>().sharedMaterial = goreMats[kind];
            t.localScale = Vector3.one * gScale[i];
            t.gameObject.SetActive(true);
        }
    }

    void UpdateGore(float dt, Quaternion face)
    {
        if (gTf == null) return;
        for (int i = 0; i < GoreCap; i++)
        {
            if (gAge[i] < 0f) continue;
            gAge[i] += dt;
            float k = gAge[i] / gLife[i];
            Transform t = gTf[i];
            if (k >= 1f)
            {
                gAge[i] = -1f;
                t.gameObject.SetActive(false);
                continue;
            }
            byte kind = gKind[i];
            if (kind == 3) gVel[i] *= 1f - 1.5f * dt; // the soul floats up and slows
            else gVel[i].y -= 9.8f * dt;
            t.position += gVel[i] * dt;
            if (kind == 2) t.rotation *= Quaternion.Euler(720f * dt, 410f * dt, 0f); // bone chips tumble
            else t.rotation = face;
            float sz = kind == 3 ? gScale[i] * Mathf.Sin(Mathf.PI * k) : gScale[i] * (k < 0.7f ? 1f : (1f - k) / 0.3f);
            if (kind <= 1) t.localScale = new Vector3(sz, sz * (1f + 0.02f * gVel[i].magnitude / Mathf.Max(gScale[i], 1e-3f)), sz); // drops stretch with speed
            else t.localScale = Vector3.one * sz;
        }
        for (int i = 0; i < SplatCap; i++)
        {
            if (sAge[i] < 0f) continue;
            sAge[i] += dt;
            float a = sAge[i];
            if (a >= 3f)
            {
                sAge[i] = -1f;
                sTf[i].gameObject.SetActive(false);
                continue;
            }
            // slams out in 60 ms, holds, then shrinks away (an opaque stain cannot fade: it soaks in)
            float grow = a < 0.06f ? Mathf.Lerp(0.3f, 1.15f, a / 0.06f) : a < 0.15f ? Mathf.Lerp(1.15f, 1f, (a - 0.06f) / 0.09f) : 1f;
            float shrink = a < 2.2f ? 1f : 1f - (a - 2.2f) / 0.8f;
            sTf[i].localScale = Vector3.one * (sScale[i] * grow * shrink);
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
