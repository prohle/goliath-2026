using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 34, "some of them throw arrows at the user": an archer (Ghost.Archer) stops at range, draws (a creak, a
/// lean back) and Fire()s a thin visible arrow at the head in a slight arc (3 m/s, a 3 m/s^2 drop). A hit on
/// the head costs a life (GameManager.ArrowHit). The player can:
/// - slap it out of the air: an open hand moving over 0.8 m/s within 7 cm of the shaft knocks it down (HandSmash
///   calls Swat); it falls and lies on the floor a moment, harmless;
/// - catch it: a fresh pinch within 5 cm of a flying or fallen arrow takes it (GhostGrab calls Nearest/Take),
///   held as a prop in the fingers; released over 0.8 m/s it is THROWN back and every ghost its tip passes
///   through takes 2 damage; released slowly it drops.
/// The arrow scales with the ghosts (the gear's size). Logged as "[GOLIATH archer]".
/// </summary>
public class Arrows : MonoBehaviour
{
    public class Arrow
    {
        public Transform T;
        public Vector3 P, V;
        public float Age;
        public int State; // 0 off, 1 flying at the player, 2 knocked down / dropped, 3 held, 4 thrown back
        public string From = "";
        public bool Whooshed;
        public readonly HashSet<Ghost> Hit = new HashSet<Ghost>();
    }

    const float SpeedMps = 3f;
    const float Drop = 3f;
    const float HeadHitM = 0.11f;
    GhostFactory f;
    GameManager game;
    readonly List<Arrow> pool = new List<Arrow>();
    readonly List<Ghost> buf = new List<Ghost>();
    Material shaftMat, headMat, fletchMat;
    Mesh mesh;
    int fired, hits, swatted, caught, thrownKills;

    void Awake()
    {
        f = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
    }

    float LengthM => Mathf.Max(0.14f, 1.3f * f.GhostHeightM);

    public void Fire(Ghost from, Vector3 at, Vector3 target)
    {
        Arrow a = Get();
        if (a == null) return;
        float d = Vector3.Distance(at, target);
        float t = Mathf.Max(d / SpeedMps, 0.15f);
        a.P = at;
        a.V = (target - at) / t + Vector3.up * (0.5f * Drop * t);
        a.Age = 0f;
        a.State = 1;
        a.From = from != null ? from.name : "?";
        a.Whooshed = false;
        a.Hit.Clear();
        a.T.localScale = Vector3.one * LengthM;
        a.T.gameObject.SetActive(true);
        Place(a);
        fired++;
        Debug.Log($"[GOLIATH archer] t={Time.unscaledTime:F2}: {a.From} FIRES from {d:F2} m ({t:F2} s to the head), {fired} fired, {hits} hit, {swatted} slapped, {caught} caught");
    }

    /// <summary>GhostGrab: the nearest catchable arrow (flying or lying) to a pinch point.</summary>
    public Arrow Nearest(Vector3 p, out float dist)
    {
        dist = float.PositiveInfinity;
        Arrow best = null;
        for (int i = 0; i < pool.Count; i++)
        {
            Arrow a = pool[i];
            if (a.State != 1 && a.State != 2) continue;
            float d = SegDist(a, p);
            if (d < dist)
            {
                dist = d;
                best = a;
            }
        }
        return best;
    }

    public void Take(Arrow a, string hand)
    {
        bool midair = a.State == 1;
        a.State = 3;
        caught++;
        Debug.Log($"[GOLIATH archer] t={Time.unscaledTime:F2}: {hand} CATCHES {(midair ? "an arrow in flight" : "a fallen arrow")} from {a.From}");
    }

    public void HoldAt(Arrow a, Vector3 p, Vector3 dir)
    {
        a.P = p;
        if (dir.sqrMagnitude > 1e-6f) a.V = dir.normalized * 0.01f;
        Place(a);
    }

    /// <summary>The pinch opened: over 0.8 m/s it is thrown (2 damage on whatever its tip goes through), else it drops.</summary>
    public void Let(Arrow a, Vector3 vel)
    {
        if (vel.magnitude > 0.8f)
        {
            a.State = 4;
            a.V = vel * 1.4f;
            a.Age = 0f;
            a.Hit.Clear();
            Debug.Log($"[GOLIATH archer] t={Time.unscaledTime:F2}: arrow THROWN BACK at {a.V.magnitude:F1} m/s (2 damage)");
        }
        else
        {
            a.State = 2;
            a.V = vel;
            a.Age = 0f;
        }
    }

    /// <summary>HandSmash, every tracked frame per hand: a fast palm through a flying arrow knocks it down.</summary>
    public void Swat(Vector3 palm, Vector3 vel)
    {
        if (vel.sqrMagnitude < 0.64f) return;
        for (int i = 0; i < pool.Count; i++)
        {
            Arrow a = pool[i];
            if (a.State != 1 || SegDist(a, palm) > 0.07f) continue;
            a.State = 2;
            a.V = vel * 0.5f + Vector3.down * 0.5f;
            a.Age = 0f;
            swatted++;
            if (f.Voices != null) f.Voices.Play(Sfx.Bang, a.P, 0.5f, 1.6f);
            Debug.Log($"[GOLIATH archer] t={Time.unscaledTime:F2}: arrow from {a.From} SLAPPED out of the air at {vel.magnitude:F1} m/s");
        }
    }

    void Update()
    {
        if (GhostArgue.ConversationActive) return;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        Vector3 head = f.HeadWorld;
        for (int i = 0; i < pool.Count; i++)
        {
            Arrow a = pool[i];
            if (a.State == 0 || a.State == 3) continue;
            a.Age += dt;
            float floor = f.FloorY;
            switch (a.State)
            {
                case 1:
                    a.V.y -= Drop * dt;
                    a.P += a.V * dt;
                    if (!a.Whooshed && (a.P - head).sqrMagnitude < 0.8f * 0.8f)
                    {
                        a.Whooshed = true;
                        if (f.Voices != null) f.Voices.Play(Sfx.Whoosh, a.P, 0.8f, 1f);
                    }
                    if ((Tip(a) - head).sqrMagnitude < HeadHitM * HeadHitM)
                    {
                        hits++;
                        Off(a);
                        if (game != null) game.ArrowHit(a.From);
                        continue;
                    }
                    if (a.P.y < floor || a.Age > 4f) a.State = 2;
                    break;
                case 2:
                    if (a.P.y > floor + 0.004f)
                    {
                        a.V.y -= 9.8f * dt;
                        a.P += a.V * dt;
                        if (a.P.y <= floor + 0.004f)
                        {
                            a.P.y = floor + 0.004f;
                            a.V = new Vector3(a.V.x, 0f, a.V.z).normalized * 0.01f;
                            a.Age = 0f;
                        }
                    }
                    else if (a.Age > 3f) Off(a);
                    break;
                case 4:
                    a.V.y -= 9.8f * 0.3f * dt;
                    a.P += a.V * dt;
                    Sweep(a);
                    if (a.P.y < floor || a.Age > 2f) a.State = 2;
                    break;
            }
            if (a.State != 0) Place(a);
        }
        FrameCost.Add(FrameCost.Arrows, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    void Sweep(Arrow a)
    {
        buf.Clear();
        Vector3 tip = Tip(a);
        IReadOnlyList<Ghost> live = f.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || a.Hit.Contains(g)) continue;
            if ((g.transform.position - tip).sqrMagnitude > 0.5f) continue;
            if (g.DistanceTo(tip) > 0.01f) continue;
            a.Hit.Add(g);
            buf.Add(g);
        }
        if (buf.Count == 0 || game == null) return;
        Debug.Log($"[GOLIATH archer] t={Time.unscaledTime:F2}: the thrown-back arrow goes through {buf.Count} ghost(s) ({buf[0].name}): 2 damage each");
        game.DamageKills(buf);
        for (int i = buf.Count - 1; i >= 0; i--) if (!buf[i].Alive) buf.RemoveAt(i);
        if (buf.Count > 0) game.DamageKills(buf);
        thrownKills++;
    }

    Vector3 Tip(Arrow a) => a.P + (a.V.sqrMagnitude > 1e-8f ? a.V.normalized : a.T.forward) * (LengthM * 0.5f);

    float SegDist(Arrow a, Vector3 p)
    {
        Vector3 dir = a.T.forward * (LengthM * 0.5f);
        Vector3 s0 = a.P - dir, s1 = a.P + dir;
        Vector3 d = s1 - s0;
        float t = Mathf.Clamp01(Vector3.Dot(p - s0, d) / Mathf.Max(d.sqrMagnitude, 1e-8f));
        return Vector3.Distance(p, s0 + d * t);
    }

    void Place(Arrow a)
    {
        if (a.V.sqrMagnitude > 1e-8f) a.T.SetPositionAndRotation(a.P, Quaternion.LookRotation(a.V.normalized, Vector3.up));
        else a.T.position = a.P;
    }

    void Off(Arrow a)
    {
        a.State = 0;
        a.T.gameObject.SetActive(false);
    }

    Arrow Get()
    {
        for (int i = 0; i < pool.Count; i++) if (pool[i].State == 0) return pool[i];
        if (pool.Count >= 16 || f.UnlitMaterial == null) return null;
        if (mesh == null)
        {
            mesh = ArrowMesh();
            shaftMat = new Material(f.UnlitMaterial) { renderQueue = 2400 };
            shaftMat.SetColor("_BaseColor", new Color32(0x6b, 0x4a, 0x2a, 0xff));
            headMat = new Material(f.UnlitMaterial) { renderQueue = 2400 };
            headMat.SetColor("_BaseColor", new Color32(0x8a, 0x8e, 0x90, 0xff));
            fletchMat = new Material(f.UnlitMaterial) { renderQueue = 2400 };
            fletchMat.SetColor("_BaseColor", new Color32(0x7a, 0x14, 0x14, 0xff));
        }
        var go = new GameObject("Arrow");
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { shaftMat, headMat, fletchMat };
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        go.SetActive(false);
        var a = new Arrow { T = go.transform };
        pool.Add(a);
        return a;
    }

    /// <summary>Unit length along +Z (-0.5 tail to 0.5 tip): a square shaft, a pyramid head, two crossed
    /// red fletch fins. Three submeshes.</summary>
    static Mesh ArrowMesh()
    {
        var v = new List<Vector3>();
        var shaft = new List<int>();
        var head = new List<int>();
        var fl = new List<int>();
        const float r = 0.018f;
        Vector3[] sq = { new Vector3(r, r), new Vector3(-r, r), new Vector3(-r, -r), new Vector3(r, -r) };
        for (int i = 0; i < 4; i++)
        {
            v.Add(sq[i] + Vector3.forward * -0.5f);
            v.Add(sq[i] + Vector3.forward * 0.38f);
        }
        for (int i = 0; i < 4; i++)
        {
            int a = i * 2, b = ((i + 1) % 4) * 2;
            shaft.AddRange(new[] { a, a + 1, b, b, a + 1, b + 1 });
        }
        int h0 = v.Count;
        const float hr = 0.05f;
        v.Add(new Vector3(hr, 0f, 0.36f)); v.Add(new Vector3(0f, hr, 0.36f)); v.Add(new Vector3(-hr, 0f, 0.36f)); v.Add(new Vector3(0f, -hr, 0.36f));
        v.Add(new Vector3(0f, 0f, 0.5f));
        for (int i = 0; i < 4; i++) head.AddRange(new[] { h0 + i, h0 + 4, h0 + (i + 1) % 4 });
        head.AddRange(new[] { h0, h0 + 1, h0 + 2, h0, h0 + 2, h0 + 3 });
        int f0 = v.Count;
        v.Add(new Vector3(0f, 0f, -0.48f)); v.Add(new Vector3(0f, 0.06f, -0.5f)); v.Add(new Vector3(0f, 0.04f, -0.3f)); v.Add(new Vector3(0f, 0f, -0.32f));
        v.Add(new Vector3(0f, 0f, -0.48f)); v.Add(new Vector3(0.06f, 0f, -0.5f)); v.Add(new Vector3(0.04f, 0f, -0.3f)); v.Add(new Vector3(0f, 0f, -0.32f));
        for (int k = 0; k < 2; k++)
        {
            int b = f0 + k * 4;
            fl.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3, b, b + 2, b + 1, b, b + 3, b + 2 });
        }
        var m = new Mesh { name = "Arrow" };
        m.SetVertices(v);
        m.subMeshCount = 3;
        m.SetTriangles(shaft, 0);
        m.SetTriangles(head, 1);
        m.SetTriangles(fl, 2);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
