using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 27, the bubble the seal blooms into: one translucent, iridescent, wobbling glass shell round every
/// ghost the loop caught (GOLIATH/Arcane glass on a 642-vertex icosphere, deformed on the CPU). Inside,
/// the ghosts know they are trapped: each runs at the wall, hits it (the shell bulges there and the
/// bubble bobs, a muffled bang, now and then their trapped voice), presses its face to the glass (often
/// on the side facing the player), then tries another wall. After riseDelayS it breaks free and floats
/// up, slow then faster, the ghosts tumbling. It pops - the full kill juice for everyone inside, a spatial
/// pop, shards and a small shake - at the room's real ceiling, at openSkyM over the floor where there is
/// none, or when a hand swishes through it (over swishPopMps). A slower hand bats it about (an impulse).
/// Never a silent despawn. Logged as "[GOLIATH trap]".
/// </summary>
public class TrapBubble : MonoBehaviour
{
    const float BloomS = 0.3f;
    const float RiseDelayS = 1.5f;
    const float OpenSkyM = 2.5f;
    const float SwishPopMps = 1.5f;
    const float BatMinMps = 0.3f;
    const float MaxLifeS = 15f;
    const float InsideG = 3.4f;

    class Inmate
    {
        public Ghost G;
        public Vector3 C, V, Target;
        public float PressUntil;
        public float NextVoice;
        public float Yaw;
        public Vector3 TumbleAxis;
        public float TumblePhase;
    }

    struct Dent
    {
        public Vector3 N;
        public float Amp;
        public float T0;
    }

    TrapCircle owner;
    readonly List<Inmate> inmates = new List<Inmate>();
    readonly List<Ghost> killBuf = new List<Ghost>();
    readonly Dent[] dents = new Dent[6];
    int nextDent;
    Mesh mesh;
    Vector3[] baseN, verts;
    Material mat;
    Vector3 centre, vel, bob, bobV;
    float r, h, age, groundY, riseT = -1f, nextBang, nextBat, ceilingY, nextCeiling;
    bool haveCeiling, popped;

    public Vector3 Centre => centre;
    public bool Rising => riseT >= 0f;
    public float Radius => r;

    static Mesh sphere;

    /// <summary>The bloom: round the caught ghosts, sized to hold them all; they are pulled in.</summary>
    public static TrapBubble Create(TrapCircle owner, List<Ghost> ghosts, float elapsed)
    {
        var caught = new List<Ghost>();
        foreach (Ghost g in ghosts)
            if (g != null && g.Alive && !g.Held && !g.Trapped && !g.Entombed) caught.Add(g);
        if (caught.Count == 0)
        {
            Debug.Log("[GOLIATH trap] the caught ghosts were gone before the bubble formed (taken, killed)");
            return null;
        }
        var go = new GameObject("Trap Bubble");
        var b = go.AddComponent<TrapBubble>();
        b.owner = owner;
        b.age = elapsed;
        GhostFactory f = owner.Factory;
        b.h = f.GhostHeightM;
        Vector3 c = Vector3.zero;
        float ground = float.PositiveInfinity;
        foreach (Ghost g in caught)
        {
            c += g.Centre;
            ground = Mathf.Min(ground, g.transform.position.y);
        }
        c /= caught.Count;
        float spread = 0f, hull = 0f;
        foreach (Ghost g in caught)
        {
            spread = Mathf.Max(spread, Vector3.Distance(g.Centre, c));
            Bounds vb = g.VisualBounds; // brief 36: the shell must swallow every visible limb
            hull = Mathf.Max(hull, Vector3.Distance(vb.center, c) + vb.extents.magnitude + 0.01f);
        }
        b.r = Mathf.Clamp(Mathf.Max(spread + 1.0f * b.h, hull), 1.0f * b.h, 0.7f);
        // resting on the surface they stood on (the floor, a table), or where they hang in the air
        b.groundY = Mathf.Min(ground, c.y - b.h * 0.5f);
        b.centre = new Vector3(c.x, Mathf.Max(c.y, b.groundY + b.r), c.z);
        foreach (Ghost g in caught)
        {
            g.Trap();
            b.inmates.Add(new Inmate
            {
                G = g,
                C = g.Centre - b.centre,
                Yaw = g.transform.eulerAngles.y,
                Target = b.NewTarget(),
                NextVoice = Time.unscaledTime + Random.Range(0.2f, 1.2f),
                TumbleAxis = Random.onUnitSphere,
                TumblePhase = Random.value * 6f,
            });
        }
        b.Build();
        Debug.Log($"[GOLIATH trap] t={Time.unscaledTime:F2}: BUBBLE round {caught.Count} ghost(s), radius {b.r * 100f:F0} cm, " +
                  $"at {b.centre.ToString("F2")}, {b.centre.y - f.FloorY:F2} m over the floor; rises in {RiseDelayS:F1} s");
        return b;
    }

