using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 26, the riser's hole: a procedural dirt mound (no asset) that bulges out of the floor, holds
/// while the ghost climbs out of its dark pit, then settles and fades. One shared mesh, unit radius, two
/// slots: the dirt (vertex-coloured: clods, a dark throat, a few wet red-brown streaks; drawn with the
/// creatures' vertex-colour material) and the pit floor (black, the void material). 20 segments x 6
/// rings + a 20-triangle pit: 260 triangles. The pit is shallow (1.2 lip heights) so it never shows
/// through the real floor from a standing eye. Pooled by GhostFactory.
/// </summary>
public class GraveMound : MonoBehaviour
{
    const int Segments = 20;
    const float PitY = -1.2f;
    const float HoleR = 0.38f;

    static Mesh shared;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    static readonly int GlowColorId = Shader.PropertyToID("_GlowColor");
    static readonly int ClipYId = Shader.PropertyToID("_ClipY");

    MeshRenderer mr;
    MaterialPropertyBlock block;
    float radius;
    float height;
    float bulgeS;
    float holdS;
    float t = -1f;
    float lastAlpha = -1f;

    const float SettleS = 0.9f;
    Clods clods;
    bool burst;

    public bool Playing => t >= 0f;

    public static GraveMound Create(Transform parent, Material dirt, Material pit)
    {
        var go = new GameObject("Grave Mound");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = Shared();
        var m = go.AddComponent<GraveMound>();
        m.mr = go.AddComponent<MeshRenderer>();
        m.mr.sharedMaterials = new[] { dirt, pit };
        m.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        m.mr.receiveShadows = false;
        m.block = new MaterialPropertyBlock();
        m.clods = new Clods(parent, pit);
        go.SetActive(false);
        return m;
    }

    /// <summary>Bulge at a Horde-local floor point: bulgeS up, hold holdS (the rise), then settle.</summary>
    public void Play(Vector3 at, float radiusM, float heightM, float bulge, float hold)
    {
        radius = radiusM;
        height = heightM;
        bulgeS = Mathf.Max(bulge, 0.05f);
        holdS = hold;
        t = 0f;
        lastAlpha = -1f;
        transform.localPosition = at + Vector3.up * 0.002f; // over the floor, no z-fight
        transform.localRotation = Quaternion.Euler(0f, at.x * 997f % 360f, 0f); // each hole its own lumps
        transform.localScale = new Vector3(radius, 1e-4f, radius);
        gameObject.SetActive(true);
        Paint(1f);
        burst = false;
        clods.Crumble(at); // brief 35: the earth groans as it bulges
    }

    void Update()
    {
        if (t < 0f) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        t += dt;
        clods.Tick(dt);
        if (!burst && t >= bulgeS * 0.7f)
        {
            burst = true; // brief 35: the lip breaks and the dirt flies
            clods.Burst(transform.localPosition, Vector3.up, radius);
        }
        float y, xz = 1f, alpha = 1f;
        if (t < bulgeS)
        {
            float k = t / bulgeS;
            float c = 1.9f; // easeOutBack: it heaves past full, then sags
            float e = 1f + (c + 1f) * Mathf.Pow(k - 1f, 3f) + c * Mathf.Pow(k - 1f, 2f);
            y = e;
            xz = 1f + 0.05f * Mathf.Sin(t * 47f) * (1f - k);
        }
        else if (t < bulgeS + holdS)
        {
            float k = (t - bulgeS) / holdS;
            y = 1f + 0.08f * Mathf.Sin(k * Mathf.PI) ; // the body pushing through lifts the lip
            xz = 1f + 0.02f * Mathf.Sin(t * 31f);
        }
        else
        {
            float k = (t - bulgeS - holdS) / SettleS;
            if (k >= 1f && !clods.Flying)
            {
                t = -1f;
                gameObject.SetActive(false);
                return;
            }
            k = Mathf.Min(k, 1f);
            y = 1f - 0.4f * k;
            alpha = 1f - k * k;
        }
        transform.localScale = new Vector3(radius * xz, Mathf.Max(height * y, 1e-4f), radius * xz);
        Paint(alpha);
    }

    void Paint(float alpha)
    {
        if (alpha == lastAlpha) return;
        lastAlpha = alpha;
        block.Clear();
        block.SetColor(BaseColorId, new Color(1f, 1f, 1f, alpha));
        block.SetColor(EmissionColorId, new Color(0.015f, 0.01f, 0.008f, 1f));
        block.SetColor(GlowColorId, Color.black);
        block.SetFloat(ClipYId, -1000f);
        mr.SetPropertyBlock(block, 0);
        block.Clear();
        block.SetColor(BaseColorId, new Color(0f, 0f, 0f, alpha));
        mr.SetPropertyBlock(block, 1);
    }

