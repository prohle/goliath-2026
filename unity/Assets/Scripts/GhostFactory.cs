using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the one ghost soldier and owns the live horde. The mesh is a procedural copy of web
/// ghost.ts (capsule torso, cone hood, two eye pits): 172 triangles, two submeshes (body, eyes).
/// All ghosts live under a runtime "Horde" root that KillJuice rotates about the head for the shake.
/// One enemy type, forever.
/// </summary>
public class GhostFactory : MonoBehaviour
{
    [Header("Materials (create per README-ASSEMBLY)")]
    [Tooltip("M_Ghost: URP/Lit, Surface Type Transparent, Emission on. Colours are set by script.")]
    [SerializeField] Material ghostMaterial;
    [Tooltip("M_Unlit: URP/Unlit, Surface Type Transparent. Used for eyes, particles, trail, vignette.")]
    [SerializeField] Material unlitMaterial;

    [Header("Scale")]
    [Tooltip("Unity-only. Metres per web world unit; scales size, speed, drift and reach together. " +
             "1 = the web build: a 2.25 m ghost.")]
    [SerializeField] float worldScale = 1f;

    [Header("March (web waves.ts)")]
    [SerializeField] float baseSpeed = 1.6f; // web: waves.ts GHOST_BASE_SPEED
    [SerializeField] float reachDist = 2.0f; // web: waves.ts GHOST_REACH_DIST
    [SerializeField] float driftAmplitude = 0.15f; // web: waves.ts DRIFT_AMPLITUDE
    [SerializeField] float driftRadPerS = 1.3f; // web: waves.ts DRIFT_RAD_PER_S
    [Tooltip("web makeMarchGhost: speed * (0.9 + rand * 0.2)")]
    [SerializeField] float speedJitter = 0.2f;
    [SerializeField] int capacity = 512; // web: horde.ts HORDE_CAPACITY

    [Header("Walk (web horde.ts ghostMatrix)")]
    [SerializeField] float stepRate = 6f;
    [SerializeField] float bobHeight = 0.12f;
    [SerializeField] float leanRad = 0.12f;
    [SerializeField] float leanSwingRad = 0.05f;
    [SerializeField] float rollSwingRad = 0.08f;

    [Header("Death (web juice.ts squashScale)")]
    [SerializeField] float squashInMs = 120f; // web: juice.ts SQUASH_IN_MS
    [SerializeField] float squashOutMs = 130f; // web: juice.ts SQUASH_OUT_MS
    [SerializeField] float squashY = 0.1f; // web: juice.ts SQUASH_Y
    [SerializeField] float squashXZ = 1.6f; // web: juice.ts SQUASH_XZ

    [Header("Look (web ghost.ts createGhost)")]
    [SerializeField] Color bodyColor = new Color32(0xcf, 0xee, 0xdd, 0xff); // 0xcfeedd
    [SerializeField] Color emissiveColor = new Color32(0x4f, 0xa8, 0x7a, 0xff); // 0x4fa87a
    [SerializeField] float emissiveIntensity = 0.35f;
    [SerializeField] float opacity = 0.8f;

    readonly List<Ghost> live = new List<Ghost>();
    Mesh mesh;
    Material bodyTemplate;
    Material eyeMaterial;
    Transform horde;
    FlickRecognizer recognizer;
    GameManager game;

    public static int TriangleCount { get; private set; }
    public IReadOnlyList<Ghost> Live => live;
    public Transform Horde => horde;
    public Material UnlitMaterial => unlitMaterial;
    public Vector3 HeadLocal { get; private set; }
    public float WorldScale => worldScale;
    public float ReachDist => reachDist;
    public float DriftAmplitude => driftAmplitude;
    public float DriftRadPerS => driftRadPerS;
    public float StepRate => stepRate;
    public float BobHeight => bobHeight;
    public float LeanRad => leanRad;
    public float LeanSwingRad => leanSwingRad;
    public float RollSwingRad => rollSwingRad;

    void Awake()
    {
        recognizer = GetComponent<FlickRecognizer>();
        game = GetComponent<GameManager>();
        horde = new GameObject("Horde").transform;
        mesh = BuildMesh();
        if (TriangleCount >= 200) Debug.LogError($"GhostFactory: ghost mesh has {TriangleCount} triangles (must be < 200)");

        if (ghostMaterial == null)
        {
            Debug.LogError("GhostFactory: Ghost Material (M_Ghost) is not assigned; falling back to an opaque URP/Lit.");
            ghostMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        }
        if (unlitMaterial == null)
        {
            Debug.LogError("GhostFactory: Unlit Material (M_Unlit) is not assigned; falling back to an opaque URP/Unlit.");
            unlitMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        }
        bodyTemplate = new Material(ghostMaterial);
        Color c = bodyColor;
        c.a = opacity;
        bodyTemplate.SetColor("_BaseColor", c);
        bodyTemplate.EnableKeyword("_EMISSION");
        bodyTemplate.SetColor("_EmissionColor", emissiveColor * emissiveIntensity);
        eyeMaterial = new Material(unlitMaterial);
        eyeMaterial.SetColor("_BaseColor", Color.black); // web: MeshBasicMaterial 0x000000
    }

    void Update()
    {
        if (recognizer != null && recognizer.Head != null)
            HeadLocal = horde.InverseTransformPoint(recognizer.Head.position);
    }

