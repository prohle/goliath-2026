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
    }

    void Update()
    {
        if (t < 0f) return;
        t += Mathf.Min(Time.deltaTime, 0.05f);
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
            if (k >= 1f)
            {
                t = -1f;
                gameObject.SetActive(false);
                return;
            }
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
