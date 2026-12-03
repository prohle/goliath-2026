using UnityEngine;

/// <summary>
/// Brief 23: legs, not gliding. The creature glbs are one rig-less mesh each, so the rig is guessed
/// from build_creatures.py's proportions (hips at 0.47 of the height, knees 0.25, ankles 0.06, shoulders
/// 0.765) and the mesh itself (leg spacing from the knee band, shoulder width from the chest band), then
/// skinned at runtime: 12 bones (body, per side thigh/shin/foot, per side arm/forearm, the head), soft weights
/// across the hip, knee, ankle, elbow and neck bands so the joints bend instead of tearing. Brief 26: the head
/// bone (pivot on the neck at neckK of the height) turns the head toward the player's eyes. One skinned copy per glb, shared.
/// Brief 69: per-side forearm bones (elbow at ElbowK of the height, proportions after the Universal
/// Animation Library's human skeleton, upper arm and forearm about equal length) so the ghosts' arms
/// bend at the elbow instead of swinging as one stick.
/// Built once per glb on first spawn; null when the mesh is not CPU-readable (the ghost then keeps the
/// old bob-and-lean).
/// </summary>
public sealed class WalkRig
{
    public const int BoneCount = 12;
    public const int Body = 0, ThighA = 1, ShinA = 2, FootA = 3, ThighB = 4, ShinB = 5, FootB = 6, ArmA = 7, ArmB = 8, Head = 9,
                     ForearmA = 10, ForearmB = 11;

    const float HipK = 0.47f, KneeK = 0.25f, AnkleK = 0.06f, ShoulderK = 0.765f;
    // Brief 69: the elbow band. The UAL human skeleton puts the elbow about midway down the hanging arm;
    // with the shoulder at 0.765 and hands reaching to ~0.30 of the height, the elbow lands near 0.60.
    const float ElbowK = 0.60f;
    // Brief 26: the neck band. Above neckHi the vertex follows the head fully; the blend over the band
    // twists the neck instead of shearing the collar.
    const float NeckLoK = 0.78f, NeckHiK = 0.85f, NeckPivotK = 0.80f;

    public Mesh Mesh;
    /// <summary>Bone pivots in mesh space (Body is the origin).</summary>
    public readonly Vector3[] Pivot = new Vector3[BoneCount];
    /// <summary>Hip to ankle, mesh units.</summary>
    public float LegLength;
    public Vector3 ThighRest; // unit, hip to knee
    public Vector3 ShinRest;  // unit, knee to ankle
    public float ThighLen;
    public float ShinLen;

