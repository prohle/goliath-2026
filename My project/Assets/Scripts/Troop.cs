using UnityEngine;

/// <summary>
/// Brief 53, THE TROOP (the founder: "a troup of ghosts matching toward the users (not randomly)"): a column of the dead
/// marching in file on the player from the far approach, rank after rank, out of one tear in reality.
/// - The formation: Files abreast (2), ranks RankGap apart, FileGap between files, scaled to the ghosts' size. The column's
///   head advances along DirLocal at SpeedMps from the tear (OriginLocal); rank r steps out of the tear when the head has
///   marched r ranks (CombatDirector spawns it there), then walks its slot (Ghost.RankTick).
/// - The cadence: one drum beat per step (BeatS), a bone clatter on the off-beat; every trooper's gait is pulled into the
///   troop's step with its own small offset: in step like soldiers, never cloned.
/// - Banners of rags: the front rank carries two (a bone pole, a tattered cloth that sways with the march).
/// - The halt: at HaltAtM from the player the drums stop and the column stands; then the ranks break one after another
///   (front first, BreakGapS apart) and come in as ordinary ghosts (tokens gate their attacks as always). A trooper the
///   player takes, stuns or kills leaves the column at once; the others keep marching.
/// Logged as "[GOLIATH troop]".
/// </summary>
public class Troop
{
    public const int Files = 2;
    public const float BeatS = 0.5f;
    public const float BreakGapS = 1.3f;

    public readonly Vector3 OriginLocal;
    public readonly Vector3 DirLocal;
    public readonly Vector3 RightLocal;
    public readonly int Count;
    public readonly float SpeedMps, RankGap, FileGap, HaltAtM;
    public readonly float FloorY;
    public readonly string Theme;
    /// <summary>The first trooper (its theme sets the troop's).</summary>
    public Bestiary.Record Lead;
    public float Marched { get; private set; }
    public bool Halted { get; private set; }
    public bool Broken { get; private set; }
    public float Cadence { get; private set; }
    public int Spawned;
    public int Attempted;
    public float Age { get; private set; }
    /// <summary>The intro's staging: halted, the column stands and watches until told (never breaks by itself).</summary>
    public bool HoldHalt;

    readonly Ghost[] members;
    readonly bool[] released;
    readonly float haltDist;
    float haltT;
    float beatT;
    int beats;

    public Troop(Vector3 originLocal, Vector3 dirLocal, int count, float ghostH, float lengthM, float speedMps, float haltAtM, float floorY, string theme)
    {
        OriginLocal = originLocal;
        DirLocal = new Vector3(dirLocal.x, 0f, dirLocal.z).normalized;
        RightLocal = Vector3.Cross(Vector3.up, DirLocal).normalized;
        Count = count;
        RankGap = Mathf.Max(0.2f, 2.0f * ghostH);
        FileGap = Mathf.Max(0.15f, 1.35f * ghostH);
        SpeedMps = speedMps;
        HaltAtM = haltAtM;
        FloorY = floorY;
        Theme = theme;
        members = new Ghost[count];
        released = new bool[count];
        haltDist = Mathf.Max(0f, lengthM - haltAtM);
    }

    public int Ranks => (Count + Files - 1) / Files;

    /// <summary>The rank whose slot has reached the tear and may step out now (-1: none yet / all out).</summary>
    public int RankDue => Mathf.Min(Mathf.FloorToInt(Marched / RankGap + 1e-3f), Ranks - 1);

    public Vector3 SlotLocal(int i)
    {
        int r = i / Files, c = i % Files;
        float along = Mathf.Max(Marched - r * RankGap, 0f);
        float side = (c - (Files - 1) * 0.5f) * FileGap;
        Vector3 p = OriginLocal + DirLocal * along + RightLocal * side;
        p.y = FloorY;
        return p;
    }

    public bool Holds(Ghost g, int i) => i >= 0 && i < Count && members[i] == g && !released[i] && g != null;

