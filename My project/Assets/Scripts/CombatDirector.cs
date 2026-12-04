using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Brief 44, the founder's spec verbatim: "Create a CombatDirector script with availableTokens = 1. Add a Stalking
/// state to your ghost AI so ghosts without a token circle at 4 meters instead of charging. Restrict spawns to a
/// 180-degree cone in front of the player's headset for now until the pacing feels good." And (25 Nov evening):
/// "keep it constantly 4 ghosts at any time for now".
///
/// Tokens: no ghost enters a lunge, leap, bite, swoop, shot, drop or climb-to-bite without one. A ghost ready to
/// attack asks (Request): granted while a token is free and the global cooldown is over, else queued (first come,
/// first served). The token comes back on a hit, a block (grabbed, trapped, swallowed), a banish (a ward), a death,
/// a missed attack or after tokenTimeoutS; then cooldownS (1.0 s) runs before the Director reissues it, so hits
/// never land back to back. Token-less ghosts STALK (Ghost: orbit at stalkRadiusM, clamped to the room's depth,
/// watching, muttering; on walls and furniture they hold their place and creep).
///
/// The population: exactly populationCap (4) live ghosts at most, every moment (GhostFactory.Spawn refuses a fifth,
/// a spawn in its entry tear holds a slot); a new spawn only replaces a kill. The phases change the mix, never the count.
///
/// Spawn sectors, relative to the headset's forward gaze at spawn time: front (within 45 deg) 50%, flanks (45-110 deg)
/// 40%, behind (beyond 110 deg) 10% - and behind is OFF until the pacing feels good (the founder), its share given to
/// the others proportionally (front 56%, each flank 22%). Every spawn logs its sector ("[GOLIATH sector]").
/// Distance bubble: 5-9 m out where the room allows (clamped to the room's depth along that bearing), never under
/// 2.5 m, never in the face. No ghost pops into view: every spawn point first plays a 1.5 s tear in reality
/// (RealityTear: a dark seam that splits and glows, mist curling out, a low rip), THEN the ghost emerges.
///
/// The encounter, a state machine: Tease (one ghost dead ahead, easily banished; ends when it is gone or after
/// teaseS) -> Crossfire (front and flanks, availableTokens: they take turns) -> Climax (climaxTokens, a rusher +
/// flanker + caster mix) -> Breather (no tokens: everyone stalks, the room settles) -> the next encounter (the HUD's
/// wave). Before the first grab (Ready) nobody holds a token: the lure comes in, the others stalk.
/// Logged as "[GOLIATH director]" (tokens, phases, the queue, stalkers), "[GOLIATH sector]" and "[GOLIATH tear]".
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(WaveManager))]
public class CombatDirector : MonoBehaviour
{
    [Header("Tokens (the founder: availableTokens = 1)")]
    [SerializeField] int availableTokens = 1;
    [Tooltip("The Climax phase's token budget (the brief: tokens = 2).")]
    [SerializeField] int climaxTokens = 2;
    [Tooltip("Global cooldown after a token comes back before the Director reissues it (no back-to-back hits).")]
    [SerializeField] float cooldownS = 1f;
    [Tooltip("A holder that has not attacked within this long gives its token back.")]
    [SerializeField] float tokenTimeoutS = 20f;

    [Header("Stalking")]
    [SerializeField] float stalkRadiusM = 4f;
    [Tooltip("The orbit never comes closer than this, however small the room.")]
    [SerializeField] float stalkMinM = 1.6f;
    [Tooltip("Orbit speed, as a share of the ghost's march speed.")]
    [SerializeField] float stalkSpeedK = 0.55f;

    [Header("Population (the founder: constantly 4)")]
    [SerializeField] int populationCap = 4;
    [SerializeField] float respawnGapS = 0.7f;

    [Header("Sectors (relative to the headset's gaze at spawn time)")]
    [SerializeField] float frontShare = 0.5f;
    [SerializeField] float flankShare = 0.4f;
    [SerializeField] float behindShare = 0.1f;
    [Tooltip("The founder: OFF until the pacing feels good (all spawns inside the 180 deg in front of the headset).")]
    [SerializeField] bool behindOn = false;
    [SerializeField] float frontHalfDeg = 45f;
    [SerializeField] float flankOuterDeg = 110f;

    [Header("Distance bubble")]
    [SerializeField] float spawnMinM = 5f;
    [SerializeField] float spawnMaxM = 9f;
    [Tooltip("Never closer than this (horizontal metres from the eye).")]
    [SerializeField] float spawnFloorM = 2.5f;
    [Tooltip("No room read at all: the depth we trust along any bearing.")]
    [SerializeField] float noRoomDepthM = 3.4f;

    [Header("Phases (seconds in each state)")]
    [SerializeField] float teaseS = 10f;
    [SerializeField] float crossfireS = 20f;
    [SerializeField] float climaxS = 20f;
    [SerializeField] float breatherS = 10f;

    [Header("Entry tear")]
    [SerializeField] float tearS = 1.5f;

    [Header("Nothing blocks the view")]
    [Tooltip("A free ghost (no token) this near the eye and inside faceConeDeg of the gaze is moved back out.")]
    [SerializeField] float faceClearM = 0.55f;
    [SerializeField] float faceConeDeg = 38f;

    public enum Phase { Ready, Tease, Crossfire, Climax, Breather }
    /// <summary>Brief 53: every encounter is a scene, chosen deliberately (ShowRunner: the live LLM Director, or its rules).
    /// Baron is story mode's duel (StoryMode).</summary>
    public enum Scene { Troop, Swarm, Volley, SmugDuel, Breather, Ambush, Baron }

    [Header("Brief 53: the scenes (never random scatter)")]
    [SerializeField] int troopMin = 6; // brief 80: was 8 — the founder never reached a night clear; a tighter column keeps the pace
    [SerializeField] int troopMax = 10; // brief 80: was 12
    [SerializeField] float troopSpeedMps = 0.3f;
    [Tooltip("The column halts this far from the player (horizontal metres), then the ranks break.")]
    [SerializeField] float troopHaltM = 1.3f;
    [SerializeField] float sceneBeatS = 5f;
    [SerializeField] float breatherSceneS = 12f;

    /// <summary>Brief 53: the scene now playing.</summary>
    public Scene Show { get; private set; } = Scene.Troop;
    public float SceneT => sceneT;
    public int SceneNo => sceneNo;
    public Troop Column => troop;
    /// <summary>Brief 53: the story's forced creature for the next scene's spawns (the Bone Baron), else null.</summary>
    public Bestiary.Record Forced;
    /// <summary>Brief 53: the duel's ghost (SmugDuel, Baron), while it lives.</summary>
    public Ghost Duelist => duelist != null && duelist.Alive ? duelist : null;
    public event Action<Scene, Ghost> SceneGhost;
    public event Action<Scene> SceneEnded;
    Ghost duelist;
    Troop troop;
    RealityTear troopTear;
    float troopReadyAt;
    int sceneQuota, sceneSpawned, sceneCap, sceneNo;
    int sceneKills0; // brief 81: the kill tally at this scene's open (quota kills are per SCENE, not per encounter)
    float sceneT, sceneMaxS;
    readonly List<Ghost> sceneGhosts = new List<Ghost>();
    ShowRunner runner;
    public enum Sector { Front, Left, Right, Behind }
    public enum Role { Any, Tease, Rusher, Flanker, Caster, Crawler }