    static Mesh Shared()
    {
        if (shared != null) return shared;
        // (radius, height) profile from the outer foot to the throat, in lip heights.
        Vector2[] profile =
        {
            new Vector2(1.00f, 0.00f),
            new Vector2(0.82f, 0.38f),
            new Vector2(0.64f, 0.86f),
            new Vector2(0.50f, 1.00f), // the lip
            new Vector2(0.43f, 0.55f),
            new Vector2(0.40f, -0.30f),
            new Vector2(HoleR, PitY),
        };
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var dirt = new List<int>();
        var pit = new List<int>();
        var rnd = new System.Random(26);
        int row = Segments + 1;
        float[] lump = new float[Segments];
        for (int i = 0; i < Segments; i++) lump[i] = 0.88f + 0.24f * (float)rnd.NextDouble();
        for (int j = 0; j < profile.Length; j++)
        {
            float depthK = Mathf.Clamp01((1f - profile[j].y) / (1f - PitY)); // 0 on top, 1 at the pit
            for (int i = 0; i <= Segments; i++)
            {
                int li = i % Segments;
                float a = li / (float)Segments * Mathf.PI * 2f;
                float r = profile[j].x * (j == 0 ? 1f : Mathf.Lerp(lump[li], 1f, depthK * 0.6f));
                float y = profile[j].y * (j <= 3 ? lump[(li + 3) % Segments] : 1f);
                verts.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r));
                float clod = 0.85f + 0.3f * (float)rnd.NextDouble();
                Color top = new Color(0.25f, 0.17f, 0.11f) * clod;
                Color throat = new Color(0.03f, 0.02f, 0.015f);
                Color c = Color.Lerp(top, throat, depthK * depthK * 1.4f);
                if (j >= 2 && j <= 4 && rnd.NextDouble() < 0.12) c = new Color(0.30f, 0.06f, 0.045f) * clod; // wet
                c.a = 1f;
                cols.Add(c);
            }
        }
        for (int j = 0; j < profile.Length - 1; j++)
        {
            for (int i = 0; i < Segments; i++)
            {
                int a = j * row + i, b = a + 1, d = a + row, c = d + 1;
                dirt.Add(a); dirt.Add(d); dirt.Add(c);
                dirt.Add(a); dirt.Add(c); dirt.Add(b);
            }
        }
        int centre = verts.Count;
        verts.Add(new Vector3(0f, PitY, 0f));
        cols.Add(Color.black);
        int ring = (profile.Length - 1) * row;
        for (int i = 0; i < Segments; i++)
        {
            pit.Add(centre);
            pit.Add(ring + i + 1);
            pit.Add(ring + i);
        }
        var m = new Mesh { name = "GraveMound" };
        m.SetVertices(verts);
        m.SetColors(cols);
        m.subMeshCount = 2;
        m.SetTriangles(dirt, 0);
        m.SetTriangles(pit, 1);
        m.RecalculateNormals();
        m.RecalculateBounds();
        shared = m;
        return m;
    }
}

/// <summary>
/// Brief 35, "risers must be unmissable": the burst of earth when a riser's mound (or a crack) breaks:
/// clodCount small dark clods thrown up and out, falling back under gravity, bouncing once, fading; and a
/// crumble (a low thump under low-passed grit, PCM made here, no file) from the hole, spatialised so the
/// player turns to it.
/// </summary>
public class Clods
{
    const int Count = 12;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static AudioClip crumble;
    readonly Transform[] tf = new Transform[Count];
    readonly Renderer[] rend = new Renderer[Count];
    readonly Vector3[] vel = new Vector3[Count];
    readonly float[] restY = new float[Count];
    readonly Color[] col = new Color[Count];
    readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
    readonly AudioSource source;
    float age = -1f;
    const float LifeS = 1.6f;

    public bool Flying => age >= 0f;

    public Clods(Transform parent, Material mat)
    {
        var rnd = new System.Random(35);
        for (int i = 0; i < Count; i++)
        {
            GameObject q = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(q.GetComponent<Collider>());
            q.name = "Clod";
            q.transform.SetParent(parent, false);
            Renderer r = q.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            q.SetActive(false);
            tf[i] = q.transform;
            rend[i] = r;
            float k = 0.7f + 0.5f * (float)rnd.NextDouble();
            col[i] = rnd.NextDouble() < 0.2 ? new Color(0.26f, 0.05f, 0.04f) * k : new Color(0.22f, 0.15f, 0.09f) * k;
        }
        var host = new GameObject("Clods Crumble");
        host.transform.SetParent(parent, false);
        source = host.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 0.6f;
        source.maxDistance = 7f;
        source.volume = 0.75f;
        if (crumble == null) crumble = MakeCrumble();
    }

    public void Crumble(Vector3 local)
    {
        source.transform.localPosition = local;
        source.pitch = Random.Range(0.85f, 1.15f);
        source.PlayOneShot(crumble);
    }

