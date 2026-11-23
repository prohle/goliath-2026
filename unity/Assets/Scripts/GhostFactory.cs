using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the ghosts and owns the live horde. Each spawn is one bestiary record (Bestiary.cs): its own
/// glb (Assets/Art/Creatures/NNN.glb) when it is in the project, else its archetype's base body glb
/// (Bestiary.BaseBody), else the procedural web soldier (web ghost.ts, 172 triangles). The record sets
/// colour, size, hp and speed. Colours go through one MaterialPropertyBlock per renderer slot over a
/// handful of shared materials, so 100 creatures cost no per-ghost materials.
/// The crawler.glb (task 3.5) stays its own 12% spawn rule; bestiary crawlers use the same drag.
/// All ghosts live under a runtime "Horde" root that KillJuice rotates about the head for the shake.
/// Brief 19: the ghosts are 5 cm (ghostHeightM) and every room distance is in metres here, not web units.
/// </summary>
public class GhostFactory : MonoBehaviour
{
    enum Role { Lit, Eye, Void }

    class Model
    {
        public Mesh Mesh;
        public Role[] Roles;
        public Color[] Imported; // per slot; alpha 0 = unreadable, use the palette
        public string[] SlotNames;
        public float CentreY;    // mesh metres, the hit and particle centre
        public bool Creature;    // a bestiary NNN.glb: keep its own painted colours
        public bool VertexColours; // the glb's COLOR_0 carries the palette (brief 22)
    }

    [Header("Materials (create per README-ASSEMBLY)")]
    [Tooltip("M_Ghost: URP/Lit, Surface Type Transparent, Emission on. Colours are set by script.")]
    [SerializeField] Material ghostMaterial;
    [Tooltip("M_GhostVC: GOLIATH/Ghost Vertex Colour. Lit slots of creature glbs that carry COLOR_0.")]
    [SerializeField] Material vertexColourMaterial;
    [Tooltip("M_Unlit: URP/Unlit, Surface Type Transparent. Used for eyes, particles, trail, vignette.")]
    [SerializeField] Material unlitMaterial;

    [Header("Models (filled by GOLIATH > Assemble Everything)")]
    [Tooltip("Every glb under Assets/Art, matched by asset name: the 9 base bodies (hood, blob, skull, tall, " +
             "squat, spindly, crowned, horned, crawler) and the creatures 001..100. Missing ones fall back.")]
    [SerializeField] List<GameObject> models = new List<GameObject>();
    [Tooltip("Blender metres to web units: the Blender hood is 1.04 m, the web soldier 2.25 units.")]
    [SerializeField] float meshScale = 2.2f;

    [Header("Scale (brief 19: the room-haunt)")]
    [Tooltip("Height in metres of a size-1 ghost. The web soldier is 2.25 units tall, so the body scale " +
             "(mesh, bob, drift, particles, hit centre) is this / 2.25. Record size multiplies it.")]
    [SerializeField] float ghostHeightM = 0.05f;

    [Header("March (room metres; the web's 2 m-ghost numbers no longer apply)")]
    [Tooltip("A 3 m room in about 12 s. Times wave growth, the record's speed (0.45-1.35) and the jitter.")]
    [SerializeField] float marchSpeedMps = 0.25f;
    [Tooltip("Horizontal distance from the head that costs a life: the ghost is at your feet. Web 2.0 x 0.05.")]
    [SerializeField] float reachM = 0.10f;
    [SerializeField] float driftAmplitude = 0.15f; // web: waves.ts DRIFT_AMPLITUDE, body units
    [SerializeField] float driftRadPerS = 1.3f; // web: waves.ts DRIFT_RAD_PER_S
    [Tooltip("web makeMarchGhost: speed * (0.9 + rand * 0.2)")]
    [SerializeField] float speedJitter = 0.2f;
    [SerializeField] int capacity = 512; // web: horde.ts HORDE_CAPACITY
    [Tooltip("Scale up from 0 when a ghost crawls out of the room, ms.")]
    [SerializeField] float materialiseMs = 200f;