    GhostFactory factory;
    WaveManager waves;
    GameManager game;
    readonly List<Ghost> holders = new List<Ghost>();
    readonly Dictionary<Ghost, float> grantedAt = new Dictionary<Ghost, float>();
    readonly List<Ghost> waiting = new List<Ghost>();
    readonly Dictionary<Ghost, float> waitingSince = new Dictionary<Ghost, float>();
    readonly List<RealityTear> tears = new List<RealityTear>();
    readonly int[] sectorTally = new int[4];
    readonly Mulberry32 rnd = new Mulberry32(44);
    float cooldownUntil = -1f;
    bool cooling;
    float phaseT;
    float nextSpawnAt;
    float nextStatus;
    float nextFaceLog;
    int pending;
    int grants, returns, timeouts, spawns, refusedCap, maxAliveSeen;
    int encounterKills;
    int roleCycle;
    int sinceCrawler;
    Sector lastSector = Sector.Front;
    float lastYaw = 999f;
    Ghost teaseGhost;
    bool teaseSpawned;
    bool budgetLogged;
    bool lureTearing;
    int noPoint;

    bool LureAlive()
    {
        if (lureTearing) return true;
        foreach (Ghost g in factory.Live) if (g.Alive && g.Lure) return true;
        return false;
    }

    public Phase Now { get; private set; } = Phase.Ready;
    /// <summary>The encounter number (the HUD's wave): 1 on the first grab, +1 after each Breather.</summary>
    public int Encounter { get; private set; }
    /// <summary>The most ghosts any scene allows (brief 53: a troop is 8-12; every other scene keeps the founder's 4-6).</summary>
    public int Cap => Mathf.Max(populationCap, GoliathSettings.CrowdCount(troopMax) + 2, 12);
    /// <summary>Brief 53: the scene's cap right now (the founder's constant 4 outside the troop and the swarm).</summary>
    public int CapNow => Now == Phase.Ready || Now == Phase.Tease ? populationCap : Mathf.Max(sceneCap, 1);
    public int Pending => pending;
    public float StalkRadiusM => stalkRadiusM;
    public float StalkMinM => stalkMinM;
    public float StalkSpeedK => stalkSpeedK;
    public int Grants => grants;
    public int Returns => returns;
    public int HoldersCount => holders.Count;
    public IReadOnlyList<Ghost> Holders => holders;
    public int[] SectorTally => sectorTally;
    /// <summary>Brief 44: a ghost standing on nothing (Ghost.FeetProbe), since launch. The soak's acceptance: 0.</summary>
    public static int AirViolations;
    /// <summary>The token budget of the state the encounter is in.</summary>
    public int TokensNow => Now == Phase.Climax ? climaxTokens : Now == Phase.Tease || Now == Phase.Crossfire ? availableTokens : 0;
    public bool CoolingDown => Time.time < cooldownUntil;

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        waves = GetComponent<WaveManager>();
        game = GetComponent<GameManager>();
        runner = GetComponent<ShowRunner>();
        float b = behindOn ? behindShare : 0f;
        float sum = frontShare + flankShare + b;
        Debug.Log($"[GOLIATH director] up: availableTokens {availableTokens} (Climax {climaxTokens}), cooldown {cooldownS:F1} s, " +
                  $"free ghosts APPROACH to {ApproachRingM:F2} m (brief 51; tokens gate attacks only), population exactly {populationCap}; sectors front {frontShare / sum * 100f:F0}%, " +
                  $"flanks {flankShare / sum * 100f:F0}% (each {flankShare / sum * 50f:F0}%), behind {(behindOn ? (b / sum * 100f).ToString("F0") + "%" : "OFF (the founder: 180 deg in front of the headset until the pacing feels good)")}; " +
                  $"spawns {spawnMinM:F0}-{spawnMaxM:F0} m (room-clamped, never under {spawnFloorM:F1} m), {tearS:F1} s entry tear; " +
                  $"phases Tease {teaseS:F0} s, Crossfire {crossfireS:F0} s, Climax {climaxS:F0} s, Breather {breatherS:F0} s");
    }

    // ------------------------------------------------------------------------------------------ tokens

    public bool Holds(Ghost g) => g != null && holders.Contains(g);

    /// <summary>A ghost ready to attack asks. True: it holds a token (granted now or before). False: queued.</summary>
    public bool Request(Ghost g)
    {
        if (g == null || !g.Alive || GhostArgue.ConversationActive) return false;
        var grasp = GetComponent<GhostGrab>();
        if (grasp != null && g.Centre.y < grasp.AttackFloor) {
            Return(g, "below the tracked hands");
            return false;
        }
        if (holders.Contains(g)) return true;
        if (!waitingSince.ContainsKey(g))
        {
            waiting.Add(g);
            waitingSince[g] = Time.time;
        }
        return false;
    }

    /// <summary>The attack is over (hit, block, banish, death, miss, timeout): the token comes back and the cooldown runs.</summary>
    public void Return(Ghost g, string why)
    {
        if (g == null) return;
        Unqueue(g);
        if (!holders.Remove(g)) return;
        float held = grantedAt.TryGetValue(g, out float at) ? Time.time - at : 0f;
        grantedAt.Remove(g);
        returns++;
        cooldownUntil = Time.time + cooldownS;
        cooling = true;
        Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: token RETURNED by {Name(g)} ({why}) after {held:F1} s; " +
                  $"{cooldownS:F1} s cooldown before it is reissued; holders {holders.Count}/{TokensNow}, queue {waiting.Count}");
    }

    void Unqueue(Ghost g)
    {
        if (waitingSince.Remove(g)) waiting.Remove(g);
    }

    static string Name(Ghost g) => g != null ? g.name : "(gone)";

    void Grant()
    {
        if (Time.time < cooldownUntil) return;
        if (cooling)
        {
            cooling = false;
            Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: cooldown over ({cooldownS:F1} s of recovery): the token may be reissued");
        }
        // the Tease: its ghost dead ahead goes first (hands warmed on an easy one)
        if (Now == Phase.Tease && teaseGhost != null && waitingSince.ContainsKey(teaseGhost) && waiting[0] != teaseGhost)
        {
            waiting.Remove(teaseGhost);
            waiting.Insert(0, teaseGhost);
        }
        while (holders.Count < TokensNow && waiting.Count > 0)
        {
            Ghost g = waiting[0];
            float since = waitingSince.TryGetValue(g, out float s) ? s : Time.time;
            Unqueue(g);
            if (g == null || !Eligible(g)) continue;
            var grasp = GetComponent<GhostGrab>();
            if (grasp != null && g.Centre.y < grasp.AttackFloor) continue;
            holders.Add(g);
            grantedAt[g] = Time.time;
            grants++;
            Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: token GRANTED to {g.name} ({g.Where}, {FlatDist(g.transform.position, factory.HeadWorld):F1} m) " +
                      $"after {Time.time - since:F1} s in the queue; holders {holders.Count}/{TokensNow}, {waiting.Count} still queued; it CLOSES");
        }
    }

    static bool Eligible(Ghost g) => g.Alive && !g.Held && !g.Trapped && !g.Entombed && !g.Lure && !g.Riding;

    void Prune()
    {
        float now = Time.time;
        for (int i = holders.Count - 1; i >= 0; i--)
        {
            Ghost g = holders[i];
            string why = g == null ? "gone" : !g.Alive ? "death" : g.Held ? "blocked: grabbed" : g.Trapped ? "blocked: trapped"
                : g.Entombed ? "blocked: swallowed" : g.Repelled ? "banished by a ward" : g.Riding ? "blocked: on a palm" : null;
            var grasp = GetComponent<GhostGrab>();
            if (why == null && grasp != null && g.Centre.y < grasp.AttackFloor) why = "below the tracked hands";
            if (why == null && grantedAt.TryGetValue(g, out float at) && now - at > tokenTimeoutS)
            {
                why = $"timed out ({tokenTimeoutS:F0} s without an attack)";
                timeouts++;
            }
            if (why != null) Return(g, why);
        }
        for (int i = waiting.Count - 1; i >= 0; i--)
        {
            Ghost g = waiting[i];
            if (g == null || !Eligible(g) || g.Repelled)
            {
                waiting.RemoveAt(i);
                if (g != null) waitingSince.Remove(g);
            }
        }
        if (holders.Count > TokensNow && Now == Phase.Breather)
        {
            // the Breather takes the tokens back: whoever was closing turns away
            for (int i = holders.Count - 1; i >= 0; i--) Return(holders[i], "the Breather: the room settles");
        }
    }

    // ------------------------------------------------------------------------------------------ the encounter

    /// <summary>The first grab (or the soak) starts play: the encounter begins with the Tease.</summary>
    public void Begin()
    {
        Encounter = 0;
        NextEncounter();
    }

    void NextEncounter()
    {
        Encounter++;
        if (Encounter > 1)
        {
            encounterKills = 0;
            string why = "no show-runner: the troop";
            Scene next = runner != null ? runner.Next(out why) : Scene.Troop;
            StartScene(next, why);
            return;
        }
        encounterKills = 0;
        teaseGhost = null;
        teaseSpawned = false;
        // the lure (or any ghost already dead ahead) is the Tease's ghost
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = Flat(factory.HeadForwardWorld);
        float best = 25f;
        foreach (Ghost g in factory.Live)
        {
            if (!g.Alive || g.Held) continue;
            float yaw = Mathf.Abs(Vector3.SignedAngle(fwd, Flat(g.transform.position - eye), Vector3.up));
            if (yaw < best)
            {
                best = yaw;
                teaseGhost = g;
            }
        }
        teaseSpawned = teaseGhost != null;
        Enter(Phase.Tease, teaseGhost != null ? $"{teaseGhost.name} is already dead ahead" : "one ghost will come dead ahead");
    }

    void Enter(Phase p, string why)
    {
        Phase was = Now;
        float spent = phaseT;
        Now = p;
        phaseT = 0f;
        Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: PHASE {was} -> {p} (encounter {Encounter}, {spent:F1} s in {was}; {why}): " +
                  $"tokens {TokensNow}, alive {AliveCount()}/{populationCap}, holders {holders.Count}, queue {waiting.Count}, kills this encounter {encounterKills}; " +
                  $"sectors so far front {sectorTally[0]}, left {sectorTally[1]}, right {sectorTally[2]}, behind {sectorTally[3]}");
    }

    /// <summary>GameManager: a ghost died to the player (any kill verb).</summary>
    public void Killed(Ghost g)
    {
        encounterKills++;
        if (g == teaseGhost && Now == Phase.Tease && phaseT > 1f) FirstScene($"the Tease's ghost ({g.name}) is banished: hands warm");
    }

    // ------------------------------------------------------------------------------------------ brief 53: the scenes

    /// <summary>The Tease is over: the show opens with the troop (the money shot), unless the story says otherwise.</summary>
    void FirstScene(string why)
    {
        string w = "the troop opens the show";
        Scene s = runner != null ? runner.First(out w) : Scene.Troop;
        StartScene(s, why + "; " + w);
    }

    /// <summary>Brief 53: scene s begins. Its phase (the token budget), its cap, its quota and its clock.</summary>
    public void StartScene(Scene s, string why)
    {
        if (troop != null && !troop.Broken) troop.Disband("a new scene");
        Show = s;
        sceneNo++;
        sceneT = 0f;
        sceneSpawned = 0;
        sceneKills0 = encounterKills; // brief 81: quota kills are counted from HERE (see SceneOver)
        sceneGhosts.Clear();
        duelist = null;
        Phase ph = Phase.Crossfire;
        switch (s)
        {
            case Scene.Troop:
                sceneQuota = GoliathSettings.CrowdCount(Mathf.Clamp(troopMin + (sceneNo * 2) % (troopMax - troopMin + 1), troopMin, troopMax));
                sceneCap = sceneQuota + 2; sceneMaxS = 80f;
                if (!PlanTroop(sceneQuota))
                {
                    Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: no straight approach long enough for a troop in this room: the SWARM instead");
                    StartScene(Scene.Swarm, why + "; (no room for the column)");
                    return;
                }
                break;
            case Scene.Swarm: sceneQuota = sceneCap = GoliathSettings.CrowdCount(6); sceneMaxS = 40f * GoliathSettings.CrowdIntensity; ph = Phase.Climax; break;
            case Scene.Volley: sceneQuota = sceneCap = GoliathSettings.CrowdCount(4); sceneMaxS = 45f * GoliathSettings.CrowdIntensity; break;
            case Scene.SmugDuel: sceneQuota = 1; sceneCap = 1 + AliveCount(); sceneMaxS = 70f; break;
            case Scene.Ambush: sceneQuota = sceneCap = GoliathSettings.CrowdCount(4); sceneMaxS = 40f * GoliathSettings.CrowdIntensity; ph = Phase.Climax; break;
            case Scene.Baron: sceneQuota = 1; sceneCap = 1 + AliveCount(); sceneMaxS = float.PositiveInfinity; break;
            default: sceneQuota = 2; sceneCap = 2; sceneMaxS = breatherSceneS; ph = Phase.Breather; break;
        }
        Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: SCENE {sceneNo} {s.ToString().ToUpperInvariant()} ({why}): quota {sceneQuota}, cap {sceneCap}, " +
                  $"{(float.IsInfinity(sceneMaxS) ? "until the duel is won" : $"at most {sceneMaxS:F0} s")}, phase {ph}");
        Enter(ph, "scene " + s);
        if (ph == Phase.Breather) breatherLenS = breatherSceneS;
        // Brief 57: the scene is telegraphed, then its cast arrives TelegraphS later (the player gets a beat to plan)
        string line = TelegraphLine(s);
        if (game != null && line != null) game.Telegraph(line, TelegraphS + 0.8f);
        nextSpawnAt = Time.time + TelegraphS;
        if (s == Scene.Troop) troopReadyAt = Mathf.Max(troopReadyAt, Time.time + TelegraphS);
        if (s == Scene.Troop) troopsMarched++;
        Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: SCENE {sceneNo} telegraphed \"{line}\": the cast arrives in {TelegraphS:F1} s " +
                  $"(troops so far this session: {troopsMarched})");
    }

    /// <summary>Brief 57: seconds between a scene's announcement and its first ghost.</summary>
    public const float TelegraphS = 2.5f;
    int troopsMarched;
    float troopYaw;
    /// <summary>Brief 57: troops that marched this session (the founder's session had none).</summary>
    public int TroopsMarched => troopsMarched;

    /// <summary>Brief 57: threat, direction and scale in one line.</summary>
    string TelegraphLine(Scene s)
    {
        bool hall = WorldMode.On;
        switch (s)
        {
            case Scene.Troop:
                string from = Mathf.Abs(troopYaw) < 20f ? (hall ? "down the nave" : "straight ahead") : troopYaw < 0f ? "from your left" : "from your right";
                return $"A troop of {sceneQuota} marches {from}";
            case Scene.Swarm: return $"They swarm \u2014 {sceneQuota} at once, fast";
            case Scene.Volley: return hall ? "Archers in the aisles \u2014 keep moving" : "Archers take aim \u2014 keep moving";
            case Scene.SmugDuel: return "A smug one steps out \u2014 roast it first";
            case Scene.Ambush: return hall ? "Ambush from the side arches!" : "Ambush \u2014 from the sides!";
            case Scene.Baron: return "The Baron stirs.";
            case Scene.Breather: return "A lull. Two stalk you.";
            default: return null;
        }
    }

    public bool LastSceneEarned { get; private set; }
    public int EncounterTarget => sceneQuota;
    public int EncounterProgress => Mathf.Clamp(encounterKills - sceneKills0, 0, sceneQuota);

    bool SceneOver()
    {
        if (sceneT < 3f) return false;
        if (Show == Scene.SmugDuel || Show == Scene.Baron) return duelist != null && !duelist.Alive;
        if (sceneT >= sceneMaxS) return true;
        // Brief 80 (the founder never sees the level-up: no night ever cleared in the soak): the quota is
        // a KILL count, not a death toll — banish that many of the cast and the scene is done, whatever
        // is still standing. Before this, every spawned ghost had to be dead first, so a few shy
        // survivors stalled the scene for its full timeout and no night ever ended (log evidence:
        // 286k lines, zero SceneEnded, encounter 1 stuck in Crossfire with 10 alive).
        // Brief 81: the count is PER SCENE (sceneKills0 at the open). The founder's night 1 cleared itself:
        // encounterKills carried over from the troop made a fresh duel's quota of 1 pass at the 3 s mark —
        // "SCENE 2 SMUGDUEL over after 3 s (0 kills)", then the Bone Baron the same, the duel never formed
        // and the watchdog cleared the night anyway (the founder: "too simple to the effect of super boring").
        if (sceneSpawned > 0 && encounterKills - sceneKills0 >= sceneQuota) return true;
        if (Show == Scene.Troop) return troop != null && troop.Attempted > 0 && pending == 0 && troop.Alive == 0 && (troop.Broken || troop.Attempted >= troop.Count);
        // Brief 81: a duel (SmugDuel, Baron) is over only when its duelist has STEPPED OUT and died —
        // never before. sceneSpawned increments when the spawn is planned, but the ghost lands in
        // sceneGhosts only after its 1.5 s tear; in that gap the all-dead loop below saw an empty
        // list and declared the duel over at the 3 s mark (the same log line as above).
        if (Show == Scene.SmugDuel || Show == Scene.Baron) return duelist != null && !duelist.Alive;
        if (sceneSpawned < sceneQuota) return false;
        if (pending > 0) return false; // a cast ghost is still inside its tear: it counts as alive
        foreach (Ghost g in sceneGhosts) if (g != null && g.Alive) return false;
        return sceneGhosts.Count > 0; // no ghost ever landed: the scene is not "cleared", it failed to form — keep waiting for its timeout
    }

    void SceneTick(float dt)
    {
        sceneT += dt;
        if (Show == Scene.Troop) TroopTick(dt);
        if ((Now == Phase.Crossfire || Now == Phase.Climax) && SceneOver())
        {
            LastSceneEarned = (Show == Scene.SmugDuel || Show == Scene.Baron)
                ? duelist != null && !duelist.Alive
                : EncounterProgress >= sceneQuota || (sceneT < sceneMaxS && sceneSpawned > 0);
            Scene was = Show;
            Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: SCENE {sceneNo} {was.ToString().ToUpperInvariant()} over after {sceneT:F0} s " +
                      $"({encounterKills} kills this encounter): a {sceneBeatS:F0} s beat, then the Director's next pick");
            if (troop != null && !troop.Broken) troop.Disband("the scene is over");
            SceneEnded?.Invoke(was);
            Enter(Phase.Breather, $"the {was} is over");
            breatherLenS = sceneBeatS;
        }
    }

    float breatherLenS = 10f;

    // ------------------------------------------------------------------------------------------ brief 53: the troop

    /// <summary>The column's line: the longest clear straight approach in the front arc (a floor-level and a chest-level
    /// ray onto the room), far enough for the ranks to file out and march; the tear opens at its far end.</summary>
    bool PlanTroop(int n)
    {
        Vector3 head = factory.HeadLocal;
        Vector3 fwd = factory.FrameForwardLocal; // brief 58: the troop lane in the play frame
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        float floor = factory.FloorY;
        float h = factory.GhostHeightM;
        int ranks = (n + Troop.Files - 1) / Troop.Files;
        float rankGap = Mathf.Max(0.2f, 2.0f * h);
        float need = troopHaltM + 1.2f;
        float bestL = -1f, bestYaw = 0f;
        RoomScene room = factory.Room;
        bool roomUp = room != null && room.Ready;
        foreach (float yaw in new[] { 0f, -18f, 18f, -36f, 36f, -52f, 52f })
        {
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * fwd;
            float L = noRoomDepthM;
            if (roomUp)
            {
                L = 9f;
                foreach (float y in new[] { floor + 0.08f, floor + 0.5f, Mathf.Max(head.y - 0.3f, floor + 1f) })
                {
                    Vector3 o = factory.Horde.TransformPoint(new Vector3(head.x, y, head.z));
                    if (Physics.Raycast(o, factory.Horde.TransformDirection(dir), out RaycastHit hit, 9f, RoomScene.Mask, QueryTriggerInteraction.Ignore))
                        L = Mathf.Min(L, hit.distance / Mathf.Max(factory.Horde.lossyScale.x, 1e-4f));
                }
            }
            L = Mathf.Min(L - 0.4f, spawnMaxM);
            float score = L - Mathf.Abs(yaw) * 0.02f; // dead ahead wins a near tie: the money shot is straight down the line
            if (score > bestL - Mathf.Abs(bestYaw) * 0.02f) { bestL = L; bestYaw = yaw; }
        }
        // Brief 57 (the founder: "the llm does not bring about any troup"): a small room used to refuse the column and run
        // the swarm instead, every time. Now the troop always comes: the longest straight line in the front arc, even a
        // short one; under the full need the column halts closer (never under 0.8 m) and its tear opens on the wall itself.
        float halt = troopHaltM;
        if (bestL < need)
        {
            float was = bestL;
            bestL = Mathf.Max(bestL, 1.6f);
            halt = Mathf.Clamp(bestL - 1.0f, 0.8f, troopHaltM);
            Debug.Log($"[GOLIATH troop] t={Time.unscaledTime:F2}: the longest clear line is {Mathf.Max(was, 0f):F1} m (a full march needs {need:F1} m): " +
                      $"the column comes anyway, {bestL:F1} m out of a tear on the room's edge, halting {halt:F1} m from the giant");
        }
        troopYaw = bestYaw;
        Vector3 d = Quaternion.Euler(0f, bestYaw, 0f) * fwd;
        Vector3 origin = new Vector3(head.x + d.x * bestL, floor, head.z + d.z * bestL);
        Bestiary.Record lead = waves.PickTrooper(waves.ThemeLock); // brief 64: the night's troops march under the night's theme
        string theme = lead != null ? lead.theme : "";
        troop = new Troop(origin, -d, n, h, bestL, troopSpeedMps, halt, floor, theme);
        troop.Lead = lead;
        troopReadyAt = Time.time + tearS;
        troopTear = TearFor();
        Vector3 at = factory.Horde.TransformPoint(origin);
        float tearH = Mathf.Max(0.5f, 3.4f * h);
        if (troopTear != null) troopTear.Play(at, Flat(factory.HeadWorld - at), tearH, tearS);
        if (factory.Voices != null) factory.Voices.Play(Sfx.Tear, at, 1f, 0.8f);
        Debug.Log($"[GOLIATH troop] t={Time.unscaledTime:F2}: THE TROOP: {n} of {(string.IsNullOrEmpty(theme) ? "the dead" : theme)} in {ranks} ranks of {Troop.Files}, " +
                  $"out of one tear {bestL:F1} m away ({bestYaw:+0;-0;0} deg off the gaze, {tearH * 100f:F0} cm tall), marching at {troopSpeedMps:F2} m/s " +
                  $"to a halt {halt:F1} m from the giant ({(bestL - halt) / troopSpeedMps:F0} s of drums); rank gap {rankGap * 100f:F0} cm");
        return true;
    }

    void TroopTick(float dt)
    {
        if (troop == null || GameManager.Paused || Time.time < troopReadyAt) return;
        bool beat = troop.Tick(dt, factory.SpeedMul, out bool off);
        // the ranks file out of the tear as the column's head clears it
        while (troop.Attempted < troop.Count && troop.Attempted / Troop.Files <= troop.RankDue)
        {
            int i = troop.Attempted++;
            Bestiary.Record rec = i == 0 && troop.Lead != null ? troop.Lead : waves.PickTrooper(troop.Theme);
            Vector3 p = troop.SlotLocal(i);
            if (!factory.Spawn(p, waves.SpeedFor(waves.Wave), rec, false, rnd.Next, Vector3.up, false, false, "troop"))
            {
                Debug.Log($"[GOLIATH troop] t={Time.unscaledTime:F2}: trooper {i + 1} refused (the cap: {AliveCount()} alive of {CapNow})");
                continue;
            }
            Ghost g = factory.LastSpawned;
            troop.Spawned++;
            sceneSpawned++;
            sceneGhosts.Add(g);
            troop.Enlist(g, i);
            if (i < Troop.Files) Troop.Banner(g, factory.UnlitMaterial, i); // the front rank carries the rags
            SceneGhost?.Invoke(Scene.Troop, g);
        }
        if (troop.Attempted >= troop.Count && troopTear != null)
        {
            troopTear.Close(true);
            troopTear = null;
        }
        if (factory.Voices == null || troop.Broken || troop.Halted) return;
        Vector3 at = factory.Horde.TransformPoint(troop.SlotLocal(0));
        if (beat) factory.Voices.Play(Sfx.Thump, at, 0.55f, (troop.Cadence % 1f) < 0.5f ? 0.5f : 0.58f); // the drum: left, right
        else if (off) factory.Voices.PlaySoft(Sfx.Clatter, at, 0.22f, 1.35f); // bone on bone, the off-beat
    }

    void PhaseTick(float dt)
    {
        if (game == null || !game.IsPlaying)
        {
            if (Now != Phase.Ready) Enter(Phase.Ready, "not playing");
            return;
        }
        if (Now == Phase.Ready)
        {
            Begin();
            return;
        }
        phaseT += dt;
        switch (Now)
        {
            case Phase.Tease:
                if (teaseSpawned && (teaseGhost == null || !teaseGhost.Alive) && phaseT > 1f) FirstScene("the Tease's ghost is gone");
                else if (phaseT >= teaseS) FirstScene($"{teaseS:F0} s of Tease");
                break;
            case Phase.Crossfire:
            case Phase.Climax:
                SceneTick(dt); // brief 53: the scene decides when it is over
                break;
            case Phase.Breather:
                sceneT += dt;
                if (phaseT >= breatherLenS && !WorldMode.Travelling) // brief 55: the next scene waits for a drift to settle
                {
                    if (Show == Scene.Breather) SceneEnded?.Invoke(Scene.Breather);
                    NextEncounter();
                }
                break;
        }
    }

    // ------------------------------------------------------------------------------------------ the frame

    float conversationPauseAt = -1f;
    void Update()
    {
        if (GhostArgue.ConversationActive)
        {
            if (conversationPauseAt < 0f) conversationPauseAt = Time.time;
            return;
        }
        if (conversationPauseAt >= 0f)
        {
            float waited = Time.time - conversationPauseAt;
            cooldownUntil += waited;
            nextSpawnAt += waited;
            foreach (var g in holders) if (grantedAt.ContainsKey(g)) grantedAt[g] += waited;
            foreach (var g in waiting) if (waitingSince.ContainsKey(g)) waitingSince[g] += waited;
            conversationPauseAt = -1f;
        }
        if (factory == null || waves == null) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (!budgetLogged && waves.RoomIsSettled)
        {
            budgetLogged = true;
            waves.LogSurfaceBudget();
        }
        PhaseTick(dt);
        Prune();
        Grant();
        SpawnTick();
        FaceGuard();
        int alive = AliveCount();
        if (alive > maxAliveSeen) maxAliveSeen = alive;
        if (Time.unscaledTime >= nextStatus)
        {
            nextStatus = Time.unscaledTime + 5f;
            Status(alive);
        }
    }

    void Status(int alive)
    {
        var sb = new System.Text.StringBuilder(256);
        int stalkers = 0;
        foreach (Ghost g in factory.Live)
        {
            if (!g.Alive) continue;
            if (g.StalkingNow)
            {
                stalkers++;
                if (stalkers <= 4) sb.Append(stalkers > 1 ? "; " : "").Append(g.name).Append(' ').Append(g.StalkWhere);
            }
        }
        string hs = "";
        for (int i = 0; i < holders.Count; i++) hs += (i > 0 ? ", " : "") + Name(holders[i]);
        Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: {Now} {phaseT:F0} s (encounter {Encounter}): tokens {holders.Count}/{TokensNow}" +
                  $"{(hs.Length > 0 ? " held by " + hs : "")}{(CoolingDown ? $", cooling {cooldownUntil - Time.time:F1} s" : "")}, queue {waiting.Count}; " +
                  $"alive {alive}/{populationCap} (+{pending} tearing in, max ever {maxAliveSeen}), stalking {stalkers}{(stalkers > 0 ? ": " + sb : "")}; " +
                  $"grants {grants}, returns {returns}, timeouts {timeouts}; air violations {AirViolations}");
    }

    /// <summary>Brief 57: the dead left to eradicate right now: alive, tearing in, and the current scene's cast still to come.</summary>
    public int Remaining()
    {
        int n = AliveCount() + pending;
        if (Now == Phase.Crossfire || Now == Phase.Climax)
        {
            if (Show == Scene.Troop && troop != null && !troop.Broken) n += Mathf.Max(0, troop.Count - troop.Attempted);
            else if (Show != Scene.Troop) n += Mathf.Max(0, sceneQuota - sceneSpawned);
        }
        return n;
    }

    public int AliveCount()
    {
        int n = 0;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++) if (live[i] != null && live[i].Alive) n++;
        return n;
    }

    /// <summary>GhostFactory.Spawn: false refuses the spawn (the cap: the live ghosts plus the tears still opening).
    /// leaving: a ghost about to go (a smug split's parent) that does not count.</summary>
    public bool HasRoom(Ghost leaving)
    {
        int alive = AliveCount();
        if (leaving != null && leaving.Alive) alive--;
        int load = alive + pending;
        if (load < CapNow) return true;
        refusedCap++;
        if (refusedCap <= 5 || refusedCap % 50 == 0)
            Debug.Log($"[GOLIATH director] spawn refused: {alive} alive + {pending} tearing in = the cap of {CapNow} ({Show}; {refusedCap} refused so far)");
        return false;
    }

    /// <summary>Brief 51 (the founder: "the ghost is not moving toward me"): the token-less ring is no longer a 4 m stalk.
    /// Approach is the default: every free ghost closes to this ring (horizontal metres from the eye), inside the
    /// GhostFactory arm-reach envelope, and sidles there, grabbable. Tokens govern the attacks only.</summary>
    public const float ApproachRingM = 0.55f;

    /// <summary>Brief 51: the ring every token-less ghost comes in to (was brief 44's 4 m stalk orbit).</summary>
    public float StalkRadius(Vector3 headLocal, Vector3 dirFlat) => Mathf.Min(ApproachRingM, factory.ArmReachM - 0.1f);

    // ------------------------------------------------------------------------------------------ spawns

    /// <summary>Brief 53: the story's intro holds every spawn (its own staging is on stage).</summary>
    public static bool Hold;

    void SpawnTick()
    {
        // brief 75 diagnostics: when nothing spawns the gate is named, throttled to one line per 15 s (the founder's
        // "nothing is going on" sessions showed Ready + 0 ghosts with no clue which gate held)
        string gate = null;
        if (GameManager.Paused) gate = "the game is paused";
        else if (Hold) gate = "the intro/story holds every spawn (CombatDirector.Hold)";
        else if (factory.HeadTransform == null) gate = "no head pose";
        else if (factory.UnlitMaterial == null) gate = "no unlit material";
        else if (Time.timeSinceLevelLoad < 1f) gate = "the first second";
        else if (Time.time < nextSpawnAt) gate = $"the lane beat ({nextSpawnAt - Time.time:F1} s left)";
        if (gate != null)
        {
            if (Time.unscaledTime >= nextGateLog)
            {
                nextGateLog = Time.unscaledTime + 15f;
                Debug.Log($"[GOLIATH director] spawn GATE: {gate} (phase {Now}, alive {AliveCount()}/{populationCap}, pending {pending})");
            }
            return;
        }
        float now = Time.time;
        int alive = AliveCount();
        bool first = Now == Phase.Ready && !LureAlive(); // the lure (again, if it was lost before the first grab)
        if (alive + pending >= (Now == Phase.Ready || Now == Phase.Tease ? populationCap : CapNow)) return;
        // brief 53: a scene spawns its own cast and no more (the troop files out of its tear in TroopTick)
        if (Now != Phase.Ready && Now != Phase.Tease)
        {
            if (Show == Scene.Troop || sceneSpawned >= sceneQuota) return;
            if (Now == Phase.Breather && Show != Scene.Breather) return; // the beat between scenes is quiet
        }
        // brief 42: the first lure is a flyer (no room needed); the rest wait for the room
        if (!first && !waves.RoomIsSettled) return;
        // Brief 48, the floor rule: no room read (no anchors, no depth surfaces, not the ghost world) = spawning PAUSES
        // (the HUD says "no room read — switch to WORLD"); nobody is ever floor-spawned instead.
        RoomScene room = factory.Room;
        if (!first && room != null && !room.RoomRead)
        {
            if (now >= nextPauseLog)
            {
                nextPauseLog = now + 10f;
                Debug.Log($"[GOLIATH director] spawning PAUSED: no room read ({room.RoomReadWhy}); the gear offers the ghost world");
            }
            return;
        }
        // Brief 48, strategic front spawning: one entrance at a time, each in a lane of the front arc (never the same lane
        // twice running), at a readable distance, a beat apart, so the player always sees where the next threat comes from.
        nextSpawnAt = now + Mathf.Max(respawnGapS, Show == Scene.Swarm && Now == Phase.Climax ? 0.6f : LaneBeatS);
        Role role = PickRole(first);
        int lane0 = role == Role.Tease ? 2 : NextLane();
        if (Now != Phase.Ready && Now != Phase.Tease && Show == Scene.Ambush) lane0 = (sceneSpawned % 2 == 0) ? 0 : 4; // from the arches: the wide lanes
        for (int k = 0; k < Lanes.Length; k++)
        {
            int lane = (lane0 + LaneOrder[k]) % Lanes.Length;
            laneYaw = role == Role.Tease && k == 0 ? 0f : Lanes[lane];
            Sector sector = Mathf.Abs(laneYaw) <= 20f ? Sector.Front : laneYaw < 0f ? Sector.Left : Sector.Right;
            if (SpawnInSector(role, sector))
            {
                lastLane = lane;
                laneYaw = float.NaN;
                return;
            }
        }
        laneYaw = float.NaN;
        // Brief 75 (the founder, 2 Dec: "there is no ghost right now, nothing is going on"): the first lure can
        // NEVER be refused by geometry — if every lane fails in an odd room, it tears in dead ahead at eye height,
        // so the "Grab one." moment always happens.
        if (first)
        {
            Bestiary.Record rec = waves.PickRecord(Role.Tease, true, out bool crawl);
            WaveManager.Plan fallback = waves.PlanLureDeadAhead(rec, crawl, rnd.Next);
            fallback.Lure = true;
            fallback.Sector = "FRONT";
            fallback.Role = Role.Tease.ToString();
            lastSector = Sector.Front;
            spawns++;
            sectorTally[(int)Sector.Front]++;
            lureTearing = true;
            Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: THE LURE tears in DEAD AHEAD (2.2 m, eye height): the lane planner " +
                      $"refused every lane — the 'Grab one.' moment happens anyway");
            StartCoroutine(Emerge(fallback, false));
        }
    }

    // brief 48: the front arc's lanes (degrees off the gaze): wide left, left, centre, right, wide right
    static readonly float[] Lanes = { -48f, -24f, 0f, 24f, 48f };
    static readonly int[] LaneOrder = { 0, 2, 3, 1, 4 };
    static readonly int[] LaneCycle = { 2, 0, 4, 1, 3, 2, 4, 0, 3, 1 };
    const float LaneHalfDeg = 9f, LaneMinM = 3f, LaneMaxM = 6f, LaneBeatS = 1.8f;
    float laneYaw = float.NaN;
    int lastLane = -1, laneStep;
    float nextPauseLog;
    float nextGateLog; // brief 75: the spawn-gate diagnostic throttle

    int NextLane()
    {
        int lane = LaneCycle[laneStep++ % LaneCycle.Length];
        if (lane == lastLane) lane = LaneCycle[laneStep++ % LaneCycle.Length];
        return lane;
    }

    Role PickRole(bool firstLure)
    {
        if (firstLure) return Role.Tease;
        if (Now == Phase.Tease && !teaseSpawned) return Role.Tease;
        // brief 53: the scene casts its creatures
        if (Now != Phase.Ready && Now != Phase.Tease)
            switch (Show)
            {
                case Scene.Swarm: return Role.Rusher;
                case Scene.Volley: return Role.Caster;
                case Scene.Ambush: return Role.Flanker;
                case Scene.SmugDuel: case Scene.Baron: return Role.Any;
            }
        // crawlers must crawl (the founder: "there is no crawling at all"): one spawn in four is a crawler body
        if (++sinceCrawler >= 4)
        {
            sinceCrawler = 0;
            return Role.Crawler;
        }
        if (Now == Phase.Climax)
        {
            Role[] mix = { Role.Rusher, Role.Flanker, Role.Caster };
            return mix[roleCycle++ % mix.Length];
        }
        return Role.Any;
    }

    Sector PickSector(Role role)
    {
        if (role == Role.Tease) return Sector.Front;
        if (role == Role.Flanker) return lastSector == Sector.Left ? Sector.Right : Sector.Left;
        float b = behindOn ? behindShare : 0f;
        // behind: at most one ghost back there at a time
        if (b > 0f && AnyBehind()) b = 0f;
        float sum = frontShare + flankShare + b;
        float u = rnd.Next() * sum;
        if (u < frontShare) return Sector.Front;
        if (u < frontShare + flankShare)
        {
            // never the same flank twice in a row
            Sector s = rnd.Next() < 0.5f ? Sector.Left : Sector.Right;
            if (s == lastSector) s = s == Sector.Left ? Sector.Right : Sector.Left;
            return s;
        }
        return Sector.Behind;
    }

    bool AnyBehind()
    {
        Vector3 fwd = Flat(factory.FrameForwardWorld);
        foreach (Ghost g in factory.Live)
            if (g.Alive && Mathf.Abs(Vector3.SignedAngle(fwd, Flat(g.transform.position - factory.HeadWorld), Vector3.up)) > flankOuterDeg) return true;
        return false;
    }

    void YawRange(Sector s, Role role, out float lo, out float hi)
    {
        if (!float.IsNaN(laneYaw))
        {
            lo = laneYaw - LaneHalfDeg;
            hi = laneYaw + LaneHalfDeg;
            return;
        }
        switch (s)
        {
            case Sector.Left: lo = -flankOuterDeg; hi = -frontHalfDeg; break;
            case Sector.Right: lo = frontHalfDeg; hi = flankOuterDeg; break;
            case Sector.Behind: lo = flankOuterDeg; hi = 360f - flankOuterDeg; break;
            default:
                if (role == Role.Tease) { lo = -10f; hi = 10f; } // dead ahead
                else { lo = -frontHalfDeg; hi = frontHalfDeg; }
                break;
        }
    }

    bool SpawnInSector(Role role, Sector sector)
    {
        YawRange(sector, role, out float lo, out float hi);
        bool lure = Now == Phase.Ready && role == Role.Tease; // brief 30: the one lure comes in and waves; the rest stalk
        Bestiary.Record rec = waves.PickRecord(role, lure, out bool crawl);
        bool sceneCast = Now != Phase.Ready && Now != Phase.Tease;
        if (sceneCast && Show == Scene.Baron && Forced != null) { rec = Forced; crawl = false; }
        else if (sceneCast && Show == Scene.SmugDuel) { rec = waves.PickDuelist(); crawl = false; }
        float minM = spawnFloorM;
        bool relaxed = false;
        float wantMin = float.IsNaN(laneYaw) ? spawnMinM : LaneMinM, wantMax = float.IsNaN(laneYaw) ? spawnMaxM : LaneMaxM; // brief 48: readable
        if (!waves.PlanDirected(rec, crawl, role, lo, hi, minM, wantMin, wantMax, noRoomDepthM, lastYaw, rnd.Next, out WaveManager.Plan plan))
        {
            // a small room: nothing in this sector is 2.5 m away. Closer (never in the face) beats no ghost at all.
            relaxed = true;
            minM = 1.6f;
            if (!waves.PlanDirected(rec, crawl, role, lo, hi, minM, wantMin, wantMax, noRoomDepthM, lastYaw, rnd.Next, out plan))
            {
                if (++noPoint > 6 && noPoint % 25 != 0) return false;
                Debug.Log($"[GOLIATH sector] no spawn point in the {sector.ToString().ToUpperInvariant()} sector ({lo:F0}..{hi:F0} deg) for " +
                          $"{(rec != null ? rec.name : crawl ? "the crawler" : "?")} (room {(factory.Room != null ? factory.Room.Source : "none")})");
                return false;
            }
        }
        plan.Lure = lure;
        plan.Sector = sector.ToString().ToUpperInvariant();
        plan.Role = role.ToString();
        lastSector = sector;
        lastYaw = plan.Yaw;
        spawns++;
        sectorTally[(int)sector]++;
        Debug.Log($"[GOLIATH sector] t={Time.unscaledTime:F2}: spawn #{spawns} {plan.Who}: {plan.Sector}{(float.IsNaN(laneYaw) ? "" : $" lane {laneYaw:+0;-0;0} deg")} ({plan.Yaw:F0} deg {(plan.Yaw < 0f ? "left" : "right")} of the gaze), " +
                  $"{plan.Dist:F1} m (wanted {plan.Wanted:F1}, room allows {plan.RoomM:F1}{(relaxed ? ", RELAXED to 1.6 m: no point 2.5 m out in this room" : "")}), " +
                  $"{plan.Kind}, role {plan.Role}, phase {Now}{(lure ? " (a lure)" : "")}; tally front {sectorTally[0]}, left {sectorTally[1]}, " +
                  $"right {sectorTally[2]}, behind {sectorTally[3]}{(behindOn ? "" : " (OFF)")}");
        if (lure) lureTearing = true;
        if (sceneCast) sceneSpawned++;
        StartCoroutine(Emerge(plan, role == Role.Tease && Now != Phase.Ready));
        return true;
    }

    IEnumerator Emerge(WaveManager.Plan plan, bool tease)
    {
        pending++;
        RealityTear tear = TearFor();
        Vector3 at = factory.Horde.TransformPoint(plan.TearAt);
        Vector3 face = plan.Kind.StartsWith("wall") ? factory.Horde.TransformDirection(plan.N) : Flat(factory.HeadWorld - at);
        float h = Mathf.Max(0.26f, 1.7f * factory.GhostHeightM * plan.SizeK);
        if (tear != null) tear.Play(at, face, h, tearS);
        if (factory.Voices != null) factory.Voices.Play(Sfx.Tear, at, 1f, Mathf.Lerp(0.9f, 1.1f, rnd.Next()));
        Debug.Log($"[GOLIATH tear] t={Time.unscaledTime:F2}: a seam opens at {at.ToString("F2")} ({plan.Kind}, {FlatDist(at, factory.HeadWorld):F1} m), " +
                  $"{h * 100f:F0} cm tall: {plan.Who} emerges in {tearS:F1} s");
        yield return new WaitForSeconds(tearS);
        while (GhostArgue.ConversationActive) yield return null;
        pending--;
        Ghost g = waves.ExecutePlan(plan);
        if (plan.Lure) lureTearing = false;
        if (tear != null) tear.Close(g != null);
        if (g == null)
        {
            Debug.Log($"[GOLIATH tear] t={Time.unscaledTime:F2}: the seam closes empty ({plan.Who} refused: {(AliveCount() >= populationCap ? "the cap" : "no room")})");
            yield break;
        }
        if (tease || plan.Role == "Tease") { teaseGhost = g; teaseSpawned = true; }
        else if (Now != Phase.Ready && Now != Phase.Tease)
        {
            sceneGhosts.Add(g);
            if (Show == Scene.SmugDuel || Show == Scene.Baron)
            {
                if (!g.Smug) g.MakeSmug(); // the roast is the fight
                duelist = g;
                Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: the {(Show == Scene.Baron ? "BONE BARON" : "SMUG DUEL")}: {g.name} steps out alone, smug (roast it, then kill it)");
            }
            SceneGhost?.Invoke(Show, g);
        }
        Debug.Log($"[GOLIATH tear] t={Time.unscaledTime:F2}: {g.name} EMERGES from the tear ({g.Where}); alive {AliveCount()}/{populationCap}");
    }

    RealityTear TearFor()
    {
        for (int i = 0; i < tears.Count; i++) if (!tears[i].Playing) return tears[i];
        if (tears.Count >= populationCap + 2 || factory.UnlitMaterial == null) return null;
        var t = RealityTear.Create(factory.UnlitMaterial, GetComponent<TrapCircle>());
        tears.Add(t);
        return t;
    }

    /// <summary>Brief 44, "the ghost should never block the user view": a free ghost (no token, not in the hand, not on a
    /// palm) inside the near-face cone is moved back out along the eye ray.</summary>
    void FaceGuard()
    {
        Vector3 eye = factory.HeadWorld;
        Vector3 fwd = factory.HeadForwardWorld;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || g.Held || g.Riding || g.Trapped || g.Entombed || g.Latched || g.Flying || g.Snapping || holders.Contains(g)) continue;
            Vector3 to = g.Centre - eye;
            float d = to.magnitude;
            if (d >= faceClearM || d < 1e-4f || Vector3.Angle(fwd, to) > faceConeDeg) continue;
            Vector3 push = to / d * Mathf.Min(faceClearM - d, 0.02f);
            g.Shove(push, "the face");
            if (Time.unscaledTime >= nextFaceLog)
            {
                nextFaceLog = Time.unscaledTime + 2f;
                Debug.Log($"[GOLIATH view] t={Time.unscaledTime:F2}: {g.name} was {d * 100f:F0} cm from the eye inside the {faceConeDeg:F0} deg view cone: moved back out (nothing blocks the view)");
            }
        }
    }

    static float FlatDist(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-8f ? v.normalized : Vector3.forward;
    }

    // ------------------------------------------------------------------------------------------ the soak

    /// <summary>Brief 44 soak evidence: the director's own summary line.</summary>
    public string Summary() =>
        $"phase {Now} (encounter {Encounter}), grants {grants}, returns {returns}, timeouts {timeouts}, max alive {maxAliveSeen}/{populationCap}, " +
        $"cap refusals {refusedCap}, spawns {spawns} (front {sectorTally[0]}, left {sectorTally[1]}, right {sectorTally[2]}, behind {sectorTally[3]}), " +
        $"air violations {AirViolations}";

    public int MaxAliveSeen => maxAliveSeen;
}

