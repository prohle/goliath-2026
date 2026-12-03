using System.Collections.Generic;
using System.Text;
using UnityEngine;
using Scene = CombatDirector.Scene;

/// <summary>
/// Brief 53, the live LLM Director (the founder: "an llm that is live at play time to know how to keep the user engage").
/// The on-device Qwen that argues in the hand also runs the show: every askEveryS (20 s) of play it reads a compact
/// game-state line (seconds since the last kill, head motion, live ghosts, the recent kill verbs, attacks taken, the kill
/// streak, the last scene) and picks the NEXT SCENE from a fixed palette (troop / swarm / volley / smugduel / breather /
/// ambush) with one line of why. Structured choice only: the reply is parsed for a palette word; the execution is
/// CombatDirector's deterministic machinery (tokens, sectors, phases). The LLM never generates gameplay.
/// - Its own KV slot (LocalAI.DirectorSlot, 2): the persona is read once; the hands' conversations keep slots 0 and 1.
/// - Never in the way: it asks only while nobody is held (a held ghost's reply always comes first) and the brain thread
///   is idle; otherwise, or with no model, or on an unparseable reply, the same rules as the prompt decide (logged "rules").
/// - Story mode (StoryMode.Active) overrides it: the story picks its scenes.
/// Logged as "[GOLIATH director] state ... -> chose X: reason (llm|rules ...)".
/// </summary>
public class ShowRunner : MonoBehaviour
{
    [SerializeField] float askEveryS = 20f;
    [SerializeField] int maxTokens = 28;
    [SerializeField] float temperature = 0.5f;

    static readonly List<(float t, string verb)> verbs = new List<(float, string)>();
    static float lastKillAt = -1f;
    static readonly List<float> killTimes = new List<float>();

    /// <summary>GameManager: n ghosts died to verb (throw, slap, fist, crush).</summary>
    public static void NoteKill(string verb, int n)
    {
        float now = Time.unscaledTime;
        lastKillAt = now;
        for (int i = 0; i < n; i++) killTimes.Add(now);
        verbs.Add((now, verb));
        if (verbs.Count > 8) verbs.RemoveAt(0);
        while (killTimes.Count > 0 && now - killTimes[0] > 60f) killTimes.RemoveAt(0);
    }

    LocalAI ai;
    GhostArgue argue;
    GameManager game;
    CombatDirector director;
    float nextAsk = 20f;
    bool personaAsked, personaReady;
    bool asking;
    Scene pick = Scene.Troop;
    string pickWhy;
    bool havePick;
    Scene last = Scene.Troop;
    int decisions, llmDecisions;
    // head motion (degrees per second, smoothed over the window)
    Quaternion lastHead;
    bool haveHead;
    float headDegAcc, headT;
    readonly List<(float t, int attacks)> attackMarks = new List<(float, int)>();

    const int TroopEvery = 2;
    int sinceTroop;

    public int Decisions => decisions;
    public int LlmDecisions => llmDecisions;

    void Start()
    {
        ai = GetComponent<LocalAI>();
        argue = GetComponent<GhostArgue>();
        game = GetComponent<GameManager>();
        director = GetComponent<CombatDirector>();
        Debug.Log($"[GOLIATH director] the show-runner is up: every {askEveryS:F0} s of play the on-device LLM picks the next scene " +
                  "(troop / swarm / volley / smugduel / breather / ambush); the rules decide when the brain is busy or absent");
    }

    // ---------------------------------------------------------------- what the Director asks for

    /// <summary>The show's opening scene: the troop (the money shot), or the story's.</summary>
    public Scene First(out string why)
    {
        if (StoryMode.Active && StoryMode.Instance != null) return StoryMode.Instance.NextScene(out why);
        why = "the troop opens the show";
        last = Scene.Troop;
        sinceTroop = 0;
        return Scene.Troop;
    }

    /// <summary>The next scene: the story's, then the night's demand (brief 64: a boss duel outranks the LLM), else the LLM's latest pick, else the rules on the state right now.</summary>
    public Scene Next(out string why)
    {
        if (StoryMode.Active && StoryMode.Instance != null) return StoryMode.Instance.NextScene(out why);
        if (NightsManager.Instance != null && NightsManager.Instance.RequestScene(out Scene demanded, out why))
        {
            last = demanded;
            return demanded;
        }
        Scene s;
        if (havePick && pick != last)
        {
            s = pick;
            why = pickWhy;
            havePick = false;
        }
        else
        {
            string st = State(out Facts f);
            s = Rules(f, out string r);
            why = $"rules: {r}";
            decisions++;
            Debug.Log($"[GOLIATH director] state {st} -> chose {Word(s)}: {r} (rules: {(havePick ? "the LLM repeated the last scene" : "no fresh LLM pick")})");
            havePick = false;
        }
        // Brief 57 (the founder: "the llm does not bring about any troup"): the troop is the showpiece. It opens the show,
        // and whatever the LLM or the rules pick, it comes back after at most two other scenes (never against a pressured
        // player: the breather keeps its place).
        if (s != Scene.Troop && s != Scene.Breather && sinceTroop >= TroopEvery)
        {
            Debug.Log($"[GOLIATH director] t={Time.unscaledTime:F2}: the TROOP is due ({sinceTroop} scenes without one): it replaces {Word(s)} ({why})");
            why = $"the troop is due ({sinceTroop} scenes without the showpiece; was: {why})";
            s = Scene.Troop;
        }
        sinceTroop = s == Scene.Troop ? 0 : sinceTroop + 1;
        last = s;
        return s;
    }