    [Header("Climb (scene obstacles from RoomScene)")]
    [Tooltip("Seconds between the forward probes (the brief's raycast every 100 ms).")]
    [SerializeField] float probeIntervalS = 0.1f;
    [Tooltip("How far ahead the probe looks, metres: about a ghost's depth.")]
    [SerializeField] float probeAheadM = 0.02f;
    [SerializeField] float climbSpeedMps = 0.15f;
    [SerializeField] float descendSpeedMps = 0.3f;

    [Header("Lift (GhostGrab)")]
    [SerializeField] float struggleHz = 4f;
    [SerializeField] float struggleAmpM = 0.004f;
    [SerializeField] float struggleDeg = 20f;
    [SerializeField] float gravity = 9.8f;
    [Tooltip("A thrown ghost damages every other ghost whose centre passes this close, metres.")]
    [SerializeField] float throwHitRadiusM = 0.03f;
    [SerializeField] float throwTumbleDegPerS = 900f;
    [Tooltip("Hit centre height of a size-1 soldier in body units (FlickSweep.hitCentreHeight, web 1.1).")]
    [SerializeField] float centreHeight = 1.1f;

    [Header("Crawler (task 3.5; Unity-only)")]
    [Tooltip("Share of spawns that are the crawler.glb: 12 of the registry's 100 variants were crawlers.")]
    [SerializeField] float crawlerShare = 0.12f;
    [SerializeField] float crawlerSpeedMul = 0.5f;
    [Tooltip("Crawlers are already low: they stop nearer than the others. Web 1.2 x 0.05.")]
    [SerializeField] float crawlerReachM = 0.06f;
    [Tooltip("One reach-and-plant plus one pull, seconds.")]
    [SerializeField] float crawlCycleS = 0.9f;
    [Tooltip("Mesh metres: the planted hands sit this far ahead of the origin (build_bodies.py prints it).")]
    [SerializeField] float crawlHandForward = 0.428f;
    [Tooltip("Mesh metres: the torn waist rests this far behind the origin.")]
    [SerializeField] float crawlRearBack = 0.4f;
    [SerializeField] float crawlReachPitchDeg = 7f;
    [SerializeField] float crawlPullPitchDeg = 9f;
    [SerializeField] float crawlRollDeg = 5f;
    [Tooltip("Share of the march speed kept during the reach beat; the pull beat makes up the rest.")]
    [SerializeField] float crawlCreep = 0.15f;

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

    [Header("Hit that does not kill (hp > 1; Unity-only)")]
    [Tooltip("White flash and a squash pulse, so a flick on a 5-hp creature still lands.")]
    [SerializeField] float hitFlashMs = 120f;
    [SerializeField] float hitSquashY = 0.75f;
    [SerializeField] float hitSquashXZ = 1.2f;

    [Header("Look (web ghost.ts createGhost; the fallback when a record has no palette)")]
    [SerializeField] Color bodyColor = new Color32(0xcf, 0xee, 0xdd, 0xff); // 0xcfeedd
    [SerializeField] float emissiveIntensity = 0.35f;
    [SerializeField] float opacity = 0.8f;

    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    readonly List<Ghost> live = new List<Ghost>();
    readonly Dictionary<string, GameObject> byName = new Dictionary<string, GameObject>();
    readonly Dictionary<GameObject, Model> modelCache = new Dictionary<GameObject, Model>();
    MaterialPropertyBlock block;
    Model soldier;
    Material litShared;
    Material glowShared;
    Material voidShared;
    Material vertexShared;
    Transform horde;
    FlickRecognizer recognizer;
    GameManager game;
    RoomScene room;
    readonly List<Ghost> hitBuf = new List<Ghost>();

    const float SoldierHeightUnits = 2.25f; // web ghost.ts: hood tip at y 2.25

