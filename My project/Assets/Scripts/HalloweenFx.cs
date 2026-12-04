using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 32, the Halloween pass's effects (added at runtime by GhostFactory):
/// - the witch's death: her broom clatters to the floor as a short-lived physical prop (it falls, bounces
///   twice, lies there 2.5 s and sinks away);
/// - the jack-o'-lantern's death: pumpkin GUTS, orange stringy goo and pale seeds burst out, and the candle's
///   flame-soul escapes upward, a small orange wisp rising out of the wreckage for 1.6 s;
/// - the bat flocks: every 1-3 minutes 5-9 bats stream across the room between two wall-high points in ~4 s,
///   wings on a two-beat flap, a flutter of squeaks; once a session a set-piece flock of 22. They are fauna,
///   not enemies: a slap or a clap through one bursts it (+2 score, HandSmash.Track calls Swat); nothing
///   else touches them. One shared body mesh and one shared wing mesh, per-bat phase offsets.
/// Logged as "[GOLIATH witch]", "[GOLIATH pumpkin]", "[GOLIATH bats]".
/// </summary>
public class HalloweenFx : MonoBehaviour
{
    GhostFactory f;
    GameManager game;
    RoomScene room;
    Motes motes;
    Material wood, straw, batMat;
    Mesh stickMesh, bristleMesh, batBody, batWing;

    class Prop
    {
        public Transform T;
        public Vector3 V, Spin;
        public float Age;
        public int Bounces;
    }

    class Soul
    {
        public Vector3 P;
        public float Age;
        public float Size;
    }

    class Bat
    {
        public Transform T, WingL, WingR;
        public Vector3 A, B, C;
        public float Delay, Dur, Phase, Age;
        public bool Live;
    }

    readonly List<Prop> props = new List<Prop>();
    readonly List<Soul> souls = new List<Soul>();
    readonly List<Bat> bats = new List<Bat>();
    float nextFlock = -1f;
    bool setPieceDone;
    float setPieceAt = -1f;
    float playingSince = -1f;

    void Awake()
    {
        f = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
        room = GetComponent<RoomScene>();
    }

    void Ensure()
    {
        if (motes != null || f.UnlitMaterial == null) return;
        Transform eye = Camera.main != null ? Camera.main.transform : null;
        motes = Motes.Create("Halloween Motes", 640, Arcane.Make(f.UnlitMaterial, Color.white, Arcane.Dot, false, 6), eye);
        wood = new Material(f.UnlitMaterial) { renderQueue = 2400 };
        wood.SetColor("_BaseColor", new Color32(0x4a, 0x32, 0x20, 0xff));
        straw = new Material(f.UnlitMaterial) { renderQueue = 2400 };
        straw.SetColor("_BaseColor", new Color32(0xb9, 0x98, 0x5a, 0xff));
        batMat = new Material(f.UnlitMaterial) { renderQueue = 2400 };
        batMat.SetColor("_BaseColor", new Color32(0x1c, 0x15, 0x18, 0xff));
        stickMesh = Prism(0.5f, 0.5f, 6);
        bristleMesh = Prism(0.5f, 1.6f, 8);
        batBody = BatBody();
        batWing = BatWing();
    }

    /// <summary>GhostFactory/Ghost.Kill: the special deaths.</summary>
    public void Died(Ghost g)
    {
        Ensure();
        if (g.Locomotion == Ghost.Loco.Broom)
        {
            Broom(g);
            Debug.Log($"[GOLIATH witch] t={Time.unscaledTime:F2}: {g.name} KILLED {g.Where}: her broom clatters to the floor");
        }
        else if (g.Locomotion == Ghost.Loco.Hop)
        {
            Guts(g);
            Debug.Log($"[GOLIATH pumpkin] t={Time.unscaledTime:F2}: {g.name} KILLED {g.Where}: guts and seeds burst, the candle soul rises");
        }
    }

    void Broom(Ghost g)
    {
        if (wood == null) return;
        float len = g.HeightM * 1.25f;
        var root = new GameObject("Broom (prop)").transform;
        root.SetPositionAndRotation(g.Centre - g.transform.up * (g.HeightM * 0.25f), g.transform.rotation);
        var stick = new GameObject("Stick");
        stick.transform.SetParent(root, false);
        stick.transform.localScale = new Vector3(len * 0.03f, len * 0.03f, len);
        stick.AddComponent<MeshFilter>().sharedMesh = stickMesh;
        var mr = stick.AddComponent<MeshRenderer>();
        mr.sharedMaterial = wood;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var br = new GameObject("Bristles");
        br.transform.SetParent(root, false);
        br.transform.localPosition = new Vector3(0f, 0f, -len * 0.62f);
        br.transform.localScale = new Vector3(len * 0.12f, len * 0.12f, len * 0.3f);
        br.AddComponent<MeshFilter>().sharedMesh = bristleMesh;
        var mb = br.AddComponent<MeshRenderer>();
        mb.sharedMaterial = straw;
        mb.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        props.Add(new Prop
        {
            T = root,
            V = g.transform.forward * 0.4f + Vector3.up * 0.3f,
            Spin = new Vector3(Random.Range(-240f, 240f), Random.Range(-120f, 120f), Random.Range(-300f, 300f)),
        });
    }