    /// <summary>Spawn one ghost at a Horde-local floor point. False when over capacity (web: it never existed).</summary>
    public bool Spawn(Vector3 local, float waveSpeedMul)
    {
        if (live.Count >= capacity) return false;
        GameObject root = new GameObject("Ghost");
        root.transform.SetParent(horde, false);
        GameObject bodyGo = new GameObject("Body");
        bodyGo.transform.SetParent(root.transform, false);
        bodyGo.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer mr = bodyGo.AddComponent<MeshRenderer>();
        Material mat = new Material(bodyTemplate);
        mr.sharedMaterials = new[] { mat, eyeMaterial };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        Ghost g = root.AddComponent<Ghost>();
        float speed = baseSpeed * waveSpeedMul * (1f - speedJitter * 0.5f + Random.value * speedJitter);
        g.Init(this, bodyGo.transform, mat, local, speed, Random.value * Mathf.PI * 2f, Random.value * 10f);
        live.Add(g);
        return true;
    }

    public void Reached(Ghost g)
    {
        if (game != null) game.GhostReached(g);
        else g.Kill();
    }

    public void Release(Ghost g)
    {
        live.Remove(g);
        Destroy(g.gameObject);
    }

    /// <summary>Every live ghost plays its death; no score.</summary>
    public void KillAll()
    {
        for (int i = 0; i < live.Count; i++) live[i].Kill();
    }

    /// <summary>web juice.ts squashScale. False once the ghost has popped out of existence.</summary>
    public bool SquashScale(float ms, out Vector3 scale, out float alphaK)
    {
        if (ms < 0f) ms = 0f;
        scale = Vector3.one;
        alphaK = 1f;
        if (ms >= squashInMs + squashOutMs) return false;
        if (ms <= squashInMs)
        {
            float k = ms / squashInMs;
            float xz = 1f + (squashXZ - 1f) * k;
            scale = new Vector3(xz, 1f + (squashY - 1f) * k, xz);
            return true;
        }
        float o = 1f - (ms - squashInMs) / squashOutMs;
        scale = new Vector3(squashXZ * o, squashY * o, squashXZ * o);
        alphaK = o; // the dissolve: fade while the particles rise
        return true;
    }

    public void SetAlpha(Material m, float k)
    {
        Color c = bodyColor;
        c.a = opacity * k;
        m.SetColor("_BaseColor", c);
    }

    // --- the mesh: web ghost.ts, same dimensions, built as lathes ---

    static Mesh BuildMesh()
    {
        List<Vector3> verts = new List<Vector3>();
        List<int> body = new List<int>();
        List<int> eyes = new List<int>();

        // torso: CapsuleGeometry(0.4, 0.8, 2, 8) at y 0.8, so y 0..1.6
        List<Vector2> torso = new List<Vector2>();
        for (int i = 0; i <= 2; i++)
        {
            float a = (-90f + 45f * i) * Mathf.Deg2Rad;
            torso.Add(new Vector2(0.4f * Mathf.Cos(a), 0.4f + 0.4f * Mathf.Sin(a)));
        }
        for (int i = 0; i <= 2; i++)
        {
            float a = (45f * i) * Mathf.Deg2Rad;
            torso.Add(new Vector2(0.4f * Mathf.Cos(a), 1.2f + 0.4f * Mathf.Sin(a)));
        }
        Lathe(verts, body, torso, 8, Vector3.zero);

        // hood: ConeGeometry(0.42, 0.6, 8) at y 1.95, so base 1.65, tip 2.25, with its base cap
        List<Vector2> hood = new List<Vector2>
        {
            new Vector2(0f, 1.65f),
            new Vector2(0.42f, 1.65f),
            new Vector2(0f, 2.25f),
        };
        Lathe(verts, body, hood, 8, Vector3.zero);

        // eyes: radius 0.07 pits at (+-0.14, 1.6, 0.34)
        List<Vector2> eye = new List<Vector2>();
        for (int i = 0; i <= 3; i++)
        {
            float a = (-90f + 60f * i) * Mathf.Deg2Rad;
            eye.Add(new Vector2(0.07f * Mathf.Cos(a), 0.07f * Mathf.Sin(a)));
        }
        Lathe(verts, eyes, eye, 5, new Vector3(-0.14f, 1.6f, 0.34f));
        Lathe(verts, eyes, eye, 5, new Vector3(0.14f, 1.6f, 0.34f));

        Mesh m = new Mesh { name = "GhostSoldier" };
        m.SetVertices(verts);
        m.subMeshCount = 2;
        m.SetTriangles(body, 0);
        m.SetTriangles(eyes, 1);
        m.RecalculateNormals();
        m.RecalculateBounds();
        TriangleCount = (body.Count + eyes.Count) / 3;
        return m;
    }

    /// <summary>Revolve a (radius, y) profile, bottom to top, around the Y axis. Outward-facing in Unity's winding.</summary>
    static void Lathe(List<Vector3> verts, List<int> tris, List<Vector2> profile, int radial, Vector3 offset)
    {
        int start = verts.Count;
        for (int j = 0; j < profile.Count; j++)
        {
            for (int i = 0; i <= radial; i++)
            {
                float t = i / (float)radial * Mathf.PI * 2f;
                verts.Add(offset + new Vector3(profile[j].x * Mathf.Cos(t), profile[j].y, profile[j].x * Mathf.Sin(t)));
            }
        }
        int row = radial + 1;
        for (int j = 0; j < profile.Count - 1; j++)
        {
            for (int i = 0; i < radial; i++)
            {
                int a = start + j * row + i;
                int b = a + 1;
                int d = a + row;
                int c = d + 1;
                tris.Add(a); tris.Add(d); tris.Add(c);
                tris.Add(a); tris.Add(c); tris.Add(b);
            }
        }
    }
}