/// <summary>
/// Brief 44: the tear in reality every spawn plays before its ghost emerges (no ghost ever pops into view). Over
/// tearS: a hair-thin glowing seam draws itself (0-25%), splits open into a jagged dark lens with a hot rim and a
/// sickly halo (25-75%), mist curls out of it (Motes), it holds wide (75-100%); the ghost steps out and the seam
/// knits shut over 0.5 s. Faces the eye (on a wall: lies on the wall). Unlit, three layers: halo, rim, black core
/// (opaque black: a hole in the passthrough).
/// </summary>
public class RealityTear : MonoBehaviour
{
    Transform halo, rim, core;
    Material haloMat, rimMat, coreMat;
    Motes motes;
    float t = -1f, dur = 1.5f, closeT = -1f, h = 0.3f, mistAt;
    Vector3 facing = Vector3.forward;
    static Mesh lens;
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    /// <summary>Brief 65: the night's own colour — NightsManager sets it per night (the Drowned's tears run teal, the
    /// Burned's ember-orange...), so the horde's doorways tell you which night you're in before a single ghost speaks.</summary>
    public static Color Accent = new Color(0.35f, 0.9f, 0.55f); // the classic ectoplasm green until a night claims it

    public bool Playing => t >= 0f || closeT >= 0f;