    void Guts(Ghost g)
    {
        if (f.Voices != null) f.Voices.Play(Sfx.Squelch, g.Centre, 1f, Random.Range(0.9f, 1.1f));
        if (motes == null) return;
        float s = Mathf.Max(g.HeightM, 0.04f);
        Vector3 c = g.Centre;
        var goo = new Color(1f, 0.45f, 0.08f, 1f);
        var goo2 = new Color(0.85f, 0.3f, 0.05f, 1f);
        var seed = new Color(0.98f, 0.92f, 0.72f, 1f);
        for (int i = 0; i < 46; i++)
        {
            Vector3 d = Random.onUnitSphere;
            d.y = Mathf.Abs(d.y) * 0.8f + 0.2f;
            motes.Emit(c, d * (s * Random.Range(4f, 9f)), i % 3 == 0 ? goo2 : goo, s * Random.Range(0.08f, 0.16f), Random.Range(0.6f, 1.1f), s * 40f, 0.6f);
        }
        for (int i = 0; i < 22; i++)
        {
            Vector3 d = Random.onUnitSphere;
            d.y = Mathf.Abs(d.y) + 0.3f;
            motes.Emit(c, d * (s * Random.Range(5f, 11f)), seed, s * 0.06f, Random.Range(0.8f, 1.3f), s * 55f, 0.3f);
        }
        souls.Add(new Soul { P = c, Size = s });
    }

    /// <summary>HandSmash, every tracked frame per hand: a palm at slap speed through a bat bursts it.</summary>
    public void Swat(Vector3 palm, float speed)
    {
        if (speed < 1f || bats.Count == 0) return;
        for (int i = 0; i < bats.Count; i++)
        {
            Bat b = bats[i];
            if (!b.Live || b.Age < b.Delay) continue;
            if ((b.T.position - palm).sqrMagnitude > 0.08f * 0.08f) continue;
            b.Live = false;
            b.T.gameObject.SetActive(false);
            if (motes != null)
                for (int k = 0; k < 14; k++)
                    motes.Emit(b.T.position, Random.onUnitSphere * 0.5f, new Color(0.25f, 0.22f, 0.24f, 1f), 0.008f, 0.6f, 1.5f, 1f);
            if (f.Voices != null) f.Voices.Play(Sfx.BatSqueak, b.T.position, 1f, 1.3f);
            if (game != null) game.AddScore(2);
            Debug.Log($"[GOLIATH bats] t={Time.unscaledTime:F2}: a bat SWATTED at {speed:F1} m/s: +2");
        }
    }