    public static WalkRig Build(Mesh src)
    {
        if (src == null || !src.isReadable) return null;
        Vector3[] v = src.vertices;
        Bounds b = src.bounds;
        float h = b.max.y;
        if (v.Length == 0 || h <= 1e-4f) return null;

        float hipY = HipK * h;
        float kneeY = KneeK * h;
        float ankleY = Mathf.Min(Mathf.Max(AnkleK * h, b.min.y + 0.04f * h), kneeY - 0.06f * h);
        float shoulderY = ShoulderK * h;
        float elbowY = ElbowK * h;

        // Leg spacing: mean |x| across the knee band (the leg rings, or a robe's hem).
        float sum = 0f, chest = 0f;
        int n = 0;
        for (int i = 0; i < v.Length; i++)
        {
            float y = v[i].y, ax = Mathf.Abs(v[i].x);
            if (Mathf.Abs(y - kneeY) < 0.04f * h) { sum += ax; n++; }
            if (y > 0.55f * h && y < 0.75f * h && ax > chest) chest = ax;
        }
        float legX = Mathf.Clamp(n > 0 ? sum / n : 0.06f * h, 0.03f * h, 0.15f * h);
        if (chest < legX * 1.5f) chest = legX * 1.5f;
        float shoulderX = 0.82f * chest;

        var rig = new WalkRig();
        rig.Pivot[Body] = Vector3.zero;
        rig.Pivot[ThighA] = new Vector3(-legX, hipY, 0f);
        rig.Pivot[ShinA] = new Vector3(-legX, kneeY, 0f);
        rig.Pivot[FootA] = new Vector3(-legX, ankleY, 0f);
        rig.Pivot[ThighB] = new Vector3(legX, hipY, 0f);
        rig.Pivot[ShinB] = new Vector3(legX, kneeY, 0f);
        rig.Pivot[FootB] = new Vector3(legX, ankleY, 0f);
        rig.Pivot[ArmA] = new Vector3(-shoulderX, shoulderY, 0f);
        rig.Pivot[ArmB] = new Vector3(shoulderX, shoulderY, 0f);
        rig.Pivot[ForearmA] = new Vector3(-shoulderX, elbowY, 0f);
        rig.Pivot[ForearmB] = new Vector3(shoulderX, elbowY, 0f);
        rig.Pivot[Head] = new Vector3(0f, NeckPivotK * h, 0f);
        rig.ThighLen = hipY - kneeY;
        rig.ShinLen = kneeY - ankleY;
        rig.LegLength = rig.ThighLen + rig.ShinLen;
        rig.ThighRest = Vector3.down;
        rig.ShinRest = Vector3.down;

        var weights = new BoneWeight[v.Length];
        int[] bi = new int[7];
        float[] wi = new float[7];
        for (int i = 0; i < v.Length; i++)
        {
            float x = v[i].x, y = v[i].y, ax = Mathf.Abs(x);
            bool a = x < 0f;
            // Arms: outside the torso, between the hands' reach and the shoulder.
            float arm = Smooth(0.64f * chest, 0.76f * chest, ax) *
                        Smooth(0.28f * h, 0.34f * h, y) * (1f - Smooth(0.79f * h, 0.86f * h, y));
            // Brief 69: the arm's weight splits at the elbow band — above it follows the upper-arm bone,
            // below it the forearm (and the hand), so the elbow folds instead of the arm swinging as a stick.
            float fore = 1f - Smooth(elbowY - 0.04f * h, elbowY + 0.04f * h, y);
            // Legs: below the hip band, not the strip between the legs (a robe's middle stays put).
            float leg = (1f - Smooth(hipY - 0.05f * h, hipY + 0.02f * h, y)) * Smooth(0.2f * legX, 0.7f * legX, ax);
            leg *= 1f - arm;
            float head = Smooth(NeckLoK * h, NeckHiK * h, y) * (1f - arm);
            float shin = 1f - Smooth(kneeY - 0.04f * h, kneeY + 0.04f * h, y);
            float foot = 1f - Smooth(ankleY - 0.01f * h, ankleY + 0.03f * h, y);
            float wFoot = leg * foot;
            float wShin = leg * shin * (1f - foot);
            float wThigh = leg * (1f - shin);
            float wBody = Mathf.Max(0f, 1f - leg - arm - head);
            bi[0] = Body; wi[0] = wBody;
            bi[1] = a ? ThighA : ThighB; wi[1] = wThigh;
            bi[2] = a ? ShinA : ShinB; wi[2] = wShin;
            bi[3] = a ? FootA : FootB; wi[3] = wFoot;
            bi[4] = a ? ArmA : ArmB; wi[4] = arm * (1f - fore);
            bi[5] = Head; wi[5] = head;
            bi[6] = a ? ForearmA : ForearmB; wi[6] = arm * fore;
            weights[i] = Pack(bi, wi);
        }

        Mesh m = Object.Instantiate(src);
        m.name = src.name + " (walk)";
        m.boneWeights = weights;
        var bind = new Matrix4x4[BoneCount];
        for (int i = 0; i < BoneCount; i++) bind[i] = Matrix4x4.Translate(-rig.Pivot[i]);
        m.bindposes = bind;
        rig.Mesh = m;
        return rig;
    }

    static float Smooth(float e0, float e1, float x)
    {
        float t = Mathf.Clamp01((x - e0) / (e1 - e0));
        return t * t * (3f - 2f * t);
    }