    public static RealityTear Create(Material unlit, TrapCircle trap)
    {
        var go = new GameObject("Reality Tear");
        var rt = go.AddComponent<RealityTear>();
        rt.motes = trap != null ? trap.Motes : null;
        rt.haloMat = new Material(unlit) { renderQueue = 3050 };
        rt.rimMat = new Material(unlit) { renderQueue = 3051 };
        rt.coreMat = new Material(unlit) { renderQueue = 3052 };
        rt.halo = rt.Layer("halo", rt.haloMat, 0f);
        rt.rim = rt.Layer("rim", rt.rimMat, -0.001f);
        rt.core = rt.Layer("core", rt.coreMat, -0.002f);
        go.SetActive(false);
        return rt;
    }

    Transform Layer(string n, Material m, float z)
    {
        var go = new GameObject(n);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0f, z);
        go.AddComponent<MeshFilter>().sharedMesh = Lens();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go.transform;
    }

    /// <summary>A jagged vertical lens, unit tall (y -0.5..0.5) and unit wide at its belly: a fan from the centre,
    /// the outline torn (seeded jitter), so it reads as ripped, not as an ellipse.</summary>
    static Mesh Lens()
    {
        if (lens != null) return lens;
        const int n = 40;
        var v = new Vector3[n + 1];
        var tri = new int[n * 3];
        var r = new System.Random(4444);
        v[0] = Vector3.zero;
        for (int i = 0; i < n; i++)
        {
            float a = i / (float)n * Mathf.PI * 2f;
            float y = Mathf.Cos(a) * 0.5f;
            float w = Mathf.Sin(a) * 0.5f * Mathf.Pow(Mathf.Abs(Mathf.Sin(a)), 0.35f);
            float jag = 1f + ((float)r.NextDouble() - 0.5f) * 0.55f * Mathf.Abs(Mathf.Sin(a));
            v[i + 1] = new Vector3(w * jag, y, 0f);
            tri[i * 3] = 0;
            tri[i * 3 + 1] = i + 1;
            tri[i * 3 + 2] = (i + 1) % n + 1;
        }
        lens = new Mesh { name = "Reality Tear Lens", vertices = v, triangles = tri };
        lens.RecalculateBounds();
        return lens;
    }

    /// <summary>at: world, the seam's centre at the spawn point; face: the direction it faces (toward the eye, or the wall's normal).</summary>
    public void Play(Vector3 at, Vector3 face, float height, float seconds)
    {
        h = height;
        dur = Mathf.Max(seconds, 0.3f);
        t = 0f;
        closeT = -1f;
        facing = face.sqrMagnitude > 1e-6f ? face.normalized : Vector3.forward;
        // the lens stands on the spawn point: its foot just under it, so the ghost steps out of its belly
        transform.SetPositionAndRotation(at + Vector3.up * (h * 0.42f) + facing * 0.01f, Quaternion.LookRotation(-facing, Vector3.up));
        gameObject.SetActive(true);
        Paint(0f, 0f);
    }

    public void Close(bool emerged)
    {
        if (t < 0f) return;
        t = -1f;
        closeT = 0f;
        if (emerged && motes != null)
            for (int i = 0; i < 18; i++) Mist(1.6f);
    }

    void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (t >= 0f)
        {
            t += dt;
            float k = Mathf.Clamp01(t / dur);
            float seam = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k / 0.25f));         // the line draws itself
            float open = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k - 0.25f) / 0.5f)); // then splits
            float breathe = 1f + 0.06f * Mathf.Sin(t * 17f) * open;
            Shape(seam, (0.012f + 0.33f * open) * breathe);
            Paint(seam, open);
            if (open > 0.05f && Time.time >= mistAt)
            {
                mistAt = Time.time + 0.035f;
                Mist(open);
            }
            return;
        }
        if (closeT < 0f) return;
        closeT += dt;
        float c = Mathf.Clamp01(closeT / 0.5f);
        Shape(1f - 0.3f * c, Mathf.Lerp(0.33f, 0.004f, Mathf.SmoothStep(0f, 1f, c)));
        Paint(1f - c, 1f - c);
        if (c >= 1f)
        {
            closeT = -1f;
            gameObject.SetActive(false);
        }
    }

    void Shape(float lenK, float widthK)
    {
        float hh = h * Mathf.Max(lenK, 0.02f);
        float w = h * widthK;
        core.localScale = new Vector3(w * 0.78f, hh * 0.94f, 1f);
        rim.localScale = new Vector3(w * 0.78f + h * 0.03f, hh * 0.97f + h * 0.02f, 1f);
        halo.localScale = new Vector3(w * 1.6f + h * 0.12f, hh * 1.12f + h * 0.06f, 1f);
    }

    void Paint(float seam, float open)
    {
        float flicker = 0.85f + 0.15f * Mathf.Sin(Time.time * 31f) * Mathf.Sin(Time.time * 7.3f);
        Color rim = Color.Lerp(Accent, Color.white, 0.7f); // the rim is the night's colour lit from inside
        haloMat.SetColor(BaseColorId, new Color(Accent.r, Accent.g, Accent.b, 0.32f * seam * flicker));       // the night's halo
        rimMat.SetColor(BaseColorId, new Color(rim.r, rim.g, rim.b, Mathf.Clamp01(seam * (0.75f + 0.25f * flicker))));
        coreMat.SetColor(BaseColorId, new Color(0f, 0f, 0f, Mathf.Clamp01(open * 1.4f)));            // the hole: opaque black
    }

    void Mist(float k)
    {
        if (motes == null) return;
        Vector3 out_ = facing;
        Vector3 side = Vector3.Cross(Vector3.up, out_).normalized;
        Vector3 p = transform.position + Vector3.up * (UnityEngine.Random.Range(-0.4f, 0.4f) * h) + side * (UnityEngine.Random.Range(-0.08f, 0.08f) * h);
        Vector3 v = out_ * UnityEngine.Random.Range(0.05f, 0.16f) + side * UnityEngine.Random.Range(-0.06f, 0.06f) + Vector3.up * UnityEngine.Random.Range(0.01f, 0.06f);
        motes.Emit(p, v * k, new Color(0.7f, 0.95f, 0.8f, 0.55f), UnityEngine.Random.Range(0.006f, 0.016f) * Mathf.Max(h / 0.3f, 0.6f),
                   UnityEngine.Random.Range(0.6f, 1.3f), -0.02f, 1.2f);
    }
}