    void Update()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float now = Time.unscaledTime;
        for (int i = props.Count - 1; i >= 0; i--)
        {
            Prop p = props[i];
            p.Age += dt;
            if (p.Age > 3.6f)
            {
                Destroy(p.T.gameObject);
                props.RemoveAt(i);
                continue;
            }
            float ground = f.GroundBelow(p.T.position + Vector3.up * 0.05f);
            if (p.Bounces < 3)
            {
                p.V.y -= 9.8f * dt;
                Vector3 n = p.T.position + p.V * dt;
                p.T.Rotate(p.Spin * dt, Space.Self);
                if (n.y <= ground + 0.004f)
                {
                    n.y = ground + 0.004f;
                    if (p.Bounces == 0 && f.Voices != null) f.Voices.Play(Sfx.Clatter, n, 0.9f, 1f);
                    p.Bounces++;
                    p.V = new Vector3(p.V.x * 0.5f, -p.V.y * 0.35f, p.V.z * 0.5f);
                    p.Spin *= 0.4f;
                    if (p.Bounces >= 3)
                    {
                        // lie flat on the floor
                        Vector3 fwd = p.T.forward;
                        fwd.y = 0f;
                        if (fwd.sqrMagnitude > 1e-6f) p.T.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                    }
                }
                p.T.position = n;
            }
            else if (p.Age > 2.8f) p.T.position += Vector3.down * (0.05f * dt); // sinks away
        }
        for (int i = souls.Count - 1; i >= 0; i--)
        {
            Soul s = souls[i];
            s.Age += dt;
            if (s.Age > 1.6f || motes == null)
            {
                souls.RemoveAt(i);
                continue;
            }
            // the candle's flame-wisp: it flickers upward, swaying, shrinking as it goes
            s.P += new Vector3(Mathf.Sin(s.Age * 9f) * 0.02f, 0.22f, Mathf.Cos(s.Age * 7f) * 0.02f) * dt;
            float k = 1f - s.Age / 1.6f;
            for (int e = 0; e < 2; e++)
            {
                Color c = Color.Lerp(new Color(1f, 0.85f, 0.3f, 1f), new Color(1f, 0.35f, 0.05f, 1f), Random.value);
                motes.Emit(s.P + Random.insideUnitSphere * s.Size * 0.15f, Vector3.up * 0.08f, c, s.Size * 0.12f * (0.5f + k), 0.35f, -0.3f, 0.5f);
            }
        }
        Flocks(dt, now);
        FrameCost.Add(FrameCost.Halloween, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    // ---------------------------------------------------------------- bats

    void Flocks(float dt, float now)
    {
        bool playing = game != null && game.IsPlaying;
        if (playing && playingSince < 0f) playingSince = now;
        if (nextFlock < 0f) nextFlock = now + Random.Range(40f, 90f);
        if (setPieceAt < 0f) setPieceAt = now + Random.Range(180f, 300f);
        if (now >= nextFlock)
        {
            nextFlock = now + Random.Range(60f, 180f);
            Flock(Random.Range(5, 10), false);
        }
        if (!setPieceDone && playing && now >= setPieceAt)
        {
            setPieceDone = true;
            Flock(22, true);
        }
        for (int i = 0; i < bats.Count; i++)
        {
            Bat b = bats[i];
            if (!b.Live) continue;
            b.Age += dt;
            float u = (b.Age - b.Delay) / b.Dur;
            if (u < 0f) continue;
            if (u >= 1f)
            {
                b.Live = false;
                b.T.gameObject.SetActive(false);
                continue;
            }
            if (!b.T.gameObject.activeSelf) b.T.gameObject.SetActive(true);
            Vector3 p = Bez(b.A, b.C, b.B, u) + new Vector3(0f, 0.03f * Mathf.Sin(b.Age * 11f + b.Phase), 0f);
            Vector3 tan = Bez(b.A, b.C, b.B, Mathf.Min(u + 0.02f, 1f)) - p;
            b.T.position = p;
            if (tan.sqrMagnitude > 1e-8f) b.T.rotation = Quaternion.LookRotation(tan, Vector3.up) * Quaternion.Euler(0f, 0f, 20f * Mathf.Sin(b.Age * 3f + b.Phase));
            // the two-beat flap: a fast downstroke, a slower recovery
            float w = Mathf.Repeat(b.Age * 9f + b.Phase, 1f);
            float flap = w < 0.4f ? Mathf.Lerp(55f, -45f, w / 0.4f) : Mathf.Lerp(-45f, 55f, (w - 0.4f) / 0.6f);
            b.WingL.localRotation = Quaternion.Euler(0f, 0f, flap);
            b.WingR.localRotation = Quaternion.Euler(0f, 180f, flap);
        }
    }

    static Vector3 Bez(Vector3 a, Vector3 c, Vector3 b, float u) => (1 - u) * (1 - u) * a + 2 * (1 - u) * u * c + u * u * b;

    public void ShowRecordingBats() => Flock(22, true);

    void Flock(int n, bool setPiece)
    {
        Ensure();
        if (batMat == null) return;
        Vector3 head = f.HeadWorld;
        Vector3 fwd = f.HeadForwardWorld;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        float hi = head.y + 0.35f;
        Vector3 a, b;
        System.Func<float> r = () => Random.value;
        if (room != null && room.Ready && room.WallCount > 1 &&
            room.TryPickWall(head, r, 1f, 5f, hi + 0.4f, out a, out _) && room.TryPickWall(head, r, 1f, 5f, hi + 0.4f, out b, out _) &&
            (a - b).sqrMagnitude > 1.5f)
        {
            a.y = Mathf.Max(a.y, hi);
            b.y = Mathf.Max(b.y, hi);
        }
        else
        {
            float side = Random.value < 0.5f ? -1f : 1f;
            a = head + fwd * 1.6f + right * (2.5f * side) + Vector3.up * 0.35f;
            b = head + fwd * 1.2f - right * (2.5f * side) + Vector3.up * 0.25f;
        }
        Vector3 c = Vector3.Lerp(a, b, 0.5f);
        c = Vector3.Lerp(c, head + fwd * 0.9f + Vector3.up * 0.3f, 0.6f); // they stream through in front of you
        int made = 0;
        for (int i = 0; i < bats.Count && made < n; i++)
            if (!bats[i].Live) made += Launch(bats[i], a, b, c, made, setPiece);
        while (made < n) made += Launch(NewBat(), a, b, c, made, setPiece);
        if (f.Voices != null)
        {
            f.Voices.Play(Sfx.BatSqueak, a, 0.9f, 1f);
            f.Voices.Play(Sfx.BatSqueak, c, 1f, 1.15f);
        }
        Debug.Log($"[GOLIATH bats] t={Time.unscaledTime:F2}: {(setPiece ? "THE SET-PIECE FLOCK" : "a flock")} of {n} bats streams from {a.ToString("F1")} to {b.ToString("F1")}");
    }

    int Launch(Bat b, Vector3 a, Vector3 bb, Vector3 c, int i, bool setPiece)
    {
        Vector3 j = Random.insideUnitSphere * (setPiece ? 0.5f : 0.3f);
        b.A = a + j;
        b.B = bb + j;
        b.C = c + j * 1.5f;
        b.Delay = i * (setPiece ? 0.12f : 0.15f) + Random.value * 0.25f;
        b.Dur = Random.Range(3.4f, 4.4f);
        b.Phase = Random.value * 7f;
        b.Age = 0f;
        b.Live = true;
        b.T.gameObject.SetActive(false);
        return 1;
    }

    Bat NewBat()
    {
        var root = new GameObject("Bat").transform;
        root.localScale = Vector3.one * Random.Range(0.85f, 1.15f);
        root.gameObject.AddComponent<MeshFilter>().sharedMesh = batBody;
        var mr = root.gameObject.AddComponent<MeshRenderer>();
        mr.sharedMaterial = batMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Transform Wing(string nm)
        {
            var w = new GameObject(nm).transform;
            w.SetParent(root, false);
            w.gameObject.AddComponent<MeshFilter>().sharedMesh = batWing;
            var r = w.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial = batMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return w;
        }
        var b = new Bat { T = root, WingL = Wing("Wing L"), WingR = Wing("Wing R") };
        bats.Add(b);
        return b;
    }

    /// <summary>A body: a stretched diamond with ears, 3 cm long (about 20 tris).</summary>
    static Mesh BatBody()
    {
        var v = new List<Vector3>
        {
            new Vector3(0f, 0f, 0.016f), new Vector3(0.006f, 0f, 0f), new Vector3(0f, 0.006f, 0f), new Vector3(-0.006f, 0f, 0f),
            new Vector3(0f, -0.005f, 0f), new Vector3(0f, 0f, -0.014f),
            new Vector3(0.003f, 0.01f, 0.01f), new Vector3(-0.003f, 0.01f, 0.01f), // ears
        };
        var t = new List<int> { 0, 1, 2, 0, 2, 3, 0, 3, 4, 0, 4, 1, 5, 2, 1, 5, 3, 2, 5, 4, 3, 5, 1, 4, 0, 2, 6, 0, 7, 2, 6, 2, 0, 2, 7, 0 };
        var m = new Mesh { name = "Bat Body" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        return m;
    }

    /// <summary>A membrane wing, scalloped trailing edge, double-sided: 3 fingers, 5.5 cm span.</summary>
    static Mesh BatWing()
    {
        var v = new List<Vector3>
        {
            new Vector3(0f, 0f, 0.006f), new Vector3(0.028f, 0.004f, 0.008f), new Vector3(0.055f, 0f, 0.002f),
            new Vector3(0.042f, 0f, -0.012f), new Vector3(0.026f, 0f, -0.006f), new Vector3(0.014f, 0f, -0.016f), new Vector3(0f, 0f, -0.01f),
        };
        var t = new List<int>();
        int[] fan = { 1, 2, 3, 4, 5, 6 };
        for (int i = 0; i < fan.Length - 1; i++)
        {
            t.Add(0); t.Add(fan[i]); t.Add(fan[i + 1]);
            t.Add(0); t.Add(fan[i + 1]); t.Add(fan[i]);
        }
        var m = new Mesh { name = "Bat Wing" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        return m;
    }

    /// <summary>A unit prism along +Z from -0.5 to 0.5: radius r0 at the back, r1 at the front.</summary>
    static Mesh Prism(float r0, float r1, int sides)
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i < sides; i++)
        {
            float a = i / (float)sides * Mathf.PI * 2f;
            v.Add(new Vector3(Mathf.Cos(a) * r0, Mathf.Sin(a) * r0, 0.5f));
            v.Add(new Vector3(Mathf.Cos(a) * r1, Mathf.Sin(a) * r1, -0.5f));
        }
        for (int i = 0; i < sides; i++)
        {
            int a = i * 2, b = ((i + 1) % sides) * 2;
            t.Add(a); t.Add(b); t.Add(a + 1);
            t.Add(b); t.Add(b + 1); t.Add(a + 1);
        }
        var m = new Mesh { name = "Prism" };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        return m;
    }
}
