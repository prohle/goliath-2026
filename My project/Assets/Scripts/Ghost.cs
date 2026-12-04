using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One ghost, one bestiary creature (hp 1-5; a flick is 1 damage, a hit that does not kill flashes and
/// pulses): marches straight at the head with a sideways drift (web waves.ts stepGhost),
/// walks with a bob and a lean (web horde.ts ghostMatrix), dies with the squash (web juice.ts
/// squashScale) and fades out while its particles rise. Built and owned by GhostFactory.
/// Positions are in the factory's Horde-local space (= world, the Horde sits at the origin).
/// A crawler (task 3.5) replaces the walk with a two-beat drag: reach (the front rears up about the
/// torn waist, the march creeps), then pull (the body pitches about the planted hands and surges
/// forward). Pure transforms on the rig-less mesh, no Animator.
/// Brief 19: it materialises (scale 0 to 1 over materialiseMs), can be held by GhostGrab (it struggles
/// at 4 Hz), and when released falls or flies under gravity; it takes 1 damage on landing when thrown
/// or held long enough. Brief 24: it walks on the room's colliders (RoomScene): a downward raycast every
/// groundProbeS steps it onto small rises and drops it off edges (a fall, unhurt); a forward raycast at
/// knee height climbs faces whose top is within climbMaxM, and walks around anything higher.
/// Brief 25: on the scene mesh the probes read each triangle's class and scene label: the ground probe
/// runs every 200 ms and the ghost follows slopes and walks down small drops; a climb turns its up to the
/// face normal and walks up the face; couch slows and sinks it, table speeds it, bed bounces it.
/// Sprinters burst and weave.
/// Brief 23: a creature with a WalkRig walks on its legs (WalkLegs.Stride, the phase locked to the
/// distance walked) and kicks when held, flying or climbing (WalkLegs.Flail); in pinch range it pulses
/// with the grab glow.
/// Brief 26: a ghost never dies on arrival. Reaching the player is an attack (a life, through
/// GhostFactory.Reached) and it hops back and comes again. A plain drop is harmless; only a throw lands
/// for 1 damage. Every free ghost watches the player's eyes: the head bone (or, rig-less, the whole body
/// up to bodyGazeMaxDeg) holds still, drifts slowly and snaps in saccades. Risers climb out of the floor
/// through a mound (the shader clips them at the floor line); a dismissed ghost (restart) sinks back
/// under it. Two hands on one ghost stretch it along the hands' axis (StretchAt). Each ghost hesitates on
/// its own clock (stops and stares), so the horde reads as individuals.
/// Brief 31: the player is terrain. A ghost that reaches the player's feet LATCHES (GhostFactory.TryLatch,
/// at most maxClimbers at once; the rest wait at waitReachM, watching) and climbs a capsule on the head's
/// vertical axis, re-anchored to the head XZ every frame, with the climb pose; at bite height it bites (a
/// life) and drops off with a flinch. A ghost walking off furniture within leapMaxM of the player LEAPS at
/// the upper body; on contact it bites (above bite height) or latches where it hit. Habitats: Wall (walks
/// the wall plane, feet on it, lingers at its height, then comes down to the floor, detouring around
/// frames), Ceiling (upside down, crawls to above the player and drops on them), Hanging (The Hanged:
/// upside down on a rope from the ceiling, swaying at head height, drops when the player comes close).
/// A grab plucks a ghost out of any of them.
/// </summary>
public class Ghost : MonoBehaviour
{
    GhostFactory f;
    Transform body;
    Renderer rend;
    Color[] colours;
    int hp;
    float size;
    float meshK;
    float heightK;
    float hitMs = -1f;
    float bx;
    float by;
    float bz;
    float phase;
    float age;
    float speed;
    float bobT;
    float dyingMs = -1f;
    bool dead;
    SlotRole[] roles;
    bool clipCapable;
    // brief 26: burrowing = rising out of the floor (riseT >= 0) or sinking back under it (sinkT >= 0)
    float riseT = -1f;
    float sinkT = -1f;
    float burrowDelayS;
    float burrowY;
    float riseFrom;
    // brief 35: a crack riser pulling itself out of the wall (crackT >= 0): the seam, the wall's normal (Horde-local)
    float crackT = -1f;
    Vector3 crackSeam;
    Vector3 crackN;
    Vector3 crackOut;
    // brief 26: the gaze, degrees; yaw/pitch of the head bone (pitch up positive)
    float gazeYaw;
    float gazePitch;
    float gazeRoll;
    float gazeRollTarget;
    float glanceYaw;
    float nextSaccade;
    bool snapping;
    // brief 26: two-hand stretch
    float tension;
    Vector3 stretchAxis = Vector3.right;
    float attackReadyAt;
    float hesEvery;
    float hesDur;
    float lastAlpha = -1f, lastFlash = -1f, lastGlow = -1f, lastClip = float.NaN, lastEyeA = -1f, lastVoidA = -1f;
    Vector4 lastPlane = new Vector4(float.NaN, 0f, 0f, 0f);
    bool crawler;
    float crawlT;
    float spawnMs;
    float probeT;
    float groundT;
    bool climbing;
    float climbTop = float.NegativeInfinity;
    float mountLeft;
    float detourT;
    float detourSign = 1f;
    Vector3 holdPoint;
    bool flying;
    bool thrown;
    bool hurtOnLand;
    Vector3 vel;
    readonly HashSet<Ghost> thrownHits = new HashSet<Ghost>();
    WalkLegs legs;
    float gaitU;
    float flashK;
    float grabbableAt = -1f;
    float groundTarget;
    SurfaceLabel ground = SurfaceLabel.None;
    float sinkY = 1f;
    Vector3 climbNormal = Vector3.back;
    Vector3 climbFwd = Vector3.up;
    // brief 31: climbing the player, the room's walls and ceiling, the rope
    enum Habitat : byte { Ground, Wall, Ceiling, Hanging }
    Habitat habitat;
    bool latched;
    float latchH;
    float latchA;
    float latchR;
    float climbLogAt;
    bool aimed;
    string aimedWhy = "";
    Vector3 wallN = Vector3.forward;
    Vector3 surfFwd = Vector3.up;
    float wallHoldY;
    float habitatUntil;
    float surfY;
    Vector3 hangAnchor;
    float ropeLen;
    LineRenderer rope;
    float perchUntil;
    // brief 29: the smug rule and the tactile squash; briefs 32/34: flight, hops, archers, perches, peeks, the haul
    float scaleK = 1f, scaleTarget = 1f;
    float puffT = -1f;
    float rebuffT = -1f;
    float flickerUntil = -1f;
    float squeeze;
    Vector3 squeezeAxis = Vector3.up;
    float hoverAlt;
    float hoverBack;
    Vector3 airVel;
    float bank;
    float broomTheta, broomR = 1.5f, broomW = 0.45f, nextSwoop, broomRNow;
    int swoop;
    float swoopT;
    Vector3 swoopAway;
    Vector3 covenFrom, covenTo;
    float covenT = -1f, covenS = 4f;
    float hopU;
    bool hopAir;
    float drawT = -1f, nextShot = 1.5f, strafeT, strafeSign = 1f, archerRange;
    const float DrawS = 0.9f;
    float peekAt, peekK, peekSide;
    bool peeking;
    float haulT, climbReachK;
    // brief 27: the horror layer - the voice, the ward's push, the bubble, the grave
    bool spotted;
    float screamAt;
    bool standingNow;
    float repelUntil = -1f;
    Vector3 repelFrom;
    float fleeBest;
    float fleeStuck;
    bool cowering;
    bool trapped;
    bool entombed;
    float tombT;
    float tombFloorY;
    Vector3 tombFrom, tombTo;
    float tombVoiceAt;
    // brief 36: the visual truth. The mesh's own bounds (mesh space, un-inflated: the skinned renderer's
    // culling box is padded by half its diagonal and would make every hit test twice too generous).
    Bounds meshBounds;
    float ankleH;          // mesh units, ankle pivot to sole (legged rigs)
    int vbFrame = -1;
    Bounds vb;
    /// <summary>Brief 36 (the 33 anchor audit): mesh units the body is lifted so its soles (mesh bounds
    /// min y) stand on the root, the surface point. -min.y; 0 for a creature designed to hover.</summary>
    public float FeetLift { get; set; }
    // brief 40: the snap into the hand (the lenient grasp), the floor clamp, the glass crawl and its peel
    Vector3 snapFrom;
    float snapT = -1f, snapS, snapDist;
    int clampN;
    float clampSince = -1e9f, clampLogAt = -1e9f;
    static float clampAnyLogAt = -1e9f;
    static int riserAudits;
    /// <summary>Brief 40: every floor clamp since launch (the soak's audit reads it).</summary>
    public static int ClampsTotal;
    bool glass, glassBound, glassAsked;
    Vector2 glassUV, glassTo;
    Vector3 glassUp = Vector3.up;
    float glassBiteAt, glassDepth;
    // brief 42: the floor is lava
    float floorS;
    bool floorLogged;
    string floorWhy = "spawned";
    string flightWhy = "";
    float landedAt = -1e9f;
    bool dashing;
    bool wallTopStuck;
    bool dashPlayer;
    Vector3 dashTo, dashN;
    float dashRetarget;
    float peelK;
    Vector3 peelTo;
    // brief 44: the Director's token, the stalk orbit, the feet probe, the black hole's spiral
    float stalkSign = 1f, stalkR = -1f, stalkRAt = -1e9f;
    bool stalkingNow;
    // brief 51: its own tempo (every animation clock runs at it, so no two ghosts share a beat), when it leaves its
    // surface and comes to the player, the cross's stun, the attack's telegraph, the footstep counter
    float tempo = 1f;
    float approachAt = 2f;
    bool cameToYou;
    float stunUntil = -1f;
    float tellUntil = -1f;
    int stepCount;
    /// <summary>Brief 51: this ghost's animation tempo (0.8-1.2, spawn-seeded).</summary>
    public float Tempo => tempo;
    /// <summary>Brief 51: it left its wall, ceiling, rope or floor and floats in to the player.</summary>
    public bool CameToYou => cameToYou;
    /// <summary>Brief 51: knocked down by the cross, cowering, not moving.</summary>
    public bool Stunned => Time.unscaledTime < stunUntil;
    /// <summary>Brief 51: the gait phase (0..1), for the desync soak.</summary>
    public float GaitPhase => Mathf.Repeat(gaitU, 1f);
    float feetProbeAt;
    int airLogs;
    bool vortex;
    Vector3 vortexC;
    float vortexR0, vortexA, vortexH0, vortexS = 1.4f, vortexK = 1f;
    Vector3 tumbleAxis = Vector3.right;
    float tumble;
    /// <summary>Brief 40: the lens plane, metres in front of the centre eye (the Quest 3's front glass).</summary>
    public const float LensM = 0.1f;
    /// <summary>Brief 40: seconds on the glass before it bites (a life) and falls off.</summary>
    public const float GlassBiteS = 10f;
    /// <summary>Brief 40: on the headset's front glass, parented to the HMD's tracked pose.</summary>
    public bool OnGlass => glass;
    /// <summary>Brief 40: climbing the player with a glass slot taken: it tops out onto the lens.</summary>
    public bool GlassBound => glassBound && latched;
    /// <summary>Brief 40: where it sits on the lens, metres in the head frame (x right, y up).</summary>
    public Vector2 GlassUV => glassUV;
    /// <summary>Brief 40: flying into the hand (the lenient grasp's snap).</summary>
    public bool Snapping => snapT >= 0f;
    /// <summary>Brief 40: under its own feet on the ground habitat (walking or hopping: not held, flying, on the
    /// player, the glass, a palm, a wall, the ceiling or a rope, and not under the floor by design).</summary>
    public bool FloorBound => rank == null && Alive && !Held && !flying && !latched && !glass && !trapped && !entombed && !Burrowing && !riding &&
                              habitat == Habitat.Ground && (Locomotion == Loco.Walk || Locomotion == Loco.Hop) && spawnMs >= f.MaterialiseMs;
    /// <summary>Brief 40: its feet within 10 cm of the floor plane (not on a couch or a table).</summary>
    public bool OnTheFloor => by - f.FloorY < 0.1f;
    /// <summary>Brief 40: its feet above the floor plane, metres (negative = sunk).</summary>
    public float FeetAboveFloor => transform.position.y - f.FloorY;
    /// <summary>Brief 27: the voice row (GhostVoices' theme table), the pitch, the last line's time.</summary>
    public int VoiceTheme { get; set; }
    public float VoicePitch { get; set; } = 1f;
    public float VoiceAt { get; set; } = -1e9f;
    /// <summary>Brief 38: this ghost's own voice (GhostVoices.Signature index), and per state when it may
    /// cry that state again (6-10 s apart) and which phrase it used last (never the same twice in a row).</summary>
    public int VoiceSig { get; set; }
    public readonly float[] VoiceRestUntil = new float[9];
    public readonly sbyte[] VoiceLastPhrase = { -1, -1, -1, -1, -1, -1, -1, -1, -1 };
    /// <summary>Brief 27: standing still (a hesitation, a perch, a lure that arrived, the frozen horde): it mutters.</summary>
    public bool Standing => standingNow || f.Frozen;
    /// <summary>Brief 27: inside a trap bubble (TrapBubble moves it).</summary>
    public bool Trapped => trapped;
    /// <summary>Brief 39: standing on the ground habitat (not latched, not on a wall, the ceiling or a rope).</summary>
    public bool OnGround => habitat == Habitat.Ground && !latched && !glass;
    /// <summary>Brief 39: standing on the player's open palm (HandTouch places it every frame).</summary>
    public bool Riding => riding;
    /// <summary>Brief 39: the live contact dent 0..1 (a fingertip or the palm pressing it).</summary>
    public float Dented => dentK;
    /// <summary>Brief 27: in the grave's pit, waiting for the dirt.</summary>
    public bool Entombed => entombed;
    /// <summary>Brief 27: a held ward is near: it flees (or cowers when cornered).</summary>
    public bool Repelled => Time.unscaledTime < repelUntil;
    public bool Cowering => Repelled && cowering;
    /// <summary>Brief 31: GameManager's attack-log throttle (one line per ghost per 2 s).</summary>
    public float AttackLogAt { get; set; } = -1e9f;
    /// <summary>Brief 31: on the player's capsule, climbing.</summary>
    public bool Latched => latched;
    /// <summary>Brief 48: no attack ever launches at the player's body or face (the leaps, the ceiling and rope drops).</summary>
    public static bool NoJump = true;
    public float LatchAngle => latchA;
    /// <summary>Brief 31: standing upright on a floor or a top (not on a wall, the ceiling, a rope or the player).</summary>
    public bool Upright => !latched && !glass && habitat == Habitat.Ground && !flying && !trapped && !entombed && transform.up.y > 0.7f;
    /// <summary>Brief 31, for the logs: where it is.</summary>
    public string Where => glass ? $"on the headset's glass ({glassUV.x * 100f:F1}, {glassUV.y * 100f:F1}) cm"
        : latched ? $"on the player {latchH:F2} m up"
        : habitat == Habitat.Wall ? $"on a wall {transform.position.y - f.FloorY:F2} m up"
        : habitat == Habitat.Ceiling ? "on the ceiling"
        : habitat == Habitat.Hanging ? "hanging from the ceiling"
        : Airborne ? $"{(Locomotion == Loco.Broom ? "on her broom" : "hovering")} {transform.position.y - f.FloorY:F2} m up"
        : flying ? "in the air"
        : by > f.FloorY + 0.1f ? $"on {(ground == SurfaceLabel.None ? "a top" : ground.ToString().ToLowerInvariant())} {by - f.FloorY:F2} m up"
        : "on the floor";

    /// <summary>Brief 42, the strata census: which layer of the room it lives in right now ("FLOOR" is the lava).</summary>
    public string Stratum => glass ? "glass" : latched ? "player" : riding ? "palm" : Held ? "hand" : trapped ? "trap"
        : entombed ? "grave" : Burrowing ? "emerging" : habitat == Habitat.Wall ? "wall" : habitat == Habitat.Ceiling ? "ceiling"
        : habitat == Habitat.Hanging ? "rope" : Airborne ? "air" : flying ? "falling" : spawnMs < f.MaterialiseMs ? "materialising"
        : OnTheFloor ? "FLOOR" : "furniture";
    /// <summary>Brief 42: seconds on the floor in the current stint (0 when off it).</summary>
    public float FloorSeconds => floorS;

    /// <summary>Brief 32/34: how it moves: walks on its body, hovers like Casper, rides a broom, hops.</summary>
    public enum Loco : byte { Walk, Hover, Broom, Hop }
    public Loco Locomotion { get; set; }
    /// <summary>Brief 34: stops at range, draws (a creak, a lean back) and fires an arrow at the head.</summary>
    public bool Archer { get; set; }
    /// <summary>Brief 29: intangible until roasted: grabs whiff, squashes bounce (a squash on it splits it).</summary>
    public bool Smug { get; private set; }
    /// <summary>Brief 29: roasted: deflated to bite size, tangible, panicked an octave up.</summary>
    public bool Cracked { get; private set; }
    /// <summary>Brief 29: one of a split pair: never smug, never splits again.</summary>
    public bool SplitChild { get; set; }
    /// <summary>Not one of the wave's count (a coven witch, a cluster pumpkin, a split twin's extra).</summary>
    public bool Extra { get; set; }
    public bool Coven => covenT >= 0f;
    public Bestiary.Record Record { get; set; }
    /// <summary>Brief 29: the shout (or the stare) made it flinch: grabbable for the window, the grab cracks it.</summary>
    public bool Flickering => Smug && Time.unscaledTime < flickerUntil;
    /// <summary>Brief 34: hovering or riding in the air under its own power (not a fall or a throw).</summary>
    public bool Airborne => Alive && !Held && !flying && !latched && !trapped && !entombed && !Burrowing &&
                            (Locomotion == Loco.Hover || Locomotion == Loco.Broom);
    /// <summary>Brief 29: the live squeeze pressure 0..1 while held.</summary>
    public float Squeezed => squeeze;
    public bool Perched => age < perchUntil && Upright;

    // ---------------------------------------------------------------- brief 53: the marching troop

    Troop rank;
    int rankSlot;
    float rankPhase;
    /// <summary>Brief 53: marching in a troop's formation (CombatDirector's Troop moves the slots; the ghost walks its own).</summary>
    public bool InRank => rank != null;

    /// <summary>Brief 53: it takes its place in the column (slot = rank * files + file). Its gait locks to the troop's
    /// cadence plus its own small offset: coordinated like soldiers, never cloned (brief 51's desync stays).</summary>
    public void JoinRank(Troop t, int slot, float phaseOffset)
    {
        rank = t;
        rankSlot = slot;
        rankPhase = phaseOffset;
        Locomotion = Loco.Walk;
        habitat = Habitat.Ground;
        Vector3 p = transform.localPosition;
        bx = p.x; by = p.y; bz = p.z;
        gaitU = t.Cadence + phaseOffset;
    }

    /// <summary>Brief 53: out of the column (the troop broke, or the player took it): ordinary approach from here.</summary>
    public void LeaveRank(string why)
    {
        if (rank == null) return;
        rank = null;
        Vector3 p = transform.localPosition;
        bx = p.x; by = p.y; bz = p.z;
        groundTarget = by;
        approachAt = Mathf.Min(approachAt, age + 0.4f + 0.3f * (rankSlot % 3));
    }

    /// <summary>Brief 53: one frame in the column: walk to the slot (never faster than 1.8x the march), feet on the
    /// troop's floor, facing the march, the stride distance-locked to the ground covered. False = no longer in rank.</summary>
    bool RankTick(float dt)
    {
        if (rank == null) return false;
        if (!rank.Holds(this, rankSlot))
        {
            LeaveRank("released");
            return false;
        }
        Vector3 want = rank.SlotLocal(rankSlot);
        Vector3 p = transform.localPosition;
        Vector3 to = new Vector3(want.x - p.x, 0f, want.z - p.z);
        float max = rank.SpeedMps * 1.8f * dt * Mathf.Max(f.SpeedMul, 0.25f);
        Vector3 step = to.magnitude > max ? to.normalized * max : to;
        bx = p.x + step.x;
        bz = p.z + step.z;
        by = Mathf.MoveTowards(p.y, want.y, 0.5f * dt);
        transform.localPosition = new Vector3(bx, by, bz);
        FaceAlong(new Vector2(rank.DirLocal.x, rank.DirLocal.z));
        if (legs != null)
        {
            // the troop's cadence drives every stride (in step), each body a fraction off it (desynced unison)
            float target = rank.Cadence + rankPhase;
            float moved = step.magnitude;
            gaitU += moved / Mathf.Max(legs.StrideM(f.WorldScale * meshK, f.StrideLegs), 1e-4f);
            float err = Mathf.DeltaAngle(Mathf.Repeat(gaitU, 1f) * 360f, Mathf.Repeat(target, 1f) * 360f) / 360f;
            gaitU += err * Mathf.Clamp01(dt * 2f); // pulled softly into step
        }
        standingNow = rank.Halted;
        stalkingNow = false;
        return true;
    }

    // ---------------------------------------------------------------- brief 44: the Director

    CombatDirector D => f != null ? f.Director : null;
    /// <summary>Brief 44: it holds one of the Director's attack tokens (no Director: always).</summary>
    public bool HasToken => D == null || D.Holds(this);
    /// <summary>Brief 44: without a token it stalks: it circles at the Director's radius, watching, and never charges.</summary>
    bool Stalks => D != null && !Lure && Alive && !HasToken;
    /// <summary>Brief 44, the Director's status line: stalking right now (orbiting, holding its wall, perched).</summary>
    public bool StalkingNow => stalkingNow && Alive && !Held;
    public string StalkWhere => $"{Stratum} at {Flat(transform.position - f.HeadWorld):F1} m" + (stalkR > 0f ? $" (orbit {stalkR:F1} m)" : "");
    /// <summary>Brief 44: swallowed by the black hole, spiralling down (Grave reads it).</summary>
    public bool InVortex => vortex;
    /// <summary>Brief 44: falling because the player let it go, threw it, or tipped it off a palm (only these may be
    /// buried by the black hole: a ghost never falls in by itself).</summary>
    public bool FromHand => flying && (flightWhy == "thrown" || flightWhy == "let go" || flightWhy == "off the palm");
    public bool VortexDone => vortex && tombT >= vortexS;

    // ------------------------------------------------------------------------------ brief 51: they come to you

    const float TellS = 0.9f;

    /// <summary>Brief 51: approach is the default. A free ghost (no token) on a wall, the ceiling, a rope, the floor or a
    /// far top leaves it after its own settle (approachAt, 1.2-4 s of life) and floats in to the ring inside arm's reach.</summary>
    bool WantsToCome()
    {
        if (cameToYou || !Stalks || f.Frozen || Repelled || latched || glass || riding || age < approachAt) return false;
        if (Locomotion == Loco.Broom || Locomotion == Loco.Hover && habitat == Habitat.Ground) return false; // it flies in already
        if (habitat != Habitat.Ground) return true;
        if (OnTheFloor) return true; // the floor is lava (brief 42): it rises off it toward the player
        return Flat(transform.position - f.HeadWorld) > 1.2f; // a top out of reach
    }

    /// <summary>Brief 51: off its surface and into the air, a slow drift in at chest height (Hover does the rest).</summary>
    void ComeToYou()
    {
        string from = Stratum;
        Unhook();
        Vector3 p = transform.localPosition;
        bx = p.x;
        by = p.y;
        bz = p.z;
        climbing = false;
        climbTop = float.NegativeInfinity;
        dashing = false;
        Locomotion = Loco.Hover;
        Vector3 head = f.HeadLocal;
        hoverAlt = Mathf.Clamp(head.y - f.FloorY - 0.42f, 0.7f, 1.5f);
        airVel = Vector3.zero;
        hoverBack = 0f;
        cameToYou = true;
        Vector3 to = new Vector3(head.x - p.x, 0f, head.z - p.z);
        transform.localRotation = Quaternion.LookRotation(to.sqrMagnitude > 1e-6f ? to.normalized : Vector3.forward, Vector3.up);
        Debug.Log($"[GOLIATH approach] t={Time.unscaledTime:F2}: {name} leaves the {from} {Flat(transform.position - f.HeadWorld):F1} m out " +
                  $"after {age:F1} s and comes to the player (ring {StalkRadius():F2} m, inside the {f.ArmReachM:F2} m arm reach)");
    }

    /// <summary>Brief 51, threat legibility: an attack telegraphs with sound first (the in-breath and a hiss), TellS before it comes.</summary>
    void Telegraph(string what)
    {
        tellUntil = age + TellS;
        if (f.Voices != null)
        {
            f.Voices.Say(this, VoiceKind.Spotted);
            f.Voices.Play(Sfx.Snicker, Centre, 0.7f, VoicePitch * 0.8f);
        }
        Debug.Log($"[GOLIATH tell] t={Time.unscaledTime:F2}: {name} TELEGRAPHS {what} ({TellS:F1} s: the hiss first, reared back) from {Flat(transform.position - f.HeadWorld):F2} m");
    }

    /// <summary>Brief 51, the cross's holy light: it is knocked down and cowers, frozen, for seconds (never a kill).</summary>
    public void Banish(Vector3 fromWorld, float seconds)
    {
        if (!Alive || Held || trapped || entombed || Burrowing || spawnMs < f.MaterialiseMs) return;
        Repel(fromWorld);
        stunUntil = Time.unscaledTime + seconds;
        repelUntil = Mathf.Max(repelUntil, stunUntil); // the arms stay up the whole time
        cowering = true;
    }

    /// <summary>Brief 44: the orbit radius toward where it is now, re-measured against the room every half second.</summary>
    float StalkRadius()
    {
        if (D == null) return 4f;
        if (lifeT - stalkRAt > 0.5f || stalkR < 0f)
        {
            stalkRAt = lifeT;
            Vector3 head = f.HeadLocal;
            Vector3 me = transform.localPosition;
            stalkR = D.StalkRadius(head, new Vector3(me.x - head.x, 0f, me.z - head.z));
        }
        return stalkR;
    }

    /// <summary>Brief 44, the orbit heading from the player-ward unit vector and distance: mostly round, a correction
    /// toward the radius (in when outside it, out when inside).</summary>
    Vector2 StalkHeading(Vector2 toHead, float d)
    {
        float r = StalkRadius();
        float err = Mathf.Clamp((d - r) / 0.6f, -1f, 1f);
        Vector2 round = new Vector2(-toHead.y, toHead.x) * stalkSign;
        Vector2 h = round * (1f - 0.6f * Mathf.Abs(err)) + toHead * err;
        return h.sqrMagnitude > 1e-6f ? h.normalized : round;
    }

    /// <summary>Brief 44: pushed by the hand (it collides: no more phasing through it) or out of the face. Ground walkers
    /// slide along their surface, wall and ceiling walkers in their plane, flyers in the air.</summary>
    public void Shove(Vector3 worldDelta, string why)
    {
        if (!Alive || Held || riding || trapped || entombed || Burrowing || latched || glass || habitat == Habitat.Hanging) return;
        float m = worldDelta.magnitude;
        if (m < 1e-5f) return;
        if (m > 0.03f) worldDelta *= 0.03f / m; // never a teleport: 3 cm a frame at most
        Vector3 d = transform.parent != null ? transform.parent.InverseTransformVector(worldDelta) : worldDelta;
        Vector3 p = transform.localPosition;
        if (flying || Airborne)
        {
            p += d;
            if (p.y < f.FloorY + 0.02f) p.y = f.FloorY + 0.02f;
        }
        else if (habitat == Habitat.Wall)
        {
            d -= wallN * Vector3.Dot(d, wallN);
            p += d;
            if (f.Room != null) p = f.Room.ClampOnWall(p, wallN, p);
        }
        else
        {
            d.y = 0f; // on the floor, a top or the ceiling: along the surface
            p += d;
        }
        transform.localPosition = p;
        bx = p.x;
        bz = p.z;
        if (flying || Airborne || habitat == Habitat.Wall) by = p.y;
        shovedAt = Time.unscaledTime;
        shoveWhy = why;
        vbFrame = -1; // the box moved with it this frame
    }

    float shovedAt = -1e9f;
    string shoveWhy = "";
    /// <summary>Brief 44: a hand blocked it this frame or the last (HandTouch's collision).</summary>
    public bool Blocked => Time.unscaledTime - shovedAt < 0.1f;

    /// <summary>
    /// Brief 44, feet on the ground (the founder: "the ghost have to walk on flat surface, right now they walk in the
    /// air"). Every 0.3 s a walking, climbing or perching ghost probes for the surface under its feet: down on the ground
    /// habitat (a top, the floor), into the wall it walks, up into the ceiling, the rope's anchor. Nothing there: an AIR
    /// VIOLATION, logged, and it self-corrects at once: off the wall or the ceiling it lets go and falls; on the ground
    /// habitat it falls onto whatever is below (the floor at worst). Flyers, the held, the thrown and the player's
    /// climbers are exempt (the air, the hand and the player's capsule are their surface).
    /// </summary>
    void FeetProbe()
    {
        if (lifeT < feetProbeAt) return;
        feetProbeAt = lifeT + 0.3f;
        if (!Alive || Held || flying || latched || glass || riding || trapped || entombed || Burrowing || Airborne || climbing && habitat == Habitat.Ground) return;
        if (spawnMs < f.MaterialiseMs) return;
        Vector3 p = transform.position;
        string where = null;
        float h = Mathf.Max(HeightM, 0.05f);
        // the footprint, not a point: a body half on a furniture edge still stands on it
        float foot = Mathf.Clamp(0.35f * h, 0.015f, 0.05f);
        switch (habitat)
        {
            case Habitat.Ground:
                if (p.y - f.FloorY < 0.03f) return; // the floor plane itself
                if (Physics.SphereCast(p + Vector3.up * (0.3f * h + foot), foot, Vector3.down, out _, 0.3f * h + 0.06f, RoomScene.Mask, QueryTriggerInteraction.Ignore)) return;
                where = $"standing {p.y - f.FloorY:F2} m over the floor with nothing under its feet";
                break;
            case Habitat.Wall:
                Vector3 nw = transform.parent != null ? transform.parent.TransformDirection(wallN) : wallN;
                if (Physics.SphereCast(p + nw * (0.12f + foot), foot, -nw, out _, 0.2f, RoomScene.Mask, QueryTriggerInteraction.Ignore)) return;
                where = $"walking a wall {p.y - f.FloorY:F2} m up with no wall behind it";
                break;
            case Habitat.Ceiling:
                if (Physics.SphereCast(p + Vector3.down * (0.12f + foot), foot, Vector3.up, out _, 0.2f, RoomScene.Mask, QueryTriggerInteraction.Ignore)) return;
                if (f.Room != null && f.Room.CeilingAt(transform.localPosition, out float cy) && Mathf.Abs(cy - transform.localPosition.y) < 0.05f) return;
                where = "crawling a ceiling that is not there";
                break;
            case Habitat.Hanging:
                if (f.Room != null && f.Room.CeilingAt(hangAnchor, out float ay) && Mathf.Abs(ay - hangAnchor.y) < 0.1f) return;
                where = "hanging from a rope tied to nothing";
                break;
        }
        if (where == null) return;
        CombatDirector.AirViolations++;
        if (airLogs < 20)
        {
            airLogs++;
            Debug.Log($"[GOLIATH floor] t={Time.unscaledTime:F2}: AIR VIOLATION #{CombatDirector.AirViolations}: {name} {where} ({Where}, room {(f.Room != null ? f.Room.Source : "none")}): " +
                      $"self-corrects: it lets go and falls to the surface below");
        }
        if (habitat != Habitat.Ground) LetGo("air violation: no surface");
        else
        {
            flying = true;
            thrown = false;
            hurtOnLand = false;
            aimed = false;
            flightWhy = "air violation: no surface under its feet";
            vel = Vector3.zero;
            thrownHits.Clear();
        }
    }
    public bool Peeking => peeking;

    public void MakeSmug()
    {
        if (SplitChild || Cracked) return;
        Smug = true;
    }

    /// <summary>Brief 29, the tone path: a shout (or a held stare) and it flinches for s seconds.</summary>
    public void Flicker(float s, string why)
    {
        if (!Smug || !Alive) return;
        if (!Flickering) Debug.Log($"[GOLIATH smug] t={Time.unscaledTime:F2}: {name} FLINCHES ({why}): grabbable for {s:F1} s");
        flickerUntil = Time.unscaledTime + s;
    }

    /// <summary>Brief 29: seen through. Bite size, tangible, the voice an octave up.</summary>
    public void CrackSmug(string how)
    {
        if (!Smug) return;
        Smug = false;
        Cracked = true;
        scaleTarget = 0.6f;
        VoicePitch *= 2f;
        flashK = 0f;
        panicUntil = Time.unscaledTime + 2.5f; // brief 43: roasted through its composure, it panics (earned)
        Debug.Log($"[GOLIATH smug] t={Time.unscaledTime:F2}: {name} CRACKED ({how}): deflates to 60%, tangible, panicked");
    }

    /// <summary>Brief 29: a grab or a squash bounced off it: a rubbery wobble and a boing.</summary>
    public void Rebuff()
    {
        rebuffT = 0f;
        if (f.Voices != null) f.Voices.Play(Sfx.Boing, Centre, 0.8f, Mathf.Clamp(0.11f / Mathf.Max(HeightM, 0.03f), 0.7f, 1.5f));
    }

    /// <summary>Brief 29: squashed while smug: it puffs to 1.2x for a beat (the tell) before it splits.</summary>
    public void Puff() => puffT = 0f;

    public void ScaleTo(float k, bool snap)
    {
        scaleTarget = k;
        if (snap) scaleK = k;
    }

    /// <summary>Brief 29, GhostGrab every held frame: the pinch closure 0..1 and the thumb-index axis (world).</summary>
    public void Squeeze(float p, Vector3 worldAxis)
    {
        squeeze = Mathf.Clamp01(p);
        if (worldAxis.sqrMagnitude > 1e-8f) squeezeAxis = worldAxis.normalized;
    }

    /// <summary>Brief 34, Casper: it hovers this high over the floor (it rises to the face when close).</summary>
    public void HoverAt(float altM)
    {
        hoverAlt = altM;
    }

    /// <summary>Brief 32, the witch: cruise at altM over the floor, radius r round the player.</summary>
    public void Ride(float altM, float r, bool clockwise)
    {
        hoverAlt = altM;
        broomR = r;
        broomW = clockwise ? -0.45f : 0.45f;
        Vector3 head = f.HeadLocal;
        Vector3 p = transform.localPosition;
        broomTheta = Mathf.Atan2(p.z - head.z, p.x - head.x);
    }

    /// <summary>Brief 32, the coven fly-by: straight across the room from a to b over s seconds, then gone.</summary>
    public void CovenFly(Vector3 a, Vector3 b, float s)
    {
        covenFrom = a;
        covenTo = b;
        covenS = Mathf.Max(s, 1f);
        covenT = 0f;
        Vector3 d = b - a;
        airVel = d / covenS;
    }

    /// <summary>Brief 25: bursts (sprintBurstS at sprintMul, sprintPauseS standing) and a weave on the heading.</summary>
    public bool Sprinter { get; set; }
    /// <summary>Brief 30: one of the Ready-state lures. It stops at lureStandM and waves until the first grab.</summary>
    public bool Lure { get; set; }
    bool waving;
    float waveClock;
    float lifeT;
    bool seen;
    static int seenLogged;
    /// <summary>Brief 25: the scene label of the surface under the feet at the last ground probe.</summary>
    public SurfaceLabel GroundLabel => ground;

    public bool Alive => !dead;
    /// <summary>Brief 26: climbing out of the floor or sinking back under it.</summary>
    public bool Burrowing => riseT >= 0f || sinkT >= 0f || crackT >= 0f;
    /// <summary>Brief 26: the shader can cut this ghost at the floor line (vertex-colour creature slots).</summary>
    public bool ClipCapable => clipCapable;
    public bool Crawler => crawler;
    /// <summary>Hit and particle centre height relative to the soldier's (1.1 web units).</summary>
    public float HeightK => heightK;
    /// <summary>The record's size: scales the hit radius.</summary>
    public float Size => size;
    public int Hp => hp;
    public bool Held { get; private set; }
    /// <summary>Brief 38, the opaque invariant (GhostFactory.GuardOpaque) reads what this ghost wears.</summary>
    public Renderer BodyRenderer => rend;
    public SlotRole[] SlotRoles => roles;
    /// <summary>Brief 38: alive, whole, out of the ground, the wall and the tomb: every slot must be at alpha 1.</summary>
    public bool PaintSettled => !dead && !Burrowing && !entombed;
    /// <summary>Brief 38: the theme's skin response (x sheen, y sheen power, z light wrap, w rim darkening).</summary>
    public Vector4 Skin { get; set; } = new Vector4(0.03f, 8f, 0.35f, 0.45f);
    /// <summary>Brief 38: the invariant found a slot off alpha 1 on a live ghost: paint it whole again now.</summary>
    public void ForceRepaint()
    {
        lastAlpha = -1f;
        Repaint(1f);
    }
    /// <summary>In the air after a drop or a throw.</summary>
    public bool Flying => flying;
    /// <summary>Grumble corpus body (hood, blob, ...): Bestiary.BaseBody of the record's archetype.</summary>
    public string GrumbleBody { get; set; } = "any";
    /// <summary>Brief 69: the lines this ghost has already said, so its haunting never repeats itself
    /// (the pool refills when the corpus for a moment is exhausted).</summary>
    public readonly HashSet<string> SaidLines = new HashSet<string>();
    /// <summary>World centre of the body: the hit, grab and particle point.</summary>
    public Vector3 Centre => transform.position + transform.up * CentreOffset; // brief 48: held ones hang any way up
    float CentreOffset => f.CentreHeight * f.WorldScale * heightK * scaleK;
    /// <summary>World height of the whole body, about twice the centre height.</summary>
    public float HeightM => 2f * CentreOffset;

    public void Init(GhostFactory factory, Transform bodyTransform, Renderer bodyRenderer, Color[] slotColours,
                     Vector3 local, float marchSpeed, float driftPhase, float bobOffset, bool crawls,
                     int hitPoints, float sizeK, float meshScaleK, float hitHeightK, WalkLegs walkLegs,
                     SlotRole[] slotRoles, bool clips)
    {
        legs = walkLegs;
        roles = slotRoles;
        clipCapable = clips;
        // Brief 26: its own hesitation clock (4-9 s apart, 0.6-1.8 s each), from its own drift phase.
        hesEvery = 4f + 5f * Frac(driftPhase * 7.31f);
        hesDur = 0.6f + 1.2f * Frac(driftPhase * 3.17f + 0.4f);
        nextSaccade = Time.unscaledTime + Frac(bobOffset) * 1.5f;
        rend = bodyRenderer;
        Mesh vm = bodyRenderer is SkinnedMeshRenderer smr ? smr.sharedMesh
            : bodyTransform.GetComponent<MeshFilter>() is MeshFilter mf ? mf.sharedMesh : null;
        meshBounds = vm != null ? vm.bounds : new Bounds(Vector3.up, Vector3.one * 2f);
        ankleH = walkLegs != null ? Mathf.Max(0f, walkLegs.Rig.Pivot[WalkRig.FootA].y - meshBounds.min.y) : 0f;
        colours = slotColours;
        hp = hitPoints;
        size = sizeK;
        meshK = meshScaleK;
        heightK = hitHeightK;
        crawler = crawls;
        crawlT = bobOffset;
        if (crawls) Debug.Log($"[GOLIATH crawl] {name} is a crawler: the heaved two-beat crawl (rear up and reach, slam and drag, the spine snaking)");
        f = factory;
        body = bodyTransform;
        bx = local.x;
        by = local.y;
        bz = local.z;
        speed = marchSpeed;
        phase = driftPhase;
        detourSign = driftPhase < Mathf.PI ? 1f : -1f;
        stalkSign = Frac(driftPhase * 1.93f) < 0.5f ? 1f : -1f; // brief 44: its own way round the player
        bobT = bobOffset;
        // Brief 51, no lockstep (the founder: "their hand go back and forth at the same time"): the spawn gap was a
        // whole number of beats, so every clock that started at zero (gait, haul, crawl) and every global rate lined up.
        tempo = 0.8f + 0.4f * Frac(driftPhase * 7.31f + bobOffset * 0.37f);
        gaitU = Frac(bobOffset * 0.618f + driftPhase * 0.11f);
        haulT = Frac(driftPhase * 3.3f) * 2f;
        approachAt = 1.2f + 2.8f * Frac(driftPhase * 5.17f + 0.3f);
        cameToYou = false;
        stunUntil = -1f;
        tellUntil = -1f;
        transform.localPosition = new Vector3(bx, by, bz);
        groundTarget = by;
        FaceHead(bx, bz);
        Pose(Vector3.zero);
        Repaint(1f);
    }

    /// <summary>Brief 25: materialise tilted to the surface it crawls out of (the walkable triangle's
    /// normal); the first step of the march stands it upright.</summary>
    public void SpawnOn(Vector3 up)
    {
        if (up.sqrMagnitude < 1e-6f) return;
        transform.localRotation = Quaternion.FromToRotation(Vector3.up, up.normalized) * transform.localRotation;
    }

    /// <summary>GhostGrab, every frame a free hand's pinch point is in range: start or keep the glow.</summary>
    public void MarkGrabbable()
    {
        grabbableAt = Time.unscaledTime;
    }

    /// <summary>Brief 36: distance from p to the ghost's visual bounds (VisualBounds), metres; 0 inside.
    /// A pinch on whatever the eye sees counts: head, torso, legs, a hanging arm.</summary>
    public float DistanceTo(Vector3 p) => BoxDistance(VisualBounds, p);

    /// <summary>Brief 36: the one shared hit volume. The world-space box of what the player actually sees
    /// this frame: the mesh's own bounds through the body's pose (bob, lean, roll, squash, the feet lift),
    /// the legs' soles from the planted foot bones, and a held ghost grown by its struggle wiggle (a clap
    /// round a writhing ghost must not whiff). Computed at most once per frame per ghost; every system
    /// (slap, clap, grab, fist, throw-sweep, latch, ward, trap) reads this, none does its own body math.</summary>
    public Bounds VisualBounds
    {
        get
        {
            int fc = Time.frameCount;
            if (vbFrame != fc)
            {
                vbFrame = fc;
                vb = ComputeVisualBounds();
            }
            return vb;
        }
    }

    /// <summary>Half the visual width (the larger horizontal half-extent), metres.</summary>
    public float VisualHalfWidth
    {
        get
        {
            Vector3 e = VisualBounds.extents;
            return Mathf.Max(e.x, e.z);
        }
    }

    Bounds ComputeVisualBounds()
    {
        // root-local first (exact for an upright ghost), then the 8 corners to world
        Matrix4x4 bm = Matrix4x4.TRS(body.localPosition, body.localRotation, body.localScale);
        Vector3 c = meshBounds.center, e = meshBounds.extents;
        Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
        for (int i = 0; i < 8; i++)
        {
            Vector3 q = bm.MultiplyPoint3x4(c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z));
            lo = Vector3.Min(lo, q);
            hi = Vector3.Max(hi, q);
        }
        if (legs != null && Alive)
        {
            // The hips crouch while the IK keeps the feet planted: the soles, not the dropped bind box, are the bottom.
            float sole = float.MaxValue;
            for (int s = 0; s < 2; s++)
            {
                Vector3 a = transform.InverseTransformPoint(legs.Bones[s == 0 ? WalkRig.FootA : WalkRig.FootB].position);
                sole = Mathf.Min(sole, a.y - ankleH * body.localScale.y);
                lo.x = Mathf.Min(lo.x, a.x);
                lo.z = Mathf.Min(lo.z, a.z);
                hi.x = Mathf.Max(hi.x, a.x);
                hi.z = Mathf.Max(hi.z, a.z);
            }
            lo.y = sole;
            if (hi.y < lo.y) hi.y = lo.y;
        }
        Matrix4x4 rm = transform.localToWorldMatrix;
        Vector3 wlo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), whi = -wlo;
        for (int i = 0; i < 8; i++)
        {
            Vector3 q = rm.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? lo.x : hi.x, (i & 2) == 0 ? lo.y : hi.y, (i & 4) == 0 ? lo.z : hi.z));
            wlo = Vector3.Min(wlo, q);
            whi = Vector3.Max(whi, q);
        }
        var b = new Bounds((wlo + whi) * 0.5f, whi - wlo);
        if (Held) b.Expand(2f * f.StruggleAmpM * (1f + 2f * tension));
        return b;
    }

    /// <summary>Distance from p to box b (0 inside).</summary>
    public static float BoxDistance(in Bounds b, Vector3 p)
    {
        Vector3 mn = b.min, mx = b.max;
        float dx = Mathf.Max(Mathf.Max(mn.x - p.x, 0f), p.x - mx.x);
        float dy = Mathf.Max(Mathf.Max(mn.y - p.y, 0f), p.y - mx.y);
        float dz = Mathf.Max(Mathf.Max(mn.z - p.z, 0f), p.z - mx.z);
        return Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>Horizontal distance from p to the visual bounds' footprint (0 over it).</summary>
    public float FlatDistanceTo(Vector3 p)
    {
        Bounds b = VisualBounds;
        float dx = Mathf.Max(Mathf.Max(b.min.x - p.x, 0f), p.x - b.max.x);
        float dz = Mathf.Max(Mathf.Max(b.min.z - p.z, 0f), p.z - b.max.z);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    /// <summary>Brief 36: in flight, world m/s (the throw-sweep grows its box by a frame of travel).</summary>
    public Vector3 FlightVelocity => vel;

    /// <summary>The grab glow: pulses while marked, fades out grabGlowFadeS after the last mark.</summary>
    float GlowK()
    {
        if (grabbableAt < 0f || Held) return 0f;
        float since = Time.unscaledTime - grabbableAt;
        float fade = 1f - Mathf.Clamp01((since - 0.05f) / f.GrabGlowFadeS);
        if (fade <= 0f)
        {
            grabbableAt = -1f;
            return 0f;
        }
        float dip = f.GrabGlowPulseDepth;
        return fade * (1f - dip + dip * Mathf.Sin(2f * Mathf.PI * Time.unscaledTime / f.GrabGlowPulseS));
    }

    static float Frac(float x) => x - Mathf.Floor(x);

    /// <summary>Paint only when the fade, the hit flash, the glow, the floor clip or the eye/void
    /// visibility changed. clipY: the floor line while burrowing, else off.</summary>
    void Repaint(float alphaK, float clipY = -1000f, float eyeA = 1f, float voidA = 1f, Vector4 plane = default)
    {
        float glow = GlowK();
        if (alphaK == lastAlpha && flashK == lastFlash && glow == lastGlow && clipY == lastClip &&
            eyeA == lastEyeA && voidA == lastVoidA && plane == lastPlane) return;
        lastPlane = plane;
        lastAlpha = alphaK;
        lastFlash = flashK;
        lastGlow = glow;
        lastClip = clipY;
        lastEyeA = eyeA;
        lastVoidA = voidA;
        f.Paint(rend, colours, roles, alphaK, flashK, glow, clipY, eyeA, voidA, plane, Skin);
    }

    /// <summary>Brief 30: 3 s after it appears, the first dozen ghosts log what the renderer holds, once
    /// each: where it is, whether any camera drew it, its bounds, each slot's shader and alpha.</summary>
    void LogSeen()
    {
        seen = true;
        if (seenLogged >= 12) return;
        seenLogged++;
        var sb = new System.Text.StringBuilder(256);
        Material[] mats = rend.sharedMaterials;
        for (int i = 0; i < mats.Length; i++)
        {
            Material m = mats[i];
            sb.Append(i == 0 ? "" : "; ").Append(m != null ? m.shader.name : "null")
              .Append(m != null && !m.shader.isSupported ? " UNSUPPORTED" : "")
              .Append(" a ").Append(i < colours.Length ? (colours[i].a * lastAlpha).ToString("F2") : "?");
        }
        Bounds b = rend.bounds;
        Bounds v = VisualBounds;
        Vector3 surf = transform.parent != null ? transform.parent.TransformPoint(new Vector3(bx, by, bz)) : new Vector3(bx, by, bz);
        if (Upright && !Burrowing && !Held)
            Debug.Log($"[GOLIATH anchor] {name} seen {Where}: soles {v.min.y:F3} on surface {surf.y:F3} " +
                      $"(gap {(v.min.y - surf.y) * 1000f:F1} mm), crown {v.max.y:F3}, visual {v.size.x * 100f:F1} x {v.size.y * 100f:F1} x {v.size.z * 100f:F1} cm, " +
                      $"feet offset {FeetLift:F4} mesh units, clip {(lastClip > -999f ? lastClip.ToString("F2") + " STUCK" : "off")}");
        Debug.Log($"[GOLIATH see] {name}: at {transform.position.ToString("F2")}, {HeightM * 100f:F0} cm, enabled {rend.enabled}, " +
                  $"drawn {rend.isVisible}, bounds {b.center.ToString("F2")} size {b.size.ToString("F3")}, clip {lastClip:F2}, " +
                  $"eye {f.HeadWorld.ToString("F2")}, slots: {sb}");
    }

    /// <summary>One flick's damage. True when it killed (the caller scores it); else flash and pulse.</summary>
    public bool Hit()
    {
        if (!Alive || GhostArgue.Protects(this)) return false;
        hp--;
        if (hp <= 0)
        {
            Kill();
            return true;
        }
        hitMs = 0f;
        return false;
    }

    /// <summary>Start the death (the squash), after delayS. Idempotent. Alive is false at once.</summary>
    public void Kill(float delayS = 0f)
    {
        if (GhostArgue.Protects(this)) return;
        if (Alive)
        {
            dead = true;
            dyingMs = -delayS * 1000f;
            if (f.Fx != null) f.Fx.Died(this); // brief 32: the broom clatters down, the pumpkin's guts and its candle soul
        }
        squeeze = 0f;
        Held = false;
        flying = false;
        tension = 0f;
        Unhook();
        if (D != null) D.Return(this, "death"); // brief 44
    }

    /// <summary>Brief 31: off the player, the wall, the ceiling and the rope.</summary>
    void Unhook()
    {
        riding = false; // brief 39: plucked or trapped off the palm
        if (glass) LeaveGlass();
        glassBound = false;
        peelK = 0f;
        latched = false;
        aimed = false;
        habitat = Habitat.Ground;
        if (rope != null)
        {
            Destroy(rope.gameObject);
            rope = null;
        }
    }

    void OnDestroy()
    {
        if (rope != null) Destroy(rope.gameObject);
        if (D != null) D.Return(this, "gone");
    }

    /// <summary>Brief 26, the restart's fresh board: after delayS it sinks under the floor line it stands
    /// on (no score, no squash) and is released. A ghost the shader cannot clip squashes instead.</summary>
    public void Sink(float delayS)
    {
        if (!Alive) return;
        if (!clipCapable || Held || latched || glass || habitat != Habitat.Ground || flying || trapped || entombed)
        {
            Kill(delayS);
            return;
        }
        dead = true;
        dyingMs = 0f;
        flying = false;
        riseT = -1f;
        sinkT = 0f;
        burrowDelayS = delayS;
        burrowY = by;
    }

    /// <summary>Brief 26, a riser: it starts under the floor line floorY and climbs out over riseS
    /// once delayS has passed (the mound bulges first). Only clip-capable ghosts rise.</summary>
    public void Rise(float floorY, float delayS)
    {
        if (!clipCapable) return;
        spawnMs = f.MaterialiseMs; // no scale-in: it climbs out whole
        riseT = 0f;
        burrowDelayS = delayS;
        burrowY = floorY;
        by = floorY;
        groundTarget = floorY;
        riseFrom = HeightM * 1.05f;
        transform.localPosition = new Vector3(bx, floorY - riseFrom, bz);
        Pose(Vector3.one);
        Repaint(1f, floorY, 0f, 0f);
    }

    /// <summary>Brief 35, a crack riser: it starts inside the wall behind seam (Horde-local, on the wall plane
    /// at floor height) and drags itself out along the wall's normal n once delayS has passed (the crack
    /// splits first); the shader cuts whatever is still behind the wall plane.</summary>
    public void Crack(Vector3 seam, Vector3 n, float delayS)
    {
        if (!clipCapable) return;
        n.y = 0f;
        n = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.forward;
        spawnMs = f.MaterialiseMs;
        crackT = 0f;
        burrowDelayS = delayS;
        crackSeam = seam;
        crackN = n;
        crackOut = seam + n * (f.BodyRadiusK * HeightM * 1.6f + 0.01f);
        bx = crackOut.x;
        bz = crackOut.z;
        by = seam.y;
        groundTarget = by;
        transform.localPosition = crackOut - n * (HeightM * 0.75f + f.BodyRadiusK * HeightM * 1.6f);
        transform.localRotation = Quaternion.LookRotation(n, Vector3.up) * Quaternion.Euler(35f, 0f, 0f);
        Pose(Vector3.one);
        Repaint(1f, -1000f, 0f, 0f, CrackPlane());
    }

    Vector4 CrackPlane()
    {
        Transform parent = transform.parent;
        Vector3 nw = parent != null ? parent.TransformDirection(crackN) : crackN;
        Vector3 pw = parent != null ? parent.TransformPoint(crackSeam) : crackSeam;
        return new Vector4(nw.x, nw.y, nw.z, Vector3.Dot(nw, pw));
    }

    /// <summary>Brief 35: out of the crack: a lunge, a catch, a lunge, the body pitched forward over the
    /// floor as if hauling itself by the arms, upright once its feet are clear of the wall.</summary>
    void CrackOut(float dt)
    {
        crackT += dt;
        float dur = f.RiseS * GhostFactory.CrackRiseK;
        float k = Mathf.Clamp01((crackT - burrowDelayS) / dur);
        float e = k - 0.07f * Mathf.Sin(k * Mathf.PI * 4f);
        Vector3 from = crackOut - crackN * (HeightM * 0.75f + f.BodyRadiusK * HeightM * 1.6f);
        transform.localPosition = Vector3.LerpUnclamped(from, crackOut, e);
        float pitch = 35f * (1f - Mathf.SmoothStep(0.55f, 1f, k));
        float wob = (1f - k) * k * 4f * f.RiseWobbleDeg * Mathf.Sin(crackT * 13f);
        transform.localRotation = Quaternion.LookRotation(crackN, Vector3.up) * Quaternion.Euler(pitch, 0f, wob);
        bobT += tempo * dt * 0.5f;
        Pose(Vector3.one);
        Gaze(dt);
        if (k < 1f)
        {
            Repaint(1f, -1000f, k > 0.25f ? 1f : 0f, k > 0.97f ? 1f : 0f, CrackPlane());
            return;
        }
        crackT = -1f;
        by = crackSeam.y;
        groundTarget = by;
        groundT = 0f;
        probeT = 0f;
        Repaint(1f);
        float up = crackSeam.y - f.FloorY;
        if (Locomotion != Loco.Walk)
        {
            if (up > 0.05f) Debug.Log($"[GOLIATH wall] t={Time.unscaledTime:F2}: {name} is out of the wall {up:F2} m up: drifts off it");
            return;
        }
        // Brief 42: out of the crack it turns onto the wall face and crawls (it never peels off onto the floor);
        // a crack at the seam sends it straight up the wall to its own height.
        Vector3 onWall = new Vector3(crackSeam.x, Mathf.Max(crackSeam.y, f.FloorY + 0.03f), crackSeam.z) + crackN * 0.005f;
        transform.localPosition = onWall;
        bx = onWall.x;
        by = onWall.y;
        bz = onWall.z;
        OnWall(crackN, Mathf.Lerp(1f, 3f, Frac(phase * 2.9f)), up > 0.3f ? onWall.y : f.FloorY + WallHoldHeight());
        Debug.Log($"[GOLIATH wall] t={Time.unscaledTime:F2}: {name} is out of the wall {up:F2} m up: clings to the face and crawls " +
                  $"(holds at {wallHoldY - f.FloorY:F2} m)");
    }

    /// <summary>GhostGrab: the pinch closed on this ghost.</summary>
    public void Grab(Vector3 worldCentre, float snapSeconds = 0f) => Grab(worldCentre, snapSeconds, Quaternion.identity, false);

    /// <summary>Brief 48: the grab with the holding hand's rotation (the wrist bone): the held ghost hangs from the exact
    /// body part seized and turns with the hand's twist.</summary>
    public void Grab(Vector3 worldCentre, float snapSeconds, Quaternion hand, bool hasHand)
    {
        if (!Alive) return;
        // Brief 48, the grab point is the hang point: the seized spot in the body's own frame, kept inside the body
        // (its height 4-96%, within 80% of its half-width off the axis); a magnet grab seizes the part facing the hand.
        {
            Quaternion r0 = transform.rotation;
            Vector3 l = Quaternion.Inverse(r0) * (worldCentre - transform.position);
            float hgt = Mathf.Max(HeightM, 0.01f);
            l.y = Mathf.Clamp(l.y, 0.04f * hgt, 0.96f * hgt);
            // Brief 62 (the founder, 28 Nov: "some of them when being grasp they lie horizontal,
            // that is wrong"): a body lying flat in the world, seized on its top-middle, would
            // hang lying flat in the hand (the middle-of-axis grab aligns its thin dimension
            // with gravity). For a mostly-horizontal long axis grabbed mid-band, re-seize the
            // NEAREST END of the axis instead — the hang then dangles the body lengthwise,
            // the way a body actually hangs from your fingers. Upright bodies are untouched.
            Vector3 bodyUpW = r0 * Vector3.up;
            if (Mathf.Abs(bodyUpW.y) < 0.5f && l.y > 0.3f * hgt && l.y < 0.7f * hgt)
                l.y = (l.y >= 0.5f ? 0.78f : 0.22f) * hgt;
            // Brief 79 (the founder, 3 Dec: "the holding of the ghost in hand is not at the neck or leg or hand
            // area"): a hard snap to three fixed levels (neck/hand/leg) made every pinch land on the head, because
            // a pinch at face height always mapped nearest to 85%. Brief 80 holds the ghost at the EXACT part
            // pinched (clamped inside the body): take it by a leg and it hangs from that leg, by the hand side it
            // hangs from the hand, by the neck from the neck — the dangle already hangs it from the seized point.
            l.y = Mathf.Clamp(l.y, 0.06f * hgt, 0.94f * hgt);
            // Assist the grip onto a readable collar or limb instead of the face.
            if (l.y > 0.72f * hgt) l.y = 0.76f * hgt;
            else if (l.y < 0.38f * hgt) l.y = 0.24f * hgt;
            Vector2 rad = new Vector2(l.x, l.z);
            float maxR = 0.8f * VisualHalfWidth;
            if (rad.magnitude > maxR) rad = rad.normalized * maxR;
            grabLocal = new Vector3(rad.x, l.y, rad.y);
            grabRot0 = r0;
            Vector3 v0 = r0 * (Vector3.up * CentreOffset - grabLocal);
            hangRot0 = v0.sqrMagnitude > 1e-8f ? Quaternion.FromToRotation(v0.normalized, (Vector3.down + 0.02f * (r0 * Vector3.forward)).normalized) * r0 : r0;
            handRot0 = hand;
            handRot = hand;
            hasHandRot = hasHand;
            holdRot = r0;
            grabShare = l.y / hgt;
            invertedLogged = false;
            Debug.Log($"[GOLIATH hold] t={Time.unscaledTime:F2}: {name} seized at {grabShare * 100f:F0}% of its height " +
                      $"({(grabShare > 0.75f ? "the head" : grabShare > 0.45f ? "the body" : grabShare > 0.25f ? "the hips" : "a leg")}), " +
                      $"{rad.magnitude * 100f:F1} cm off its axis: it hangs from there{(hasHand ? ", turning with the hand" : "")}");
        }
        if (glass)
        {
            Debug.Log($"[GOLIATH glass] t={Time.unscaledTime:F2}: {name} PEELED off the glass at ({glassUV.x * 100f:F1}, {glassUV.y * 100f:F1}) cm: a held ghost");
            if (f.Voices != null) f.Voices.Play(Sfx.Squelch, Centre, 1f, 0.75f);
        }
        Vector3 rootWas = transform.position;
        if (latched || habitat != Habitat.Ground)
            Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} PLUCKED off {Where}");
        Unhook();
        Held = true;
        flying = false;
        waving = false;
        if (D != null) D.Return(this, "blocked: grabbed"); // brief 44: a grab blocks the attack
        spawnMs = f.MaterialiseMs; // a half-materialised ghost is whole once it is in your fingers
        if (riseT >= 0f)
        {
            riseT = -1f; // plucked out of its hole
            by = burrowY;
        }
        crackT = -1f; // brief 35: plucked out of its crack
        holdPoint = worldCentre;
        tension = 0f;
        BeginScruff(); // brief 43
        // brief 40, the promise: the lenient grasp's ghost visibly flies into the hand over snapSeconds (<= 120 ms)
        snapT = snapSeconds > 0f ? 0f : -1f;
        snapS = snapSeconds;
        snapFrom = rootWas;
        snapDist = Vector3.Distance(rootWas + Vector3.up * CentreOffset, worldCentre);
        screamAt = Time.unscaledTime + 0.05f; // brief 27: it screams the moment it leaves the ground
    }

    /// <summary>GhostGrab, every frame while held: where the pinch midpoint is.</summary>
    public void HoldAt(Vector3 worldCentre)
    {
        holdPoint = worldCentre;
        tension = 0f;
    }

    /// <summary>Brief 48: held at the pinch, turned by the holding hand (its wrist rotation this frame).</summary>
    public void HoldAt(Vector3 worldCentre, Quaternion hand)
    {
        holdPoint = worldCentre;
        tension = 0f;
        handRot = hand;
    }

    // brief 48: the grab point (body frame), the rotations at the grab, the hand's twist, the eased hold rotation
    Vector3 grabLocal;
    Quaternion grabRot0 = Quaternion.identity, hangRot0 = Quaternion.identity, handRot0 = Quaternion.identity, handRot = Quaternion.identity,
               holdRot = Quaternion.identity;
    bool hasHandRot, invertedLogged;
    float grabShare;
    /// <summary>Brief 48: the held ghost keeps this share of the hand's turn against its limp weight (1 = rigid).</summary>
    const float FollowK = 0.9f;
    /// <summary>Brief 48: how much of the turn away from hanging its weight takes back (0 = none, 1 = always hangs).</summary>
    const float SagK = 0.2f;

    /// <summary>Brief 48: how upside down the held ghost hangs (1 = head straight down, -1 = upright); 0 when free.</summary>
    public float Inverted => Held ? -(transform.rotation * Vector3.up).y : 0f;

    /// <summary>Brief 26, pull-apart: two hands hold it; it hangs at their midpoint and stretches along
    /// their axis by tension (0 = slack, 1 = about to tear).</summary>
    public void StretchAt(Vector3 worldCentre, Vector3 worldAxis, float tensionK)
    {
        holdPoint = worldCentre;
        if (worldAxis.sqrMagnitude > 1e-8f) stretchAxis = worldAxis.normalized;
        tension = Mathf.Clamp01(tensionK);
    }

    /// <summary>Two-hand tension 0..1 (the pull-apart).</summary>
    public float Tension => tension;

    /// <summary>GhostGrab: the pinch opened. A drop (isThrow false) falls unhurt: brief 26, a grab never
    /// kills. A throw flies with the hand's velocity and lands for 1 damage.</summary>
    // --- brief 39: the hand is solid (contact dents) and the palm is terrain ---------------------------

    bool riding;
    bool rideWalking;
    float dentK, dentVel, dentTarget;
    Vector3 dentAxis = Vector3.forward;

    /// <summary>HandTouch, every frame a fingertip or the palm presses this body: the deepest press this frame
    /// wins. k 0..1, worldFrom: the contact point (the body flattens along centre-to-contact).</summary>
    public void Dent(Vector3 worldFrom, float k)
    {
        if (!Alive || k <= dentTarget) return;
        dentTarget = Mathf.Clamp01(k);
        Vector3 a = Centre - worldFrom;
        if (a.sqrMagnitude > 1e-8f) dentAxis = a.normalized;
    }

    /// <summary>Pressed: it follows the press in ~30 ms. Released: an underdamped spring back (about 4 Hz,
    /// three or four visible wobbles), so a poke reads as flesh, not a scale snap.</summary>
    void DentStep(float dt)
    {
        float target = dentTarget;
        dentTarget = 0f;
        if (target > dentK)
        {
            dentK = Mathf.Lerp(dentK, target, 1f - Mathf.Exp(-dt / 0.03f));
            dentVel = 0f;
            return;
        }
        dentVel += (-600f * (dentK - target) - 14f * dentVel) * dt;
        dentK += dentVel * dt;
        if (Mathf.Abs(dentK) < 1e-4f && Mathf.Abs(dentVel) < 1e-3f) dentK = dentVel = 0f;
    }

    Vector3 DentScale()
    {
        if (Mathf.Abs(dentK) < 1e-4f) return Vector3.one;
        Vector3 l = Quaternion.Inverse(transform.rotation) * dentAxis;
        float c = Mathf.Max(1f - 0.38f * dentK, 0.45f);
        float bulge = 1f / Mathf.Sqrt(c);
        return new Vector3(Mathf.Lerp(bulge, c, l.x * l.x), Mathf.Lerp(bulge, c, l.y * l.y), Mathf.Lerp(bulge, c, l.z * l.z));
    }

    /// <summary>HandTouch: it steps onto the open palm (or is scooped up). From now on RideAt places it.</summary>
    public void Mount()
    {
        if (!Alive || Held) return;
        Unhook();
        riding = true;
        flying = false;
        thrown = false;
        waving = false;
        if (riseT >= 0f) { riseT = -1f; by = burrowY; }
        crackT = -1f;
        spawnMs = f.MaterialiseMs;
    }

    /// <summary>HandTouch, every frame on the palm: where the soles are and how it stands (world).</summary>
    public void RideAt(Vector3 worldFeet, Quaternion worldRot, float walkedM)
    {
        transform.SetPositionAndRotation(worldFeet, worldRot);
        Vector3 l = transform.localPosition;
        bx = l.x;
        by = l.y;
        bz = l.z;
        groundTarget = by;
        rideWalking = walkedM > 1e-5f;
        if (legs != null && rideWalking) gaitU += walkedM / Mathf.Max(legs.StrideM(f.WorldScale * meshK, f.StrideLegs), 1e-4f);
    }

    /// <summary>HandTouch: off the palm. Slid off a tilted hand or the hand lost: it falls, unhurt. Flung by a fast
    /// hand: a throw (1 damage on landing, the throw rule).</summary>
    public void Dismount(Vector3 worldVelocity, bool flung)
    {
        if (!riding) return;
        riding = false;
        flying = true;
        thrown = flung;
        hurtOnLand = flung;
        flightWhy = "off the palm";
        vel = worldVelocity;
        thrownHits.Clear();
    }

    public void Drop(Vector3 worldVelocity, bool isThrow)
    {
        if (!Held) return;
        Held = false;
        tension = 0f;
        squeeze = 0f;
        if (f.Voices != null) f.Voices.Silence(this); // brief 34: dropped, it falls silent mid-word
        flying = true;
        thrown = isThrow;
        hurtOnLand = isThrow;
        flightWhy = isThrow ? "thrown" : "let go";
        vel = isThrow ? worldVelocity : Vector3.zero;
        thrownHits.Clear();
    }

    // --- brief 27: the horror layer -------------------------------------------------------------------

    /// <summary>The trap circle sealed around it: off whatever it was on, into the bubble. TrapBubble moves it
    /// from now on (TrappedAt) until the pop kills it.</summary>
    public void Trap()
    {
        if (!Alive) return;
        Unhook();
        if (riseT >= 0f)
        {
            riseT = -1f;
            by = burrowY;
        }
        crackT = -1f;
        spawnMs = f.MaterialiseMs;
        trapped = true;
        Held = false;
        flying = false;
        waving = false;
        Lure = false;
        repelUntil = -1f;
    }

    /// <summary>TrapBubble, every frame: where it is in the shell (world feet) and how it is turned.</summary>
    public void TrappedAt(Vector3 worldFeet, Quaternion worldRot)
    {
        transform.SetPositionAndRotation(worldFeet, worldRot);
        Vector3 l = transform.localPosition;
        bx = l.x;
        by = l.y;
        bz = l.z;
    }

    /// <summary>The grave: it fell into the pit. It drops to the bottom (bottomWorld, feet) and is cut at the
    /// floor line, out of sight, gurgling, until the dirt closes over it.</summary>
    public void Entomb(Vector3 bottomWorld, float floorY)
    {
        if (!Alive) return;
        Unhook();
        entombed = true;
        Held = false;
        flying = false;
        thrown = false;
        hurtOnLand = false;
        tombT = 0f;
        tombFloorY = floorY;
        tombFrom = transform.position;
        tombTo = bottomWorld;
        tombVoiceAt = Time.unscaledTime + 0.3f;
    }

    /// <summary>Brief 44, the black hole: swallowed where it touched the disc, it spirals in round the centre, tumbling and
    /// shrinking, faster and faster, down through the event horizon (cut at the disc's plane) over vortexS; then the
    /// Grave scores it (the burial kill).</summary>
    public void Vortex(Vector3 centreWorld, float discY)
    {
        if (!Alive) return;
        Unhook();
        entombed = true;
        vortex = true;
        Held = false;
        flying = false;
        thrown = false;
        hurtOnLand = false;
        tombT = 0f;
        tombFloorY = discY;
        vortexC = new Vector3(centreWorld.x, discY, centreWorld.z);
        Vector3 off = transform.position - vortexC;
        off.y = 0f;
        vortexR0 = Mathf.Max(off.magnitude, 0.015f);
        vortexA = Mathf.Atan2(off.z, off.x);
        vortexH0 = Mathf.Max(transform.position.y - discY, 0.01f);
        tumbleAxis = Random.onUnitSphere;
        tumble = 0f;
        vortexK = 1f;
        tombVoiceAt = Time.unscaledTime + 0.05f;
        if (D != null) D.Return(this, "blocked: swallowed by the black hole");
    }

    void VortexTick(float dt)
    {
        tombT += dt;
        float u = Mathf.Clamp01(tombT / vortexS);
        float r = vortexR0 * Mathf.Pow(1f - u, 1.6f);
        vortexA += (2.5f + 16f * u * u) * dt;
        float y = tombFloorY + vortexH0 * (1f - u) * (1f - u) - 0.7f * HeightM * u * u * u; // down the throat at the end
        Vector3 radial = new Vector3(Mathf.Cos(vortexA), 0f, Mathf.Sin(vortexA));
        transform.position = new Vector3(vortexC.x + radial.x * r, y, vortexC.z + radial.z * r);
        tumble += (80f + 760f * u) * dt;
        transform.rotation = Quaternion.AngleAxis(tumble, tumbleAxis) * Quaternion.LookRotation(Vector3.Cross(Vector3.up, radial), Vector3.up);
        vortexK = Mathf.Max(0.02f, Mathf.Pow(1f - u, 0.85f));
        bobT += tempo * dt * 3f;
        Pose(Vector3.one);
        if (!clipCapable) rend.enabled = vortexK > 0.06f && transform.position.y + HeightM * 0.5f > tombFloorY;
        Repaint(1f, tombFloorY);
        if (Time.unscaledTime >= tombVoiceAt && f.Voices != null && u < 0.6f)
        {
            tombVoiceAt = Time.unscaledTime + 10f; // one scream on the way down
            f.Voices.Say(this, VoiceKind.Scream);
        }
    }

    /// <summary>The grave closed: up to the mound's surface (so the kill juice bursts out of the earth).</summary>
    public void Unearth(Vector3 worldFeet)
    {
        transform.position = worldFeet;
        rend.enabled = true;
    }

    /// <summary>
    /// A held ward (garlic, cross) within its radius of this ghost, every frame it stays: it turns and flees
    /// from it, arms up, shrieking at the onset. Off the player, a wall, the ceiling or the rope, it falls
    /// first. Pushed, never killed. A ghost that cannot get farther (a corner, the room's edge) cowers.
    /// </summary>
    // A visible ballistic shove, without a second damage event on landing.
    public void Knockback(Vector3 worldDirection, float speed = 2.2f)
    {
        if (!Alive || Held || entombed) return;
        trapped = false;
        Unhook();
        if (D != null) D.Return(this, "knocked back");
        Vector3 direction = Vector3.ProjectOnPlane(worldDirection, Vector3.up);
        if (direction.sqrMagnitude < 0.001f) direction = PlayFrame.Forward;
        flying = true;
        thrown = false;
        hurtOnLand = false;
        flightWhy = "attack knockback";
        vel = f.Horde.InverseTransformVector(direction.normalized * speed + Vector3.up * 0.8f);
        thrownHits.Clear();
    }

    public void Repel(Vector3 wardWorld)
    {
        if (!Alive || Held || trapped || entombed || Burrowing || spawnMs < f.MaterialiseMs) return;
        bool fresh = !Repelled;
        if (fresh && D != null) D.Return(this, "banished by a ward"); // brief 44
        repelFrom = wardWorld;
        repelUntil = Time.unscaledTime + 0.3f;
        if (latched || glass || habitat != Habitat.Ground) LetGo("repelled by the ward");
        if (!fresh) return;
        fleeBest = Flat(transform.position - wardWorld);
        fleeStuck = 0f;
        cowering = false;
        detourT = 0f;
        if (f.Voices != null) f.Voices.Say(this, VoiceKind.Shriek);
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    /// <summary>Brief 27: in the bubble. Kicks, gazes at the eye; TrapBubble places it.</summary>
    void Imprisoned(float dt)
    {
        bobT += tempo * dt * 3f;
        Pose(HitPulse(dt));
        Gaze(dt);
        Repaint(1f);
    }

    /// <summary>Brief 27: the fall into the pit (0.35 s, gravity-eased), then waiting below the floor line,
    /// gurgling now and then (GhostVoices muffles an entombed voice).</summary>
    void Tomb(float dt)
    {
        if (vortex)
        {
            VortexTick(dt);
            return;
        }
        tombT += dt;
        float k = Mathf.Clamp01(tombT / 0.35f);
        transform.position = Vector3.Lerp(tombFrom, tombTo, k * k);
        bobT += tempo * dt * 2f;
        Pose(Vector3.one);
        if (!clipCapable) rend.enabled = transform.position.y + HeightM * 0.9f > tombFloorY;
        Repaint(1f, tombFloorY);
        float now = Time.unscaledTime;
        if (now >= tombVoiceAt && f.Voices != null)
        {
            tombVoiceAt = now + Random.Range(1.8f, 3.2f);
            f.Voices.Say(this, Random.value < 0.6f ? VoiceKind.Trapped : VoiceKind.Plea);
        }
    }

    void Update()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        Tick();
        FrameCost.Add(FrameCost.Ghosts, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    void Tick()
    {
        if (Alive && !Held && GhostArgue.ConversationActive)
        {
            Gaze(Mathf.Min(Time.deltaTime, 0.05f));
            Repaint(1f);
            return;
        }
        float dt = Mathf.Min(Time.deltaTime, 0.05f); // web main loop caps dt at 50 ms
        bobT += tempo * dt;
        lifeT += dt;
        DentStep(dt);
        if (!seen && lifeT >= 3f) LogSeen();
        if (scaleK != scaleTarget) scaleK = Mathf.MoveTowards(scaleK, scaleTarget, dt * 1.6f);
        if (puffT >= 0f) puffT += dt;
        if (rebuffT >= 0f && (rebuffT += dt) > 0.5f) rebuffT = -1f;
        // brief 29, the smug tell: a slow self-satisfied glint; a flinch strobes
        if (Smug && hitMs < 0f && Alive)
            flashK = Flickering ? 0.35f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 38f))
                                : 0.14f * Mathf.Max(0f, Mathf.Sin(Time.unscaledTime * 2.2f + phase));
        if (sinkT >= 0f)
        {
            Burrow(dt, false);
            return;
        }
        if (!Alive)
        {
            dyingMs += dt * 1000f;
            if (!f.SquashScale(dyingMs, out Vector3 squash, out float alphaK))
            {
                f.Release(this);
                return;
            }
            Pose(squash);
            flashK = 0f;
            Repaint(alphaK);
            return;
        }
        FloorWatch(dt); // brief 42
        if (trapped)
        {
            Imprisoned(dt);
            return;
        }
        if (entombed)
        {
            Tomb(dt);
            return;
        }
        if (glass)
        {
            GlassTick(dt);
            if (!glass || !Alive) return;
            Gaze(dt);
            Repaint(1f);
            return;
        }
        if (Held)
        {
            if (Time.unscaledTime >= screamAt && f.Voices != null)
            {
                // brief 27: it argues while dangling. Brief 38: in turns (a scream, a plea), each cry at most
                // every 6-10 s per ghost (GhostVoices.Say refuses sooner), so quiet seconds sit between them
                if (!f.Voices.Say(this, VoiceKind.Scream)) f.Voices.Say(this, VoiceKind.Plea);
                screamAt = Time.unscaledTime + Random.Range(2.5f, 4f);
            }
            Struggle();
            Gaze(dt);
            Repaint(1f);
            return;
        }
        if (pinned)
        {
            // brief 43, the soak: a face-height target held still in the air, watching you
            Pose(Vector3.one);
            Gaze(dt);
            Repaint(1f);
            return;
        }
        if (riding)
        {
            // brief 39: on the palm. HandTouch moved the root; it stands (or ambles), watching your eyes.
            Pose(HitPulse(dt));
            Gaze(dt);
            Repaint(1f);
            return;
        }
        if (riseT >= 0f)
        {
            Burrow(dt, true);
            return;
        }
        if (crackT >= 0f)
        {
            CrackOut(dt);
            return;
        }
        if (flying)
        {
            Fly(dt);
            Gaze(dt);
            Repaint(1f);
            return;
        }
        if (spawnMs < f.MaterialiseMs)
        {
            spawnMs += dt * 1000f;
            Pose(Vector3.one * Mathf.Clamp01(spawnMs / f.MaterialiseMs));
            Repaint(1f);
            return;
        }
        // Brief 53: in a troop's column: it marches with the others until the troop breaks (no token while in rank)
        if (rank != null && Time.unscaledTime >= stunUntil && RankTick(dt))
        {
            Pose(HitPulse(dt));
            Gaze(dt);
            Repaint(1f);
            return;
        }
        // Brief 44: ready to attack, it asks the Director for a token (granted or queued); every attack below reads HasToken.
        if (D != null && f.Playing && !Lure && age >= attackReadyAt && !Repelled) D.Request(this);
        stalkingNow = Stalks;
        if (Time.unscaledTime < stunUntil)
        {
            // brief 51: knocked down by the cross: it cowers where it is, arms up, until the holy light fades
            Pose(HitPulse(dt));
            Gaze(dt);
            Repaint(1f);
            return;
        }
        if (WantsToCome()) ComeToYou();
        FeetProbe();
        if (Locomotion == Loco.Broom && !latched && habitat == Habitat.Ground)
        {
            Broom(dt);
            if (!Alive || this == null) return;
            Pose(HitPulse(dt));
            Gaze(dt);
            Repaint(1f);
            return;
        }
        if (Locomotion == Loco.Hover && !latched && habitat == Habitat.Ground)
        {
            Hover(dt);
            Pose(HitPulse(dt));
            Gaze(dt);
            Repaint(1f);
            return;
        }
        if (crawler) crawlT += tempo * dt;
        if (latched || habitat != Habitat.Ground)
        {
            age += dt;
            if (Lure && f.Playing) Lure = false; // brief 42: a lure on a wall or the ceiling joins wave 1 on the first grab
            if (latched) Climb(dt);
            else if (habitat == Habitat.Wall) WallWalk(dt);
            else if (habitat == Habitat.Ceiling) CeilingWalk(dt);
            else Hang(dt);
            if (!flying) Pose(HitPulse(dt));
            Gaze(dt);
            Repaint(1f);
            return;
        }
        March(dt);
        Vector3 pulse = HitPulse(dt);
        pulse.y *= sinkY; // brief 25: sunk into a couch cushion
        if (Cowering)
        {
            // brief 27: cornered by the ward: crouched small and shaking
            float shake = 0.03f * Mathf.Sin(Time.unscaledTime * 41f + phase);
            pulse = Vector3.Scale(pulse, new Vector3(1.06f + shake, 0.78f - shake, 1.06f + shake));
        }
        Pose(pulse);
        Gaze(dt);
        Repaint(1f);
    }

    /// <summary>Brief 26: rising out of the floor (the mound bulged first) or sinking back under it.
    /// The lit slots are clipped at the floor line; the eyes show once the head is up, the void slots
    /// (wound interiors) only when the body is whole, so nothing floats under the real floor.</summary>
    void Burrow(float dt, bool rising)
    {
        float t = rising ? (riseT += dt) : (sinkT += dt);
        float dur = rising ? f.RiseS : f.SinkS;
        float k = Mathf.Clamp01((t - burrowDelayS) / dur);
        float up = rising ? k : 1f - k; // share of the body above the floor line
        float depth = HeightM * 1.05f;
        if (rising) depth = riseFrom;
        // ease: a heave, a pause, a heave (a body dragging itself up), not a lift
        float e = up - 0.06f * Mathf.Sin(up * Mathf.PI * 4f);
        float wob = (1f - up) * up * 4f * f.RiseWobbleDeg * Mathf.Sin(t * 13f);
        transform.localPosition = new Vector3(bx, burrowY - depth * (1f - e), bz);
        Vector3 head = f.HeadLocal;
        float yaw = Mathf.Atan2(head.x - bx, head.z - bz) * Mathf.Rad2Deg;
        transform.localRotation = Quaternion.Euler(0f, yaw, wob);
        bobT += tempo * dt * 0.5f; // a slow claw
        Pose(Vector3.one);
        Gaze(dt);
        Repaint(1f, burrowY, up > 0.3f ? 1f : 0f, up > 0.97f ? 1f : 0f);
        if (k < 1f) return;
        if (!rising)
        {
            f.Release(this);
            return;
        }
        riseT = -1f;
        // brief 40: the clip phase ends: the feet exactly ON the surface (never under the floor plane)
        float feetWas = transform.localPosition.y;
        by = burrowY < f.FloorY ? FloorClamp(burrowY, "riser out") : burrowY;
        transform.localPosition = new Vector3(transform.localPosition.x, by, transform.localPosition.z);
        if (riserAudits < 12)
        {
            riserAudits++;
            Debug.Log($"[GOLIATH clamp] t={Time.unscaledTime:F2}: riser {name} out of the floor: the clip phase ends with the feet " +
                      $"{(feetWas - burrowY) * 1000f:F2} mm off its mound's surface, now {(by - f.FloorY) * 1000f:F2} mm above the floor plane {f.FloorY:F3}");
        }
        groundTarget = by;
        groundT = 0f;
        probeT = 0f;
        Repaint(1f);
    }

    /// <summary>
    /// Brief 26: watch the player's eyes. The target is the eye seen from the head bone (or, rig-less, the
    /// body centre), in the body's frame, clamped. Most of the time the gaze drifts toward it slowly; every
    /// 0.5-2.8 s it snaps there (a saccade) and cocks the head a little; one saccade in seven glances aside
    /// first. A ghost walking away turns its head back as far as the clamp allows.
    /// </summary>
    void Gaze(float dt)
    {
        Vector3 eye = f.HeadWorld;
        bool rig = legs != null;
        Vector3 from = rig ? legs.Head.position : Centre;
        Quaternion frame = rig ? body.rotation : transform.rotation;
        Vector3 d = Quaternion.Inverse(frame) * (eye - from);
        float flat = Mathf.Sqrt(d.x * d.x + d.z * d.z);
        float yawMax = rig ? f.GazeYawMaxDeg : 0f;
        float pitchMax = rig ? f.GazePitchMaxDeg : f.BodyGazeMaxDeg;
        float now = Time.unscaledTime;
        bool calm = Held && panicK < 0.5f; // brief 43: held, it looks up at you steadily: no saccades, no glances
        if (calm)
        {
            nextSaccade = now + 0.5f;
            snapping = false;
            glanceYaw = 0f;
            gazeRollTarget = 0f;
        }
        else if (now >= nextSaccade)
        {
            snapping = true;
            nextSaccade = now + Mathf.Lerp(0.5f, 2.8f, Random.value);
            gazeRollTarget = (Random.value - 0.5f) * 2f * f.HeadCockDeg;
            glanceYaw = Random.value < 0.15f ? (Random.value < 0.5f ? -1f : 1f) * Mathf.Lerp(20f, 35f, Random.value) : 0f;
        }
        float ty = Mathf.Clamp(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + glanceYaw, -yawMax, yawMax);
        float tp = Mathf.Clamp(Mathf.Atan2(d.y, flat) * Mathf.Rad2Deg, -pitchMax, pitchMax);
        float rate = (snapping ? f.SaccadeDegPerS : f.GazeDriftDegPerS) * dt;
        gazeYaw = Mathf.MoveTowards(gazeYaw, ty, rate);
        gazePitch = Mathf.MoveTowards(gazePitch, tp, rate);
        gazeRoll = Mathf.MoveTowards(gazeRoll, gazeRollTarget, (snapping ? 240f : 15f) * dt);
        if (snapping && Mathf.Abs(gazeYaw - ty) < 0.5f && Mathf.Abs(gazePitch - tp) < 0.5f)
        {
            snapping = false;
            glanceYaw = 0f; // the next drift settles back on the eyes
            // brief 27: the first time it locks onto the player's eyes, it draws a breath
            if (!spotted && lifeT < 10f && Alive && !Held && !trapped && f.Voices != null)
                spotted = f.Voices.Say(this, VoiceKind.Spotted);
        }
        if (rig) legs.Head.localRotation = Held && Alive
            ? Quaternion.Euler(-gazePitch + headPitchAdd, gazeYaw + headYawAdd, gazeRoll + headRollAdd) // brief 43: its gestures
            : Quaternion.Euler(-gazePitch, gazeYaw, gazeRoll);
        // brief 34, the climb study: on the reach the head looks up the route, then back at you
        if (rig && climbing && Alive && !Held) legs.Head.localRotation = Quaternion.Slerp(legs.Head.localRotation, Quaternion.Euler(-35f, 0f, 0f), 0.7f * climbReachK);
    }

    /// <summary>Rig-less bodies: the gaze pitch, applied to the whole body (degrees, up positive).</summary>
    float BodyGazePitch => legs == null ? gazePitch : 0f;

    /// <summary>The non-lethal hit: squash toward hitSquash and back, white flash fading, over hitFlashMs.</summary>
    Vector3 HitPulse(float dt)
    {
        if (hitMs < 0f) return Vector3.one;
        hitMs += dt * 1000f;
        float k = 1f - hitMs / f.HitFlashMs;
        if (k <= 0f)
        {
            hitMs = -1f;
            flashK = 0f;
            return Vector3.one;
        }
        flashK = k;
        float xz = 1f + (f.HitSquashXZ - 1f) * k;
        return new Vector3(xz, 1f + (f.HitSquashY - 1f) * k, xz);
    }

    void March(float dt)
    {
        age += dt;
        if (Lure && f.Playing)
        {
            Lure = false; // the first grab: it is a wave 1 ghost now
            perchUntil = Mathf.Min(perchUntil, age + 1f); // brief 31: a lure on a top comes on soon after
        }
        if (FloorDash(dt)) return; // brief 42: the floor is lava
        Vector3 head = f.HeadLocal;
        float s = f.WorldScale;
        // Brief 31: in play, arriving means latching onto the player; with the climbers capped, the rest wait
        // a step further out, watching, instead of mobbing the feet.
        bool canLatch = !Lure && f.Playing && !f.Frozen;
        bool fleeing = Repelled; // brief 27: a held ward is near
        if (fleeing) canLatch = false;
        float reach = Lure ? f.LureReachM(by) : crawler ? f.CrawlerReachM : f.ReachM;
        if (canLatch && !f.ClimbSlotFree) reach = Mathf.Max(reach, f.WaitReachM);
        // Brief 40, the founder: every ghost ON THE FLOOR ends up inside full arm reach (lures and waiters too)
        bool onFloor = by - f.FloorY < 0.1f;
        if (onFloor) reach = Mathf.Min(reach, f.ArmReachM);
        Vector3 before = transform.localPosition;
        float dx = head.x - bx;
        float dz = head.z - bz;
        float d = Mathf.Max(Mathf.Sqrt(dx * dx + dz * dz), 1e-6f);
        bool reached = d <= reach;
        Vector2 toHead = new Vector2(dx / d, dz / d);
        // Brief 40: the frozen horde (game over) stays, watching, but a floor ghost out of arm's reach walks in
        // to the envelope first: a grab restarts, so one must be reachable.
        float marchK = f.MarchK;
        if (f.Frozen && !GameManager.Paused && onFloor && !fleeing && d > f.ArmReachM)
        {
            marchK = Mathf.Max(f.SpeedMul, 0.5f);
            reach = f.ArmReachM * 0.9f;
        }
        if (fleeing)
        {
            // Away from the ward; when it can get no farther for 0.7 s (a wall, a corner), it cowers.
            float fx = bx - repelFrom.x, fz = bz - repelFrom.z;
            float fd = Mathf.Max(Mathf.Sqrt(fx * fx + fz * fz), 1e-6f);
            toHead = new Vector2(fx / fd, fz / fd);
            d = 1e3f;
            reach = 0f;
            reached = false;
            if (fd > fleeBest + 0.01f)
            {
                fleeBest = fd;
                fleeStuck = 0f;
                cowering = false;
            }
            else if ((fleeStuck += dt) > 0.7f) cowering = true;
        }
        // Brief 44, the Stalking state: no token, no charge. On the floor it circles the player at the Director's radius
        // (4 m, less where the room is smaller); on a furniture top it holds its place, watching, dripping, muttering.
        bool stalk = !fleeing && Stalks && !f.Frozen;
        if (stalk)
        {
            // brief 51: approach is the default: on the floor or a top it walks in to the ring inside arm's reach
            canLatch = false;
            toHead = StalkHeading(toHead, d);
            d = 1e3f;
            reach = 0f;
            reached = false;
        }
        standingNow = reached;
        if (detourT > 0f) detourT -= dt;
        // Detour: walk along the obstacle (90 degrees off the line to the player) until the way is clear.
        Vector2 heading = detourT > 0f ? new Vector2(-toHead.y, toHead.x) * detourSign : toHead;
        float speedK = f.LabelSpeedK(ground);
        if (stalk)
        {
            // brief 44: a slow, watching orbit; well inside the ring (it just bit) it scuttles back out to it first
            Vector3 hp = f.HeadLocal;
            float dNow = Mathf.Sqrt((hp.x - bx) * (hp.x - bx) + (hp.z - bz) * (hp.z - bz));
            float ring = StalkRadius();
            speedK *= dNow < ring - 0.3f ? Mathf.Max(1f, f.FloorDashMps / Mathf.Max(speed, 1e-3f)) : dNow > ring + 0.3f ? 1f : 0.3f; // brief 51
        }
        if (Locomotion == Loco.Hop)
        {
            // brief 32: a candle-lit bounce: it only covers ground in the air
            hopU += dt * 1.5f * Mathf.Max(f.MarchK, 0.25f);
            bool air = Mathf.Repeat(hopU, 1f) < 0.62f;
            if (hopAir && !air && f.Voices != null && Flat(transform.position - f.HeadWorld) < 2.5f)
                f.Voices.Play(Sfx.Thump, transform.position, 0.12f, 1.8f);
            hopAir = air;
            speedK *= air ? 1.6f : 0f;
        }
        bool shooting = Archer && !Lure && f.Playing && !f.Frozen && !fleeing && f.Arrows != null && HasToken; // brief 44: a shot is an attack
        if (shooting)
        {
            canLatch = false;
            if (archerRange <= 0f) archerRange = 1.4f + 0.8f * Frac(phase * 3.7f);
            // brief 42: archers live on furniture tops and shoot from wherever they stand up there
            float range = by > f.FloorY + 0.15f ? Mathf.Max(archerRange, 3.5f) : archerRange;
            if (strafeT > 0f)
            {
                // re-position between shots: a few steps sideways
                strafeT -= dt;
                heading = new Vector2(-toHead.y, toHead.x) * strafeSign;
                reached = false;
                d = 1e3f;
                reach = 0f;
            }
            else
            {
                reach = Mathf.Max(reach, range);
                reached = d <= reach;
                if (reached) ArcherTick(dt, d);
            }
            standingNow = reached;
        }
        PeekTick(dt);
        if (Sprinter)
        {
            // Brief 25: burst, stand, burst; the heading weaves left and right.
            speedK *= Mathf.Repeat(age, f.SprintBurstS + f.SprintPauseS) < f.SprintBurstS ? f.SprintMul : 0f;
            if (detourT <= 0f) heading = Rotate(heading, f.SprintWeaveRad * Mathf.Sin(2f * Mathf.PI * f.SprintWeaveHz * age));
        }
        climbing = false;
        float climbed = 0f;
        if (climbTop > by + 1e-4f)
        {
            // Brief 25: up the face along its own slope, feet on the face.
            haulT += tempo * dt;
            climbed = f.ClimbSpeedMps * dt * (crawler ? 1f : Haul());
            by += climbFwd.y * climbed;
            bx += climbFwd.x * climbed;
            bz += climbFwd.z * climbed;
            climbing = true;
            if (by >= climbTop - 1e-4f)
            {
                by = climbTop;
                groundTarget = by;
                climbTop = float.NegativeInfinity;
                mountLeft = f.MountM(HeightM); // over the lip before the ground probe may drop it again
                groundT = f.GroundProbeS;
            }
        }
        else if (!reached)
        {
            climbTop = float.NegativeInfinity;
            groundT -= dt;
            if (groundT <= 0f)
            {
                groundT = f.GroundProbeS;
                if (Ground(heading)) return; // walked off an edge: falling
            }
            probeT -= dt;
            if (probeT <= 0f)
            {
                probeT = f.ProbeIntervalS;
                Forward(heading);
            }
            if (climbTop <= by)
            {
                // Brief 26: the gear's attack speed (0-2x, 0 while frozen) and its own hesitations.
                float hes = Sprinter || Mathf.Repeat(age + phase, hesEvery) >= hesDur ? 1f : 0f;
                if (age < perchUntil && !HasToken) hes = 0f; // brief 31: a percher stands on its top, watching, first (brief 44: a token calls it)
                if (peekK > 0.5f && LookedAt(9f)) hes = 0f; // brief 29: looked at directly, the peeker freezes
                if (fleeing) hes = cowering ? 0f : 1.9f; // brief 27: running from the ward, no hesitation
                else if (hes == 0f) standingNow = true;
                float step = Mathf.Min(speed * speedK * marchK * hes * dt * (crawler ? CrawlSurge() : 1f), d - reach);
                bx += heading.x * step;
                bz += heading.y * step;
                if (mountLeft > 0f) mountLeft -= step;
                if (detourT <= 0f && d - step <= reach + 1e-6f) reached = true;
                // Brief 25: follow the probed ground (slopes, cushions, small steps) between probes.
                by = Mathf.MoveTowards(by, groundTarget, f.GroundFollowMps * dt);
            }
        }
        if (by < f.FloorY)
        {
            by = FloorClamp(by, "walk"); // brief 40: never under the floor, not even 1 mm: back onto it and keep walking
            if (groundTarget < by) groundTarget = by;
        }
        float drift = climbing ? 0f : f.DriftAmplitude * s * Mathf.Sin(age * tempo * f.DriftRadPerS + phase);
        float x = bx + (-toHead.y) * drift; // perpendicular to the heading
        float z = bz + toHead.x * drift;
        float stepPhase = legs != null ? 2f * Mathf.PI * gaitU : bobT * f.StepRate;
        float bounce = ground == SurfaceLabel.Bed && !climbing ? f.BedBounceK * HeightM * Mathf.Abs(Mathf.Sin(stepPhase)) : 0f;
        transform.localPosition = new Vector3(x, by + bounce, z);
        if (climbing) transform.localRotation = Quaternion.LookRotation(climbFwd, climbNormal);
        else if (fleeing && cowering) FaceAlong(-toHead); // cornered: it turns and watches the ward
        else FaceAlong(heading);
        float sit = age < perchUntil && by > f.FloorY + 0.15f ? 0.86f : 1f; // brief 29: a percher settles down on its edge
        sinkY = Mathf.MoveTowards(sinkY, climbing ? 1f : f.LabelSinkY(ground) * sit, dt / Mathf.Max(f.SurfaceBlendS, 1e-3f));
        if (legs != null)
        {
            // Distance-locked gait: one cycle per stride walked (or climbed), so the planted foot cannot skate.
            float moved = climbing ? climbed : new Vector2(x - before.x, z - before.z).magnitude;
            gaitU += moved / Mathf.Max(legs.StrideM(s * meshK, f.StrideLegs), 1e-4f);
            int steps = Mathf.FloorToInt(gaitU * 2f);
            if (steps != stepCount)
            {
                // brief 51: a footfall per step near the player (an idle sfx slot only: it never steals a kill's sound)
                stepCount = steps;
                if (!climbing && moved > 0f && f.Voices != null && Flat(transform.position - f.HeadWorld) < 2.2f)
                    f.Voices.PlaySoft(Sfx.Scuff, transform.position, 0.12f, 1.5f + 0.5f * tempo);
            }
        }
        // Brief 31: arriving is never an attack at the feet (and never a death): it latches and climbs; the
        // bite lands at torso height (Climb).
        if (reached && canLatch && age >= attackReadyAt && f.TryLatch(this)) StartLatch(by - f.FloorY, d);
        // Brief 30: a lure that has arrived waves to get the player's attention, then watches, then waves.
        bool standing = Lure && (reached || age < perchUntil) && !climbing && !flying; // brief 31: or on its top
        if (standing && waveClock == 0f)
            Debug.Log($"[GOLIATH lure] {name} stands {d:F2} m from the eye (stop {reach:F2} m, view bottom {f.ViewBottomDegNow:F0} deg) and waves");
        if (standing) waveClock += dt;
        else waveClock = 0f;
        waving = standing && Mathf.Repeat(waveClock, f.WaveBurstS + f.WavePauseS) < f.WaveBurstS;
    }

    /// <summary>Brief 26: after an attack, away from the player (unhurt on landing). Brief 31: a flinch,
    /// not a leap: a few centimetres off the bitten spot.</summary>
    void Recoil(Vector2 toHead)
    {
        flying = true;
        thrown = false;
        hurtOnLand = false;
        aimed = false;
        flightWhy = "bite recoil";
        Vector2 hv = -toHead * f.RecoilHorizontalMps;
        vel = new Vector3(hv.x, f.RecoilUpMps, hv.y);
        thrownHits.Clear();
    }

    // --- brief 31: the player is terrain --------------------------------------------------------------

    /// <summary>Onto the player's capsule at height h above the floor, from horizontal distance r.</summary>
    void StartLatch(float h, float r)
    {
        Vector3 head = f.HeadLocal;
        Vector3 p = transform.localPosition;
        latched = true;
        aimed = false;
        flying = false;
        habitat = Habitat.Ground;
        glassAsked = false; // brief 40: each climb asks for the glass once, at bite height
        latchH = Mathf.Max(h, 0f);
        latchA = f.SpreadAngle(this, Mathf.Atan2(p.z - head.z, p.x - head.x));
        latchR = Mathf.Max(r, f.PlayerRadiusM);
        climbLogAt = Time.unscaledTime + 1f;
        Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} LATCHED on the player at {latchH:F2} m " +
                  $"(from {r:F2} m, angle {latchA * Mathf.Rad2Deg:F0} deg), bites at {f.BiteHeightM:F2} m, {f.ClimberCount} climbing");
    }

    /// <summary>Up the player: re-anchored to the head XZ every frame (it rides them as they move), the
    /// radius easing in onto the capsule, feet on it, the climb pose. At bite height: the bite, then off.</summary>
    void Climb(float dt)
    {
        Vector3 head = f.HeadLocal;
        haulT += tempo * dt;
        float climbed = f.PlayerClimbMps * f.MarchK * dt * (crawler ? CrawlSurge() : Haul());
        latchH += climbed;
        latchR = Mathf.MoveTowards(latchR, f.PlayerRadiusM, 0.8f * dt);
        latchA += 0.25f * Mathf.Sin(age * 0.9f + phase) * dt * f.MarchK; // a slow spiral, its own
        Vector3 outward = new Vector3(Mathf.Cos(latchA), 0f, Mathf.Sin(latchA));
        float top = Mathf.Max(head.y - f.FloorY - 0.15f, 0.3f);
        latchH = Mathf.Min(latchH, top);
        transform.localPosition = new Vector3(head.x, f.FloorY + latchH, head.z) + outward * latchR;
        transform.localRotation = Quaternion.LookRotation(Vector3.up, outward);
        climbing = true;
        if (legs != null) gaitU += climbed / Mathf.Max(legs.StrideM(f.WorldScale * meshK, f.StrideLegs), 1e-4f);
        if (Time.unscaledTime >= climbLogAt)
        {
            climbLogAt = Time.unscaledTime + 3f; // brief 31: progress every 3 s per climber, so logcat keeps the grab lines
            Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} climbing the player: {latchH:F2} m up " +
                      $"(bites at {f.BiteHeightM:F2}), r {latchR:F2} m, angle {latchA * Mathf.Rad2Deg:F0} deg, {f.ClimberCount} climbing");
        }
        if (latchH < f.BiteHeightM || age < attackReadyAt) return;
        // Brief 40: some climbers do not bite at the torso: they top out at head height onto the headset's glass
        bool ask = !glassBound && !glassAsked && f.Playing;
        if (ask) glassAsked = true;
        if (ask && f.TryGlass())
        {
            glassBound = true;
            Debug.Log($"[GOLIATH glass] t={Time.unscaledTime:F2}: {name} climbs past the torso for your face ({latchH:F2} m up, top {top:F2} m)");
        }
        if (glassBound)
        {
            if (latchH >= top - 1e-3f) StartGlass();
            return;
        }
        Bite("climbed to the torso", outward);
    }

    /// <summary>Brief 40, the soak: onto the player now at bite height with a glass slot, so it tops out on the lens.</summary>
    public void SoakGlassClimb()
    {
        if (!Alive || Held) return;
        Unhook();
        flying = false;
        Vector3 head = f.HeadLocal;
        Vector3 p = transform.localPosition;
        StartLatch(f.BiteHeightM, Mathf.Max(Mathf.Sqrt((p.x - head.x) * (p.x - head.x) + (p.z - head.z) * (p.z - head.z)), f.PlayerRadiusM));
        glassBound = f.TryGlass(true);
        attackReadyAt = age;
        spawnMs = f.MaterialiseMs;
    }

    // --- brief 40: the glass crawl -----------------------------------------------------------------------

    /// <summary>Off the top of the player onto the headset's front glass: parented to the HMD's tracked pose
    /// (the head transform the rig moves, late-latched with the camera), so it is exactly on the lens wherever
    /// the head goes. It climbs in over the bottom edge.</summary>
    void StartGlass()
    {
        Transform head = f.HeadTransform;
        glassBound = false;
        if (head == null)
        {
            Bite("topped out, no head to climb onto", Vector3.forward);
            return;
        }
        latched = false;
        glass = true;
        peelK = 0f;
        Bounds b = VisualBounds;
        glassDepth = Mathf.Clamp(Mathf.Min(b.extents.x, b.extents.z), 0.01f, 0.06f);
        transform.SetParent(head, true);
        glassUV = new Vector2(Random.Range(-0.03f, 0.03f), -0.085f); // over the bottom edge of the view
        glassTo = new Vector2(Random.Range(-0.045f, 0.045f), Random.Range(-0.03f, 0.035f));
        glassUp = Vector3.up;
        glassBiteAt = age + GlassBiteS;
        if (f.Voices != null) f.Voices.Play(Sfx.Squelch, Centre, 0.9f, 1.25f);
        GlassPose();
        Debug.Log($"[GOLIATH glass] t={Time.unscaledTime:F2}: {name} LATCH onto the headset's front glass at lens ({glassUV.x * 100f:F1}, {glassUV.y * 100f:F1}) cm, " +
                  $"{LensM * 100f:F0} cm in front of the eye (head frame, parented to the HMD pose), crawling to ({glassTo.x * 100f:F1}, {glassTo.y * 100f:F1}); " +
                  $"bites in {GlassBiteS:F0} s unless peeled; {f.GlassCount} on the glass");
    }

    /// <summary>Back into the room (peeled, fallen, killed, trapped): world pose kept, parent the horde.</summary>
    void LeaveGlass()
    {
        glass = false;
        peelK = 0f;
        transform.SetParent(f.Horde, true);
        Vector3 p = transform.localPosition;
        bx = p.x;
        by = p.y;
        bz = p.z;
    }

    /// <summary>Brief 40, the peel: a pinch on it pulls (0..1); it stretches toward the pinch, tacky, still stuck.</summary>
    public void PeelPull(Vector3 pinchWorld, float k)
    {
        peelTo = pinchWorld;
        peelK = Mathf.Clamp01(k);
    }

    /// <summary>The pinch opened before it came free: it snaps back flat onto the glass.</summary>
    public void PeelRelease()
    {
        if (peelK > 0.05f)
            Debug.Log($"[GOLIATH glass] t={Time.unscaledTime:F2}: {name} snaps back onto the glass (the pinch let go at {peelK * 100f:F0}% of the peel)");
        peelK = 0f;
    }

    /// <summary>Crawling across the lens like a bug: toward a wander point, a new one on arrival, the gait
    /// hand over hand, facing the eye. Paused (dt 0) it stays exactly where it is on the lens.</summary>
    void GlassTick(float dt)
    {
        age += dt;
        Vector2 to = glassTo - glassUV;
        float dist = to.magnitude;
        if (dist < 0.004f)
        {
            glassTo = new Vector2(Random.Range(-0.05f, 0.05f), Random.Range(-0.035f, 0.04f));
            to = glassTo - glassUV;
            dist = to.magnitude;
        }
        float hes = Mathf.Repeat(age + phase, hesEvery) >= hesDur ? 1f : 0.15f;
        float step = Mathf.Min(0.03f * f.MarchK * hes * (1f - peelK) * dt * (crawler ? CrawlSurge() : 1f), dist);
        if (dist > 1e-5f)
        {
            glassUV += to / dist * step;
            Vector3 dir = new Vector3(to.x / dist, to.y / dist, 0f);
            glassUp = Vector3.Slerp(glassUp, (Vector3.up + 0.8f * dir).normalized, Mathf.Clamp01(3f * dt)).normalized;
        }
        climbing = true;
        haulT += tempo * dt;
        if (legs != null) gaitU += step / Mathf.Max(legs.StrideM(f.WorldScale * meshK, f.StrideLegs), 1e-4f);
        if (crawler) crawlT += tempo * dt;
        GlassPose();
        if (age >= glassBiteAt && peelK <= 0f && f.Playing && f.Reached(this))
        {
            Debug.Log($"[GOLIATH glass] t={Time.unscaledTime:F2}: {name} BITES through the glass after {GlassBiteS:F0} s on it (a life) and falls off");
            attackReadyAt = age + f.AttackCooldownS;
            Vector3 fwd = transform.parent != null ? transform.parent.forward : Vector3.forward;
            LeaveGlass();
            flying = true;
            thrown = false;
            hurtOnLand = false;
            aimed = false;
            vel = new Vector3(fwd.x, 0f, fwd.z) * 0.3f;
            thrownHits.Clear();
        }
    }

    /// <summary>The lens-plane frame: its centre at (u, v) on the glass, its face pressed to it (looking back
    /// into the eye), its back outward; the peel pulls it toward the pinch and stretches it along the pull.</summary>
    void GlassPose()
    {
        Vector3 c = new Vector3(glassUV.x, glassUV.y, LensM + glassDepth);
        Quaternion rot = Quaternion.LookRotation(Vector3.back, glassUp);
        Vector3 pulse = HitPulse(Time.deltaTime);
        if (peelK > 0f && transform.parent != null)
        {
            Vector3 pull = transform.parent.InverseTransformPoint(peelTo) - c;
            c += pull * (0.45f * peelK); // sticky: it leaves the glass slowly, stretched
            if (pull.sqrMagnitude > 1e-8f)
            {
                Vector3 l = Quaternion.Inverse(rot) * pull.normalized;
                float sk = 1f + 0.9f * peelK;
                float thin = 1f / Mathf.Sqrt(sk);
                pulse = Vector3.Scale(pulse, new Vector3(Mathf.Lerp(thin, sk, l.x * l.x), Mathf.Lerp(thin, sk, l.y * l.y), Mathf.Lerp(thin, sk, l.z * l.z)));
            }
            flashK = Mathf.Max(flashK, 0.3f * peelK);
        }
        transform.localRotation = rot;
        transform.localPosition = c - rot * Vector3.up * CentreOffset;
        Pose(pulse);
    }

    // --- brief 40: nobody lives under the floor ----------------------------------------------------------

    /// <summary>The floor plane for feet at y: counted, and logged when it fires twice on one ghost within 5 s
    /// (repeated clamping means its anchor still drifts: brief 41's feet-offset audit, noted, not chased here).</summary>
    float FloorClamp(float y, string where)
    {
        float floor = f.FloorY;
        if (y >= floor) return y;
        ClampsTotal++;
        float now = Time.unscaledTime;
        if (now - clampSince > 5f)
        {
            clampSince = now;
            clampN = 0;
        }
        clampN++;
        if (clampN >= 2 && now - clampLogAt >= 5f && now - clampAnyLogAt >= 1f)
        {
            clampLogAt = now;
            clampAnyLogAt = now;
            Debug.Log($"[GOLIATH clamp] t={now:F2}: {name} clamped {clampN} times in 5 s ({where}: feet {(floor - y) * 100f:F1} cm under the floor {floor:F3}, " +
                      $"{Where}); its anchor still drifts (brief 41's feet-offset audit)");
        }
        return floor;
    }

    /// <summary>The attack: a life (GhostFactory.Reached: vignette, squeal), then it lets go with a flinch.
    /// Outside play (frozen) it stays where it is, watching.</summary>
    void Bite(string how, Vector3 outward)
    {
        if (!f.Reached(this)) return;
        attackReadyAt = age + f.AttackCooldownS;
        Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} BITES ({how}) at {transform.position.y - f.FloorY:F2} m and drops off");
        latched = false;
        Vector3 p = transform.localPosition;
        bx = p.x;
        by = p.y;
        bz = p.z;
        Recoil(new Vector2(-outward.x, -outward.z));
    }

    /// <summary>Brief 31, in flight after a leap or a drop: touching the player's capsule bites (high) or
    /// latches where it hit (low; a bite instead when the climbers are capped).</summary>
    void Contact()
    {
        Vector3 head = f.HeadLocal;
        Vector3 c = transform.localPosition + Vector3.up * CentreOffset;
        float dx = c.x - head.x, dz = c.z - head.z;
        float r = Mathf.Sqrt(dx * dx + dz * dz);
        if (r > f.PlayerRadiusM + VisualHalfWidth + 0.03f) return; // brief 36: its visual half-width, not a radius constant
        float h = c.y - f.FloorY;
        if (h < 0.05f || c.y > head.y - 0.08f) return;
        Vector3 outward = r > 1e-4f ? new Vector3(dx / r, 0f, dz / r) : -f.HeadForwardLocal;
        Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} hit the player ({aimedWhy}) at {h:F2} m");
        aimed = false;
        if (h < f.BiteHeightM && f.Playing && f.TryLatch(this))
        {
            StartLatch(h, r);
            return;
        }
        Bite(aimedWhy, outward);
    }

    /// <summary>Brief 31: a ghost walking off furniture toward a player in range leaps at their upper body.</summary>
    bool TryLeap(float dropM)
    {
        // Brief 48 (the founder: "they are not allow to jump at the user"): the leap at the player is REMOVED.
        if (NoJump) return false;
        if (Lure || !f.Playing || f.Frozen || dropM < f.LeapMinDropM || !HasToken) return false; // brief 44
        Vector3 head = f.HeadLocal;
        Vector3 p = transform.localPosition;
        Vector3 flat = new Vector3(head.x - p.x, 0f, head.z - p.z);
        float d = flat.magnitude;
        if (d > f.LeapMaxM || d < 1e-3f) return false;
        Vector3 target = new Vector3(head.x, f.FloorY + f.BiteHeightM * 0.95f, head.z) - flat / d * f.PlayerRadiusM;
        float t = Mathf.Clamp(d / 1.8f, 0.3f, 0.7f);
        vel = (target - p) / t + Vector3.up * (0.5f * f.Gravity * t);
        flying = true;
        thrown = false;
        hurtOnLand = false;
        aimed = true;
        aimedWhy = "leap";
        flightWhy = "leap off furniture, missed";
        thrownHits.Clear();
        Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} LEAPS off {ground.ToString().ToLowerInvariant()} " +
                  $"{by - f.FloorY:F2} m up, {d:F2} m from the player, at {vel.magnitude:F2} m/s");
        return true;
    }

    /// <summary>Brief 31: on a wall (WaveManager), feet on the plane, at its spawn height for lingerS.</summary>
    public void OnWall(Vector3 normal, float lingerS, float holdY = float.NaN)
    {
        habitat = Habitat.Wall;
        wallN = new Vector3(normal.x, 0f, normal.z).normalized;
        wallHoldY = float.IsNaN(holdY) ? transform.localPosition.y : holdY;
        habitatUntil = age + lingerS;
        wallTopStuck = false;
        surfFwd = Vector3.up;
        transform.localRotation = Quaternion.LookRotation(surfFwd, wallN);
    }

    /// <summary>Brief 31: upside down on the ceiling at y (the feet), crawling to above the player.</summary>
    public void OnCeiling(float lingerS)
    {
        habitat = Habitat.Ceiling;
        surfY = transform.localPosition.y;
        habitatUntil = age + lingerS;
        Vector3 head = f.HeadLocal;
        Vector3 to = new Vector3(head.x - bx, 0f, head.z - bz);
        surfFwd = to.sqrMagnitude > 1e-6f ? to.normalized : Vector3.forward;
        transform.localRotation = Quaternion.LookRotation(surfFwd, Vector3.down);
    }

    /// <summary>Brief 31, The Hanged: by the feet on a rope from anchor (the ceiling), the body around head
    /// height, for up to maxS or until the player comes within hangDropM.</summary>
    public void HangFrom(Vector3 anchor, float length, float maxS)
    {
        habitat = Habitat.Hanging;
        hangAnchor = anchor;
        ropeLen = Mathf.Max(length, 0.05f);
        habitatUntil = age + maxS;
        rope = f.MakeRope();
        Hang(0f);
    }

    /// <summary>Brief 31: stand and watch on a furniture top for s seconds before marching.</summary>
    public void PerchFor(float s)
    {
        perchUntil = s;
        if (s < 1e4f && s >= 6f)
            Debug.Log($"[GOLIATH perch] t={Time.unscaledTime:F2}: {name} perches {Where} for {s:F0} s, watching you");
    }

    /// <summary>Wall: toward the player's projection on the wall, at its own height while it lingers. Frames and art
    /// are walked around. Brief 42, the floor is lava: it never comes down. After its linger it attacks from the
    /// wall: a leap at the player within leap range; else up the wall onto the ceiling and across it (it drops onto
    /// the player); no ceiling: along the wall to the point nearest the player, then the long leap.</summary>
    void WallWalk(float dt)
    {
        Vector3 p = transform.localPosition;
        Vector3 head = f.HeadLocal;
        Vector3 n = wallN;
        // brief 44: the token is the signal to close (it no longer waits out its linger); without one it holds its wall
        bool go = f.Playing && !f.Frozen && HasToken;
        float floor = f.FloorY;
        Vector3 proj = head - n * Vector3.Dot(head - p, n);
        Vector3 target = new Vector3(proj.x, wallHoldY, proj.z);
        float keep = 0.35f; // lingering: it closes in sideways to about a third of a metre, then watches
        if (go)
        {
            keep = 0f;
            float dHead = Flat(head - p);
            if (dHead <= f.LeapMaxM && age >= attackReadyAt && LeapAtPlayer("leap off the wall", f.LeapMaxM)) return;
            float cy = 0f;
            bool up = !wallTopStuck && dHead > f.LeapMaxM && f.Room != null && f.Room.CeilingAt(p, out cy) && cy - floor < 3.4f;
            if (up)
            {
                if (p.y >= cy - 0.6f * HeightM - 0.02f)
                {
                    OntoCeiling(p, n, cy);
                    return;
                }
                target = new Vector3(Mathf.Lerp(p.x, proj.x, 0.25f), cy, Mathf.Lerp(p.z, proj.z, 0.25f)); // up, edging the player's way
                // a wall that stops short of the ceiling (a shelf, a partition): the long leap instead
                if (f.Room != null && (f.Room.ClampOnWall(p, n, target) - p).magnitude < 0.02f) wallTopStuck = true;
            }
            if (!up || wallTopStuck)
            {
                target = new Vector3(proj.x, Mathf.Clamp(head.y - 0.45f, floor + 0.5f, floor + 1.6f), proj.z);
                Vector3 left = (f.Room != null ? f.Room.ClampOnWall(p, n, target) : target) - p;
                left -= n * Vector3.Dot(left, n);
                if (left.magnitude < 0.06f && age >= attackReadyAt && LeapAtPlayer("long leap off the wall", 4.5f)) return;
            }
        }
        if (f.Room != null) target = f.Room.ClampOnWall(p, n, target);
        Vector3 to = target - p;
        to -= n * Vector3.Dot(to, n);
        float dist = to.magnitude;
        Vector3 dir = dist > 1e-3f ? to / dist : Vector3.zero;
        if (dir != Vector3.zero) dir = f.AroundArt(p, n, dir);
        float hes = Mathf.Repeat(age + phase, hesEvery) >= hesDur ? 1f : 0f;
        haulT += tempo * dt;
        float haul = crawler ? CrawlSurge() : dir.y > 0.3f ? Haul() : 1f;
        float step = Mathf.Min(speed * f.MarchK * hes * dt * haul, Mathf.Max(dist - keep, 0f));
        p += dir * step;
        transform.localPosition = p;
        if (step > 1e-6f) surfFwd = Vector3.Slerp(surfFwd, dir, Mathf.Clamp01(8f * dt)).normalized;
        transform.localRotation = Quaternion.LookRotation(surfFwd, n);
        climbing = true;
        if (legs != null) gaitU += step / Mathf.Max(legs.StrideM(f.WorldScale * meshK, f.StrideLegs), 1e-4f);
    }

    /// <summary>Brief 42: off the top of a wall onto the ceiling, upside down, then CeilingWalk takes it over the player.</summary>
    void OntoCeiling(Vector3 p, Vector3 n, float cy)
    {
        Vector3 q = new Vector3(p.x, cy, p.z) + n * (0.6f * HeightM + 0.02f);
        transform.localPosition = q;
        bx = q.x;
        by = q.y;
        bz = q.z;
        Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} tops the wall onto the ceiling {cy - f.FloorY:F2} m up, " +
                  $"{Flat(f.HeadLocal - q):F1} m from the player");
        OnCeiling(0f);
    }

    /// <summary>Brief 42: a leap from a wall (or anywhere off the floor) at the player's upper body: it bites, or
    /// latches on where it hits. False when the player is out of maxM or play is not on.</summary>
    bool LeapAtPlayer(string why, float maxM)
    {
        if (NoJump) return false; // brief 48: removed; the wall crawler holds its wall and creeps instead
        if (Lure || !f.Playing || f.Frozen || !HasToken) return false; // brief 44: a leap is an attack
        Vector3 head = f.HeadLocal;
        Vector3 p = transform.localPosition;
        Vector3 flat = new Vector3(head.x - p.x, 0f, head.z - p.z);
        float d = flat.magnitude;
        if (d > maxM || d < 1e-3f) return false;
        Vector3 target = new Vector3(head.x, f.FloorY + f.BiteHeightM * 0.95f, head.z) - flat / d * f.PlayerRadiusM;
        float t = Mathf.Clamp(d / 1.8f, 0.3f, 0.8f);
        Unhook(); // off the wall or the ceiling: the ground habitat while it flies
        bx = p.x;
        by = p.y;
        bz = p.z;
        vel = (target - p) / t + Vector3.up * (0.5f * f.Gravity * t);
        flying = true;
        thrown = false;
        hurtOnLand = false;
        aimed = true;
        aimedWhy = why;
        flightWhy = why + ", missed";
        thrownHits.Clear();
        Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} {why.ToUpperInvariant()} {p.y - f.FloorY:F2} m up, {d:F2} m from the player, " +
                  $"at {vel.magnitude:F2} m/s");
        return true;
    }

    /// <summary>Brief 42: the height it holds on a wall: The Drowned stay low (0.2-0.5 m), the rest 0.5-1.4 m, its own.</summary>
    float WallHoldHeight()
    {
        float k = Frac(phase * 7.31f);
        return Record != null && Record.theme == "The Drowned" ? Mathf.Lerp(0.2f, 0.5f, k) : Mathf.Lerp(0.5f, 1.4f, k);
    }

    /// <summary>
    /// Brief 42, the floor is lava. On the floor (landed from a throw, a plain release, a missed leap or drop, a
    /// bite's recoil, a walk off an edge) it gets up (FloorGetUpS) and RUNS, cockroach-fast (FloorDashMps), for the
    /// nearest vertical surface: the player's legs when a climbing slot is free and they are nearer than any wall
    /// (it latches and climbs them), else the nearest wall, which it climbs. A climbable furniture side across the
    /// way is climbed instead (the march takes over on its face). False: not on the floor, fleeing a ward, or the
    /// room has nothing vertical (then the old floor march: the only floor walking left, with the HUD's notice).
    /// </summary>
    bool FloorDash(float dt)
    {
        if (!OnTheFloor || climbTop > by + 1e-4f || Repelled || f.Room == null || !f.Room.Ready ||
            (Locomotion != Loco.Walk && Locomotion != Loco.Hop))
        {
            dashing = false;
            return false;
        }
        Vector3 head = f.HeadLocal;
        float dxh = head.x - bx, dzh = head.z - bz;
        float dHead = Mathf.Sqrt(dxh * dxh + dzh * dzh);
        if (!dashing || age >= dashRetarget)
        {
            dashRetarget = age + 0.35f;
            bool wall = f.Room.NearestWall(new Vector3(bx, by, bz), out Vector3 wp, out Vector3 wn, out float dw);
            bool player = !Lure && f.Playing && !f.Frozen && f.ClimbSlotFree && age >= attackReadyAt && HasToken; // brief 44
            if (!wall && !player)
            {
                dashing = false;
                return false;
            }
            dashPlayer = player && (!wall || dHead - f.PlayerRadiusM < dw);
            dashTo = wp;
            dashN = wn;
            dashing = true;
        }
        standingNow = false;
        climbing = false;
        if (GameManager.Paused || age - landedAt < f.FloorGetUpS) return true; // the world waits; it gets up first
        float reachP = f.ReachM;
        if (dashPlayer && dHead <= reachP && f.TryLatch(this))
        {
            dashing = false;
            StartLatch(by - f.FloorY, dHead);
            return true;
        }
        Vector2 to;
        if (dashPlayer) to = new Vector2(dxh, dzh);
        else
        {
            float off = Vector3.Dot(new Vector3(bx - dashTo.x, 0f, bz - dashTo.z), dashN);
            to = new Vector2(dashTo.x - bx, dashTo.z - bz);
            if (off <= f.BodyRadiusK * HeightM + 0.03f || to.sqrMagnitude < 4e-4f)
            {
                OntoWallFromFloor();
                return true;
            }
        }
        float dist = to.magnitude;
        Vector2 dir = dist > 1e-4f ? to / dist : Vector2.zero;
        float step = Mathf.Min(f.FloorDashMps * Mathf.Max(f.SpeedMul, 0.5f) * dt, Mathf.Max(dist - (dashPlayer ? reachP * 0.9f : 0f), 0f));
        bx += dir.x * step;
        bz += dir.y * step;
        by = Mathf.Max(by, f.FloorY);
        groundTarget = by;
        probeT -= dt;
        if (probeT <= 0f)
        {
            probeT = f.ProbeIntervalS;
            if (dir != Vector2.zero) Forward(dir); // a climbable side across the way: climbTop set, the march climbs it
            detourT = 0f;
        }
        transform.localPosition = new Vector3(bx, by, bz);
        if (dir != Vector2.zero) FaceAlong(dir);
        if (legs != null) gaitU += step / Mathf.Max(legs.StrideM(f.WorldScale * meshK, f.StrideLegs), 1e-4f);
        return true;
    }

    /// <summary>Brief 42: the dash reached the wall: onto its face at the floor, up to its own height, a short linger.</summary>
    void OntoWallFromFloor()
    {
        dashing = false;
        Vector3 q = new Vector3(dashTo.x, f.FloorY + 0.03f, dashTo.z);
        transform.localPosition = q;
        bx = q.x;
        by = q.y;
        bz = q.z;
        OnWall(dashN, Mathf.Lerp(0.6f, 2.2f, Frac(phase * 5.3f)), f.FloorY + WallHoldHeight());
    }

    /// <summary>Brief 42: the floor timer. Every stint on the floor ends in a transit line (how long, how it got
    /// there, where it went); one over 2 s is a loiterer, logged loudly: it should be almost impossible.</summary>
    void FloorWatch(float dt)
    {
        if (GameManager.Paused) return;
        bool on = FloorBound && OnTheFloor;
        if (on)
        {
            floorS += dt;
            if (!floorLogged && floorS > 2f)
            {
                floorLogged = true;
                f.FloorLoiter(this, FloorReason());
            }
            return;
        }
        if (floorS <= 0f) return;
        f.FloorTransit(this, floorS, floorWhy, Stratum);
        floorS = 0f;
        floorLogged = false;
        floorWhy = "walked";
    }

    string FloorReason()
    {
        if (f.Room == null || !f.Room.Ready) return "no room read: the floor is the only habitat (the HUD says so)";
        if (Repelled) return "running from a ward";
        if (f.Frozen) return "game over: the horde is frozen";
        if (GameManager.Paused) return "paused";
        if (climbTop > by + 1e-4f) return "climbing a furniture side";
        if (!dashing) return "no wall and no free climbing slot";
        return dashPlayer ? "still running for the player's legs" : $"still running for a wall {Flat(dashTo - transform.localPosition):F2} m away";
    }

    /// <summary>Ceiling: upside down toward the point over the player; over them (or after lingerS) it lets go.</summary>
    void CeilingWalk(float dt)
    {
        Vector3 p = transform.localPosition;
        Vector3 head = f.HeadLocal;
        Vector3 to = new Vector3(head.x - p.x, 0f, head.z - p.z);
        float dist = to.magnitude;
        // brief 42: it lets go only over the player (a drop anywhere else would land it on the floor)
        if (!NoJump && f.Playing && !f.Frozen && dist <= f.DropRadiusM && age >= attackReadyAt && HasToken)
        {
            LetGo("ceiling drop");
            return;
        }
        if (NoJump && HasToken && dist <= f.DropRadiusM + 0.6f)
        {
            // brief 48: no drop onto the player: overhead it hangs on, glares, and gives the attack back
            if (D != null) D.Return(this, "no drop onto the player (brief 48)");
            dist = 0f;
        }
        if (Stalks)
        {
            // brief 44: no token: it circles on the ceiling at the Director's radius instead of coming overhead
            Vector3 away = dist > 1e-3f ? -to / dist : surfFwd;
            Vector3 ring = head + Quaternion.Euler(0f, 25f * stalkSign, 0f) * away * StalkRadius();
            to = new Vector3(ring.x - p.x, 0f, ring.z - p.z);
            dist = to.magnitude;
        }
        Vector3 dir = dist > 1e-3f ? to / dist : surfFwd;
        float hes = Mathf.Repeat(age + phase, hesEvery) >= hesDur ? 1f : 0f;
        float step = Mathf.Min(speed * f.MarchK * hes * dt * (crawler ? CrawlSurge() : 1f), Mathf.Max(dist - 0.05f, 0f));
        p += dir * step;
        p.y = surfY;
        transform.localPosition = p;
        if (step > 1e-6f) surfFwd = Vector3.Slerp(surfFwd, dir, Mathf.Clamp01(8f * dt)).normalized;
        transform.localRotation = Quaternion.LookRotation(surfFwd, Vector3.down);
        climbing = true;
        if (legs != null) gaitU += step / Mathf.Max(legs.StrideM(f.WorldScale * meshK, f.StrideLegs), 1e-4f);
    }

    /// <summary>The Hanged: a slow pendulum on the rope, turning to watch; drops on approach.</summary>
    void Hang(float dt)
    {
        Vector3 head = f.HeadLocal;
        float t = lifeT;
        float sway = f.HangSwayDeg * Mathf.Sin(2f * Mathf.PI * 0.3f * t + phase);
        Vector3 axis = new Vector3(Mathf.Cos(phase), 0f, Mathf.Sin(phase));
        Vector3 ropeDir = Quaternion.AngleAxis(sway, axis) * Vector3.down;
        Vector3 feet = hangAnchor + ropeDir * ropeLen;
        Vector3 toHead = head - feet;
        toHead -= ropeDir * Vector3.Dot(toHead, ropeDir);
        Vector3 fwd = toHead.sqrMagnitude > 1e-6f ? toHead.normalized : Vector3.forward;
        fwd = Quaternion.AngleAxis(12f * Mathf.Sin(0.7f * t + phase * 2f), ropeDir) * fwd; // a slow twist
        transform.localPosition = feet;
        transform.localRotation = Quaternion.LookRotation(fwd, ropeDir);
        bobT += tempo * dt * 0.3f;
        if (rope != null)
        {
            rope.SetPosition(0, hangAnchor);
            rope.SetPosition(1, feet);
        }
        float dx = head.x - feet.x, dz = head.z - feet.z;
        if (dt <= 0f || !f.Playing || f.Frozen) return;
        if (!NoJump && dx * dx + dz * dz <= f.HangDropM * f.HangDropM && HasToken)
        {
            LetGo("dropped off the rope");
            return;
        }
        if (!HasToken) return; // brief 44: without a token it only hangs there, swaying, watching; with one it comes
        // brief 42: the player never came under it: it hauls itself up its rope and goes for them across the ceiling
        ropeLen -= 0.22f * Mathf.Max(f.MarchK, 0.3f) * dt;
        if (ropeLen > 0.03f) return;
        if (rope != null)
        {
            Destroy(rope.gameObject);
            rope = null;
        }
        transform.localPosition = hangAnchor;
        bx = hangAnchor.x;
        by = hangAnchor.y;
        bz = hangAnchor.z;
        Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} climbs its rope onto the ceiling {hangAnchor.y - f.FloorY:F2} m up");
        OnCeiling(0f);
    }

    /// <summary>Off the wall, the ceiling or the rope: it falls, flips upright, and bites or latches on contact.</summary>
    void LetGo(string why)
    {
        if (glass) Debug.Log($"[GOLIATH glass] t={Time.unscaledTime:F2}: {name} {why}: off the glass");
        Unhook(); // brief 40: first (off the glass its pose is the head's frame until it leaves)
        Vector3 p = transform.localPosition;
        Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} {why} from {p.y - f.FloorY:F2} m");
        bx = p.x;
        by = p.y;
        bz = p.z;
        flying = true;
        thrown = false;
        hurtOnLand = false;
        aimed = true;
        aimedWhy = why;
        flightWhy = why + ", missed";
        vel = Vector3.zero;
        thrownHits.Clear();
    }

    static Vector2 Rotate(Vector2 v, float a)
    {
        float c = Mathf.Cos(a), sn = Mathf.Sin(a);
        return new Vector2(v.x * c - v.y * sn, v.x * sn + v.y * c);
    }

    /// <summary>
    /// Brief 25, every groundProbeS (200 ms): a raycast straight down from knee height onto the room,
    /// classified. A rise under the knee, or a drop of up to stepDownK of the body onto a surface this
    /// ghost can stand on (dot(n, up) over 0.7, crawlers 0.5), becomes the ground it follows; a deeper drop
    /// starts a fall under gravity, unhurt, with the walking speed carried forward. The surface's scene
    /// label (couch, table, bed) sets the speed, the sink and the bounce. True when it started falling.
    /// </summary>
    bool Ground(Vector2 heading)
    {
        if (mountLeft > 0f) return false;
        float h = HeightM;
        float knee = f.KneeK * h;
        RoomSurface g = f.GroundSurface(new Vector3(bx, by + knee, bz));
        float gy = g.Point.y;
        if (gy < f.FloorY - 0.01f) gy = FloorClamp(gy, "ground probe under the floor (a seam)"); // brief 40
        else if (gy < f.FloorY) gy = f.FloorY;
        bool standable = g.Kind == SurfaceKind.Walkable || g.Normal.y > (crawler ? RoomScene.CrawlDot : RoomScene.WalkDot);
        if (standable) ground = g.Label;
        if (gy >= by - f.StepDownM || (standable && gy >= by - f.StepDownK * h))
        {
            groundTarget = Mathf.Min(gy, by + knee);
            return false;
        }
        if (TryLeap(by - gy)) return true;
        flying = true;
        thrown = false;
        hurtOnLand = false;
        aimed = false;
        flightWhy = "walked off an edge";
        vel = new Vector3(heading.x, 0f, heading.y) * speed;
        thrownHits.Clear();
        return true;
    }

    /// <summary>
    /// Brief 25, every probeIntervalS: a raycast forward at knee height. A face this ghost cannot walk up
    /// (steeper than 45 degrees, crawlers 60), classified Climbable, with a walkable top within climbMaxM
    /// of the current ground, is climbed: the ghost's up turns to the face normal and it walks up the face,
    /// then across the top. An Obstacle face, or one with no top in reach, sends the ghost sideways around
    /// it (the other side if that way is blocked too).
    /// </summary>
    void Forward(Vector2 heading)
    {
        float h = HeightM;
        Vector3 dir = new Vector3(heading.x, 0f, heading.y);
        Vector3 origin = new Vector3(bx, by + f.KneeK * h, bz);
        float walkDot = crawler ? RoomScene.CrawlDot : RoomScene.WalkDot;
        if (!f.ForwardHit(origin, dir, f.BodyRadiusK * h + f.ProbeAheadM, walkDot, out RoomSurface face)) return;
        if (face.Kind != SurfaceKind.Obstacle && f.ClimbableTop(face.Point + dir * f.TopInsetM, by, out float top))
        {
            climbTop = top;
            Vector3 n = face.Normal;
            Vector3 up = Vector3.up - n * Vector3.Dot(Vector3.up, n); // up the face, in its plane
            if (up.sqrMagnitude < 1e-4f) up = Vector3.up;
            climbNormal = n;
            climbFwd = up.normalized;
            bx = face.Point.x + n.x * 0.01f; // feet on the face
            bz = face.Point.z + n.z * 0.01f;
            detourT = 0f;
            return;
        }
        if (detourT > 0f) detourSign = -detourSign; // that way is blocked too
        detourT = f.DetourS;
    }

    // ---------------------------------------------------------------- brief 43: the scruff hold
    // The founder: "must act like a cat being grasp at the neck, right now, it immediately flicks". A cat taken by
    // the scruff goes limp. On the grab one startle beat (StartleS), then it hangs from the pinch with weight: a
    // damped pendulum driven by the carry (SwingHz, the ease of a hung cloth), the limbs dangling soft and trailing
    // the swing, the body curled a little. At rest: a slow breath, the head lifted to the player's eyes, now and
    // then one small fidget (a hand curls, a leg re-tucks, the head tilts). Talking: the head turns, a hand lifts
    // for emphasis, a head shake at your worst points (Gesture). No per-frame noise and no scale change: only a
    // deliberate squeeze deforms (past SqueezeDeadK); only the squeeze toward the squish (PanicSqueezeK), the
    // pull-apart or a roast through its smugness (CrackSmug) brings back the pedalling panic.
    const float StartleS = 0.18f;
    const float SwingHz = 0.8f, SwingDamp = 0.24f, SwingMaxDeg = 34f;
    const float HangK = 0.62f; // the pinch sits this share of its height above the soles: the scruff
    const float ScruffDrive = 0.6f; // share of a free pendulum's lean under the carry's acceleration
    public const float SqueezeDeadK = 0.3f, PanicSqueezeK = 0.45f;

    public enum HeldGesture { HeadShake, Cower }

    float heldT, heldYaw, panicK, panicUntil = -1f, talkK, breathPh;
    Vector2 swing, swingVel, swingLag; // radians: where the soles hang off the pinch (world x/z) and their rate
    Vector3 lastPivot, pivotVel;
    bool pivotInit;
    float fidgetAt, fidgetT = -1f, gestureT = -1f;
    int fidgetKind;
    HeldGesture gesture;
    // the limbs (degrees; x negative = forward/up, knees positive = bent), eased toward this frame's targets
    float hipA, hipB, kneeA, kneeB, armA, armB, sideA, sideB, legSide, headYawAdd, headPitchAdd, headRollAdd, bodyPitch, bodyRoll;

    /// <summary>Brief 43: GhostVoices: it is speaking (its voice slot plays) until this unscaled time.</summary>
    public float TalkUntil { get; set; } = -1f;
    /// <summary>Brief 43: 0 limp .. 1 pedalling panic (earned: the squeeze, the tear, the roast).</summary>
    public float PanicK => panicK;
    // Brief 66 (the founder: a held ghost should feel like a puppy or kitten in the palm): the gentle always-on
    // pedal and the face's slow nuzzle under the covering hand. Small by design — the earned panic pedal stays louder.
    const float KittyPedalHz = 0.85f;   // stepping kicks; brief 73: one slow, legible struggle beat (1.1 read as tremor)
    const float KittySquirmHz = 0.23f;  // the face's nuzzle-wander under the palm
    // Brief 70 (the founder: "they should protest with their hand, and moving their feet, currently it just look
    // like glitching random"): the old 7/10/4-degree wiggles at five incommensurate rates read as noise. These
    // are BIG, coordinated moves on one phase family, so the protest reads at arm's length.
    // Brief 73 (the founder, 2 Dec: same complaint again): ONE dominant slow cycle — both arms shove together on
    // a single bell, the nuzzle drops to a single term (no fractional frequencies), amplitudes up further.
    const float KittyHipDeg = 30f, KittyKneeDeg = 36f, KittyArmDeg = 55f;
    const float KittyYawDeg = 7f, KittyPitchDeg = 4f;
    /// <summary>Brief 43: the pendulum's lean off the pinch, degrees.</summary>
    public float SwingDeg => swing.magnitude * Mathf.Rad2Deg;
    public float HeldFor => Held ? heldT : 0f;

    /// <summary>Brief 43, GhostArgue: a conversational gesture from the limp hold.</summary>
    public void Gesture(HeldGesture g)
    {
        if (!Held || !Alive) return;
        gesture = g;
        gestureT = 0f;
    }

    bool pinned;

    /// <summary>Brief 43, the face-reach soak: the root held still at world (its centre at eye height), facing the eye.</summary>
    public void SoakPin(Vector3 world)
    {
        if (!Alive || Held) return;
        Unhook();
        pinned = true;
        flying = false;
        transform.position = world;
        Vector3 l = transform.localPosition;
        bx = l.x;
        by = l.y;
        bz = l.z;
        FaceHead(l.x, l.z);
    }

    public void SoakUnpin() => pinned = false;

    void BeginScruff()
    {
        pinned = false;
        heldT = 0f;
        panicK = 0f;
        talkK = 0f;
        swing = swingVel = swingLag = Vector2.zero;
        pivotInit = false;
        heldYaw = transform.localEulerAngles.y;
        fidgetT = -1f;
        gestureT = -1f;
        fidgetAt = 2.5f + 3f * Frac(phase * 5.3f);
    }

    static float Bell(float u) => u <= 0f || u >= 1f ? 0f : Mathf.Sin(Mathf.PI * u) * Mathf.Sin(Mathf.PI * u);

    static float Ease(float cur, float target, float dt, float tau) => cur + (target - cur) * (1f - Mathf.Exp(-dt / tau));

    /// <summary>Held: it hangs limp from the pinch (brief 43). Brief 26: under two-hand tension it writhes, blanches and
    /// stretches along the hands' axis; brief 29: a deliberate squeeze flattens it.</summary>
    void Struggle()
    {
        float now = Time.unscaledTime;
        float dt = Mathf.Clamp(Time.unscaledDeltaTime, 1e-4f, 0.05f);
        heldT += dt;
        // panic is earned, never the default: a calm hold never escalates on its own
        float squeezeP = Mathf.SmoothStep(0f, 1f, (squeeze - PanicSqueezeK) / 0.3f); // full pedalling by 0.75: near the squish
        float wantPanic = Mathf.Max(squeezeP, Mathf.Clamp01(tension * 2.5f), now < panicUntil ? 1f : 0f);
        panicK = Mathf.MoveTowards(panicK, wantPanic, dt * (wantPanic > panicK ? 5f : 1.2f));

        // the pendulum, driven by the pinch's smoothed acceleration (hand-tracking noise never reaches the body)
        Vector3 pivot = holdPoint;
        if (!pivotInit)
        {
            pivotInit = true;
            lastPivot = pivot;
            pivotVel = Vector3.zero;
        }
        Vector3 vNow = (pivot - lastPivot) / dt;
        lastPivot = pivot;
        Vector3 vWas = pivotVel;
        pivotVel = Vector3.Lerp(pivotVel, vNow, 1f - Mathf.Exp(-dt / 0.06f));
        Vector3 acc = snapT >= 0f ? Vector3.zero : (pivotVel - vWas) / dt; // the snap's flight is not a carry
        float w0 = 2f * Mathf.PI * SwingHz;
        float len = 9.81f / (w0 * w0);
        var a2 = new Vector2(acc.x, acc.z);
        float hs = dt * 0.5f;
        for (int i = 0; i < 2; i++)
        {
            Vector2 sa = -w0 * w0 * swing - 2f * SwingDamp * w0 * swingVel - ScruffDrive * a2 / len; // the scruff is a little stiff
            swingVel += sa * hs;
            swing += swingVel * hs;
        }
        float maxR = SwingMaxDeg * Mathf.Deg2Rad;
        if (swing.magnitude > maxR)
        {
            swing = swing.normalized * maxR;
            swingVel *= 0.5f;
        }
        swingLag = Vector2.Lerp(swingLag, swing, 1f - Mathf.Exp(-dt / 0.18f)); // the limbs trail the body
        float ang = swing.magnitude;
        Quaternion tilt = ang > 1e-5f
            ? Quaternion.AngleAxis(ang * Mathf.Rad2Deg, Vector3.Cross(Vector3.down, new Vector3(swing.x / ang, 0f, swing.y / ang)))
            : Quaternion.identity;

        // Brief 48: no turn-to-face: the body turns with the hand's twist (FollowK of it), from the limp hang it took
        // off the seized part, and its weight sags it back toward hanging from that point (cat-by-the-scruff, from
        // wherever you took it). It eases over ~0.15 s, so a leg grab visibly swings it over head-down.
        Quaternion handDelta = hasHandRot ? handRot * Quaternion.Inverse(handRot0) : Quaternion.identity;
        Quaternion follow = Quaternion.Slerp(Quaternion.identity, handDelta, FollowK) * hangRot0;
        Vector3 hv = follow * (Vector3.up * CentreOffset - grabLocal);
        Quaternion want = follow;
        if (hv.sqrMagnitude > 1e-8f)
        {
            Vector3 hn = hv.normalized;
            Vector3 sagTo = Vector3.Slerp(hn, Vector3.down, SagK).normalized;
            want = Quaternion.FromToRotation(hn, sagTo) * follow;
        }
        holdRot = Quaternion.Slerp(holdRot, want, 1f - Mathf.Exp(-dt / 0.15f));

        // the panic only: the old thrash (wiggle and rotation jitter), scaled by how earned it is
        float w = 2f * Mathf.PI * f.StruggleHz * (1f + tension + 0.8f * squeeze) * now;
        float amp = f.StruggleAmpM * (1f + 2f * tension + 1.2f * squeeze) * panicK;
        Vector3 wiggle = new Vector3(Mathf.Sin(w) * amp, Mathf.Sin(w + 2.1f) * amp, Mathf.Sin(w + 4.2f) * amp);
        float j = f.StruggleDeg * panicK;
        Quaternion thrash = Quaternion.Euler(Mathf.Sin(w * 1.3f) * j, Mathf.Sin(w + 1f) * j, Mathf.Sin(w * 0.7f + 2f) * j);
        Quaternion rootRot = tilt * holdRot * thrash;

        Vector3 at = pivot - (tilt * holdRot) * grabLocal + wiggle; // brief 48: it hangs from the seized point
        float inv = -(rootRot * Vector3.up).y;
        if (inv > 0.5f && !invertedLogged)
        {
            invertedLogged = true;
            Debug.Log($"[GOLIATH hold] t={now:F2}: {name} is UPSIDE DOWN in the hand ({inv:F2}; seized at {grabShare * 100f:F0}% of its height)");
        }
        else if (inv < 0.1f) invertedLogged = false;
        if (snapT >= 0f)
        {
            snapT += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(snapT / Mathf.Max(snapS, 1e-3f));
            float e = 1f - (1f - k) * (1f - k) * (1f - k); // ease out: it leaps, then settles into the fingers
            at = Vector3.LerpUnclamped(snapFrom, at, e);
            if (k >= 1f)
            {
                Debug.Log($"[GOLIATH grab] t={Time.unscaledTime:F2}: {name} SNAP lands: flew {snapDist * 100f:F1} cm into the grip in {snapT * 1000f:F0} ms");
                snapT = -1f;
            }
        }
        transform.SetPositionAndRotation(at, rootRot);
        Vector3 local = transform.localPosition;
        bx = local.x;
        by = local.y;
        bz = local.z;
        Scruff(now, dt);
        bobT += tempo * Time.unscaledDeltaTime * (2f + 2f * tension); // the panic's pedalling clock
        if (hitMs < 0f) flashK = 0f; // the tension blanch below is per frame
        Vector3 pulse = HitPulse(Mathf.Min(Time.deltaTime, 0.05f));
        if (tension > 0f)
        {
            // Stretch along the hands' axis in body space, thin across it (about volume-preserving).
            Vector3 l = Quaternion.Inverse(transform.rotation) * stretchAxis;
            float sk = 1f + f.StretchMax * tension;
            float thin = 1f / Mathf.Sqrt(sk);
            pulse = Vector3.Scale(pulse, new Vector3(Mathf.Lerp(thin, sk, l.x * l.x), Mathf.Lerp(thin, sk, l.y * l.y),
                                                     Mathf.Lerp(thin, sk, l.z * l.z)));
            flashK = Mathf.Max(flashK, 0.45f * tension);
        }
        // Brief 43: the size stays true in the hand. A relaxed pinch drifts and jitters by millimetres (pressure up to
        // ~0.25); only a deliberate squeeze past SqueezeDeadK flattens it and lights the panicked glow.
        float sq = Mathf.Clamp01((squeeze - SqueezeDeadK) / (1f - SqueezeDeadK));
        if (sq > 0.001f)
        {
            // Brief 29, the tactile squash: volume-preserving, flattened along the pinch axis and bulging out the
            // sides (1/sqrt of the compression), a panicked glow rising with the pressure.
            Vector3 l = Quaternion.Inverse(transform.rotation) * squeezeAxis;
            float c = 1f - 0.55f * sq;
            float bulge = 1f / Mathf.Sqrt(c);
            pulse = Vector3.Scale(pulse, new Vector3(Mathf.Lerp(bulge, c, l.x * l.x), Mathf.Lerp(bulge, c, l.y * l.y),
                                                     Mathf.Lerp(bulge, c, l.z * l.z)));
            flashK = Mathf.Max(flashK, 0.32f * sq * sq);
        }
        Pose(pulse);
    }

    /// <summary>Brief 43: this frame's limb, head and body targets for the scruff hold, eased (never set) so every
    /// change is soft: the startle, the limp dangle trailing the swing, the breath, a fidget, talking, a gesture.
    /// The panic's pedalling is mixed in on top in HeldShape.</summary>
    void Scruff(float now, float dt)
    {
        float startle = heldT < StartleS ? Mathf.Sin(Mathf.PI * heldT / StartleS) : 0f;
        breathPh += dt * 2f * Mathf.PI * 0.24f;
        float breath = Mathf.Sin(breathPh + phase);
        talkK = Mathf.MoveTowards(talkK, now < TalkUntil ? 1f : 0f, dt * 3f);
        // the limbs trail the swing, in the body's frame (x sideways, z forward)
        Vector3 lagW = new Vector3(swing.x - swingLag.x, 0f, swing.y - swingLag.y) * Mathf.Rad2Deg;
        Vector3 lag = Quaternion.Inverse(transform.rotation) * lagW;
        float trailX = Mathf.Clamp(1.6f * lag.z, -30f, 30f), trailZ = Mathf.Clamp(-1.6f * lag.x, -25f, 25f);

        // limp: legs hang a little forward (curled), knees soft, arms forward and loose
        float tHipA = -14f, tHipB = -10f, tKneeA = 24f, tKneeB = 18f, tArmA = -12f, tArmB = -9f, tSideA = 0f, tSideB = 0f;
        float tYaw = 0f, tPitch = 0f, tRoll = 0f, tBodyPitch = 7f + 1.2f * breath, tBodyRoll = 0f;
        // the startle: one flinch, limbs drawn in
        tHipA -= 30f * startle; tHipB -= 30f * startle; tKneeA += 40f * startle; tKneeB += 40f * startle;
        tArmA -= 45f * startle; tArmB -= 45f * startle; tBodyPitch -= 9f * startle;

        // a fidget now and then (never while talking or panicking): one small, slow move
        if (fidgetT < 0f && heldT >= fidgetAt && talkK < 0.05f && panicK < 0.05f)
        {
            fidgetT = 0f;
            fidgetKind = Mathf.FloorToInt(Frac(phase * 3.7f + heldT * 0.61f) * 5f);
        }
        if (fidgetT >= 0f)
        {
            fidgetT += dt;
            float u = fidgetT / 1.1f, b = Bell(u);
            switch (fidgetKind)
            {
                case 0: tArmA -= 30f * b; break;                 // a hand curls up
                case 1: tArmB -= 30f * b; break;
                case 2: tHipA -= 26f * b; tKneeA += 38f * b; break; // a leg re-tucks
                case 3: tHipB -= 26f * b; tKneeB += 38f * b; break;
                default: tRoll += 11f * b; break;                // the head tilts
            }
            if (u >= 1f)
            {
                fidgetT = -1f;
                fidgetAt = heldT + 3f + 3.5f * Frac(phase * 2.9f + heldT * 0.37f);
            }
        }
        // talking from the limp hold: the head turns, a hand lifts on the beats, a small nod
        if (talkK > 0.001f)
        {
            float tt = now + phase;
            float beat = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 0.7f * tt));
            beat = beat * beat * beat;
            tYaw += talkK * 13f * Mathf.Sin(2f * Mathf.PI * 0.42f * tt);
            tArmB -= talkK * 48f * beat;
            tPitch += talkK * 4f * beat;
            tBodyPitch -= talkK * 3f * beat;
        }
        // brief 66 (the founder, 2 Dec: "when the ghost is picked up it should act more like a puppy or cat still
        // with gentle hand covering their face movement. the feet if any should do small step walk kicking"):
        // a held ghost is a kitten in your palm — it ALWAYS pedals a small counter-phase stepping kick and nuzzles
        // its face under the covering hand, gently, so the hold reads alive even when it isn't scared.
        // The earned panic pedal (panicK) is bigger and takes the stage; these shrink politely as it rises.
        // Brief 70 (the founder: "protest with their hand, and moving their feet... it just look like glitching
        // random"): ONE phase family now — the kick, the arm protest and the nuzzle all share the pedal's phase,
        // so the motion is a coordinated struggle (a visible beat), never five wiggles at five rates.
        float kittenW = 1f - 0.6f * panicK;
        float pedal = 2f * Mathf.PI * KittyPedalHz * (heldT + phase);
        float pedalL = Mathf.Sin(pedal), pedalR = -pedalL;
        // the stepping kick: hips counter-phase at full stride, the knee pumps on each step
        tHipA += KittyHipDeg * pedalL * kittenW; tHipB += KittyHipDeg * pedalR * kittenW;
        tKneeA += KittyKneeDeg * Mathf.Max(0f, pedalL) * kittenW; tKneeB += KittyKneeDeg * Mathf.Max(0f, pedalR) * kittenW;
        // the protest: the hands SHOVE at your covering fingers. Brief 73 made them one slow bell (the old
        // half-rate bells read as glitch); brief 80 (the founder: "they are not struggling by moving individual
        // leg or hand") gives each hand its own beat — left shoves, then right — inside the same rate family,
        // so every limb reads as an individual struggling, never a synced twitch.
        float pushA = Mathf.Max(0f, Mathf.Sin(pedal * 0.5f));
        float pushB = Mathf.Max(0f, Mathf.Sin(pedal * 0.5f + Mathf.PI * 0.9f));
        tArmA -= KittyArmDeg * pushA * kittenW;
        tArmB -= KittyArmDeg * pushB * kittenW;
        tSideA += 10f * pushA * kittenW; tSideB += 10f * pushB * kittenW;    // a little outward shove with each push
        if (talkK < 0.05f) // the face under your palm: a slow nuzzle-wander (quiet only; talking already conducts the head)
        {
            float squirm = pedal * KittySquirmHz / KittyPedalHz; // one family, one term (brief 73: no fractional frequencies)
            tYaw += KittyYawDeg * Mathf.Sin(squirm) * kittenW;
            tPitch += KittyPitchDeg * Mathf.Sin(squirm + 1.2f) * kittenW; // the nod rides the SAME wave, phase-shifted
        }
        if (gestureT >= 0f)
        {
            gestureT += dt;
            if (gesture == HeldGesture.HeadShake)
            {
                float u = gestureT / 0.9f;
                tYaw += 20f * Mathf.Sin(2f * Mathf.PI * 2.4f * gestureT) * Mathf.Clamp01(1f - u) * Mathf.Clamp01(gestureT / 0.12f);
                if (u >= 1f) gestureT = -1f;
            }
            else
            {
                float u = gestureT / 0.6f, b = Bell(u);
                tArmA -= 60f * b; tArmB -= 60f * b; tHipA -= 30f * b; tHipB -= 30f * b; tPitch -= 14f * b;
                if (u >= 1f) gestureT = -1f;
            }
        }
        // A seized limb stays restrained while its opposite fights the hold.
        float gripHeight = grabLocal.y / Mathf.Max(HeightM, 0.01f);
        bool leftHeld = grabLocal.x < 0f;
        if (gripHeight < 0.4f) {
            if (leftHeld) { tHipA *= 0.15f; tKneeA *= 0.15f; tHipB *= 1.25f; }
            else { tHipB *= 0.15f; tKneeB *= 0.15f; tHipA *= 1.25f; }
        } else if (gripHeight < 0.8f && Mathf.Abs(grabLocal.x) > VisualHalfWidth * 0.45f) {
            if (leftHeld) { tArmA *= 0.15f; tSideA *= 0.15f; tArmB *= 1.25f; }
            else { tArmB *= 0.15f; tSideB *= 0.15f; tArmA *= 1.25f; }
        }
        // the swing: limbs trail, the body follows a little
        tHipA += trailX; tHipB += trailX; tArmA += trailX * 0.8f; tArmB += trailX * 0.8f;
        tSideA += trailZ; tSideB += trailZ;
        tBodyPitch += 0.25f * trailX;
        tBodyRoll += 0.25f * trailZ;

        float tau = heldT < StartleS ? 0.03f : 0.08f; // the flinch is quick; brief 73: looser smoothing (0.12 muffled the struggle beat into mush)
        hipA = Ease(hipA, tHipA, dt, tau); hipB = Ease(hipB, tHipB, dt, tau);
        kneeA = Ease(kneeA, tKneeA, dt, tau); kneeB = Ease(kneeB, tKneeB, dt, tau);
        armA = Ease(armA, tArmA, dt, tau); armB = Ease(armB, tArmB, dt, tau);
        sideA = Ease(sideA, tSideA, dt, tau); sideB = Ease(sideB, tSideB, dt, tau);
        legSide = Ease(legSide, trailZ * 0.5f, dt, tau);
        headYawAdd = Ease(headYawAdd, tYaw, dt, 0.08f);
        headPitchAdd = Ease(headPitchAdd, tPitch, dt, 0.1f);
        headRollAdd = Ease(headRollAdd, tRoll, dt, 0.15f);
        bodyPitch = Ease(bodyPitch, tBodyPitch, dt, tau);
        bodyRoll = Ease(bodyRoll, tBodyRoll, dt, tau);
    }

    /// <summary>Brief 43: the held body pose (every body type): curled, breathing, its limbs from Scruff; the panic's
    /// pedalling mixed in by PanicK. The scale is the pose's squash only (the deliberate squeeze, the tear).</summary>
    void HeldShape(Vector3 squash)
    {
        float k = f.WorldScale * meshK;
        float breathUp = 0.006f * HeightM * Mathf.Sin(breathPh + phase);
        float pw = 2f * Mathf.PI * f.FlailHz * 1.6f * bobT;
        if (legs != null)
        {
            body.localPosition = new Vector3(0f, breathUp, 0f);
            body.localRotation = Quaternion.Euler(bodyPitch, 0f, bodyRoll);
            body.localScale = squash * k;
            float p = panicK, s = Mathf.Sin(pw), c = Mathf.Cos(pw), a = Mathf.Sin(pw * 1.3f + 1f);
            float hd = f.FlailHipDeg * 1.2f, kd = f.FlailKneeDeg, ad = f.FlailArmDeg;
            legs.Dangle(Mathf.Lerp(hipA, -hd * s, p), Mathf.Lerp(kneeA, kd * (0.5f + 0.5f * c), p),
                        Mathf.Lerp(hipB, hd * s, p), Mathf.Lerp(kneeB, kd * (0.5f - 0.5f * c), p),
                        Mathf.Lerp(armA, -ad * (0.6f + 0.4f * a), p), Mathf.Lerp(armB, -ad * (0.6f - 0.4f * a), p),
                        Mathf.Lerp(sideA, -ad * 0.3f * a, p), Mathf.Lerp(sideB, ad * 0.3f * a, p), legSide * (1f - p));
            return;
        }
        // rig-less (and the crawler): the whole body is the gesture, the head's turn carried by the body.
        // Brief 80 (the founder: the held ones do not struggle limb by limb): even without a rig it still
        // struggles limb-wise — the legs' alternating stepping kick reads as a roll beat, the arms' shove as a
        // pitch beat, in the same rate family as the rigged bodies, scaled by the same kitten calm.
        float pk = panicK * 8f;
        float pedalW = 1f - 0.6f * panicK;
        float stepBeat = Mathf.Sin(2f * Mathf.PI * KittyPedalHz * (heldT + phase)) * 10f * pedalW; // alternating, leg-like
        float shoveBeat = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 0.5f * KittyPedalHz * (heldT + phase))) * -8f * pedalW; // the arm protest
        body.localPosition = new Vector3(0f, breathUp, 0f);
        body.localRotation = Quaternion.Euler(bodyPitch * 0.6f + headPitchAdd * 0.5f - BodyGazePitch + shoveBeat + pk * Mathf.Sin(pw),
                                              headYawAdd * 0.6f, bodyRoll + headRollAdd * 0.6f + stepBeat + pk * Mathf.Sin(pw * 1.3f));
        body.localScale = squash * k;
    }

    /// <summary>Dropped or thrown: gravity, a tumble when thrown, 1 damage on landing.</summary>
    void Fly(float dt)
    {
        vel.y -= f.Gravity * dt;
        Vector3 p = transform.localPosition + vel * dt;
        RoomSurface below = f.GroundSurface(transform.localPosition + Vector3.up * 0.02f);
        float groundY = below.Point.y;
        bool shortProbe = groundY < f.FloorY; // brief 40: a seam or a mesh hole: it lands on the floor plane, never sinks
        if (shortProbe) groundY = f.FloorY;
        if (thrown)
        {
            transform.localRotation *= Quaternion.Euler(f.ThrowTumbleDegPerS * dt, 0f, 0f);
            f.ThrowSweep(this, thrownHits);
        }
        else
        {
            // Brief 31: off a wall, the ceiling or a rope it turns feet-down as it falls.
            Vector3 hd = f.HeadLocal - transform.localPosition;
            float yaw = Mathf.Atan2(hd.x, hd.z) * Mathf.Rad2Deg;
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation, Quaternion.Euler(0f, yaw, 0f), f.FlipDegPerS * dt);
        }
        if (aimed)
        {
            Contact();
            if (!flying) return; // latched on
        }
        // brief 44: the black hole takes what visibly touches its disc, mid-fall (its capture volume IS the rendered disc)
        if (vel.y < 0f && f.Grave != null && f.Grave.TryTake(this, p)) return;
        if (p.y <= groundY)
        {
            // brief 27: dropped INTO the grave's pit, it falls on in; beside it, it just lands
            if (f.Grave != null && f.Grave.TryTake(this, p)) return;
            if (shortProbe) FloorClamp(below.Point.y, "landing (the probe fell through)");
            p.y = groundY;
            flying = false;
            if (D != null && D.Holds(this)) D.Return(this, "landed: " + (flightWhy.Length > 0 ? flightWhy : "the attack missed")); // brief 44
            thrown = false;
            aimed = false;
            floorWhy = flightWhy.Length > 0 ? flightWhy : "fell"; // brief 42: why it is on the floor, for the transit log
            flightWhy = "";
            landedAt = age;
            dashing = false;
            bx = p.x;
            by = groundY;
            bz = p.z;
            groundTarget = groundY;
            ground = below.Label; // brief 25: landed on a couch, a table, a bed, the floor
            probeT = 0f;
            groundT = f.GroundProbeS;
            mountLeft = 0f;
            climbTop = float.NegativeInfinity;
            transform.localPosition = p;
            FaceHead(p.x, p.z);
            if (hurtOnLand) f.Landed(this); // a fall off an edge, or a grab let straight go, is unhurt
            hurtOnLand = false;
            return;
        }
        transform.localPosition = p;
        Pose(HitPulse(dt));
    }

    void FaceHead(float x, float z)
    {
        Vector3 head = f.HeadLocal;
        float yaw = Mathf.Atan2(head.x - x, head.z - z) * Mathf.Rad2Deg;
        transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>Face the walking direction (the player, or along an obstacle on a detour).</summary>
    void FaceAlong(Vector2 heading)
    {
        float yaw = Mathf.Atan2(heading.x, heading.y) * Mathf.Rad2Deg;
        transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    /// <summary>web horde.ts ghostMatrix: bob on y (scaled by squash y), lean on x, roll on z, then scale.
    /// Climbing: upright, no bob, a fast scramble roll. Brief 30: a waving lure on top.</summary>
    void Pose(Vector3 squash)
    {
        squash *= SizeMul();
        // brief 39: pressed by a finger or the palm. Brief 43: never in the hand (the fingers round a held body
        // dented it every frame: "its size can't be deform")
        if (Alive && !Held) squash = Vector3.Scale(squash, DentScale());
        PoseBody(squash);
        if (waving && Alive && !Held) WavePose();
        if (!Alive || Held) return;
        if (drawT >= 0f)
        {
            // brief 34: the drawn bow telegraphs the shot: it leans back, the bow arm out, the string arm pulled
            float k = Mathf.Clamp01(drawT / DrawS);
            body.localRotation *= Quaternion.Euler(-16f * k, 0f, 0f);
            if (legs != null) legs.Aim(k);
        }
        if (peekK > 0.001f)
        {
            // brief 29: the peek: the head leans out past the wall's edge, the body tilting after it
            Vector3 eye = f.HeadWorld;
            Vector3 right = Vector3.Cross(Vector3.up, transform.position - eye).normalized * peekSide;
            Vector3 lr = transform.InverseTransformDirection(right);
            body.localPosition += lr * (HeightM * 0.55f * peekK);
            body.localRotation = Quaternion.AngleAxis(-28f * peekK, Vector3.Cross(Vector3.up, lr).normalized) * body.localRotation;
        }
    }

    /// <summary>Brief 29: the crack's deflation, the split's puff, the rebuff's wobble, the smug swell and flinch.</summary>
    float SizeMul()
    {
        float k = scaleK * (vortex ? vortexK : 1f); // brief 44: shrinking down the black hole
        if (puffT >= 0f) k *= 1f + 0.2f * Mathf.Clamp01(puffT / 0.2f) + 0.04f * Mathf.Sin(puffT * 60f);
        if (rebuffT >= 0f) k *= 1f + 0.14f * Mathf.Sin(rebuffT * 40f) * (1f - rebuffT / 0.5f);
        if (Held) return k; // brief 43: the size stays true in the hand (the crack's own deflation is scaleK)
        if (Flickering) k *= 1f + 0.05f * Mathf.Sin(Time.unscaledTime * 55f);
        else if (Smug) k *= 1.06f;
        return k;
    }

    bool LookedAt(float deg)
    {
        Vector3 to = Centre - f.HeadWorld;
        return to.sqrMagnitude > 1e-6f && Vector3.Angle(f.HeadForwardWorld, to) < deg;
    }

    /// <summary>Brief 30: the lure's wave. Legged: the right arm up, swept side to side, a hop on each
    /// sweep. Rig-less: the whole body rocks side to side and hops.</summary>
    void WavePose()
    {
        float w = 2f * Mathf.PI * f.WaveHz * waveClock;
        float hop = f.WaveHopK * HeightM * Mathf.Abs(Mathf.Sin(w));
        body.localPosition += Vector3.up * hop;
        if (legs != null) legs.Wave(Mathf.Sin(w), f.WaveLiftDeg, f.WaveSwingDeg);
        else body.localRotation *= Quaternion.Euler(0f, 0f, f.WaveRockDeg * Mathf.Sin(w));
    }

    void PoseBody(Vector3 squash)
    {
        PoseShape(squash);
        if (legs == null || Alive && (Held || flying || Burrowing || habitat == Habitat.Hanging || trapped || entombed))
            body.localPosition += Lift(squash); // the legged walk adds it itself, before the IK plants the feet; a dying one keeps its last pose
    }

    /// <summary>Brief 36 (33's anchor audit): the soles onto the root, scaled with the body.</summary>
    Vector3 Lift(Vector3 squash) => new Vector3(0f, FeetLift * f.WorldScale * meshK * squash.y, 0f);

    void PoseShape(Vector3 squash)
    {
        if (Alive && Held)
        {
            HeldShape(squash); // brief 43: the scruff hold, every body type
            return;
        }
        if (Locomotion != Loco.Walk && !crawler && Alive && !Held && !flying && !trapped && !entombed && !Burrowing && !latched)
        {
            AirPose(squash);
            return;
        }
        if (crawler)
        {
            CrawlPose(squash); // brief 25: crawlers crawl up a face too (the root is turned onto it)
            return;
        }
        if (legs != null)
        {
            LegPose(squash);
            return;
        }
        float s = f.WorldScale;
        float step = bobT * f.StepRate;
        if (climbing)
        {
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(step * 2f) * f.RollSwingRad * 3f * Mathf.Rad2Deg);
            body.localScale = squash * s * meshK;
            return;
        }
        body.localPosition = new Vector3(0f, Mathf.Abs(Mathf.Sin(step)) * f.BobHeight * s * size * squash.y, 0f);
        float lean = (f.LeanRad + Mathf.Sin(step) * f.LeanSwingRad) * Mathf.Rad2Deg - BodyGazePitch;
        float roll = Mathf.Sin(step * 0.5f) * f.RollSwingRad * Mathf.Rad2Deg;
        body.localRotation = Quaternion.Euler(lean, 0f, roll);
        body.localScale = squash * s * meshK;
    }

    /// <summary>
    /// Brief 23, the legged walk. The hips drop by bobLegs at each double support (u 0.05 and 0.55, both
    /// feet down) and rise over the planted leg at mid-stance; the lean nods twice per cycle; the roll
    /// shifts the weight over the planted foot. Held, flying, climbing: upright and kicking.
    /// </summary>
    void LegPose(Vector3 squash)
    {
        float k = f.WorldScale * meshK;
        if (!Alive)
        {
            body.localScale = squash * k; // the death squash; the legs keep their last pose
            return;
        }
        if (Held || flying || Burrowing || habitat == Habitat.Hanging || trapped || entombed)
        {
            body.localPosition = Vector3.zero;
            body.localRotation = Quaternion.identity;
            body.localScale = squash * k;
            legs.Flail(bobT, f.FlailHz, f.FlailHipDeg, f.FlailKneeDeg, f.FlailArmDeg); // Struggle runs bobT at 3x; the rope 0.3x
            return;
        }
        // Walking, or (brief 25) climbing: the root is turned onto the face, so the same stride walks up it.
        float u = Mathf.Repeat(gaitU, 1f);
        float leg = legs.Rig.LegLength * k;
        float drop = leg * (f.CrouchLegs + f.BobLegs * 0.5f * (1f + Mathf.Cos(4f * Mathf.PI * (u - 0.05f))));
        body.localPosition = new Vector3(0f, -drop * squash.y, 0f) + Lift(squash);
        float lean = (f.LeanRad + Mathf.Sin(4f * Mathf.PI * u) * f.LeanSwingRad) * Mathf.Rad2Deg + (climbing ? 0f : HunchDeg);
        float roll = Mathf.Sin(2f * Mathf.PI * u) * f.RollSwingRad * Mathf.Rad2Deg;
        body.localRotation = Quaternion.Euler(lean, 0f, roll);
        body.localScale = squash * k;
        if (squash.y > 1e-3f) legs.Stride(u, f.Gait, Lift(squash).y); // not while materialising from zero
        climbReachK = 0f;
        if (climbing && squash.y > 1e-3f)
        {
            // Brief 34, the climb study (design/creature-craft-study.md part 3): hand over hand. The leading arm
            // reaches up the face while the body creeps, grips (a held beat), then hauls: the torso pitches in
            // toward the face and the weight swings under the hanging arm; the lead alternates every haul.
            float hu = HaulU;
            float rk = hu < 0.38f ? Mathf.SmoothStep(0f, 1f, hu / 0.38f) : hu < 0.5f ? 1f
                     : hu < 0.78f ? 1f - Mathf.SmoothStep(0f, 1f, (hu - 0.5f) / 0.28f) : 0f;
            int lead = Mathf.FloorToInt(haulT / HaulCycleS) & 1;
            climbReachK = rk;
            legs.Haul(lead, rk);
            body.localRotation *= Quaternion.Euler(18f + 14f * (1f - rk), 0f, (lead == 0 ? -1f : 1f) * 6f * rk);
        }
        if (Repelled) legs.ArmsUp(bobT, cowering ? 160f : 125f); // brief 27: fleeing the ward, arms thrown up
    }

    /// <summary>Brief 44: the crawl's heave on the pitch, and the spine's snake (degrees of yaw at the peak of a beat).</summary>
    const float CrawlHeaveK = 2.4f, CrawlSnakeDeg = 11f;
    /// <summary>Brief 44: a crawly gait on an upright body (drag, scuttle, claw, lurch, belly, knuckle): it walks hunched over.</summary>
    float hunchDeg = -1f;
    float HunchDeg
    {
        get
        {
            if (hunchDeg >= 0f) return hunchDeg;
            string gait = Record != null && Record.movement != null ? Record.movement.gait : null;
            hunchDeg = gait != null && (gait.Contains("crawl") || gait.Contains("drag") || gait.Contains("scuttl") || gait.Contains("claw") ||
                                        gait.Contains("lurch") || gait.Contains("belly") || gait.Contains("knuckle")) ? 16f : 0f;
            if (hunchDeg > 0f) Debug.Log($"[GOLIATH crawl] {name}: gait \"{gait}\" on an upright body: it walks hunched {hunchDeg:F0} deg");
            return hunchDeg;
        }
    }

    /// <summary>Cycle position 0..1: the first half is the reach, the second the pull.</summary>
    float CrawlU => Mathf.Repeat(crawlT / f.CrawlCycleS, 1f);

    /// <summary>March speed multiplier; averages 1 over a cycle (creep on the reach, sin^2 surge on the pull).</summary>
    float CrawlSurge()
    {
        float u = CrawlU;
        float c = f.CrawlCreep;
        if (u < 0.5f) return c;
        float p = Mathf.Sin(Mathf.PI * (u - 0.5f) * 2f);
        return c + 4f * (1f - c) * p * p;
    }

    /// <summary>Reach: rear up about the waist. Pull: pitch about the planted hands. Rolls toward the
    /// reaching hand, alternating left and right each cycle.</summary>
    void CrawlPose(Vector3 squash)
    {
        float k = f.WorldScale * meshK;
        float u = CrawlU;
        bool reach = u < 0.5f;
        float beat = Mathf.Sin(Mathf.PI * (reach ? u : u - 0.5f) * 2f);
        float side = Mathf.Repeat(crawlT / f.CrawlCycleS, 2f) < 1f ? 1f : -1f;
        Vector3 pivot = reach ? new Vector3(0f, 0f, -f.CrawlRearBack * k) : new Vector3(0f, 0f, f.CrawlHandForward * k);
        // Brief 44, "there is no crawling at all, all walking ugly": the old 7-9 deg rock of a rigid body read as a slide.
        // The crawl is now heaved: the front rears well up on the reach, the body slams down and drags itself forward
        // on the pull (a lunge along its length), the spine snakes side to side (yaw) toward the reaching arm, and it
        // rolls into each reach. Same two-beat cycle, same surge, the hands still planted at the pivot.
        float pitch = (reach ? -f.CrawlReachPitchDeg * beat : f.CrawlPullPitchDeg * beat) * CrawlHeaveK;
        float roll = (reach ? beat : 1f - beat) * 0.5f * f.CrawlRollDeg * side * 2f;
        float snake = CrawlSnakeDeg * side * (reach ? beat : 1f - beat);
        Quaternion q = Quaternion.Euler(pitch - BodyGazePitch, snake, roll);
        body.localRotation = q;
        float lunge = (reach ? -0.05f : 0.09f) * beat * HeightM; // metres along its length
        body.localPosition = (pivot - q * pivot) * squash.y + Vector3.forward * lunge;
        body.localScale = squash * k;
    }

    // --- brief 34: the climb haul (the craft study's rhythm) ----------------------------------------

    /// <summary>One reach-grip-pull-settle cycle: about a body length a haul at 11 cm, never under 0.6 s.</summary>
    float HaulCycleS => Mathf.Max(0.6f, 7f * HeightM);
    float HaulU => Mathf.Repeat(haulT / HaulCycleS, 1f);

    /// <summary>Climb speed multiplier, 1 on average over a cycle: a creep on the reach (0.3), nothing on the
    /// grip, an eased surge on the pull (peak 4.6x), a creep on the settle.</summary>
    float Haul()
    {
        float u = HaulU;
        if (u < 0.38f) return 0.3f;
        if (u < 0.5f) return 0f;
        if (u < 0.78f) return 4.6f * Mathf.Sin(Mathf.PI * (u - 0.5f) / 0.28f);
        return 0.3f;
    }

    // --- brief 34: Casper flight -----------------------------------------------------------------------

    /// <summary>Hover and drift: no walk, no legs on the ground. It comes by air, over the furniture, at its
    /// own height, and rises (or sinks) to the player's face as it closes; at the face it bites and backs off.</summary>
    void Hover(float dt)
    {
        age += dt;
        if (Lure && f.Playing) Lure = false;
        Vector3 head = f.HeadLocal;
        Vector3 p = transform.localPosition;
        float h = HeightM;
        Vector3 flat = new Vector3(head.x - p.x, 0f, head.z - p.z);
        float d = flat.magnitude;
        Vector3 dir = d > 1e-4f ? flat / d : Vector3.forward;
        if (hoverAlt <= 0f) hoverAlt = Mathf.Clamp(p.y - f.FloorY, 1.05f, 1.6f); // brief 80: never at the floor's level
        bool wantsBite = !Lure && f.Playing && !f.Frozen && age >= attackReadyAt && HasToken && !Repelled; // brief 44
        // Brief 51, threat legibility: the attack telegraphs with sound first (a hiss and the in-breath), then it comes
        if (!wantsBite) tellUntil = -1f;
        else if (tellUntil < 0f) Telegraph("the flying bite");
        bool canBite = wantsBite && age >= tellUntil;
        bool telling = wantsBite && !canBite;
        // brief 44, nothing blocks the view: only an attack comes up to the face; the lure waits under the eye line
        float face = canBite ? head.y - 0.1f : head.y - 0.32f;
        bool stalk = Stalks && !Repelled;
        float alt = f.FloorY + hoverAlt;
        // Brief 80 (the founder: "the user is attacked but could not see the ghosts"): an attacker rises to the face
        // well before it is in reach (2.2 m out, not 1.1), so the bite is seen coming; anyone else stays above the waist.
        float riseFrom = wantsBite ? 2.2f : 1.1f;
        if (d < riseFrom) alt = Mathf.Lerp(face, alt, Mathf.Clamp01((d - 0.3f) / (riseFrom - 0.3f)));
        probeT -= dt;
        if (probeT <= 0f)
        {
            probeT = 0.25f;
            RoomSurface g = f.GroundSurface(new Vector3(p.x + dir.x * 0.15f, p.y + 0.2f, p.z + dir.z * 0.15f));
            groundTarget = g.Point.y + h * 1.4f; // over the furniture, never through it
        }
        alt = Mathf.Max(alt, groundTarget);
        float stopAt = Lure ? Mathf.Max(f.LureReachM(alt), 0.55f) : canBite ? 0f : f.WaitReachM;
        Vector3 want = dir;
        float spd = speed * f.MarchK * 1.1f;
        if (Repelled)
        {
            Vector3 away = new Vector3(p.x - repelFrom.x, 0f, p.z - repelFrom.z);
            want = away.sqrMagnitude > 1e-6f ? away.normalized : -dir;
            spd *= 1.9f;
        }
        else if (hoverBack > 0f)
        {
            hoverBack -= dt;
            want = -dir;
            spd *= 0.8f;
        }
        else if (stalk)
        {
            // brief 51: it comes to the player: in to the ring inside arm's reach (fast from afar), then a slow sidle there
            float ring = StalkRadius();
            Vector2 sh = StalkHeading(new Vector2(dir.x, dir.z), d);
            want = new Vector3(sh.x, 0f, sh.y);
            spd *= d < ring - 0.25f ? 1.2f : d > 2f ? 1.6f : d > ring + 0.3f ? 1f : 0.25f;
        }
        else if (telling) spd = 0f; // brief 51: it rears back, hissing, before it comes
        else if (d <= stopAt) spd = 0f;
        standingNow = spd == 0f;
        // the Casper drift: a slow sideways sway on the approach
        Vector3 side = new Vector3(-dir.z, 0f, dir.x) * (0.35f * Mathf.Sin(age * tempo * 0.8f + phase));
        Vector3 v = (want + side).normalized * spd;
        airVel = Vector3.Lerp(airVel, v, Mathf.Clamp01(2.5f * dt));
        p.x += airVel.x * dt;
        p.z += airVel.z * dt;
        float bob = 0.25f * h * Mathf.Sin(2f * Mathf.PI * 0.55f * tempo * age + phase);
        p.y = Mathf.MoveTowards(p.y, alt + bob, 0.35f * dt);
        transform.localPosition = p;
        bx = p.x;
        by = p.y;
        bz = p.z;
        float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
        float tilt = Mathf.Clamp(airVel.magnitude * 40f, 0f, 10f);
        if (telling) tilt = -22f * Mathf.Clamp01(1f - (tellUntil - age) / TellS); // brief 51: reared back, about to come
        transform.localRotation = Quaternion.Euler(tilt, yaw, 4f * Mathf.Sin(age * tempo * 0.9f + phase));
        if (canBite && (Centre - f.HeadWorld).magnitude < 0.16f + VisualHalfWidth && f.Reached(this))
        {
            attackReadyAt = age + f.AttackCooldownS;
            hoverBack = 0.9f;
            Debug.Log($"[GOLIATH climb] t={Time.unscaledTime:F2}: {name} BITES (flew to the face) at {p.y - f.FloorY:F2} m and drifts back");
        }
    }

    // --- brief 32: the witch on her broom --------------------------------------------------------------

    void Broom(float dt)
    {
        age += dt;
        if (Lure && f.Playing) Lure = false;
        Vector3 head = f.HeadLocal;
        Vector3 p = transform.localPosition;
        Vector3 target;
        float spd;
        float cruiseY = f.FloorY + (hoverAlt > 0f ? hoverAlt : 1.6f);
        if (covenT >= 0f)
        {
            covenT += dt;
            float k = covenT / covenS;
            target = Vector3.Lerp(covenFrom, covenTo, Mathf.Clamp01(k + 0.08f));
            spd = Vector3.Distance(covenFrom, covenTo) / covenS * 1.1f;
            if (k >= 1f)
            {
                Debug.Log($"[GOLIATH witch] t={Time.unscaledTime:F2}: {name} (coven) is gone through the far wall");
                dead = true;
                f.Release(this);
                return;
            }
        }
        else
        {
            bool attack = f.Playing && !f.Frozen && !Lure && HasToken; // brief 44: a swoop is an attack
            if (nextSwoop <= 0f) nextSwoop = age + Random.Range(4f, 7f);
            // brief 44: without a token her arcs widen to the stalking radius
            // brief 51: without a token she closes in to ride round the player inside arm's reach, under the eye line
            broomRNow = Mathf.MoveTowards(broomRNow > 0f ? broomRNow : broomR, Stalks ? Mathf.Min(broomR, StalkRadius() + 0.2f) : broomR, 0.6f * dt);
            if (Stalks) cruiseY = Mathf.Min(cruiseY, head.y - 0.4f);
            Vector3 cruise = new Vector3(head.x + Mathf.Cos(broomTheta) * broomRNow, cruiseY + 0.1f * Mathf.Sin(age * tempo * 0.7f + phase),
                                         head.z + Mathf.Sin(broomTheta) * broomRNow);
            switch (swoop)
            {
                case 0: // great sweeping arcs round the player
                    broomTheta += broomW * Mathf.Max(f.MarchK, 0.2f) * dt;
                    target = cruise;
                    spd = 1.3f;
                    if (attack && age >= nextSwoop)
                    {
                        swoop = 1;
                        swoopT = 0f;
                        if (f.Voices != null) f.Voices.Play(Sfx.Cackle, Centre, 1f, VoicePitch);
                        Debug.Log($"[GOLIATH witch] t={Time.unscaledTime:F2}: {name} SWOOPS at the head from {Vector3.Distance(p, head):F1} m, cackling");
                    }
                    break;
                case 1: // the dive: brief 48, it swoops PAST (half a metre beside the head, shoulder-low), never into the face
                    swoopT += dt;
                    {
                        Vector3 side = Vector3.Cross(Vector3.up, new Vector3(head.x - p.x, 0f, head.z - p.z)).normalized;
                        if (side.sqrMagnitude < 0.5f) side = Vector3.right;
                        target = head + side * (0.5f * (broomW >= 0f ? 1f : -1f)) + Vector3.down * 0.25f;
                    }
                    spd = 2.1f * Mathf.Max(f.MarchK, 0.3f);
                    if ((p - target).magnitude < 0.18f + VisualHalfWidth)
                    {
                        if (f.Reached(this))
                        {
                            Debug.Log($"[GOLIATH witch] t={Time.unscaledTime:F2}: {name} HITS (the swoop), peels off low");
                            if (f.Voices != null) f.Voices.Play(Sfx.Cackle, Centre, 1f, VoicePitch * 1.12f);
                        }
                        Vector3 aw = new Vector3(airVel.x, 0f, airVel.z);
                        swoopAway = aw.sqrMagnitude > 1e-4f ? aw.normalized : -f.HeadForwardLocal;
                        swoop = 2;
                        swoopT = 0f;
                    }
                    else if (swoopT > 4f)
                    {
                        swoop = 3;
                        if (D != null) D.Return(this, "the swoop missed");
                    }
                    break;
                case 2: // peel off low over the furniture
                    swoopT += dt;
                    target = head + swoopAway * 1.4f;
                    target.y = f.FloorY + 0.55f;
                    spd = 1.7f;
                    if (swoopT > 1.1f)
                    {
                        swoop = 3;
                        swoopT = 0f;
                    }
                    break;
                default: // and climb back to the cruise
                    swoopT += dt;
                    target = cruise;
                    target.y = cruiseY;
                    spd = 1.2f;
                    if (Mathf.Abs(p.y - cruiseY) < 0.12f || swoopT > 2.5f)
                    {
                        swoop = 0;
                        nextSwoop = age + Random.Range(6f, 9f);
                        broomTheta = Mathf.Atan2(p.z - head.z, p.x - head.x);
                    }
                    break;
            }
        }
        Vector3 to = target - p;
        Vector3 want = to.sqrMagnitude > 1e-6f ? to.normalized * spd : Vector3.zero;
        Vector3 prev = airVel;
        airVel = Vector3.Lerp(airVel, want, Mathf.Clamp01(2.2f * dt));
        if (Repelled)
        {
            // the wards repel her hard: she veers off, shrieking
            Vector3 away = p - repelFrom;
            airVel += (away.sqrMagnitude > 1e-6f ? away.normalized : Vector3.up) * 6f * dt;
            if (swoop == 1)
            {
                swoop = 3;
                swoopT = 0f;
                if (f.Voices != null) f.Voices.Play(Sfx.Cackle, Centre, 1f, VoicePitch * 1.3f);
                Debug.Log($"[GOLIATH witch] t={Time.unscaledTime:F2}: {name} veers off the ward, shrieking");
            }
        }
        p += airVel * dt;
        if (p.y < f.FloorY + 0.25f) p.y = f.FloorY + 0.25f;
        transform.localPosition = p;
        bx = p.x;
        by = p.y;
        bz = p.z;
        Vector3 fl = new Vector3(airVel.x, 0f, airVel.z);
        if (fl.sqrMagnitude > 1e-5f)
        {
            float yaw = Mathf.Atan2(fl.x, fl.z) * Mathf.Rad2Deg;
            float turn = Vector3.SignedAngle(new Vector3(prev.x, 0f, prev.z), fl, Vector3.up) / Mathf.Max(dt, 1e-4f);
            bank = Mathf.Lerp(bank, Mathf.Clamp(-turn * 0.35f, -40f, 40f), Mathf.Clamp01(4f * dt));
            float pitch = Mathf.Clamp(-Mathf.Atan2(airVel.y, fl.magnitude) * Mathf.Rad2Deg, -35f, 35f);
            transform.localRotation = Quaternion.Euler(pitch, yaw, bank);
        }
    }

    /// <summary>Brief 32/34: the flyers' and the hopper's body pose (no walk cycle).</summary>
    void AirPose(Vector3 squash)
    {
        float k = f.WorldScale * meshK;
        if (Locomotion == Loco.Hop)
        {
            float u = Mathf.Repeat(hopU, 1f);
            float hop = u < 0.62f ? 0.45f * HeightM * Mathf.Sin(Mathf.PI * u / 0.62f) : 0f;
            float land = u >= 0.62f ? Mathf.Sin(Mathf.PI * (u - 0.62f) / 0.38f) : 0f;
            Vector3 sq = new Vector3(1f + 0.14f * land, 1f - 0.2f * land, 1f + 0.14f * land);
            body.localPosition = Vector3.up * hop; // PoseBody adds the (zero) feet lift on top
            body.localRotation = Quaternion.Euler(-BodyGazePitch, 0f, 7f * Mathf.Sin(2f * Mathf.PI * hopU * 0.5f));
            body.localScale = Vector3.Scale(squash, sq) * k;
            return;
        }
        float sway = Mathf.Sin(bobT * 1.1f + phase);
        if (legs != null)
        {
            body.localPosition = Lift(squash);
            body.localRotation = Quaternion.Euler(Locomotion == Loco.Broom ? 0f : 6f * sway, 0f, 5f * sway);
            body.localScale = squash * k;
            legs.Flail(bobT * 0.35f, f.FlailHz, f.FlailHipDeg * 0.35f, f.FlailKneeDeg * 0.5f, f.FlailArmDeg * 0.5f); // dangling, not walking
            return;
        }
        body.localPosition = Vector3.zero; // PoseBody adds the lift for a rig-less body
        body.localRotation = Quaternion.Euler(Locomotion == Loco.Broom ? 0f : 6f * sway - BodyGazePitch, 0f, Locomotion == Loco.Broom ? 0f : 5f * sway);
        body.localScale = squash * k;
    }

    // --- brief 34: the archer --------------------------------------------------------------------------

    void ArcherTick(float dt, float d)
    {
        if (drawT < 0f)
        {
            if (age < nextShot) return;
            drawT = 0f;
            if (f.Voices != null) f.Voices.Play(Sfx.Creak, Centre, 0.9f, Random.Range(0.9f, 1.1f));
            Debug.Log($"[GOLIATH archer] t={Time.unscaledTime:F2}: {name} DRAWS at {d:F2} m (fires in {DrawS:F1} s)");
            return;
        }
        drawT += dt;
        if (drawT < DrawS) return;
        drawT = -1f;
        nextShot = age + Random.Range(3.5f, 5.5f);
        strafeT = Random.Range(0.8f, 1.4f);
        strafeSign = Random.value < 0.5f ? -1f : 1f;
        f.Arrows.Fire(this, Centre + transform.up * (HeightM * 0.25f), f.HeadWorld);
        if (D != null) D.Return(this, "the arrow is loosed"); // brief 44
    }

    // --- brief 29: the peek ----------------------------------------------------------------------------

    /// <summary>Every ~0.5 s: is it hidden from the eye by the room? Then the side its head can lean out on.</summary>
    void PeekTick(float dt)
    {
        float now = Time.unscaledTime;
        if (now >= peekAt)
        {
            peekAt = now + 0.5f + 0.1f * Frac(phase);
            bool was = peeking;
            peeking = false;
            if (!Lure && !climbing)
            {
                Vector3 eye = f.HeadWorld;
                Vector3 c = Centre;
                Vector3 to = c - eye;
                float dist = to.magnitude;
                if (dist > 0.6f && dist < 5f &&
                    Physics.Raycast(eye, to / dist, dist - HeightM * 0.6f, RoomScene.Mask, QueryTriggerInteraction.Ignore))
                {
                    Vector3 right = Vector3.Cross(Vector3.up, to).normalized;
                    float off = Mathf.Max(HeightM * 0.9f, 0.06f);
                    for (int sd = -1; sd <= 1 && !peeking; sd += 2)
                    {
                        Vector3 c2 = c + right * (sd * off) + Vector3.up * (HeightM * 0.3f);
                        Vector3 t2 = c2 - eye;
                        if (!Physics.Raycast(eye, t2.normalized, t2.magnitude - 0.02f, RoomScene.Mask, QueryTriggerInteraction.Ignore))
                        {
                            peeking = true;
                            peekSide = sd;
                        }
                    }
                    if (peeking && !was)
                        Debug.Log($"[GOLIATH peek] t={now:F2}: {name} is hidden {dist:F1} m away ({Where}): leans its head out to the {(peekSide > 0 ? "right" : "left")}, watching");
                }
            }
        }
        peekK = Mathf.MoveTowards(peekK, peeking ? 1f : 0f, dt * 2.5f);
    }
}