    /// <summary>The four heaviest of the (bone, weight) pairs, normalised, heaviest first. Sorts in place.</summary>
    static BoneWeight Pack(int[] bi, float[] wi)
    {
        for (int i = 1; i < bi.Length; i++)
            for (int j = i; j > 0 && wi[j] > wi[j - 1]; j--)
            {
                (wi[j], wi[j - 1]) = (wi[j - 1], wi[j]);
                (bi[j], bi[j - 1]) = (bi[j - 1], bi[j]);
            }
        float s = wi[0] + wi[1] + wi[2] + wi[3];
        if (s <= 1e-6f) return new BoneWeight { boneIndex0 = Body, weight0 = 1f };
        return new BoneWeight
        {
            boneIndex0 = bi[0], weight0 = wi[0] / s,
            boneIndex1 = bi[1], weight1 = wi[1] / s,
            boneIndex2 = bi[2], weight2 = wi[2] / s,
            boneIndex3 = bi[3], weight3 = wi[3] / s,
        };
    }
}

/// <summary>
/// One ghost's bones and its gait. Stride: the gait phase advances with distance walked, never with
/// time, so a planted foot is fixed on the floor while the body passes over it (plant, hold, swing,
/// plant). Each foot: stance (stanceShare of the cycle) slides back under the hip at exactly the walking
/// speed; swing lifts it, carries it forward, sets it down. The two legs are half a cycle apart; each
/// leg is a two-bone IK chain (hip pivot, knee bending forward) to its foot target; the foot stays level
/// on the floor in stance and tips toe-down in swing; each arm swings against its own leg.
/// Flail: held, flying or climbing, the legs kick and the arms paw on a clock.
/// </summary>
public sealed class WalkLegs
{
    public struct Gait
    {
        public float StanceShare;
        public float StrideLegs;
        public float FootLiftLegs;
        public float LeanRad;
        public float ArmSwingDeg;
        public float ToeDownDeg;
    }

    readonly WalkRig rig;
    readonly Transform[] t = new Transform[WalkRig.BoneCount];

    public Transform[] Bones => t;
    public WalkRig Rig => rig;

    public WalkLegs(WalkRig walkRig, Transform body)
    {
        rig = walkRig;
        t[WalkRig.Body] = body;
        t[WalkRig.ThighA] = Make("ThighA", body, rig.Pivot[WalkRig.ThighA]);
        t[WalkRig.ShinA] = Make("ShinA", t[WalkRig.ThighA], rig.Pivot[WalkRig.ShinA] - rig.Pivot[WalkRig.ThighA]);
        t[WalkRig.FootA] = Make("FootA", t[WalkRig.ShinA], rig.Pivot[WalkRig.FootA] - rig.Pivot[WalkRig.ShinA]);
        t[WalkRig.ThighB] = Make("ThighB", body, rig.Pivot[WalkRig.ThighB]);
        t[WalkRig.ShinB] = Make("ShinB", t[WalkRig.ThighB], rig.Pivot[WalkRig.ShinB] - rig.Pivot[WalkRig.ThighB]);
        t[WalkRig.FootB] = Make("FootB", t[WalkRig.ShinB], rig.Pivot[WalkRig.FootB] - rig.Pivot[WalkRig.ShinB]);
        t[WalkRig.ArmA] = Make("ArmA", body, rig.Pivot[WalkRig.ArmA]);
        t[WalkRig.ArmB] = Make("ArmB", body, rig.Pivot[WalkRig.ArmB]);
        t[WalkRig.ForearmA] = Make("ForearmA", t[WalkRig.ArmA], rig.Pivot[WalkRig.ForearmA] - rig.Pivot[WalkRig.ArmA]);
        t[WalkRig.ForearmB] = Make("ForearmB", t[WalkRig.ArmB], rig.Pivot[WalkRig.ForearmB] - rig.Pivot[WalkRig.ArmB]);
        t[WalkRig.Head] = Make("Head", body, rig.Pivot[WalkRig.Head]);
    }

    /// <summary>The head bone (brief 26: it turns to watch the player's eyes).</summary>
    public Transform Head => t[WalkRig.Head];

    static Transform Make(string name, Transform parent, Vector3 local)
    {
        Transform x = new GameObject(name).transform;
        x.SetParent(parent, false);
        x.localPosition = local;
        return x;
    }

    /// <summary>Metres the body moves per full gait cycle (two steps) at mesh scale k.</summary>
    public float StrideM(float k, float strideLegs) => rig.LegLength * strideLegs * k;