    /// <summary>Throw the clods from a Horde-local point, up = the surface normal (the floor, or a wall's).</summary>
    public void Burst(Vector3 local, Vector3 up, float size)
    {
        age = 0f;
        Vector3 side = Vector3.Cross(up, Mathf.Abs(up.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
        Vector3 side2 = Vector3.Cross(up, side);
        float s = Mathf.Max(size, 0.03f);
        for (int i = 0; i < Count; i++)
        {
            float a = (i + Random.value * 0.6f) / Count * Mathf.PI * 2f;
            Vector3 outDir = side * Mathf.Cos(a) + side2 * Mathf.Sin(a);
            tf[i].localPosition = local + outDir * s * 0.35f + up * s * 0.15f;
            tf[i].localRotation = Random.rotation;
            tf[i].localScale = Vector3.one * s * Random.Range(0.14f, 0.26f);
            vel[i] = up * Random.Range(0.9f, 1.6f) + outDir * Random.Range(0.25f, 0.6f);
            restY[i] = local.y + 0.004f;
            tf[i].gameObject.SetActive(true);
        }
    }

    public void Tick(float dt)
    {
        if (age < 0f) return;
        age += dt;
        if (age >= LifeS)
        {
            age = -1f;
            for (int i = 0; i < Count; i++) tf[i].gameObject.SetActive(false);
            return;
        }
        float fade = age < LifeS - 0.5f ? 1f : (LifeS - age) / 0.5f;
        for (int i = 0; i < Count; i++)
        {
            vel[i] += Vector3.down * 9.81f * dt;
            Vector3 p = tf[i].localPosition + vel[i] * dt;
            if (p.y < restY[i] && vel[i].y < 0f)
            {
                p.y = restY[i];
                vel[i] = new Vector3(vel[i].x * 0.4f, -vel[i].y * 0.25f, vel[i].z * 0.4f); // one dull bounce
            }
            tf[i].localPosition = p;
            Color c = col[i];
            c.a = fade;
            block.SetColor(BaseColorId, c);
            rend[i].SetPropertyBlock(block);
        }
    }

    /// <summary>0.7 s: a 52 Hz thump with a pitch drop, under grit (white noise through a one-pole low-pass,
    /// a sharp attack and a ragged decay) and a scatter of clicks (clods landing). Seeded.</summary>
    static AudioClip MakeCrumble()
    {
        int sr = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
        int n = (int)(0.7f * sr);
        var data = new float[n];
        var rnd = new System.Random(35);
        double phase = 0.0;
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)sr;
            float f = 52f * (1f + 0.8f * Mathf.Exp(-t * 18f));
            phase += 2.0 * System.Math.PI * f / sr;
            float thump = (float)System.Math.Sin(phase) * 0.7f * Mathf.Exp(-t * 9f);
            float white = (float)rnd.NextDouble() * 2f - 1f;
            lp += (white - lp) * 0.08f; // ~600 Hz at 48 kHz
            float env = Mathf.Min(t / 0.015f, 1f) * Mathf.Exp(-t * 5f) * (0.75f + 0.25f * Mathf.Sin(t * 61f));
            float click = rnd.NextDouble() < 0.0009 ? ((float)rnd.NextDouble() - 0.5f) * 0.6f : 0f;
            data[i] = Mathf.Clamp(thump + lp * 2.2f * env + click * Mathf.Exp(-t * 3f), -1f, 1f) * 0.8f;
        }
        AudioClip clip = AudioClip.Create("Crumble", n, 1, sr, false);
        clip.SetData(data, 0);
        return clip;
    }
}

/// <summary>
/// Brief 35, the cracks: a crack riser's seam. A jagged dark split up the wall from the floor seam (a
/// tapered zigzag with two side branches, procedural, drawn with the void material, black), wide at the
/// foot where the body drags itself through. It splits upward as the earth groans, holds while the ghost
/// pulls out, then fades over fadeS. Pooled by GhostFactory with the mounds.
/// </summary>
public class WallCrack : MonoBehaviour
{
    static Mesh shared;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    MeshRenderer mr;
    MaterialPropertyBlock block;
    Clods clods;
    Vector3 normal;
    float size, splitS, holdS, t = -1f;
    bool burst;
    const float FadeS = 2.5f;

    public bool Playing => t >= 0f;

    public static WallCrack Create(Transform parent, Material dark)
    {
        var go = new GameObject("Wall Crack");
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = Shared();
        var c = go.AddComponent<WallCrack>();
        c.mr = go.AddComponent<MeshRenderer>();
        c.mr.sharedMaterial = dark;
        c.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        c.mr.receiveShadows = false;
        c.block = new MaterialPropertyBlock();
        c.clods = new Clods(parent, dark);
        go.SetActive(false);
        return c;
    }