    // ---------------------------------------------------------------- the state

    struct Facts
    {
        public float SinceKill, HeadDegS;
        public int Alive, Hits30, Streak20;
        public string Verbs;
    }

    string State(out Facts f)
    {
        float now = Time.unscaledTime;
        f = new Facts
        {
            SinceKill = lastKillAt < 0f ? (game != null ? game.PlayedS : 0f) : now - lastKillAt,
            HeadDegS = headT > 0.5f ? headDegAcc / headT : 0f,
            Alive = director != null ? director.AliveCount() : 0,
        };
        int attacksNow = game != null ? game.Attacks : 0;
        int then = attacksNow;
        foreach (var m in attackMarks) if (now - m.t <= 30f) { then = m.attacks; break; }
        f.Hits30 = Mathf.Max(0, attacksNow - then);
        int streak = 0;
        foreach (float k in killTimes) if (now - k <= 20f) streak++;
        f.Streak20 = streak;
        var sb = new StringBuilder();
        for (int i = verbs.Count - 1, n = 0; i >= 0 && n < 4; i--)
        {
            if (now - verbs[i].t > 40f) break;
            sb.Append(n++ > 0 ? "," : "").Append(verbs[i].verb);
        }
        f.Verbs = sb.Length > 0 ? sb.ToString() : "none";
        string idle = f.SinceKill > 25f && f.HeadDegS < 12f ? "idle" : f.HeadDegS > 45f ? "searching" : "active";
        return $"[since_kill={f.SinceKill:F0}s head={f.HeadDegS:F0}deg/s ({idle}) alive={f.Alive} verbs={f.Verbs} hits_taken_30s={f.Hits30} kills_20s={f.Streak20} last={Word(last)}]";
    }

    /// <summary>The prompt's own rules, deterministic: what decides when the LLM cannot.</summary>
    Scene Rules(Facts f, out string why)
    {
        Scene s;
        if (f.Hits30 >= 3 || f.Alive >= 6) { s = Scene.Breather; why = $"pressured ({f.Hits30} hits, {f.Alive} alive): a breather"; }
        else if (f.Streak20 >= 4) { s = Scene.SmugDuel; why = $"{f.Streak20} kills in 20 s: a smug duel to humble them"; }
        else if (f.SinceKill > 25f) { s = last == Scene.Troop ? Scene.Ambush : Scene.Troop; why = $"bored ({f.SinceKill:F0} s without a kill): spectacle"; }
        else
        {
            Scene[] cycle = { Scene.Swarm, Scene.Volley, Scene.Troop, Scene.Ambush };
            s = cycle[decisions % cycle.Length];
            why = "steady play: vary the threat";
        }
        if (s == last) { s = s == Scene.Troop ? Scene.Swarm : Scene.Troop; why += " (never the same scene twice)"; }
        return s;
    }

    // ---------------------------------------------------------------- the LLM

    const string Persona =
        "<|im_start|>system\nYou are the show-runner of GOLIATH, a horror game: the player is a giant who kills small ghosts with bare hands. " +
        "Every 20 seconds you choose the NEXT SCENE to keep the player engaged. The palette:\n" +
        "troop - a column of 8 to 12 dead marching in file with drums (spectacle)\n" +
        "swarm - six fast rushers at once (pressure)\n" +
        "volley - archers shooting from range (make them move)\n" +
        "smugduel - one smug ghost that must be roasted first (a duel of wits)\n" +
        "breather - a quiet beat, two stalkers (recovery)\n" +
        "ambush - ghosts from the side arches (surprise)\n" +
        "Rules: the troop is the showpiece: choose troop whenever the last scene was not troop, unless the player is pressured. " +
        "A bored or idle player gets spectacle (troop or ambush). A pressured player (hits taken, many alive) gets a breather. " +
        "A victorious streak gets a smugduel. Never repeat the last scene. " +
        "Answer with exactly one line: <scene> - <why, under 12 words>.<|im_end|>\n" +
        "<|im_start|>user\n[since_kill=41s head=6deg/s (idle) alive=1 verbs=none hits_taken_30s=0 kills_20s=0 last=volley]<|im_end|>\n" +
        "<|im_start|>assistant\ntroop - idle for 41 s, a marching column wakes them<|im_end|>\n" +
        "<|im_start|>user\n[since_kill=3s head=60deg/s (searching) alive=6 verbs=slap,slap,throw hits_taken_30s=4 kills_20s=2 last=swarm]<|im_end|>\n" +
        "<|im_start|>assistant\nbreather - four hits in 30 s, let them breathe<|im_end|>\n";

