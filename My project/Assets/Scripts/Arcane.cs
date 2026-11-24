using UnityEngine;

/// <summary>
/// Brief 27: the enchanted look shared by the spell, the bubble, the wards and the grave's dust: the
/// GOLIATH/Arcane material (falls back to a copy of the unlit material if the shader is missing), two
/// generated textures (a soft dot for motes and glows, a soft band for line halos) and Motes, one pooled
/// camera-facing quad cloud drawn as a single mesh.
/// </summary>
public static class Arcane
{
    static Texture2D dot;
    static Texture2D band;
    static Shader shader;
    static bool looked;

    public static Material Make(Material fallback, Color colour, Texture tex = null, bool glass = false, int queueOffset = 0)
    {
        if (!looked)
        {
            looked = true;
            shader = Shader.Find("GOLIATH/Arcane");
            Debug.Log(shader != null ? "[GOLIATH trap] GOLIATH/Arcane shader found" : "[GOLIATH trap] GOLIATH/Arcane shader MISSING: unlit fallback");
        }
        Material m = shader != null ? new Material(shader) : new Material(fallback);
        m.SetColor("_BaseColor", colour);
        if (tex != null)
        {
            m.SetTexture("_MainTex", tex);
            m.SetTexture("_BaseMap", tex);
        }
        if (shader != null)
        {
            m.SetFloat("_Fresnel", glass ? 1f : 0f);
            m.SetFloat("_Iri", glass ? 0.85f : 0f);
            m.SetFloat("_Cull", 0f); // both faces: the glass shows its far wall too
        }
        m.renderQueue = 3050 + queueOffset;
        return m;
    }

    /// <summary>A soft round dot: a bright core and a long glow falloff.</summary>
    public static Texture2D Dot
    {
        get
        {
            if (dot != null) return dot;
            const int s = 64;
            dot = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "ArcaneDot" };
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float u = (x + 0.5f) / s * 2f - 1f, v = (y + 0.5f) / s * 2f - 1f;
                float r = Mathf.Sqrt(u * u + v * v);
                float a = Mathf.Clamp01(1f - r);
                a = 0.65f * Mathf.Pow(a, 3f) + 0.35f * Mathf.Exp(-r * r * 40f) * 2.8f;
                px[y * s + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
            }
            dot.SetPixels(px);
            dot.Apply();
            return dot;
        }
    }

    /// <summary>A soft band across V (a line's width): clear at the edges, bright in the middle.</summary>
    public static Texture2D Band
    {
        get
        {
            if (band != null) return band;
            const int s = 32;
            band = new Texture2D(4, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "ArcaneBand" };
            var px = new Color[4 * s];
            for (int y = 0; y < s; y++)
            {
                float v = (y + 0.5f) / s * 2f - 1f;
                float a = Mathf.Exp(-v * v * 5f) * (1f - v * v);
                for (int x = 0; x < 4; x++) px[y * 4 + x] = new Color(1f, 1f, 1f, a);
            }
            band.SetPixels(px);
            band.Apply();
            return band;
        }
    }

    /// <summary>The trail, seal and shards palette: pale arcane gold to white.</summary>
    public static readonly Color Gold = new Color(1f, 0.86f, 0.52f, 1f);
    public static readonly Color PaleGold = new Color(1f, 0.95f, 0.78f, 1f);
}

/// <summary>Brief 27: up to capacity glowing motes, one draw call. Emit and forget; each drifts, drags,
/// falls by its own gravity, twinkles and shrinks out over its life.</summary>
public class Motes : MonoBehaviour
{
    int cap;
    Vector3[] pos, vel;
    Color[] col;
    float[] age, life, size, grav, drag, seed;
    int alive;
    Mesh mesh;
    Vector3[] verts;
    Color[] cols;
    Vector2[] uvs;
    int next;
    Transform eye;

    public static Motes Create(string name, int capacity, Material mat, Transform eyeTransform)
    {
        var go = new GameObject(name);
        var m = go.AddComponent<Motes>();
        m.cap = capacity;
        m.eye = eyeTransform;
        m.pos = new Vector3[capacity];
        m.vel = new Vector3[capacity];
        m.col = new Color[capacity];
        m.age = new float[capacity];
        m.life = new float[capacity];
        m.size = new float[capacity];
        m.grav = new float[capacity];
        m.drag = new float[capacity];
        m.seed = new float[capacity];
        for (int i = 0; i < capacity; i++) m.age[i] = -1f;
        m.verts = new Vector3[capacity * 4];
        m.cols = new Color[capacity * 4];
        m.uvs = new Vector2[capacity * 4];
        var tris = new int[capacity * 6];
        for (int i = 0; i < capacity; i++)
        {
            m.uvs[i * 4] = new Vector2(0f, 0f);
            m.uvs[i * 4 + 1] = new Vector2(1f, 0f);
            m.uvs[i * 4 + 2] = new Vector2(1f, 1f);
            m.uvs[i * 4 + 3] = new Vector2(0f, 1f);
            tris[i * 6] = i * 4; tris[i * 6 + 1] = i * 4 + 2; tris[i * 6 + 2] = i * 4 + 1;
            tris[i * 6 + 3] = i * 4; tris[i * 6 + 4] = i * 4 + 3; tris[i * 6 + 5] = i * 4 + 2;
        }
        m.mesh = new Mesh { name = name };
        m.mesh.MarkDynamic();
        m.mesh.vertices = m.verts;
        m.mesh.colors = m.cols;
        m.mesh.uv = m.uvs;
        m.mesh.triangles = tris;
        m.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
        go.AddComponent<MeshFilter>().sharedMesh = m.mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return m;
    }

    public int Alive => alive;

    public void Emit(Vector3 p, Vector3 v, Color c, float sizeM, float lifeS, float gravity = 0f, float dragK = 0.5f)
    {
        int i = next;
        next = (next + 1) % cap; // the oldest is overwritten when full
        pos[i] = p;
        vel[i] = v;
        col[i] = c;
        size[i] = sizeM;
        life[i] = Mathf.Max(lifeS, 0.02f);
        grav[i] = gravity;
        drag[i] = dragK;
        seed[i] = Random.value * 10f;
        age[i] = 0f;
    }

    void LateUpdate()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        Vector3 right = eye != null ? eye.right : Vector3.right;
        Vector3 up = eye != null ? eye.up : Vector3.up;
        float t = Time.unscaledTime;
        alive = 0;
        for (int i = 0; i < cap; i++)
        {
            int v = i * 4;
            if (age[i] < 0f) continue;
            age[i] += dt;
            float k = age[i] / life[i];
            if (k >= 1f)
            {
                age[i] = -1f;
                verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = Vector3.zero;
                continue;
            }
            alive++;
            vel[i].y -= grav[i] * dt;
            vel[i] *= Mathf.Max(0f, 1f - drag[i] * dt);
            pos[i] += vel[i] * dt;
            float twinkle = 0.7f + 0.3f * Mathf.Sin(t * 23f + seed[i] * 7f);
            float s = size[i] * twinkle * (k < 0.15f ? k / 0.15f : 1f - (k - 0.15f) / 0.85f * 0.7f) * 0.5f;
            Vector3 r = right * s, u = up * s;
            verts[v] = pos[i] - r - u;
            verts[v + 1] = pos[i] + r - u;
            verts[v + 2] = pos[i] + r + u;
            verts[v + 3] = pos[i] - r + u;
            Color c = col[i];
            c.a *= 1f - k * k;
            cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = c;
        }
        mesh.vertices = verts;
        mesh.colors = cols;
    }
}