    public void Enlist(Ghost g, int i)
    {
        members[i] = g;
        released[i] = false;
        g.JoinRank(this, i, Random.Range(-0.08f, 0.08f));
    }

    public int Alive
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Count; i++) if (members[i] != null && members[i].Alive) n++;
            return n;
        }
    }

    public int InRank
    {
        get
        {
            int n = 0;
            for (int i = 0; i < Count; i++) if (Holds(members[i], i)) n++;
            return n;
        }
    }

    public Ghost Member(int i) => i >= 0 && i < Count ? members[i] : null;

    /// <summary>The column's frame. Returns true on a drum beat (the Director sounds it).</summary>
    public bool Tick(float dt, float speedMul, out bool offBeat)
    {
        offBeat = false;
        Age += dt;
        // a trooper the player took (or stunned, trapped, swallowed) leaves the column at once
        for (int i = 0; i < Count; i++)
        {
            Ghost g = members[i];
            if (g == null || released[i]) continue;
            if (!g.Alive || g.Held || g.Flying || g.Trapped || g.Entombed || g.Riding || g.Repelled)
            {
                released[i] = true;
                Debug.Log($"[GOLIATH troop] t={Time.unscaledTime:F2}: {g.name} leaves the column (rank {i / Files + 1}): " +
                          $"{(!g.Alive ? "dead" : g.Held ? "taken by the giant" : g.Repelled ? "a ward" : "out of formation")}; {InRank} still in rank");
            }
        }
        if (Broken) return false;
        if (!Halted)
        {
            float step = SpeedMps * Mathf.Max(speedMul, 0.25f) * dt;
            Marched = Mathf.Min(Marched + step, haltDist);
            Cadence += dt / (2f * BeatS);
            beatT += dt;
            if (Marched >= haltDist - 1e-3f)
            {
                Halted = true;
                Debug.Log($"[GOLIATH troop] t={Time.unscaledTime:F2}: HALT {HaltAtM:F1} m from the giant after {Age:F1} s ({Marched:F1} m marched, {beats} drum beats); " +
                          $"{InRank} in rank: the ranks break front first, {BreakGapS:F1} s apart");
            }
            if (beatT >= BeatS)
            {
                beatT -= BeatS;
                beats++;
                return true;
            }
            if (beatT >= BeatS * 0.5f && beatT - dt < BeatS * 0.5f) offBeat = true;
            return false;
        }
        if (HoldHalt) return false;
        haltT += dt;
        int breakRanks = Mathf.FloorToInt((haltT - 0.6f) / BreakGapS) + 1;
        for (int i = 0; i < Count; i++)
        {
            if (released[i] || i / Files >= breakRanks) continue;
            released[i] = true;
            if (members[i] != null && members[i].Alive)
                Debug.Log($"[GOLIATH troop] t={Time.unscaledTime:F2}: rank {i / Files + 1} breaks: {members[i].name} comes for the giant");
        }
        if (InRank == 0)
        {
            Broken = true;
            Debug.Log($"[GOLIATH troop] t={Time.unscaledTime:F2}: the column is broken ({Alive} of {Count} still alive)");
        }
        return false;
    }

    /// <summary>Releases every trooper (the scene ended early, the game stopped).</summary>
    public void Disband(string why)
    {
        for (int i = 0; i < Count; i++)
        {
            if (released[i]) continue;
            released[i] = true;
        }
        Broken = true;
        Debug.Log($"[GOLIATH troop] t={Time.unscaledTime:F2}: disbanded ({why})");
    }

    // ---------------------------------------------------------------- banners of rags

    static Material poleMat, clothMat;
    static Mesh clothMesh;

    /// <summary>A banner on a trooper: a bone pole and a tattered rag, swaying with the march (BannerSway).</summary>
    public static void Banner(Ghost g, Material unlit, int seed)
    {
        if (g == null || unlit == null) return;
        float h = Mathf.Max(g.HeightM, 0.06f);
        if (poleMat == null)
        {
            poleMat = new Material(unlit) { name = "GOLIATH troop pole" };
            poleMat.SetColor("_BaseColor", new Color(0.62f, 0.57f, 0.47f));
            clothMat = new Material(unlit) { name = "GOLIATH troop rag" };
            clothMat.SetColor("_BaseColor", new Color(0.32f, 0.05f, 0.04f));
            clothMesh = RagMesh();
        }
        var root = new GameObject("Troop Banner");
        root.transform.SetParent(g.transform, false);
        root.transform.localPosition = new Vector3(0.32f * h, 0f, 0.05f * h) / Mathf.Max(g.transform.lossyScale.x, 1e-4f);
        root.transform.localScale = Vector3.one * (h / Mathf.Max(g.transform.lossyScale.x, 1e-4f));
        var pole = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.Destroy(pole.GetComponent<Collider>());
        pole.name = "Pole";
        pole.transform.SetParent(root.transform, false);
        pole.transform.localScale = new Vector3(0.035f, 2.3f, 0.035f);
        pole.transform.localPosition = new Vector3(0f, 1.15f, 0f);
        pole.GetComponent<MeshRenderer>().sharedMaterial = poleMat;
        var cross = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.Destroy(cross.GetComponent<Collider>());
        cross.name = "Crossbar";
        cross.transform.SetParent(root.transform, false);
        cross.transform.localScale = new Vector3(0.75f, 0.03f, 0.03f);
        cross.transform.localPosition = new Vector3(0.36f, 2.2f, 0f);
        cross.GetComponent<MeshRenderer>().sharedMaterial = poleMat;
        var rag = new GameObject("Rag");
        rag.transform.SetParent(root.transform, false);
        rag.transform.localPosition = new Vector3(0.02f, 2.2f, 0f);
        rag.AddComponent<MeshFilter>().sharedMesh = clothMesh;
        var mr = rag.AddComponent<MeshRenderer>();
        mr.sharedMaterial = clothMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rag.AddComponent<BannerSway>().Seed = seed;
    }

    /// <summary>A rag 0.7 wide, 1.0 long, hanging from its top edge, the bottom torn into uneven tongues.</summary>
    static Mesh RagMesh()
    {
        const int cols = 7;
        var v = new Vector3[(cols + 1) * 2];
        var t = new int[cols * 12]; // both faces: the rag reads from either side
        var rnd = new System.Random(53);
        for (int i = 0; i <= cols; i++)
        {
            float x = 0.7f * i / cols;
            float tongue = (i % 2 == 0 ? 1f : 0.62f) * (0.75f + 0.25f * (float)rnd.NextDouble());
            v[i * 2] = new Vector3(x, 0f, 0f);
            v[i * 2 + 1] = new Vector3(x + 0.02f * (float)(rnd.NextDouble() - 0.5), -1.0f * tongue, 0f);
        }
        for (int i = 0; i < cols; i++)
        {
            int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
            t[i * 6 + 0] = a; t[i * 6 + 1] = c; t[i * 6 + 2] = b;
            t[i * 6 + 3] = b; t[i * 6 + 4] = c; t[i * 6 + 5] = d;
            int o = cols * 6 + i * 6;
            t[o + 0] = a; t[o + 1] = b; t[o + 2] = c;
            t[o + 3] = b; t[o + 4] = d; t[o + 5] = c;
        }
        var m = new Mesh { name = "GOLIATH rag", vertices = v, triangles = t };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}

/// <summary>Brief 53: the rag swings with the march (a slow sway about the crossbar plus a flutter).</summary>
public class BannerSway : MonoBehaviour
{
    public int Seed;

    void Update()
    {
        float t = Time.time + Seed * 1.37f;
        float sway = 14f * Mathf.Sin(t * 2.1f) + 5f * Mathf.Sin(t * 5.3f + 0.7f);
        float twist = 22f * Mathf.Sin(t * 1.3f + Seed);
        transform.localRotation = Quaternion.Euler(sway, twist, 0f);
    }
}