    void Build()
    {
        if (sphere == null) sphere = Icosphere(3);
        mesh = Instantiate(sphere);
        mesh.name = "Bubble";
        mesh.MarkDynamic();
        baseN = sphere.normals;
        verts = new Vector3[baseN.Length];
        mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 3f);
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = gameObject.AddComponent<MeshRenderer>();
        mat = Arcane.Make(owner.Factory.UnlitMaterial, new Color(0.88f, 0.95f, 1f, 1f), null, true, 10);
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        transform.position = centre;
        Deform(0f);
    }

    Vector3 NewTarget()
    {
        Vector3 eye = owner != null ? owner.Factory.HeadWorld : Vector3.zero;
        Vector3 d = Random.value < 0.5f ? eye - centre : Random.onUnitSphere; // half the time: the side facing you
        d.y = Random.value < 0.25f ? Random.Range(0.2f, 0.7f) : 0f;            // now and then it leaps at the top
        return d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
    }

    void Update()
    {
        if (popped) return;
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float now = Time.unscaledTime;
        age += dt;
        GhostFactory f = owner.Factory;
        int alive = 0;
        for (int i = 0; i < inmates.Count; i++)
            if (inmates[i].G != null && inmates[i].G.Alive) alive++;
        if (alive == 0)
        {
            Pop("empty (its ghosts were killed or dismissed)");
            return;
        }
        float bloom = Mathf.Clamp01(age / BloomS);
        float scale = bloom < 1f ? EaseOutBack(bloom) : 1f;

        // the shell's own motion
        if (riseT < 0f && age >= BloomS + RiseDelayS)
        {
            riseT = 0f;
            Debug.Log($"[GOLIATH trap] t={now:F2}: the bubble breaks free of the floor and rises ({alive} inside)");
        }
        if (riseT >= 0f)
        {
            riseT += dt;
            float target = Mathf.Min(0.06f + 0.45f * riseT * riseT, 0.75f); // slow at first, then rising
            vel.y += (target - vel.y) * Mathf.Min(1f, 2.5f * dt);
            vel.x += Mathf.Sin(age * 1.3f) * 0.02f * dt; // a lazy drift
        }
        else vel.y = 0f;
        vel.x *= Mathf.Max(0f, 1f - 1.2f * dt);
        vel.z *= Mathf.Max(0f, 1f - 1.2f * dt);
        centre += vel * dt;
        if (centre.y < groundY + r) centre.y = groundY + r;
        // the bob from the blows inside: a damped spring
        bobV += (-bob * 60f - bobV * 7f) * dt;
        bob += bobV * dt;
        transform.position = centre + bob;

        Hands(now);
        if (popped) return;
        Inside(dt, now, scale);
        Deform(scale);
        Ceiling(now, f);
        if (!popped && age > MaxLifeS) Pop("timeout");
        FrameCost.Add(FrameCost.Trap, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    /// <summary>A hand through the shell: fast = the swish pops it; slower = it is batted away.</summary>
    void Hands(float now)
    {
        IReadOnlyList<HandPose.Hand> hands = owner.Pose.Hands;
        for (int i = 0; i < hands.Count; i++)
        {
            HandPose.Hand hd = hands[i];
            if (!hd.Tracked) continue;
            for (int k = 0; k < 2; k++)
            {
                Vector3 p = k == 0 ? hd.Palm : hd.Tip;
                Vector3 v = k == 0 ? hd.PalmVel : hd.TipVel;
                Vector3 d = p - transform.position;
                if (d.magnitude > r + 0.02f) continue;
                float speed = v.magnitude;
                if (age > BloomS && speed >= SwishPopMps)
                {
                    Pop($"SWISH ({hd.Side} {(k == 0 ? "palm" : "fingertip")} at {speed:F2} m/s, pops over {SwishPopMps:F1})");
                    return;
                }
                if (speed >= BatMinMps && now >= nextBat)
                {
                    nextBat = now + 0.25f;
                    vel += v * 0.8f;
                    Vector3 n = d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.up;
                    AddDent(n, -0.12f * r * Mathf.Clamp01(speed / SwishPopMps));
                    bobV += v * 0.3f;
                    Debug.Log($"[GOLIATH trap] t={now:F2}: bubble BATTED by the {hd.Side} {(k == 0 ? "palm" : "fingertip")} at {speed:F2} m/s");
                }
            }
        }
    }

    /// <summary>The ghosts inside: run at a wall, hit it, press against it, try another; fall when it rises.</summary>
    void Inside(float dt, float now, float scale)
    {
        float rh = Mathf.Max((r - 0.25f * h) * scale, 0.05f * h);
        float rv = Mathf.Max((r - 0.5f * h) * scale, 0.05f * h);
        float run = 2.6f * h;
        Vector3 eye = owner.Factory.HeadWorld;
        for (int i = 0; i < inmates.Count; i++)
        {
            Inmate m = inmates[i];
            if (m.G == null || !m.G.Alive) continue;
            m.V.y -= InsideG * dt;
            bool pressing = now < m.PressUntil;
            if (pressing) m.V *= Mathf.Max(0f, 1f - 8f * dt);
            else
            {
                Vector3 want = m.Target * run;
                m.V.x += (want.x - m.V.x) * Mathf.Min(1f, 5f * dt);
                m.V.z += (want.z - m.V.z) * Mathf.Min(1f, 5f * dt);
                if (want.y > 0f && m.V.y < want.y && m.C.y < -0.5f * rv) m.V.y = want.y * 1.6f; // the leap
            }
            // a little room for each other
            for (int j = 0; j < inmates.Count; j++)
            {
                if (j == i || inmates[j].G == null) continue;
                Vector3 sep = m.C - inmates[j].C;
                float sd = sep.magnitude;
                if (sd < 0.55f * h && sd > 1e-5f) m.V += sep / sd * (0.55f * h - sd) * 12f * dt;
            }
            m.C += m.V * dt;
            // the wall: an ellipsoid (the body is taller than it is wide)
            Vector3 q = new Vector3(m.C.x / rh, m.C.y / rv, m.C.z / rh);
            if (q.sqrMagnitude > 1f)
            {
                q.Normalize();
                m.C = new Vector3(q.x * rh, q.y * rv, q.z * rh);
                Vector3 n = new Vector3(q.x / rh, q.y / rv, q.z / rh).normalized;
                float hit = Vector3.Dot(m.V, n);
                if (hit > 0f) m.V -= n * hit * 1.35f; // it bounces off the glass
                if (hit > 0.35f * run && n.y > -0.7f && scale >= 1f)
                {
                    float k = Mathf.Clamp01(hit / run);
                    AddDent(n, 0.08f * r * k);
                    bobV += n * 0.25f * k * h * 4f;
                    if (now >= nextBang && owner.Voices != null)
                    {
                        nextBang = now + 0.12f;
                        owner.Voices.Play(Sfx.Bang, transform.position + n * r, 0.35f + 0.5f * k, Random.Range(0.85f, 1.15f));
                    }
                    if (now >= m.NextVoice && owner.Voices != null)
                    {
                        m.NextVoice = now + Random.Range(1.1f, 2.2f);
                        owner.Voices.Say(m.G, VoiceKind.Trapped);
                    }
                    if (Random.value < 0.65f) m.PressUntil = now + Random.Range(0.3f, 0.9f); // its face to the glass
                    m.Target = NewTarget();
                }
            }
            // turned to the wall it presses or the way it runs; tumbling once the bubble rises
            Vector3 face = now < m.PressUntil ? new Vector3(m.C.x, 0f, m.C.z) : new Vector3(m.V.x, 0f, m.V.z);
            if (face.sqrMagnitude > 1e-6f) m.Yaw = Mathf.MoveTowardsAngle(m.Yaw, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg, 540f * dt);
            Quaternion rot = Quaternion.Euler(0f, m.Yaw, 0f);
            if (riseT >= 0f)
            {
                m.TumblePhase += dt * (2f + 3f * Mathf.Min(riseT, 2f));
                float amp = Mathf.Min(15f + 25f * riseT, 50f);
                rot = Quaternion.AngleAxis(amp * Mathf.Sin(m.TumblePhase), m.TumbleAxis) * rot;
            }
            Vector3 centreW = transform.position + m.C;
            m.G.TrappedAt(centreW - rot * Vector3.up * (0.5f * m.G.HeightM), rot);
        }
    }

    void AddDent(Vector3 n, float amp)
    {
        dents[nextDent] = new Dent { N = n, Amp = amp, T0 = age };
        nextDent = (nextDent + 1) % dents.Length;
    }

    /// <summary>The shell: a slow jelly wobble, plus a bulge (or, batted, a dent) at each blow ringing out.</summary>
    void Deform(float scale)
    {
        float t = age;
        for (int i = 0; i < baseN.Length; i++)
        {
            Vector3 n = baseN[i];
            float rr = r * (1f + 0.022f * Mathf.Sin(t * 5.1f + n.y * 3.3f + n.x * 2.1f) + 0.014f * Mathf.Sin(t * 7.7f + n.z * 4f));
            for (int d = 0; d < dents.Length; d++)
            {
                if (dents[d].Amp == 0f) continue;
                float a = t - dents[d].T0;
                if (a > 0.8f) continue;
                float dot = Vector3.Dot(n, dents[d].N);
                if (dot <= 0.55f) continue;
                float w = (dot - 0.55f) / 0.45f;
                rr += dents[d].Amp * w * w * Mathf.Exp(-a * 6f) * Mathf.Cos(a * 26f);
            }
            verts[i] = n * (rr * scale);
        }
        mesh.vertices = verts;
    }

    void Ceiling(float now, GhostFactory f)
    {
        if (now >= nextCeiling)
        {
            nextCeiling = now + 0.2f;
            haveCeiling = f.Room != null && f.Room.CeilingAt(centre, out ceilingY);
        }
        float top = centre.y + r;
        if (haveCeiling && top >= ceilingY - 0.005f) Pop($"the CEILING at {ceilingY - f.FloorY:F2} m");
        else if (!haveCeiling && centre.y - f.FloorY >= OpenSkyM) Pop($"OPEN SKY ({OpenSkyM:F1} m, no ceiling over it): the juice rains down");
    }

    /// <summary>The bang: every ghost inside dies with the full kill juice; shards, a spatial pop, a small shake.</summary>
    void Pop(string why)
    {
        if (popped) return;
        popped = true;
        killBuf.Clear();
        for (int i = 0; i < inmates.Count; i++)
            if (inmates[i].G != null && inmates[i].G.Alive) killBuf.Add(inmates[i].G);
        GameManager game = owner.Game;
        Vector3 at = transform.position;
        if (owner.Voices != null) owner.Voices.Play(Sfx.Pop, at, 1f, Mathf.Clamp(0.12f / Mathf.Max(r, 0.05f), 0.7f, 1.3f));
        Motes motes = owner.Motes;
        if (motes != null)
        {
            for (int i = 0; i < 56; i++)
            {
                Vector3 n = Random.onUnitSphere;
                Color c = Color.HSVToRGB(Random.value, 0.25f, 1f);
                c.a = 0.85f;
                motes.Emit(at + n * r, n * Random.Range(0.6f, 1.4f) * Mathf.Max(r / 0.12f, 0.6f), c,
                           Random.Range(0.004f, 0.009f), Random.Range(0.45f, 0.85f), 2.2f, 1.5f);
            }
        }
        int kills = 0;
        if (game != null) game.DamageKills(killBuf, 1, "bubble");
        foreach (Ghost ghost in killBuf)
        {
            if (!ghost.Alive) kills++;
            else ghost.Knockback(ghost.Centre - at, 1f);
        }
        Debug.Log($"[GOLIATH trap] t={Time.unscaledTime:F2}: POP by {why}: {kills} killed, at {at.ToString("F2")} " +
                  $"({at.y - owner.Factory.FloorY:F2} m up), {age:F1} s after the seal");
        owner.Popped(this, kills);
        Destroy(mat);
        Destroy(mesh);
        Destroy(gameObject);
    }

    static float EaseOutBack(float k)
    {
        const float c = 1.7f;
        return 1f + (c + 1f) * Mathf.Pow(k - 1f, 3f) + c * Mathf.Pow(k - 1f, 2f);
    }

    /// <summary>A unit icosphere (subdiv 3: 642 vertices, 1280 triangles), normals = positions.</summary>
    static Mesh Icosphere(int subdiv)
    {
        float t = (1f + Mathf.Sqrt(5f)) / 2f;
        var v = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
        var f = new List<int>
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        for (int s = 0; s < subdiv; s++)
        {
            var cache = new Dictionary<long, int>();
            var nf = new List<int>(f.Count * 4);
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out int m)) return m;
                v.Add(((v[a] + v[b]) * 0.5f).normalized);
                cache[key] = v.Count - 1;
                return v.Count - 1;
            }
            for (int i = 0; i < f.Count; i += 3)
            {
                int a = f[i], b = f[i + 1], c = f[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            f = nf;
        }
        var mesh = new Mesh { name = "Icosphere" };
        mesh.SetVertices(v);
        mesh.SetNormals(v);
        mesh.SetTriangles(f, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}