    public static int TriangleCount { get; private set; }
    public IReadOnlyList<Ghost> Live => live;
    public Transform Horde => horde;
    public Material UnlitMaterial => unlitMaterial;
    public Vector3 HeadLocal { get; private set; }
    public Vector3 HeadForwardLocal { get; private set; } = Vector3.forward;
    public bool HasCrawler => Find("crawler") != null;
    public float CrawlerShare => crawlerShare;
    public float CrawlerReachM => crawlerReachM;
    public RoomScene Room => room;
    /// <summary>The walking floor: the scene's floor plane when read, else the tracking floor (0).</summary>
    public float FloorY => room != null && room.Ready ? room.FloorY : 0f;
    public float MaterialiseMs => materialiseMs;
    public float ProbeIntervalS => probeIntervalS;
    public float ProbeAheadM => probeAheadM;
    public float ClimbSpeedMps => climbSpeedMps;
    public float DescendSpeedMps => descendSpeedMps;
    public float StruggleHz => struggleHz;
    public float StruggleAmpM => struggleAmpM;
    public float StruggleDeg => struggleDeg;
    public float Gravity => gravity;
    public float ThrowTumbleDegPerS => throwTumbleDegPerS;
    public float CentreHeight => centreHeight;
    public float CrawlCycleS => crawlCycleS;
    public float CrawlHandForward => crawlHandForward;
    public float CrawlRearBack => crawlRearBack;
    public float CrawlReachPitchDeg => crawlReachPitchDeg;
    public float CrawlPullPitchDeg => crawlPullPitchDeg;
    public float CrawlRollDeg => crawlRollDeg;
    public float CrawlCreep => crawlCreep;
    /// <summary>Metres per web body unit: ghostHeightM / 2.25 (0.0222 at 5 cm).</summary>
    public float WorldScale => ghostHeightM / SoldierHeightUnits;
    public float ReachM => reachM;
    public float DriftAmplitude => driftAmplitude;
    public float DriftRadPerS => driftRadPerS;
    public float StepRate => stepRate;
    public float BobHeight => bobHeight;
    public float LeanRad => leanRad;
    public float LeanSwingRad => leanSwingRad;
    public float RollSwingRad => rollSwingRad;
    public float HitFlashMs => hitFlashMs;
    public float HitSquashY => hitSquashY;
    public float HitSquashXZ => hitSquashXZ;
    /// <summary>Linked glbs, for Verify and the log.</summary>
    public int ModelCount => models.Count;

    void Awake()
    {
        recognizer = GetComponent<FlickRecognizer>();
        game = GetComponent<GameManager>();
        room = GetComponent<RoomScene>();
        horde = new GameObject("Horde").transform;
        block = new MaterialPropertyBlock();
        foreach (GameObject m in models)
            if (m != null) byName[m.name.ToLowerInvariant()] = m;

        Mesh mesh = BuildMesh();
        if (TriangleCount >= 200) Debug.LogError($"GhostFactory: ghost mesh has {TriangleCount} triangles (must be < 200)");
        soldier = new Model
        {
            Mesh = mesh,
            Roles = new[] { Role.Lit, Role.Void },
            Imported = new[] { Color.clear, Color.clear },
            SlotNames = new[] { "Body", "Void" },
            CentreY = 1.1f, // web main.ts rebuildHash: y = 1.1 * size
        };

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
        litShared = new Material(ghostMaterial);
        litShared.EnableKeyword("_EMISSION");
        glowShared = new Material(unlitMaterial);
        voidShared = new Material(unlitMaterial);
        if (vertexColourMaterial != null) vertexShared = new Material(vertexColourMaterial);
        else Debug.LogError("GhostFactory: Vertex Colour Material (M_GhostVC) is not assigned; creatures fall back to M_Ghost and render in their material colour only.");

        int creatures = 0;
        for (int id = 1; id <= 100; id++) if (Find(id.ToString("000")) != null) creatures++;
        Debug.Log($"GhostFactory: bestiary {Bestiary.Count} records, {creatures} creature glbs, " +
                  $"{models.Count - creatures} other glbs linked; missing creatures use their base body.");
    }

    void Update()
    {
        if (recognizer != null && recognizer.Head != null)
        {
            HeadLocal = horde.InverseTransformPoint(recognizer.Head.position);
            Vector3 fwd = horde.InverseTransformDirection(recognizer.Head.forward);
            fwd.y = 0f;
            if (fwd.sqrMagnitude > 1e-6f) HeadForwardLocal = fwd.normalized;
        }
    }