    /// <summary>seam: Horde-local, on the wall plane at floor height; n: into the room.</summary>
    public void Play(Vector3 seam, Vector3 n, float bodyHeight, float split, float hold)
    {
        normal = n;
        size = bodyHeight;
        splitS = Mathf.Max(split, 0.05f);
        holdS = hold;
        t = 0f;
        burst = false;
        transform.localPosition = seam + n * 0.003f;
        transform.localRotation = Quaternion.LookRotation(n, Vector3.up);
        transform.localScale = new Vector3(size, 1e-4f, size);
        gameObject.SetActive(true);
        Paint(1f);
        clods.Crumble(seam + n * 0.05f + Vector3.up * size * 0.3f);
    }

    void Update()
    {
        if (t < 0f) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        t += dt;
        clods.Tick(dt);
        if (!burst && t >= splitS * 0.7f)
        {
            burst = true;
            clods.Burst(transform.localPosition + normal * 0.02f + Vector3.up * size * 0.35f, (normal + Vector3.up * 0.6f).normalized, size * 0.8f);
        }
        float k = Mathf.Clamp01(t / splitS);
        float grow = 1f - (1f - k) * (1f - k) * (1f - k);
        transform.localScale = new Vector3(size * (0.7f + 0.3f * grow), size * Mathf.Max(grow, 1e-3f), size);
        float after = t - splitS - holdS;
        if (after > FadeS && !clods.Flying)
        {
            t = -1f;
            gameObject.SetActive(false);
            return;
        }
        Paint(after > 0f ? 1f - Mathf.Clamp01(after / FadeS) : 1f);
    }

    void Paint(float a)
    {
        block.SetColor(BaseColorId, new Color(0.012f, 0.008f, 0.006f, a));
        mr.SetPropertyBlock(block);
    }

    /// <summary>Unit body height: 0.62 wide at the foot (the hole), 1.45 tall, x along the wall, y up.</summary>
    static Mesh Shared()
    {
        if (shared != null) return shared;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        var rnd = new System.Random(3535);
        void Ribbon(Vector2 from, Vector2 dir, int steps, float len, float w0, float w1, float jag)
        {
            int start = verts.Count;
            Vector2 p = from;
            Vector2 d = dir.normalized;
            for (int i = 0; i <= steps; i++)
            {
                float k = i / (float)steps;
                float w = Mathf.Lerp(w0, w1, Mathf.Sqrt(k)) * (0.7f + 0.6f * (float)rnd.NextDouble());
                Vector2 side = new Vector2(-d.y, d.x);
                verts.Add(new Vector3(p.x - side.x * w, p.y - side.y * w, 0f));
                verts.Add(new Vector3(p.x + side.x * w, p.y + side.y * w, 0f));
                float turn = ((float)rnd.NextDouble() * 2f - 1f) * jag;
                d = (Quaternion.Euler(0f, 0f, turn * Mathf.Rad2Deg) * new Vector3(d.x, d.y, 0f));
                d = new Vector2(d.x, Mathf.Max(d.y, 0.25f)).normalized; // a crack climbs
                p += d * (len / steps);
            }
            for (int i = 0; i < steps; i++)
            {
                int a = start + i * 2;
                tris.Add(a); tris.Add(a + 2); tris.Add(a + 1);
                tris.Add(a + 1); tris.Add(a + 2); tris.Add(a + 3);
            }
        }
        // the hole at the foot: a ragged half-disc the body squeezes through
        int c0 = verts.Count;
        verts.Add(new Vector3(0f, 0f, 0f));
        const int arc = 12;
        for (int i = 0; i <= arc; i++)
        {
            float a = i / (float)arc * Mathf.PI;
            float r = 0.31f * (0.85f + 0.3f * (float)rnd.NextDouble());
            verts.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r * 1.5f, 0f));
        }
        for (int i = 0; i < arc; i++)
        {
            tris.Add(c0); tris.Add(c0 + 1 + i + 1); tris.Add(c0 + 1 + i);
        }
        Ribbon(new Vector2(0.02f, 0.4f), new Vector2(0.1f, 1f), 9, 1.05f, 0.07f, 0.004f, 0.5f);
        Ribbon(new Vector2(-0.12f, 0.3f), new Vector2(-1f, 0.7f), 5, 0.45f, 0.035f, 0.003f, 0.6f);
        Ribbon(new Vector2(0.15f, 0.62f), new Vector2(1f, 0.9f), 5, 0.4f, 0.03f, 0.003f, 0.6f);
        Ribbon(new Vector2(-0.25f, 0.05f), new Vector2(-1f, 0.15f), 4, 0.3f, 0.025f, 0.003f, 0.4f);
        var m = new Mesh { name = "WallCrack" };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateBounds();
        shared = m;
        return m;
    }
}