    void Update()
    {
        // head motion, accumulated over the ask window
        Camera eye = Camera.main;
        if (eye != null)
        {
            Quaternion q = eye.transform.rotation;
            if (haveHead) headDegAcc += Quaternion.Angle(lastHead, q);
            lastHead = q;
            haveHead = true;
            headT += Time.unscaledDeltaTime;
        }
        float now = Time.unscaledTime;
        if (game != null && (attackMarks.Count == 0 || now - attackMarks[attackMarks.Count - 1].t >= 5f))
        {
            attackMarks.Add((now, game.Attacks));
            while (attackMarks.Count > 0 && now - attackMarks[0].t > 35f) attackMarks.RemoveAt(0);
        }
        if (ai != null && ai.BrainReady && !personaAsked)
        {
            personaAsked = true;
            ai.Prefix(LocalAI.DirectorSlot, Persona, (n, ms) =>
            {
                personaReady = n > 0;
                Debug.Log($"[GOLIATH director] the show-runner's persona in brain slot {LocalAI.DirectorSlot}: {(n > 0 ? n + " tokens" : "FAILED " + n)}, read in {ms:F0} ms");
            });
        }
        if (game == null || !game.IsPlaying || StoryMode.Active || now < nextAsk) return;
        nextAsk = now + askEveryS;
        string state = State(out Facts f);
        headDegAcc = 0f;
        headT = 0f;
        bool canAsk = ai != null && ai.BrainReady && personaReady && !asking && (argue == null || !argue.Busy) && ai.BrainBacklog == 0;
        if (!canAsk)
        {
            pick = Rules(f, out string r);
            pickWhy = "rules: " + r;
            havePick = true;
            decisions++;
            string because = ai == null || !ai.BrainReady ? "no LLM on this build" : !personaReady ? "the persona is still loading" : argue != null && argue.Busy ? "a ghost is in the hand: its reply comes first" : "the brain is busy";
            Debug.Log($"[GOLIATH director] state {state} -> chose {Word(pick)}: {r} (rules: {because})");
            return;
        }
        asking = true;
        float asked = Time.realtimeSinceStartup;
        string turns = "<|im_start|>user\n" + state + "<|im_end|>\n<|im_start|>assistant\n";
        ai.Reply(LocalAI.DirectorSlot, null, turns, maxTokens, temperature, _ => { }, (text, tokens, first, total, ok) =>
        {
            asking = false;
            decisions++;
            if (!ok || string.IsNullOrEmpty(text) || !Parse(text, out Scene s, out string why))
            {
                pick = Rules(f, out string r);
                pickWhy = "rules: " + r;
                havePick = true;
                string what = ok ? "answered '" + Clean(text) + "', no palette word" : "was cut off by a held ghost";
                Debug.Log($"[GOLIATH director] state {state} -> chose {Word(pick)}: {r} (rules: the LLM {what})");
                return;
            }
            llmDecisions++;
            pick = s;
            pickWhy = "llm: " + why;
            havePick = true;
            Debug.Log($"[GOLIATH director] state {state} -> chose {Word(s)}: {why} (llm, on-device {ai.BrainModel}, {tokens} tokens, first {first:F0} ms, total {total:F0} ms; " +
                      $"{llmDecisions} of {decisions} decisions by the LLM; it plays after the current scene)");
        });
    }

    static string Clean(string t) => (t ?? "").Replace("\n", " ").Trim();

    /// <summary>The first palette word in the reply is the scene; whatever follows the dash is the reason.</summary>
    static bool Parse(string text, out Scene s, out string why)
    {
        string t = Clean(text);
        string low = t.ToLowerInvariant();
        s = Scene.Troop;
        why = "";
        int best = int.MaxValue;
        foreach (var (word, scene) in Palette)
        {
            int i = low.IndexOf(word, System.StringComparison.Ordinal);
            if (i >= 0 && i < best) { best = i; s = scene; }
        }
        if (best == int.MaxValue) return false;
        int dash = t.IndexOfAny(new[] { '-', ':', '\u2014' }, best);
        why = dash >= 0 ? t.Substring(dash + 1).Trim() : t;
        if (why.Length > 120) why = why.Substring(0, 120);
        if (why.Length == 0) why = "(no reason given)";
        return true;
    }

    static readonly (string, Scene)[] Palette =
    {
        ("troop", Scene.Troop), ("swarm", Scene.Swarm), ("volley", Scene.Volley), ("smug", Scene.SmugDuel),
        ("breather", Scene.Breather), ("breath", Scene.Breather), ("ambush", Scene.Ambush),
    };

    static string Word(Scene s) => s == Scene.SmugDuel ? "smugduel" : s.ToString().ToLowerInvariant();
}
