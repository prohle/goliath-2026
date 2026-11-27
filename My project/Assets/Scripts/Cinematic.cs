using UnityEngine;

/// <summary>
/// Brief 53, the art essentials (the founder: "world-class, not childish"): the two biggest levers only.
/// - Lighting drama. Ghost world: near-darkness (WorldMode's baked ambient and moon cut by half, candle pools brighter
///   at the heart with a cubic falloff), the head-lamp dims to a faint cold key, and the four candle pools nearest the
///   player light the ghosts too (GoliathPools in the ghost shader, with the candles' own flicker), so a ghost walking
///   down the nave comes in and out of the light. Real room: the head-lamp becomes a warm key from above-left plus a
///   low cool fill (the flat grey ambient floor is gone), so creatures emerge shadowed, not evenly lit.
/// - The cinematic grade, ghost world only: slight desaturation, crushed blacks, cold shadows and warm highlights,
///   applied at the end of the GOLIATH shaders' fragments (GoliathGrade.hlsl): no post-processing pass, no blit, no
///   intermediate texture, nothing added to the Quest's frame beyond a few ALU ops per pixel.
/// Logged as "[GOLIATH light]" on every mode change.
/// </summary>
public class Cinematic : MonoBehaviour
{
    [Header("Ghost world")]
    [SerializeField] Vector4 grade = new Vector4(1f, 0.22f, 0.012f, 0.65f); // strength, desaturation, black crush (brief 55: 0.035 crushed the stone to black), split tone
    [SerializeField] Color shadowTint = new Color(0.84f, 0.95f, 1.2f);
    [SerializeField] Color highTint = new Color(1.14f, 1.0f, 0.82f);
    [SerializeField] Color worldFill = new Color(0.03f, 0.04f, 0.07f);
    [SerializeField] float worldKey = 0.3f;
    [SerializeField] Color worldKeyColour = new Color(0.72f, 0.8f, 1f);
    [Header("Real room")]
    [SerializeField] Color roomFill = new Color(0.085f, 0.1f, 0.135f);
    [SerializeField] float roomKey = 1.0f;
    [SerializeField] Color roomKeyColour = new Color(1f, 0.9f, 0.76f);

    static readonly int GradeId = Shader.PropertyToID("_GoliathGrade"), ShadowId = Shader.PropertyToID("_GoliathShadowTint"),
                        HighId = Shader.PropertyToID("_GoliathHighTint"), FillId = Shader.PropertyToID("_GoliathFill"),
                        PoolPId = Shader.PropertyToID("_GoliathPoolP"), PoolCId = Shader.PropertyToID("_GoliathPoolC");
    readonly Vector4[] poolP = new Vector4[4], poolC = new Vector4[4];
    WorldMode world;
    int mode = -1;
    int pools;
    Light lastKey;

    void Start()
    {
        world = GetComponent<WorldMode>();
        Shader.SetGlobalVector(ShadowId, shadowTint);
        Shader.SetGlobalVector(HighId, highTint);
        Shader.SetGlobalVectorArray(PoolPId, poolP);
        Shader.SetGlobalVectorArray(PoolCId, poolC);
    }

    void LateUpdate()
    {
        bool on = WorldMode.On && world != null;
        Light key = RenderSettings.sun;
        int m = on ? 1 : 0;
        if (m != mode || key != lastKey)
        {
            mode = m;
            lastKey = key; // the head-lamp is made by GameManager's display setup, maybe after the first frame
            Shader.SetGlobalVector(GradeId, on ? grade : Vector4.zero);
            Color fill = on ? worldFill : roomFill;
            Shader.SetGlobalVector(FillId, new Vector4(fill.r, fill.g, fill.b, 1f));
            if (key != null)
            {
                key.intensity = on ? worldKey : roomKey;
                key.color = on ? worldKeyColour : roomKeyColour;
            }
            if (!on)
            {
                for (int k = 0; k < poolP.Length; k++) { poolP[k] = Vector4.zero; poolC[k] = Vector4.zero; }
                Shader.SetGlobalVectorArray(PoolPId, poolP);
                Shader.SetGlobalVectorArray(PoolCId, poolC);
            }
            Debug.Log($"[GOLIATH light] {(on ? "GHOST WORLD" : "REAL ROOM")}: key {(key != null ? key.intensity.ToString("F2") : "none")} " +
                      $"({(on ? "cold, faint: the candles carry the light" : "warm, above-left")}), fill {fill.r:F3}/{fill.g:F3}/{fill.b:F3} " +
                      $"(cool, replaces the flat 0.16 ambient floor); grade {(on ? $"ON (desaturation {grade.y:F2}, black crush {grade.z:F3}, split tone {grade.w:F2}: cold shadows, warm highlights)" : "off")}");
        }
        if (!on) return;
        Camera eye = Camera.main;
        if (eye == null) return;
        // the pools around where the action is: a metre and a half in front of the eyes
        Vector3 at = eye.transform.position + Vector3.ProjectOnPlane(eye.transform.forward, Vector3.up).normalized * 1.5f;
        int n = world.NearestPools(at, poolP, poolC, world.Flicker);
        Shader.SetGlobalVectorArray(PoolPId, poolP);
        Shader.SetGlobalVectorArray(PoolCId, poolC);
        if (n != pools)
        {
            pools = n;
            Debug.Log($"[GOLIATH light] {n} candle pools light the ghosts (nearest to the action; the flicker rides in them)");
        }
    }
}
