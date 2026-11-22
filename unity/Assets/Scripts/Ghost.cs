using UnityEngine;

/// <summary>
/// One ghost soldier: marches straight at the head with a sideways drift (web waves.ts stepGhost),
/// walks with a bob and a lean (web horde.ts ghostMatrix), dies with the squash (web juice.ts
/// squashScale) and fades out while its particles rise. Built and owned by GhostFactory.
/// Positions are in the factory's Horde-local space, floor at y = 0.
/// </summary>
public class Ghost : MonoBehaviour
{
    GhostFactory f;
    Transform body;
    Material mat;
    float bx;
    float bz;
    float phase;
    float age;
    float speed;
    float bobT;
    float dyingMs = -1f;

    public bool Alive => dyingMs < 0f;

    public void Init(GhostFactory factory, Transform bodyTransform, Material bodyMaterial, Vector3 local,
                     float marchSpeed, float driftPhase, float bobOffset)
    {
        f = factory;
        body = bodyTransform;
        mat = bodyMaterial;
        bx = local.x;
        bz = local.z;
        speed = marchSpeed;
        phase = driftPhase;
        bobT = bobOffset;
        transform.localPosition = new Vector3(bx, 0f, bz);
        FaceHead(bx, bz);
        Pose(Vector3.one);
    }

    /// <summary>Start the death. Idempotent.</summary>
    public void Kill()
    {
        if (Alive) dyingMs = 0f;
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f); // web main loop caps dt at 50 ms
        bobT += dt;
        if (Alive)
        {
            March(dt);
            Pose(Vector3.one);
            return;
        }
        dyingMs += dt * 1000f;
        if (!f.SquashScale(dyingMs, out Vector3 squash, out float alphaK))
        {
            f.Release(this);
            return;
        }
        Pose(squash);
        f.SetAlpha(mat, alphaK);
    }

    void March(float dt)
    {
        age += dt;
        Vector3 head = f.HeadLocal;
        float s = f.WorldScale;
        float reach = f.ReachDist * s;
        float dx = head.x - bx;
        float dz = head.z - bz;
        float d = Mathf.Max(Mathf.Sqrt(dx * dx + dz * dz), 1e-6f);
        bool reached = d <= reach;
        if (!reached)
        {
            float step = Mathf.Min(speed * s * dt, d - reach);
            bx += dx / d * step;
            bz += dz / d * step;
            if (d - step <= reach + 1e-6f) reached = true;
        }
        float drift = f.DriftAmplitude * s * Mathf.Sin(age * f.DriftRadPerS + phase);
        float x = bx + (-dz / d) * drift; // perpendicular to the heading
        float z = bz + (dx / d) * drift;
        transform.localPosition = new Vector3(x, 0f, z);
        FaceHead(x, z);
        if (reached) f.Reached(this);
    }

    void FaceHead(float x, float z)
    {
        Vector3 head = f.HeadLocal;
        float yaw = Mathf.Atan2(head.x - x, head.z - z) * Mathf.Rad2Deg;
        transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>web horde.ts ghostMatrix: bob on y (scaled by squash y), lean on x, roll on z, then scale.</summary>
    void Pose(Vector3 squash)
    {
        float s = f.WorldScale;
        float step = bobT * f.StepRate;
        body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(step)) * f.BobHeight * s * squash.y, 0f);
        float lean = (f.LeanRad + Mathf.Sin(step) * f.LeanSwingRad) * Mathf.Rad2Deg;
        float roll = Mathf.Sin(step * 0.5f) * f.RollSwingRad * Mathf.Rad2Deg;
        body.localRotation = Quaternion.Euler(lean, 0f, roll);
        body.localScale = squash * s;
    }

    void OnDestroy()
    {
        if (mat != null) Destroy(mat);
    }
}