    /// <summary>
    /// Pose both legs and arms for gait phase u (0..1, leg A's heel strike at 0). The body transform must
    /// already carry this frame's bob, lean, roll and scale (root space = the ghost's transform). rootLift:
    /// brief 36's feet anchor, root metres (the soles on the surface; body.localPosition carries it too).
    /// </summary>
    public void Stride(float u, in Gait g, float rootLift = 0f)
    {
        Transform body = t[WalkRig.Body];
        Vector3 bodyPos = body.localPosition;
        Quaternion bodyRot = body.localRotation;
        Quaternion inv = Quaternion.Inverse(bodyRot);
        Vector3 kv = body.localScale;
        Vector3 invK = new Vector3(1f / Mathf.Max(kv.x, 1e-6f), 1f / Mathf.Max(kv.y, 1e-6f), 1f / Mathf.Max(kv.z, 1e-6f));
        Vector3 pole = bodyRot * Vector3.forward;
        float L = rig.LegLength;
        float half = g.StanceShare * g.StrideLegs * L * 0.5f; // stance sweep, each side of the hip, mesh units
        float centreZ = rig.Pivot[WalkRig.ThighA].y * Mathf.Sin(g.LeanRad); // the lean carries the hips forward

        for (int side = 0; side < 2; side++)
        {
            int thigh = side == 0 ? WalkRig.ThighA : WalkRig.ThighB;
            int shin = thigh + 1, foot = thigh + 2;
            float p = Mathf.Repeat(u + side * 0.5f, 1f);
            float z, lift, toe;
            if (p < g.StanceShare)
            {
                z = half * (1f - 2f * p / g.StanceShare); // planted: moves back at the walking speed
                lift = 0f;
                toe = 0f;
            }
            else
            {
                float w = (p - g.StanceShare) / (1f - g.StanceShare);
                z = -half + 2f * half * (0.5f - 0.5f * Mathf.Cos(Mathf.PI * w));
                float arc = Mathf.Sin(Mathf.PI * w);
                lift = g.FootLiftLegs * L * arc;
                toe = g.ToeDownDeg * arc;
            }
            Vector3 hipM = rig.Pivot[thigh];
            Vector3 target = Vector3.Scale(new Vector3(hipM.x, rig.Pivot[foot].y + lift, centreZ + z), kv) + new Vector3(0f, rootLift, 0f);
            Vector3 hip = bodyPos + bodyRot * Vector3.Scale(hipM, kv);
            Solve(hip, target, rig.ThighLen * kv.y, rig.ShinLen * kv.y, pole, out Vector3 knee, out Vector3 ankle);

            Vector3 kneeM = Vector3.Scale(inv * (knee - bodyPos), invK);
            Vector3 ankleM = Vector3.Scale(inv * (ankle - bodyPos), invK);
            Quaternion thighRot = Quaternion.FromToRotation(rig.ThighRest, (kneeM - hipM).normalized);
            Quaternion shinBody = Quaternion.FromToRotation(rig.ShinRest, (ankleM - kneeM).normalized);
            t[thigh].localRotation = thighRot;
            t[shin].localRotation = Quaternion.Inverse(thighRot) * shinBody;
            // Level on the floor (root space), toe-down in the swing.
            t[foot].localRotation = Quaternion.Inverse(shinBody) * inv * Quaternion.Euler(toe, 0f, 0f);
        }
        float swing = g.ArmSwingDeg * Mathf.Cos(2f * Mathf.PI * u); // arm A back while leg A is forward
        t[WalkRig.ArmA].localRotation = Quaternion.Euler(swing, 0f, 0f);
        t[WalkRig.ArmB].localRotation = Quaternion.Euler(-swing, 0f, 0f);
        // Brief 69: the forearm lags the upper arm and keeps a gentle constant fold (a real arm never
        // hangs as one straight stick).
        t[WalkRig.ForearmA].localRotation = Quaternion.Euler(-0.5f * swing - 10f, 0f, 0f);
        t[WalkRig.ForearmB].localRotation = Quaternion.Euler(0.5f * swing - 10f, 0f, 0f);
    }