    GameObject Find(string name) => byName.TryGetValue(name, out GameObject g) ? g : null;

    /// <summary>The mesh out of an imported glb, its slots mapped by material name (Body/Eye/Void/Accent).</summary>
    Model Load(GameObject asset)
    {
        if (asset == null) return null;
        if (modelCache.TryGetValue(asset, out Model cached)) return cached;
        Model m = null;
        MeshFilter mf = asset.GetComponentInChildren<MeshFilter>(true);
        MeshRenderer src = asset.GetComponentInChildren<MeshRenderer>(true);
        if (mf != null && mf.sharedMesh != null && src != null)
        {
            Mesh mesh = mf.sharedMesh;
            Material[] imported = src.sharedMaterials;
            int n = mesh.subMeshCount;
            m = new Model
            {
                Mesh = mesh,
                Roles = new Role[n],
                Imported = new Color[n],
                SlotNames = new string[n],
                CentreY = mesh.bounds.center.y,
                Creature = char.IsDigit(asset.name[0]),
                VertexColours = mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Color),
            };
            for (int i = 0; i < n; i++)
            {
                Material im = i < imported.Length ? imported[i] : null;
                string name = im != null ? im.name.ToLowerInvariant() : "body";
                m.SlotNames[i] = name;
                m.Roles[i] = name.Contains("void") ? Role.Void : name.Contains("eye") ? Role.Eye : Role.Lit;
                m.Imported[i] = ImportedColor(im);
            }
        }
        else Debug.LogError($"GhostFactory: {asset.name} has no mesh; is glTFast installed? Using the fallback.");
        modelCache[asset] = m;
        return m;
    }

    /// <summary>glTFast's shaders name the colour baseColorFactor; URP's _BaseColor. Clear when neither.</summary>
    static Color ImportedColor(Material im)
    {
        if (im == null) return Color.clear;
        if (im.HasProperty("baseColorFactor")) return Opaque(im.GetColor("baseColorFactor"));
        if (im.HasProperty(BaseColorId)) return Opaque(im.GetColor(BaseColorId));
        if (im.HasProperty("_Color")) return Opaque(im.GetColor("_Color"));
        return Color.clear;
    }

    static Color Opaque(Color c)
    {
        c.a = 1f;
        return c;
    }

    /// <summary>A base-body slot, or an unreadable creature slot, coloured from the record's palette.</summary>
    Color PaletteColor(Bestiary.Record rec, Role role, string slot)
    {
        Bestiary.Palette p = rec != null ? rec.palette : null;
        if (role == Role.Void) return Color.black;
        if (p == null) return role == Role.Eye ? new Color(0.85f, 1f, 0.92f, 1f) : bodyColor;
        if (role == Role.Eye) return Bestiary.Hex(p.fluid, Color.white);
        if (slot.Contains("accent")) return Bestiary.Hex(p.bone, bodyColor);
        if (slot.Contains("bone")) return Bestiary.Hex(p.bone, bodyColor);
        if (slot.Contains("raw") || slot.Contains("wet")) return Bestiary.Hex(p.accent, bodyColor);
        return Bestiary.Hex(p.body, bodyColor);
    }

    /// <summary>
    /// Spawn one ghost at a Horde-local point (on the floor, or on a furniture top). rec = the bestiary creature (null = the crawler.glb
    /// when crawlerGlb, else the fallback soldier). rnd = the wave's seeded generator.
    /// False when over capacity (web: it never existed).
    /// </summary>
    public bool Spawn(Vector3 local, float waveSpeedMul, Bestiary.Record rec, bool crawlerGlb, Func<float> rnd)
    {
        if (live.Count >= capacity) return false;
        Model model = null;
        bool fromGlb = true;
        if (crawlerGlb) model = Load(Find("crawler"));
        else if (rec != null) model = Load(Find(rec.id.ToString("000"))) ?? Load(Find(Bestiary.BaseBody(rec.archetype)));
        if (model == null)
        {
            model = soldier;
            fromGlb = false;
        }
        bool crawls = crawlerGlb || (rec != null && rec.archetype == "crawler");
        float size = rec != null && rec.size > 0f ? rec.size : 1f;
        int hp = rec != null ? Mathf.Clamp(rec.hp, 1, 5) : 1;
        float meshK = (fromGlb ? meshScale : 1f) * size;

        GameObject root = new GameObject(rec != null ? $"Ghost {rec.id:000} {rec.name}" : crawlerGlb ? "Ghost crawler" : "Ghost");
        root.transform.SetParent(horde, false);
        GameObject bodyGo = new GameObject("Body");
        bodyGo.transform.SetParent(root.transform, false);
        bodyGo.AddComponent<MeshFilter>().sharedMesh = model.Mesh;
        MeshRenderer mr = bodyGo.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        int n = model.Roles.Length;
        Material[] slots = new Material[n];
        Color[] colours = new Color[n];
        bool vc = model.Creature && model.VertexColours && vertexShared != null;
        for (int i = 0; i < n; i++)
        {
            Role role = model.Roles[i];
            slots[i] = role == Role.Lit ? (vc ? vertexShared : litShared) : role == Role.Eye ? glowShared : voidShared;
            Color c = vc && role == Role.Lit ? Color.white // the palette is in the vertex colours
                : model.Creature && model.Imported[i].a > 0f && role != Role.Void
                ? model.Imported[i]
                : PaletteColor(rec, role, model.SlotNames[i]);
            c.a = role == Role.Lit ? opacity : 1f;
            colours[i] = c;
        }
        mr.sharedMaterials = slots;

        Ghost g = root.AddComponent<Ghost>();
        float recSpeed = rec != null && rec.speed > 0f ? rec.speed : 1f;
        float speed = marchSpeedMps * waveSpeedMul * recSpeed * (1f - speedJitter * 0.5f + rnd() * speedJitter);
        if (crawlerGlb) speed *= crawlerSpeedMul;
        float heightK = model.CentreY * meshK / soldier.CentreY;
        g.Init(this, bodyGo.transform, mr, colours, local, speed, rnd() * Mathf.PI * 2f, rnd() * 10f,
               crawls, hp, size, meshK, heightK);
        g.GrumbleBody = rec != null ? Bestiary.BaseBody(rec.archetype) : crawlerGlb ? "any" : "hood";
        live.Add(g);
        return true;
    }

    /// <summary>A dropped or thrown ghost hit the ground: 1 damage, scored and juiced like a flick.</summary>
    public void Landed(Ghost g)
    {
        hitBuf.Clear();
        hitBuf.Add(g);
        Damage(hitBuf);
    }

    /// <summary>A thrown ghost in flight: every other live ghost its centre passes within
    /// throwHitRadiusM of takes 1 damage, once per throw.</summary>
    public void ThrowSweep(Ghost thrown, HashSet<Ghost> already)
    {
        hitBuf.Clear();
        Vector3 c = thrown.Centre;
        float r2 = throwHitRadiusM * throwHitRadiusM;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost o = live[i];
            if (o == thrown || !o.Alive || o.Held || already.Contains(o)) continue;
            if ((o.Centre - c).sqrMagnitude > r2) continue;
            already.Add(o);
            hitBuf.Add(o);
        }
        if (hitBuf.Count > 0) Damage(hitBuf);
    }

    void Damage(List<Ghost> hits)
    {
        if (game != null) game.FlickKills(hits);
        else foreach (Ghost h in hits) h.Hit();
    }

    /// <summary>
    /// Write a ghost's slot colours through the shared property block: alphaK fades (death), flashK
    /// blends to white (a hit that did not kill). Lit slots glow with their own colour.
    /// </summary>
    public void Paint(Renderer r, Color[] colours, float alphaK, float flashK)
    {
        for (int i = 0; i < colours.Length; i++)
        {
            Color c = Color.Lerp(colours[i], Color.white, flashK);
            c.a = colours[i].a * alphaK;
            block.Clear();
            block.SetColor(BaseColorId, c);
            Color e = (flashK > 0f ? Color.Lerp(colours[i], Color.white, flashK) : colours[i]) *
                      (emissiveIntensity + flashK);
            e.a = 1f;
            block.SetColor(EmissionColorId, e);
            r.SetPropertyBlock(block, i);
        }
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