    /// <summary>Brief 30: a lure waving. Arm B (the creature's right) raised liftDeg from hanging, a little
    /// toward the player, swept sideways by sweep (-1..1) x swingDeg; arm A hangs still. Brief 69: the
    /// forearm flicks with the sweep, bending at the elbow like a wrist-led wave.</summary>
    public void Wave(float sweep, float liftDeg, float swingDeg)
    {
        t[WalkRig.ArmB].localRotation = Quaternion.AngleAxis(swingDeg * sweep, Vector3.forward) *
                                        Quaternion.AngleAxis(-liftDeg, Vector3.right);
        t[WalkRig.ArmA].localRotation = Quaternion.identity;
        t[WalkRig.ForearmB].localRotation = Quaternion.AngleAxis(swingDeg * 0.6f * sweep, Vector3.forward) *
                                            Quaternion.AngleAxis(-liftDeg * 0.4f, Vector3.right);
        t[WalkRig.ForearmA].localRotation = Quaternion.Euler(-10f, 0f, 0f);
    }

    /// <summary>Brief 27: fleeing a ward: both arms thrown up over the head, trembling. Brief 69: the
    /// forearms fold inward, hands near the head.</summary>
    public void ArmsUp(float timeS, float liftDeg)
    {
        float j = 6f * Mathf.Sin(timeS * 37f);
        t[WalkRig.ArmA].localRotation = Quaternion.Euler(-liftDeg + j, 0f, -18f);
        t[WalkRig.ArmB].localRotation = Quaternion.Euler(-liftDeg - j, 0f, 18f);
        t[WalkRig.ForearmA].localRotation = Quaternion.Euler(-30f + j * 0.5f, 0f, 22f);
        t[WalkRig.ForearmB].localRotation = Quaternion.Euler(-30f - j * 0.5f, 0f, -22f);
    }

    /// <summary>Brief 34, the climb haul: the leading arm reaches up the face (k 1) and pulls down (k 0); the
    /// other arm hangs on, bent, taking the weight. Brief 69: the lead forearm extends to grab then folds
    /// to pull; the hanging forearm stays bent.</summary>
    public void Haul(int lead, float k)
    {
        float reach = Mathf.Lerp(-40f, -125f, k);
        float hold = Mathf.Lerp(-100f, -60f, k);
        t[lead == 0 ? WalkRig.ArmA : WalkRig.ArmB].localRotation = Quaternion.Euler(reach, 0f, lead == 0 ? -12f : 12f);
        t[lead == 0 ? WalkRig.ArmB : WalkRig.ArmA].localRotation = Quaternion.Euler(hold, 0f, lead == 0 ? 8f : -8f);
        t[lead == 0 ? WalkRig.ForearmA : WalkRig.ForearmB].localRotation = Quaternion.Euler(Mathf.Lerp(-70f, -8f, k), 0f, 0f);
        t[lead == 0 ? WalkRig.ForearmB : WalkRig.ForearmA].localRotation = Quaternion.Euler(-80f, 0f, 0f);
    }

    /// <summary>Brief 34, the archer's draw (k 0..1): the bow arm straight out at the player, the string arm
    /// drawn back across the chest. Brief 69: the string elbow bends as the draw comes back; the bow arm's
    /// forearm stays nearly straight.</summary>
    public void Aim(float k)
    {
        t[WalkRig.ArmA].localRotation = Quaternion.Euler(-88f * Mathf.Min(1f, k * 2f), 0f, -6f);
        t[WalkRig.ArmB].localRotation = Quaternion.Euler(-80f * Mathf.Min(1f, k * 2f), 0f, 20f + 30f * k);
        t[WalkRig.ForearmA].localRotation = Quaternion.Euler(-8f, 0f, 0f);
        t[WalkRig.ForearmB].localRotation = Quaternion.Euler(-85f * k, 0f, 0f);
    }

    /// <summary>Brief 43, the scruff hold: every limb set from Ghost.HeldShape (degrees; x negative = forward/up,
    /// knees positive = bent; side: the limb swung sideways about z). The feet hang relaxed, toes a little down.
    /// Brief 69: the forearms curl a little with the upper arms.</summary>
    public void Dangle(float hipA, float kneeA, float hipB, float kneeB, float armA, float armB, float sideA, float sideB, float legSide)
    {
        t[WalkRig.ThighA].localRotation = Quaternion.Euler(hipA, 0f, legSide);
        t[WalkRig.ShinA].localRotation = Quaternion.Euler(kneeA, 0f, 0f);
        t[WalkRig.ThighB].localRotation = Quaternion.Euler(hipB, 0f, legSide);
        t[WalkRig.ShinB].localRotation = Quaternion.Euler(kneeB, 0f, 0f);
        t[WalkRig.FootA].localRotation = Quaternion.Euler(14f, 0f, 0f);
        t[WalkRig.FootB].localRotation = Quaternion.Euler(14f, 0f, 0f);
        t[WalkRig.ArmA].localRotation = Quaternion.Euler(armA, 0f, sideA);
        t[WalkRig.ArmB].localRotation = Quaternion.Euler(armB, 0f, sideB);
        t[WalkRig.ForearmA].localRotation = Quaternion.Euler(Mathf.Clamp(-armA * 0.35f, -35f, 35f), 0f, 0f);
        t[WalkRig.ForearmB].localRotation = Quaternion.Euler(Mathf.Clamp(-armB * 0.35f, -35f, 35f), 0f, 0f);
    }

    /// <summary>Held, flying or climbing: the legs kick in counter-phase, the knees pump, the arms paw.
    /// Brief 69: the elbows paw in counter-phase too.</summary>
    public void Flail(float timeS, float hz, float hipDeg, float kneeDeg, float armDeg)
    {
        float w = 2f * Mathf.PI * hz * timeS;
        float s = Mathf.Sin(w);
        t[WalkRig.ThighA].localRotation = Quaternion.Euler(-hipDeg * s, 0f, 0f);
        t[WalkRig.ShinA].localRotation = Quaternion.Euler(kneeDeg * (0.5f + 0.5f * Mathf.Cos(w)), 0f, 0f);
        t[WalkRig.ThighB].localRotation = Quaternion.Euler(hipDeg * s, 0f, 0f);
        t[WalkRig.ShinB].localRotation = Quaternion.Euler(kneeDeg * (0.5f - 0.5f * Mathf.Cos(w)), 0f, 0f);
        t[WalkRig.FootA].localRotation = Quaternion.identity;
        t[WalkRig.FootB].localRotation = Quaternion.identity;
        float a = Mathf.Sin(w * 1.3f + 1f);
        float e = Mathf.Sin(w * 1.3f + 2.2f);
        t[WalkRig.ArmA].localRotation = Quaternion.Euler(-armDeg * (0.6f + 0.4f * a), 0f, -armDeg * 0.3f * a);
        t[WalkRig.ArmB].localRotation = Quaternion.Euler(-armDeg * (0.6f - 0.4f * a), 0f, armDeg * 0.3f * a);
        t[WalkRig.ForearmA].localRotation = Quaternion.Euler(-armDeg * 0.5f * (0.5f + 0.5f * e), 0f, 0f);
        t[WalkRig.ForearmB].localRotation = Quaternion.Euler(-armDeg * 0.5f * (0.5f - 0.5f * e), 0f, 0f);
    }

    /// <summary>Two-bone IK: the knee in the plane of hip, target and pole, bending toward the pole.</summary>
    static void Solve(Vector3 hip, Vector3 target, float l1, float l2, Vector3 pole, out Vector3 knee, out Vector3 ankle)
    {
        Vector3 d = target - hip;
        float dist = d.magnitude;
        Vector3 dir = dist > 1e-7f ? d / dist : Vector3.down;
        dist = Mathf.Clamp(dist, Mathf.Abs(l1 - l2) + 1e-6f, (l1 + l2) * 0.999f);
        float a = (l1 * l1 - l2 * l2 + dist * dist) / (2f * dist);
        float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
        Vector3 bend = pole - Vector3.Dot(pole, dir) * dir;
        bend = bend.sqrMagnitude > 1e-10f ? bend.normalized : Vector3.forward;
        knee = hip + dir * a + bend * h;
        ankle = hip + dir * dist;
    }
}
