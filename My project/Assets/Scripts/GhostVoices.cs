using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>What a ghost says. Plea has variants (help, beg, sob, whimper, a name called).</summary>
public enum VoiceKind : byte { Mutter, Moan, Spotted, Scream, Trapped, Burst, Death, Shriek, Plea }

/// <summary>Sounds that are not a ghost's voice: the seal's chime, the bubble's pop, a bang on the shell,
/// dirt sliding, the grave closing.</summary>
public enum Sfx : byte { Chime, Pop, Bang, Dirt, Thump, Boing, Squeak, Snicker, Cackle, Creak, Whoosh, Scuff, Squelch, Clatter, BatSqueak, Tear }

/// <summary>
/// Brief 27, the defect "none of them has made noise yet". Every ghost speaks, non-verbally and in 3D.
/// No files: at boot every clip is synthesised into an AudioClip (a formant voice: a Rosenberg glottal
/// pulse plus breath noise through three cascaded formant resonators, phoneme by phoneme, then the
/// theme's texture, drive, lowpass and a Schroeder room) over a few frames with a per-frame budget. The
/// voice of a creature = its theme's timbre (THE table below, one row per bestiary theme) at a pitch from
/// its size (small = higher) and id. States: idle mutter, march moan, spotted-you intake, held scream,
/// trapped rattle, kill burst, death gurgle, repelled shriek, and the pleas (help, begging, sobbing,
/// whimpering, a name called into the dark) that the director spreads across the room, favouring ghosts
/// out of view so a cry makes you turn. A hard budget: maxVoices sources, a request steals only a farther,
/// lower one; 100 ghosts never all talk. Logged as "[GOLIATH voice]".
/// </summary>
[RequireComponent(typeof(GhostFactory))]
public class GhostVoices : MonoBehaviour
{
    [Header("Budget (brief 38: the conductor caps the room at 2-3 voices, nearest first)")]
    [SerializeField] int maxVoices = 2;
    [SerializeField] int maxMoans = 2;
    [SerializeField] int maxPleas = 2;
    [SerializeField] int sfxSources = 4;
    [Header("Mix (brief 36: the founder heard nothing. Voices are the game's soul: loud, and carried across the room)")]
    [SerializeField] float master = 0.7f; // brief 36 measured: at 1.0 the ear's mix hit 0 dBFS (+1.6 dB peaks) with two voices

    /// <summary>Brief 43: the voices' master gain (logged by the audio watch; -e goliath_master overrides it, the bisect).</summary>
    public float Master { get => master; set => master = Mathf.Clamp(value, 0f, 1.5f); }
    /// <summary>Brief 43: voice slots sounding now.</summary>
    public int Sounding => Count(null, Time.unscaledTime);
    public bool Speaking
    {
        get {
            float now = Time.unscaledTime;
            foreach (var slot in slots)
                if (slot.Prio == SpeechPrio && slot.EndAt > now && slot.Src.isPlaying) return true;
            return false;
        }
    }
    [SerializeField] float maxDistanceM = 8f;
    [Header("The director (brief 36: one ambient voice at a time, nearest first, never 10 s of silence)")]
    [Tooltip("Seconds between the end of one ambient line and the next (random in the range).")]
    [SerializeField] Vector2 ambientGapS = new Vector2(1.2f, 3.5f); // brief 38: quiet seconds between lines
    [Tooltip("No voice for this long with ghosts alive: the nearest one says something, rest or no rest.")]
    [SerializeField] float silenceMaxS = 6f;
    [Tooltip("Share of ambient lines that are pleas from farther / out-of-view ghosts (the cry that makes you turn).")]
    [SerializeField] float pleaShare = 0.35f;
    [Tooltip("A ghost speaks again only this long after its last line (events like screams excepted).")]
    [SerializeField] float ambientRestS = 6f;
    [Tooltip("Brief 38: a ghost repeats the same state's cry at most once in this many seconds (random in the range, per cry).")]
    [SerializeField] Vector2 stateRestS = new Vector2(6f, 10f);
    [Header("Synthesis")]
    [SerializeField] int sampleRate = 24000;
    [SerializeField] float buildBudgetMs = 3f;
    [Tooltip("Every spawn is logged for the first this many voices, then a summary every summaryEveryS.")]
    [SerializeField] int logFirst = 40;
    [SerializeField] float summaryEveryS = 10f;

    public const int PleaVariants = 5;
    static readonly string[] PleaNames = { "help", "beg", "sob", "whimper", "call" };
    static readonly float[] KindPrio = { 1f, 2f, 5f, 8f, 6f, 10f, 9f, 7f, 4f };
    static readonly float[] KindGain = { 0.85f, 0.9f, 0.9f, 1f, 0.95f, 1f, 1f, 1f, 1f };
    // Brief 36: the near distance (full volume inside it), metres. The logarithmic rolloff is near/distance past
    // it, so a 1.2 m near distance plays a ghost at 2 m at -4.4 dB and at 3 m at -8 dB: nothing dies before 3 m.
    static readonly float[] KindNearM = { 1.1f, 1.2f, 1.2f, 1.2f, 1.2f, 1.2f, 1.2f, 1.3f, 1.6f };
    // Brief 36: every clip is levelled to this RMS (about -13 dBFS) under a soft limiter: a whisper-hiss theme
    // must be as present as a boom.
    const float TargetRms = 0.30f;

    /// <summary>
    /// THE archetype-to-timbre table (one row per bestiary theme). f0: the theme's speaking pitch, Hz.
    /// formantK scales the vocal tract (under 1 = a bigger, darker throat). breath: whisper share. fry:
    /// vocal-fry rattle (irregular, skipped pulses). gurgle: wet bubbles through the voice. crackle: dry
    /// pops. chatter: teeth. stutter: the voice chopping out. ring: a metallic ring-mod. sub: an octave
    /// under (hollow). lowpassHz: muffling. reverb: how far into the dark it sounds. trem: shiver rate and
    /// depth. drive: strain.
    /// </summary>
    struct Timbre
    {
        public string Theme;
        public float F0, FormantK, Breath, Fry, Gurgle, Crackle, Chatter, Stutter, Ring, Sub, LowpassHz, Reverb, TremHz, TremDepth, Drive;
    }

    static readonly Timbre[] Timbres =
    {
        //                                   f0   fK    brth  fry   gurg  crak  chat  stut  ring  sub   lp     verb  tHz  tDep  drive
        T("The Drowned",                    118, 0.90f, 0.30f, 0.15f, 0.85f, 0f,   0f,   0f,   0f,   0.15f, 1700f, 0.40f, 4f,  0.10f, 0.15f), // wet gurgle, underwater
        T("The Hanged",                     128, 1.05f, 0.30f, 0.85f, 0f,    0.10f, 0f,  0.10f, 0f,  0f,    3600f, 0.22f, 0f,  0f,    0.45f), // dry rattle, a crushed throat
        T("The Plague-Dead",                114, 0.95f, 0.45f, 0.35f, 0.40f, 0.10f, 0f,  0f,   0f,   0f,    2600f, 0.30f, 3f,  0.10f, 0.30f), // a wet cough in the chest
        T("The Dismembered",                124, 1.00f, 0.30f, 0.30f, 0.20f, 0f,   0f,   0.60f, 0f,  0f,    3200f, 0.30f, 0f,  0f,    0.35f), // broken, chopping out
        T("The Buried Alive",               130, 1.00f, 0.40f, 0.25f, 0f,    0.20f, 0f,  0.15f, 0f,  0f,    850f,  0.12f, 9f,  0.30f, 0.30f), // muffled under earth, panicked
        T("The Burned",                     150, 1.05f, 0.50f, 0.30f, 0f,    0.75f, 0f,  0f,   0f,   0f,    4500f, 0.20f, 0f,  0f,    0.55f), // crackling, strained
        T("The Starved",                    140, 1.05f, 0.92f, 0.10f, 0f,    0f,   0f,   0f,   0f,   0f,    6000f, 0.48f, 0f,  0f,    0.05f), // a whisper hiss, no breath left
        T("The Anatomised",                 134, 1.00f, 0.35f, 0.20f, 0.20f, 0f,   0f,   0f,   0.35f, 0f,   3800f, 0.42f, 5f,  0.20f, 0.20f), // clinical, metallic, tremor
        T("The Frozen",                     162, 1.08f, 0.50f, 0.10f, 0f,    0f,   0.70f, 0f,  0f,   0f,    5200f, 0.50f, 11f, 0.25f, 0.10f), // chattering, shivering, thin
        T("The Grand Dead",                 72,  0.85f, 0.20f, 0.20f, 0f,    0f,   0f,   0f,   0f,   0.75f, 2200f, 0.72f, 0f,  0f,    0.20f), // a hollow boom in a crypt
    };

    static Timbre T(string theme, float f0, float fk, float breath, float fry, float gurgle, float crackle, float chatter,
                    float stutter, float ring, float sub, float lp, float reverb, float tremHz, float tremDepth, float drive) =>
        new Timbre { Theme = theme, F0 = f0, FormantK = fk, Breath = breath, Fry = fry, Gurgle = gurgle, Crackle = crackle,
                     Chatter = chatter, Stutter = stutter, Ring = ring, Sub = sub, LowpassHz = lp, Reverb = reverb,
                     TremHz = tremHz, TremDepth = tremDepth, Drive = drive };

    class Slot
    {
        public AudioSource Src;
        public AudioLowPassFilter Lp;
        public AudioHighPassFilter Hp;       // brief 38: the ghost's body (thin child, full giant)
        public AudioDistortionFilter Rasp;   // brief 38: its rattle / vocal fry
        public AudioChorusFilter Wobble;     // brief 38: its wobble and breath
        public AudioEchoFilter Echo;         // brief 70: the resonance — the cave it speaks from
        public float SigLowpassHz = 22000f;
        public Ghost G;
        public VoiceKind Kind;
        public int Variant;
        public float Prio;
        public float EndAt;
        public bool HasNext;
        public VoiceKind Next;
    }

    GhostFactory factory;
    FlickRecognizer recognizer;
    readonly List<Slot> slots = new List<Slot>();
    readonly List<AudioSource> sfx = new List<AudioSource>();
    AudioClip[,,] clips;     // [theme, kind, phrase] (kind Plea unused); brief 38: a bank of phrase shapes per state
    AudioClip[,] pleas;      // [theme, variant]
    AudioClip[] sfxClips;
    bool built;
    int clipCount;
    long samples;
    float nextSummary, nextScale;
    float roomK = 1f;
    int logged;
    readonly int[] played = new int[9];
    readonly int[] refused = new int[9];
    int peak;
    readonly List<Ghost> cand = new List<Ghost>();
    readonly List<float> candW = new List<float>();

    public bool Built => built;
    Coroutine bankRoutine;
    bool rebuildBankPending;
    public void RestoreGeneratedAudio() => rebuildBankPending = true;

    void RebuildGeneratedBank()
    {
        rebuildBankPending = false;
        if (bankRoutine != null) StopCoroutine(bankRoutine);
        foreach (var slot in slots) {
            slot.Src.Stop(); slot.Src.clip = null; slot.EndAt = -1f; slot.HasNext = false;
        }
        foreach (var source in sfx) { source.Stop(); source.clip = null; }
        foreach (var source in squeakSrc) if (source != null) { source.Stop(); source.clip = null; }
        foreach (var clip in clips) if (clip != null) Destroy(clip);
        foreach (var clip in pleas) if (clip != null) Destroy(clip);
        foreach (var clip in sfxClips) if (clip != null) Destroy(clip);
        clips = new AudioClip[Timbres.Length, 9, MaxPhrases];
        pleas = new AudioClip[Timbres.Length, PleaVariants];
        sfxClips = new AudioClip[SfxCount];
        built = false;
        bankRoutine = StartCoroutine(Build());
    }

    void Awake()
    {
        factory = GetComponent<GhostFactory>();
        recognizer = GetComponent<FlickRecognizer>();
        clips = new AudioClip[Timbres.Length, 9, MaxPhrases];
        pleas = new AudioClip[Timbres.Length, PleaVariants];
        sfxClips = new AudioClip[SfxCount];
        Transform root = new GameObject("Voices").transform;
        for (int i = 0; i < maxVoices; i++)
        {
            var go = new GameObject("Voice " + i);
            go.transform.SetParent(root, false);
            var s = go.AddComponent<AudioSource>();
            Spatial(s);
            var lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 22000f;
            lp.enabled = false;
            var hp = go.AddComponent<AudioHighPassFilter>();
            hp.cutoffFrequency = 10f;
            hp.enabled = false;
            var rasp = go.AddComponent<AudioDistortionFilter>();
            rasp.distortionLevel = 0f;
            rasp.enabled = false;
            var wob = go.AddComponent<AudioChorusFilter>();
            wob.enabled = false;
            // brief 70 (the founder: "the voice is not scary enough, does not sound like ghosts, resonating"):
            // every voice slot carries an echo — the ghost's speech RESONATES off walls that are not there.
            var echo = go.AddComponent<AudioEchoFilter>();
            echo.enabled = false;
            slots.Add(new Slot { Src = s, Lp = lp, Hp = hp, Rasp = rasp, Wobble = wob, Echo = echo, EndAt = -1f });
        }
        for (int i = 0; i < sfxSources; i++)
        {
            var go = new GameObject("Sfx " + i);
            go.transform.SetParent(root, false);
            var s = go.AddComponent<AudioSource>();
            Spatial(s);
            sfx.Add(s);
        }
        for (int i = 0; i < squeakSrc.Length; i++)
        {
            var go = new GameObject("Squeeze " + i);
            go.transform.SetParent(root, false);
            var s = go.AddComponent<AudioSource>();
            Spatial(s);
            s.loop = true;
            s.minDistance = 0.6f;
            squeakSrc[i] = s;
        }
    }

    public static readonly int SfxCount = System.Enum.GetValues(typeof(Sfx)).Length;
    readonly AudioSource[] squeakSrc = new AudioSource[2];

    /// <summary>Brief 29, the tactile squash: the live squeak/groan of a squeezed ghost, its pitch and loudness
    /// rising with the pressure (small ghosts higher). Under 5% pressure it is quiet.</summary>
    public void SqueezeTone(int hand, Vector3 at, float pressure, float pitchK)
    {
        if (hand < 0 || hand >= squeakSrc.Length) return;
        AudioSource s = squeakSrc[hand];
        AudioClip c = sfxClips != null ? sfxClips[(int)Sfx.Squeak] : null;
        if (pressure < 0.05f || c == null)
        {
            if (s.isPlaying) s.Stop();
            return;
        }
        if (s.clip != c) s.clip = c;
        s.transform.position = at;
        s.pitch = pitchK * (0.75f + 1.1f * pressure);
        s.volume = Mathf.Clamp01((0.12f + 0.6f * pressure) * master);
        if (!s.isPlaying) s.Play();
    }

    /// <summary>Brief 34: speech only in the hand. Dropped, it stops mid-word (its last words, burst and death, play on).</summary>
    public void Silence(Ghost g)
    {
        for (int i = 0; i < slots.Count; i++)
        {
            Slot sl = slots[i];
            if (sl.G != g || sl.EndAt <= Time.unscaledTime || sl.Kind == VoiceKind.Burst || sl.Kind == VoiceKind.Death) continue;
            sl.Src.Stop();
            sl.EndAt = -1f;
            sl.HasNext = false;
        }
        for (int i = 0; i < squeakSrc.Length; i++) if (squeakSrc[i].isPlaying) squeakSrc[i].Stop();
    }

    /// <summary>Brief 28: the local AI's spoken sentence (piper) out of held ghost g, through its own voice slot
    /// and signature (throat, body, rattle, wobble) at pitch. Over its cries (it steals its own slot, else
    /// the farthest, lowest one); Silence(g) cuts it like any speech (the squish squeak overrides the voice).
    /// Returns the source, null when g or the clip is missing.</summary>
    public AudioSource Speech(Ghost g, AudioClip clip, float pitch)
    {
        if (g == null || clip == null || slots.Count == 0) return null;
        float now = Time.unscaledTime;
        Vector3 eye = factory.HeadWorld;
        Slot pick = null;
        for (int i = 0; i < slots.Count; i++)
            if (slots[i].G == g && slots[i].EndAt > now) pick = slots[i];
        if (pick == null)
        {
            float worst = float.PositiveInfinity;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot sl = slots[i];
                if (sl.EndAt <= now) { pick = sl; break; }
                float ss = sl.Prio - 0.6f * Vector3.Distance(sl.Src.transform.position, eye);
                if (ss < worst) { worst = ss; pick = sl; }
            }
        }
        Play(pick, g, VoiceKind.Scream, 0, clip, now);
        pick.Prio = SpeechPrio;
        pitch = 1f;
        pick.Src.pitch = pitch;
        pick.Src.spatialBlend = 0f; // Spoken replies stay as audible as the intro at every gameplay distance.
        pick.Src.volume = Mathf.Clamp01(SpeechGain * master);
        // Brief 81 (the founder: "the voice of the ghost is not clear"): Play dressed the TTS clip in the
        // full voice signature — the theme's throat lowpass (as deep as 850 Hz for the Buried Alive), the
        // rattle distortion and the heavy chorus wobble — which is the costume for the SYNTHETIC cries; on
        // clean TTS speech it smears every consonant into mud. Speech keeps the ghost's character in the
        // RESONANCE (the echo, the founder's "resonating" ask) and the pitch playback only: clear first,
        // haunted second. SigLowpassHz is set so Update's Muffle keeps the lowpass off unless the ghost is
        // truly trapped or entombed.
        pick.SigLowpassHz = 22000f;
        pick.Lp.enabled = false;
        pick.Lp.cutoffFrequency = 22000f;
        pick.Hp.enabled = false;
        pick.Rasp.enabled = false;
        pick.Rasp.distortionLevel = 0f;
        pick.Wobble.enabled = false;
        pick.Echo.enabled = false;
        pick.Echo.delay = 190f;      // the cathedral's stone, tight enough not to double the words
        pick.Echo.decayRatio = 0.4f;
        pick.Echo.wetMix = 0.22f;    // resonant, never soupy
        pick.Echo.dryMix = 1f;
        pick.EndAt = now + clip.length / Mathf.Max(pitch, 0.1f);
        g.TalkUntil = pick.EndAt; // brief 43: it gestures while it speaks
        g.VoiceAt = now;
        lastVoiceAt = now;
        return pick.Src;
    }

    const float SpeechPrio = 9.5f; // over every cry, under nothing but its own last words
    const float SpeechGain = 1.6f; // brief 65 (the founder: "i still dont hear the voice of the replying monster"): replies ride at full volume (1.6 x the 0.7 voice master clamps to 1.0)

    void Spatial(AudioSource s)
    {
        s.playOnAwake = false;
        s.spatialBlend = 1f;
        s.dopplerLevel = 0f;
        s.spread = 0f;
        s.rolloffMode = AudioRolloffMode.Logarithmic;
        s.minDistance = 1.2f;
        s.maxDistance = maxDistanceM;
    }

    EarProbe ear;
    readonly List<Heard> heard = new List<Heard>();
    float lastVoiceAt = -1e9f;
    float nextAmbient;
    float rmsMin = float.MaxValue, rmsMax;
    double rmsSum;
    int rmsN;

    /// <summary>Brief 36: a voice waiting for the ear's verdict (its peak at the listener while it played).</summary>
    struct Heard
    {
        public string Line;
        public long From, To;
    }

    void Start()
    {
        AudioListener listener = FindAnyObjectByType<AudioListener>();
        if (listener == null && Camera.main != null)
        {
            listener = Camera.main.gameObject.AddComponent<AudioListener>();
            Debug.Log("[GOLIATH voice] no AudioListener in the scene: added one to the main camera");
        }
        if (listener == null) Debug.LogError("[GOLIATH voice] NO AudioListener and no main camera: every voice is silent");
        else
        {
            int n = FindObjectsByType<AudioListener>(FindObjectsSortMode.None).Length;
            ear = listener.GetComponent<EarProbe>() ?? listener.gameObject.AddComponent<EarProbe>();
            Debug.Log($"[GOLIATH voice] listener '{listener.name}' (enabled {listener.enabled}, {n} in the scene), master {master:F2}, " +
                      $"rolloff logarithmic, near {KindNearM[(int)VoiceKind.Mutter]:F1}-{KindNearM[(int)VoiceKind.Plea]:F1} m, max {maxDistanceM:F0} m");
        }
        bankRoutine = StartCoroutine(Build());
    }

    // ---------------------------------------------------------------- per-creature voice

    /// <summary>At spawn: the creature's own voice signature (brief 38), seeded by its bestiary id.</summary>
    public void Assign(Ghost g, Bestiary.Record rec)
    {
        if (sigs == null) BuildSignatures();
        int id = rec != null && rec.id > 0 && rec.id < sigs.Length ? rec.id : 0;
        Signature sig = sigs[id];
        g.VoiceSig = id;
        g.VoiceTheme = sig.Theme;
        g.VoicePitch = sig.Pitch;
        if (sigLogged.Add(id))
            Debug.Log($"[GOLIATH voice] signature {(id > 0 ? id.ToString("000") : "crawler")} {(rec != null ? rec.name : g.name)} " +
                      $"({Timbres[sig.Theme].Theme}, {(rec != null ? rec.archetype : "crawler")}, size {(rec != null ? rec.size : 1f):F2}): " +
                      $"pitch {sig.Pitch:F2}, throat lowpass {sig.LowpassHz:F0} Hz, body highpass {sig.HighpassHz:F0} Hz, " +
                      $"rattle {sig.Rattle:F2}, wobble {sig.Wobble:F2} at {sig.WobbleHz:F1} Hz, breath {sig.Breath:F2} [key {sig.Key}]");
    }

    static float Frac(float x) => x - Mathf.Floor(x);

    // ---------------------------------------------------------------- brief 38: every ghost its own voice

    /// <summary>One creature's voice: its theme's throat (the bank row) at its own pitch, through its own
    /// body (highpass), throat (lowpass), rattle/fry (distortion) and wobble/breath (chorus).</summary>
    struct Signature
    {
        public int Theme;
        public float Pitch, LowpassHz, HighpassHz, Rattle, Wobble, WobbleHz, Breath;
        public string Key;
    }

    Signature[] sigs;
    readonly HashSet<int> sigLogged = new HashSet<int>();

    static readonly string[] RattleWords = { "rattl", "bone", "skelet", "noose", "rope", "char", "burn", "dry", "teeth", "jaw", "crack", "splint" };
    static readonly string[] WobbleWords = { "shiver", "tremb", "shak", "wobbl", "slosh", "float", "drift", "sway", "twitch", "jitter", "convuls" };
    static readonly string[] BreathWords = { "whisper", "breath", "gasp", "starv", "thin", "hollow", "wheez", "lung", "sigh", "mist" };
    static readonly string[] ThinBodies = { "child", "crone", "frozen_maiden", "starveling", "banshee", "performer" };
    static readonly string[] BigBodies = { "giant", "beast_mummy", "soldier", "bone_organ", "tree", "grave_mound", "assemblage" };

    /// <summary>All 100 at once, so no two share a signature: a quantised key per creature; a collision
    /// re-seeds that creature's draws until its key is free.</summary>
    void BuildSignatures()
    {
        Bestiary.Record[] recs = Bestiary.Records;
        int max = 0;
        if (recs != null) foreach (Bestiary.Record r in recs) max = Mathf.Max(max, r.id);
        sigs = new Signature[max + 1];
        var keys = new HashSet<string>();
        int reseeds = 0;
        sigs[0] = Make(null, 0, 0);
        keys.Add(sigs[0].Key);
        if (recs != null)
            foreach (Bestiary.Record r in recs)
            {
                if (r.id <= 0) continue;
                for (int salt = 0; salt < 64; salt++)
                {
                    Signature s = Make(r, r.id, salt);
                    if (keys.Add(s.Key) || salt == 63)
                    {
                        sigs[r.id] = s;
                        break;
                    }
                    reseeds++;
                }
            }
        Debug.Log($"[GOLIATH voice] signatures: {keys.Count} distinct voices for {(recs != null ? recs.Length : 0)} creatures + the crawler, " +
                  $"{reseeds} hash collision(s) re-seeded");
    }

    static float H(int id, int salt, int channel)
    {
        unchecked
        {
            uint h = 2166136261u;
            h = (h ^ (uint)id) * 16777619u;
            h = (h ^ (uint)(salt * 7919 + 13)) * 16777619u;
            h = (h ^ (uint)(channel * 104729 + 7)) * 16777619u;
            h ^= h >> 13;
            h *= 0x5bd1e995u;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / 16777216f;
        }
    }

    static int Hits(Bestiary.Record r, string[] words)
    {
        if (r == null) return 0;
        string all = (string.Join(" ", r.features ?? new string[0]) + " " + (r.movement != null ? r.movement.gait + " " + r.movement.tell : "") +
                      " " + r.death).ToLowerInvariant();
        int n = 0;
        foreach (string w in words) if (all.Contains(w)) n++;
        return n;
    }

    Signature Make(Bestiary.Record r, int id, int salt)
    {
        int theme = 0;
        if (r != null)
            for (int i = 0; i < Timbres.Length; i++)
                if (Timbres[i].Theme == r.theme) theme = i;
        float size = r != null && r.size > 0f ? r.size : 0.8f;
        string arch = r != null ? r.archetype : "crawler";
        bool thin = System.Array.IndexOf(ThinBodies, arch) >= 0, big = System.Array.IndexOf(BigBodies, arch) >= 0;
        var s = new Signature { Theme = theme };
        s.Pitch = Mathf.Clamp(Mathf.Pow(size, -0.42f) * (0.88f + 0.26f * H(id, salt, 0)) * (thin ? 1.12f : big ? 0.86f : 1f), 0.55f, 1.6f);
        s.HighpassHz = thin ? Mathf.Lerp(260f, 520f, H(id, salt, 1)) : big ? Mathf.Lerp(50f, 140f, H(id, salt, 1)) : Mathf.Lerp(110f, 320f, H(id, salt, 1));
        s.Breath = Mathf.Clamp01(0.12f * Hits(r, BreathWords) + 0.45f * H(id, salt, 2));
        s.LowpassHz = Mathf.Lerp(1700f, 8000f, H(id, salt, 3)) * (1f + 0.35f * s.Breath);
        s.Rattle = Mathf.Clamp(0.04f + 0.14f * Hits(r, RattleWords) + 0.3f * H(id, salt, 4), 0f, 0.62f);
        int shivers = Hits(r, WobbleWords);
        s.Wobble = Mathf.Clamp(0.05f + 0.16f * shivers + 0.35f * H(id, salt, 5), 0f, 0.75f);
        s.WobbleHz = Mathf.Lerp(0.5f, 3f, H(id, salt, 6)) + (shivers > 0 ? 2.5f : 0f);
        s.Key = $"{theme}:{Mathf.RoundToInt(s.Pitch / 0.03f)}:{Mathf.RoundToInt(s.HighpassHz / 50f)}:{Mathf.RoundToInt(s.LowpassHz / 600f)}:" +
                $"{Mathf.RoundToInt(s.Rattle / 0.1f)}:{Mathf.RoundToInt(s.Wobble / 0.1f)}";
        return s;
    }

    /// <summary>Phrase shapes in the bank per state (pleas: their PleaVariants). Brief 38: never a loop.</summary>
    const int MaxPhrases = 3;
    static readonly int[] PhrasesPerKind = { 3, 3, 3, 3, 3, 2, 2, 2, 1 };

    /// <summary>A phrase for this ghost and state: never the one it used last.</summary>
    static int PickPhrase(Ghost g, VoiceKind kind, int n)
    {
        int last = g.VoiceLastPhrase[(int)kind];
        if (n <= 1) return 0;
        int v = Random.Range(0, n - (last >= 0 ? 1 : 0));
        if (last >= 0 && v >= last) v++;
        return v;
    }

    /// <summary>Is this one of the broken ones? Brief 29's smug ghosts will answer false here and never plead.</summary>
    static bool Pleads(Ghost g) => true;

    // ---------------------------------------------------------------- requests

    /// <summary>A ghost says kind. True when it got a voice (a free one, its own lower one, or a farther,
    /// lower one stolen); false when the budget refused (counted, summarised).</summary>
    public bool Say(Ghost g, VoiceKind kind, int variant = -1)
    {
        if (g == null) return false;
        float now = Time.unscaledTime;
        // Brief 34 (the founder: "only speak when i lift them up from the ground"): a free ghost never speaks.
        // The one in the hand talks; the rest are heard only in wordless SFX. Its last words (the burst, the
        // death gurgle) are not speech and play wherever it dies.
        if (!g.Held && kind != VoiceKind.Burst && kind != VoiceKind.Death) return Refuse(kind);
        // Brief 38: a ghost cries the same state at most once per stateRestS (its last words excepted),
        // and never the same phrase twice in a row.
        bool lastWords = kind == VoiceKind.Burst || kind == VoiceKind.Death;
        if (!lastWords && now < g.VoiceRestUntil[(int)kind]) return Refuse(kind);
        if (variant < 0) variant = PickPhrase(g, kind, kind == VoiceKind.Plea ? PleaVariants : PhrasesPerKind[(int)kind]);
        AudioClip clip = Clip(g.VoiceTheme, kind, ref variant);
        if (clip == null)
        {
            refused[(int)kind]++;
            return false;
        }
        Vector3 eye = factory.HeadWorld;
        float dist = Vector3.Distance(g.Centre, eye);
        float score = KindPrio[(int)kind] - 0.6f * dist;
        Slot pick = null;
        for (int i = 0; i < slots.Count; i++)
            if (slots[i].G == g && slots[i].EndAt > now) pick = slots[i];
        if (pick != null)
        {
            if (KindPrio[(int)kind] < pick.Prio) return Refuse(kind);
        }
        else
        {
            if (kind == VoiceKind.Moan && Count(VoiceKind.Moan, now) >= maxMoans) return Refuse(kind);
            if (kind == VoiceKind.Plea && Count(VoiceKind.Plea, now) >= maxPleas) return Refuse(kind);
            float worst = float.PositiveInfinity;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (s.EndAt <= now)
                {
                    pick = s;
                    break;
                }
                float sd = s.G != null ? Vector3.Distance(s.Src.transform.position, eye) : 0f;
                float ss = s.Prio - 0.6f * sd;
                if (ss < worst)
                {
                    worst = ss;
                    pick = s;
                }
            }
            if (pick != null && pick.EndAt > now && score <= worst + 0.5f) return Refuse(kind);
        }
        Play(pick, g, kind, variant, clip, now);
        if (g.Held) g.TalkUntil = now + clip.length / Mathf.Max(pick.Src.pitch, 0.1f); // brief 43
        g.VoiceAt = now;
        g.VoiceRestUntil[(int)kind] = now + Random.Range(stateRestS.x, stateRestS.y);
        g.VoiceLastPhrase[(int)kind] = (sbyte)variant;
        lastVoiceAt = now;
        played[(int)kind]++;
        int busy = Count(null, now);
        if (busy > peak) peak = busy;
        if (ear != null)
        {
            // Brief 36: every voice event is logged once it has played, with the loudest the ear heard meanwhile.
            long from = ear.Frames;
            float len = clip.length / Mathf.Max(pick.Src.pitch, 0.1f);
            float near = pick.Src.minDistance;
            float roll = dist <= near ? 1f : near / dist;
            heard.Add(new Heard
            {
                From = from,
                To = from + (long)(len * ear.Rate),
                Line = $"{Name(kind, variant)} from {g.name} ({Timbres[g.VoiceTheme].Theme}, signature {g.VoiceSig:000}, pitch {pick.Src.pitch:F2}) {dist:F1} m {Bearing(g.Centre)}, " +
                       $"{busy}/{maxVoices} voices, source volume {pick.Src.volume:F2} x rolloff {roll:F2} ({EarProbe.Db(pick.Src.volume * roll)})",
            });
        }
        else if (logged < logFirst)
        {
            logged++;
            Debug.Log($"[GOLIATH voice] t={now:F2}: {Name(kind, variant)} from {g.name} ({Timbres[g.VoiceTheme].Theme}, pitch {g.VoicePitch:F2}) " +
                      $"{dist:F1} m {Bearing(g.Centre)}, {busy}/{maxVoices} voices (NO EAR PROBE: unmeasured)");
        }
        return true;
    }

    /// <summary>Brief 36: the voices that have finished, logged with the ear's peak while they played.</summary>
    void Hear()
    {
        if (ear == null || heard.Count == 0) return;
        long now = ear.Frames;
        for (int i = heard.Count - 1; i >= 0; i--)
        {
            Heard h = heard[i];
            if (now < h.To + ear.Rate / 10) continue;
            float pk = ear.PeakBetween(h.From, h.To);
            Debug.Log($"[GOLIATH voice] t={Time.unscaledTime:F2}: {h.Line}: peak {EarProbe.Db(pk)} at the ear" +
                      (pk < 0.001f ? " - SILENCE: the bank, the routing or the rolloff is broken" : pk < 0.03f ? " - too quiet to hear in a room" : ""));
            heard.RemoveAt(i);
        }
    }

    bool Refuse(VoiceKind kind)
    {
        refused[(int)kind]++;
        return false;
    }

    /// <summary>KillJuice: the nearest two of the killed burst, then gurgle as they die.</summary>
    public void Killed(IReadOnlyList<Ghost> killed)
    {
        Vector3 eye = factory.HeadWorld;
        Ghost a = null, b = null;
        float da = float.PositiveInfinity, db = float.PositiveInfinity;
        for (int i = 0; i < killed.Count; i++)
        {
            float d = (killed[i].transform.position - eye).sqrMagnitude;
            if (d < da)
            {
                b = a; db = da;
                a = killed[i]; da = d;
            }
            else if (d < db)
            {
                b = killed[i]; db = d;
            }
        }
        if (a != null) Chain(a);
        if (b != null) Chain(b);
    }

    void Chain(Ghost g)
    {
        if (!Say(g, VoiceKind.Burst)) return;
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].G != g || slots[i].Kind != VoiceKind.Burst) continue;
            slots[i].HasNext = true;
            slots[i].Next = VoiceKind.Death;
        }
    }

    /// <summary>A non-voice sound at a world point (the seal's chime, a pop, a bang, the dirt).</summary>
    /// <summary>Brief 51: a background sound (a footfall): only on an idle sfx source, never stealing one that plays.</summary>
    public void PlaySoft(Sfx s, Vector3 at, float volume, float pitch)
    {
        for (int i = 0; i < sfx.Count; i++)
            if (!sfx[i].isPlaying)
            {
                Play(s, at, volume, pitch);
                return;
            }
    }

    /// <summary>Brief 51, the SFX audit: every sound that reached a source since boot, by Sfx and by VoiceKind; and the
    /// requests that found no clip (a silent event).</summary>
    public readonly int[] SfxPlayed = new int[System.Enum.GetValues(typeof(Sfx)).Length];
    public readonly int[] SfxSilent = new int[System.Enum.GetValues(typeof(Sfx)).Length];
    public readonly int[] VoicePlayed = new int[System.Enum.GetValues(typeof(VoiceKind)).Length];

    /// <summary>Brief 51: the audit table, one line.</summary>
    public string AuditLine()
    {
        var b = new System.Text.StringBuilder("sfx played (silent):");
        for (int i = 0; i < SfxPlayed.Length; i++) b.Append(' ').Append((Sfx)i).Append(' ').Append(SfxPlayed[i]).Append(SfxSilent[i] > 0 ? $" ({SfxSilent[i]} SILENT)" : "");
        b.Append(" | voices:");
        for (int i = 0; i < VoicePlayed.Length; i++) b.Append(' ').Append((VoiceKind)i).Append(' ').Append(VoicePlayed[i]);
        return b.ToString();
    }

    public void Play(Sfx s, Vector3 at, float volume = 1f, float pitch = 1f)
    {
        AudioClip c = sfxClips != null ? sfxClips[(int)s] : null;
        if (c == null || sfx.Count == 0)
        {
            SfxSilent[(int)s]++;
            return;
        }
        SfxPlayed[(int)s]++;
        AudioSource best = sfx[0];
        float bestLeft = float.PositiveInfinity;
        for (int i = 0; i < sfx.Count; i++)
        {
            AudioSource a = sfx[i];
            float left = a.isPlaying && a.clip != null ? a.clip.length - a.time : 0f;
            if (left < bestLeft)
            {
                bestLeft = left;
                best = a;
            }
        }
        best.Stop();
        best.transform.position = at;
        best.clip = c;
        best.pitch = pitch;
        best.volume = Mathf.Clamp01(volume * master * 1.4f);
        // Keep attack cues directional without making distant impacts disappear.
        best.spatialBlend = 0.35f;
        best.minDistance = s == Sfx.Chime ? 1.2f : s == Sfx.Tear ? 4f : 1f; // brief 44: the tear carries across the room
        best.Play();
    }

    void Play(Slot s, Ghost g, VoiceKind kind, int variant, AudioClip clip, float now)
    {
        VoicePlayed[(int)kind]++;
        s.Src.Stop();
        s.G = g;
        s.Kind = kind;
        s.Variant = variant;
        s.Prio = KindPrio[(int)kind];
        s.HasNext = false;
        s.Src.clip = clip;
        float pitch = g.VoicePitch * (0.94f + 0.12f * Random.value); // brief 38: every cry its own pitch
        Signature sig = sigs != null && g.VoiceSig >= 0 && g.VoiceSig < sigs.Length ? sigs[g.VoiceSig] : default;
        s.SigLowpassHz = sig.LowpassHz > 0f ? sig.LowpassHz : 22000f;
        s.Hp.enabled = sig.HighpassHz > 20f;
        s.Hp.cutoffFrequency = Mathf.Max(10f, sig.HighpassHz);
        s.Rasp.enabled = sig.Rattle > 0.02f;
        s.Rasp.distortionLevel = sig.Rattle;
        s.Wobble.enabled = sig.Wobble > 0.02f;
        s.Wobble.dryMix = 0.75f;
        s.Wobble.wetMix1 = 0.2f + 0.45f * sig.Wobble;
        s.Wobble.wetMix2 = 0.25f * sig.Breath;
        s.Wobble.wetMix3 = 0f;
        s.Wobble.delay = 6f + 22f * sig.Breath;
        s.Wobble.rate = sig.WobbleHz * (0.9f + 0.2f * Random.value);
        s.Wobble.depth = sig.Wobble;
        // brief 70 (the founder: "the voice is not scary enough, does not sound like ghosts, resonating"): the
        // resonance — the theme's Reverb drives a cave echo (delay is the cave's depth, wet mix the stone's ring);
        // every creature keeps at least a little of it, so the dry speech also comes from the dark.
        float rev = sig.Theme >= 0 && sig.Theme < Timbres.Length ? Mathf.Max(Timbres[sig.Theme].Reverb, 0.25f) : 0.3f;
        s.Echo.enabled = true;
        s.Echo.delay = 130f + 170f * rev;
        s.Echo.decayRatio = 0.45f + 0.2f * rev;
        s.Echo.wetMix = 0.28f + 0.22f * rev;
        s.Echo.dryMix = 1f;
        s.Src.spatialBlend = 0.25f; // Keep direction while avoiding the narration-to-gameplay distance drop.
        s.Src.pitch = pitch;
        s.Src.volume = Mathf.Clamp01(KindGain[(int)kind] * master * 1.4f);
        s.Src.minDistance = KindNearM[(int)kind] * Mathf.Max(1f, roomK); // brief 36: a big room carries farther, a small one never quieter
        s.Src.maxDistance = maxDistanceM * roomK;
        s.Src.transform.position = g.Centre;
        Muffle(s);
        s.Src.Play();
        s.EndAt = now + clip.length / Mathf.Max(pitch, 0.1f);
    }

    void Muffle(Slot s)
    {
        if (s.Prio == SpeechPrio) { s.Lp.enabled = false; return; }
        float cut = s.G == null ? s.SigLowpassHz : s.G.Entombed ? 650f : s.G.Trapped ? 1600f : s.SigLowpassHz;
        s.Lp.enabled = cut < 20000f;
        s.Lp.cutoffFrequency = cut;
    }

    AudioClip Clip(int theme, VoiceKind kind, ref int variant)
    {
        if (!built && clips == null) return null;
        if (kind == VoiceKind.Plea)
        {
            if (variant < 0) variant = Random.Range(0, PleaVariants);
            return pleas[theme, variant % PleaVariants];
        }
        if (variant < 0) variant = 0;
        variant %= PhrasesPerKind[(int)kind];
        AudioClip c = clips[theme, (int)kind, variant];
        if (c == null && variant > 0) // its bank not built yet: the first phrase
        {
            variant = 0;
            c = clips[theme, (int)kind, 0];
        }
        return c;
    }

    int Count(VoiceKind? kind, float now)
    {
        int n = 0;
        for (int i = 0; i < slots.Count; i++)
            if (slots[i].EndAt > now && (kind == null || slots[i].Kind == kind.Value)) n++;
        return n;
    }

    static string Name(VoiceKind k, int variant) => k == VoiceKind.Plea ? $"plea ({PleaNames[variant % PleaVariants]})" : k.ToString().ToLowerInvariant();

    string Bearing(Vector3 p)
    {
        Transform head = recognizer != null ? recognizer.Head : null;
        if (head == null) return "";
        Vector3 d = p - head.position;
        d.y = 0f;
        Vector3 f = head.forward;
        f.y = 0f;
        float a = Vector3.SignedAngle(f, d, Vector3.up);
        return Mathf.Abs(a) < 35f ? "ahead" : Mathf.Abs(a) > 135f ? "BEHIND" : a > 0f ? "to the right" : "to the left";
    }

    // ---------------------------------------------------------------- the director

    void Update()
    {
        if (rebuildBankPending) RebuildGeneratedBank();
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float now = Time.unscaledTime;
        for (int i = 0; i < slots.Count; i++)
        {
            Slot s = slots[i];
            if (s.EndAt <= now)
            {
                if (s.HasNext && s.G != null)
                {
                    s.HasNext = false;
                    int v = -1;
                    AudioClip c = Clip(s.G.VoiceTheme, s.Next, ref v);
                    if (c != null) Play(s, s.G, s.Next, v, c, now);
                }
                continue;
            }
            if (s.G != null) // a destroyed ghost compares null: its last words stay where it was
            {
                s.Src.transform.position = s.G.Centre;
                Muffle(s);
            }
        }
        if (built)
        {
            if (now >= nextScale) RoomScale(now);
            Scuffs(now); // brief 34: the ambient voice director is gone; the room lives on footsteps
        }
        Hear();
        if (now >= nextSummary)
        {
            nextSummary = now + summaryEveryS;
            if (built) Summary(now);
        }
        FrameCost.Add(FrameCost.Voice, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    /// <summary>Per-room scale: the near distance and the rolloff follow how far the ghosts come from.</summary>
    void RoomScale(float now)
    {
        nextScale = now + 1f;
        IReadOnlyList<Ghost> live = factory.Live;
        Vector3 eye = factory.HeadWorld;
        float far = 0f;
        for (int i = 0; i < live.Count; i++) far = Mathf.Max(far, Flat(live[i].transform.position - eye));
        if (far > 0f) roomK = Mathf.Lerp(roomK, Mathf.Clamp(far / 3f, 0.7f, 1.6f), 0.5f);
    }

    /// <summary>
    /// Brief 36: the haunted room is never silent, and never a wall of noise. One ambient channel: when no
    /// ambient line (mutter, moan, plea) is playing and the gap has passed, the nearest free ghost (a little
    /// jitter, so not always the very nearest) speaks by its state: standing mutters, marching moans; pleaShare
    /// of the time a farther ghost, out of view by preference, pleads instead. Each ghost rests ambientRestS
    /// between its own lines, unless nobody has spoken for silenceMaxS: then the nearest speaks regardless.
    /// Events (spotted, screams, bursts, deaths, shrieks) still play over it.
    /// </summary>
    void Direct(float now)
    {
        IReadOnlyList<Ghost> live = factory.Live;
        if (live.Count == 0) return;
        if (Count(VoiceKind.Mutter, now) + Count(VoiceKind.Moan, now) + Count(VoiceKind.Plea, now) > 0) return;
        bool starved = now - lastVoiceAt >= silenceMaxS;
        if (now < nextAmbient && !starved) return;
        Vector3 eye = factory.HeadWorld;
        Transform head = recognizer != null ? recognizer.Head : null;
        Vector3 fwd = head != null ? head.forward : Vector3.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;

        bool plea = !starved && Random.value < pleaShare;
        Ghost pick = null;
        if (plea)
        {
            cand.Clear();
            candW.Clear();
            for (int i = 0; i < live.Count; i++)
            {
                Ghost g = live[i];
                if (!Free(g) || !Pleads(g) || now - g.VoiceAt < ambientRestS) continue;
                Vector3 d = g.transform.position - eye;
                float fd = Flat(d);
                if (fd < 0.7f) continue;
                float ahead = Vector3.Dot(new Vector3(d.x, 0f, d.z) / fd, fwd);
                cand.Add(g);
                candW.Add((ahead < 0.5f ? 3f : 1f) / (0.5f + fd)); // out of view: you hear it and turn; nearer first
            }
            pick = Weighted();
        }
        if (pick == null)
        {
            plea = false;
            float bd = float.PositiveInfinity;
            for (int i = 0; i < live.Count; i++)
            {
                Ghost g = live[i];
                if (!Free(g) || !starved && now - g.VoiceAt < ambientRestS) continue;
                float d = (g.transform.position - eye).sqrMagnitude * (0.7f + 0.6f * Random.value);
                if (d < bd)
                {
                    bd = d;
                    pick = g;
                }
            }
        }
        if (pick == null) return;
        VoiceKind kind = plea ? VoiceKind.Plea : pick.Standing ? VoiceKind.Mutter : VoiceKind.Moan;
        if (starved && now - lastVoiceAt >= 10f)
            Debug.LogWarning($"[GOLIATH voice] t={now:F2}: {now - lastVoiceAt:F0} s of silence with {live.Count} ghosts alive");
        if (Say(pick, kind))
        {
            float len = 0f;
            for (int i = 0; i < slots.Count; i++)
                if (slots[i].G == pick && slots[i].EndAt > now) len = Mathf.Max(len, slots[i].EndAt - now);
            nextAmbient = now + len + Random.Range(ambientGapS.x, ambientGapS.y);
        }
        else nextAmbient = now + 0.3f;
    }

    static bool Free(Ghost g) => g != null && g.Alive && !g.Held && !g.Trapped && !g.Entombed && !g.Burrowing;

    float nextScuff;

    /// <summary>Brief 34: no voices from the free horde. A soft scuff under one of the nearer walking ghosts
    /// every 0.3-0.8 s (louder near, pitched by size), so the room is alive without a spoken word.</summary>
    void Scuffs(float now)
    {
        if (now < nextScuff) return;
        nextScuff = now + Random.Range(0.3f, 0.8f);
        IReadOnlyList<Ghost> live = factory.Live;
        Vector3 eye = factory.HeadWorld;
        Ghost pick = null;
        float bd = 9f;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!Free(g) || g.Standing || g.Airborne || !g.Upright) continue;
            float d = (g.transform.position - eye).sqrMagnitude * (0.6f + 0.8f * Random.value);
            if (d < bd)
            {
                bd = d;
                pick = g;
            }
        }
        if (pick == null) return;
        Play(Sfx.Scuff, pick.transform.position, Random.Range(0.35f, 0.6f), Mathf.Clamp(0.11f / Mathf.Max(pick.HeightM, 0.03f), 0.6f, 1.6f) * Random.Range(0.9f, 1.1f));
    }

    Ghost Weighted()
    {
        float sum = 0f;
        for (int i = 0; i < candW.Count; i++) sum += candW[i];
        if (sum <= 0f) return null;
        float r = Random.value * sum;
        for (int i = 0; i < cand.Count; i++)
        {
            r -= candW[i];
            if (r <= 0f) return cand[i];
        }
        return cand[cand.Count - 1];
    }

    void Summary(float now)
    {
        var sb = new System.Text.StringBuilder(200);
        int total = 0;
        for (int k = 0; k < played.Length; k++)
        {
            if (played[k] == 0 && refused[k] == 0) continue;
            VoiceKind kind = (VoiceKind)k;
            sb.Append(sb.Length > 0 ? ", " : "").Append(kind.ToString().ToLowerInvariant()).Append(' ').Append(played[k]);
            if (refused[k] > 0) sb.Append(" (").Append(refused[k]).Append(" refused)");
            total += played[k];
            played[k] = 0;
            refused[k] = 0;
        }
        Debug.Log($"[GOLIATH voice] t={now:F2}: last {summaryEveryS:F0} s: {total} voices{(sb.Length > 0 ? ": " + sb : "")}; " +
                  $"playing {Count(null, now)}/{maxVoices}, peak {peak}, room scale {roomK:F2}, live {factory.Live.Count}");
        peak = 0;
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    // ---------------------------------------------------------------- synthesis

    struct Seg
    {
        public float Dur, P0, P1, Voice, Breath, Amp, Glide;
        public Vector3 F;
    }

    // formants F1, F2, F3 (Hz)
    static readonly Vector3 A = new Vector3(730, 1090, 2440), E = new Vector3(530, 1840, 2480), I = new Vector3(270, 2290, 3010),
                            O = new Vector3(570, 840, 2410), U = new Vector3(300, 870, 2240), Uh = new Vector3(500, 1500, 2500),
                            M = new Vector3(280, 1000, 2300), N = new Vector3(280, 1700, 2600), L = new Vector3(360, 1300, 2700),
                            R = new Vector3(490, 1350, 1690), S = new Vector3(3000, 5000, 6500), Sh = new Vector3(1800, 2600, 3500);

    /// <summary>A phoneme-by-phoneme script, rendered by Render.</summary>
    class Script
    {
        public readonly List<Seg> Segs = new List<Seg>();
        public float Tail = 0.5f;
        public float LowpassHz = 0f;   // 0 = the theme's
        public float ExtraFry, ExtraGurgle, ExtraDrive, ExtraTremHz, ExtraTremDepth;

        /// <summary>Voiced: dur s, formants, pitch from p0 to p1 (x the theme's f0).</summary>
        public Script V(float dur, Vector3 f, float p0, float p1, float amp = 1f, float breath = 0.15f, float glide = 0.04f, float voice = 1f)
        {
            Segs.Add(new Seg { Dur = dur, F = f, P0 = p0, P1 = p1, Amp = amp, Breath = breath, Glide = glide, Voice = voice });
            return this;
        }

        /// <summary>Unvoiced: breath through the formants (h, s, a gasp, a plosive's burst).</summary>
        public Script H(float dur, Vector3 f, float amp)
        {
            float p = Segs.Count > 0 ? Segs[Segs.Count - 1].P1 : 1f;
            Segs.Add(new Seg { Dur = dur, F = f, P0 = p, P1 = p, Amp = amp, Breath = 1f, Glide = 0.01f, Voice = 0f });
            return this;
        }

        public Script Gap(float dur)
        {
            float p = Segs.Count > 0 ? Segs[Segs.Count - 1].P1 : 1f;
            Vector3 f = Segs.Count > 0 ? Segs[Segs.Count - 1].F : Uh;
            Segs.Add(new Seg { Dur = dur, F = f, P0 = p, P1 = p, Amp = 0f, Breath = 0f, Glide = 0.02f, Voice = 0f });
            return this;
        }
    }

    Script ScriptFor(VoiceKind k, int theme, System.Random r)
    {
        var s = new Script();
        switch (k)
        {
            case VoiceKind.Moan: // a slow wrong "oooh-aaah", sagging
                s.Gap(0.04f).V(0.5f, U, 0.95f, 1.02f, 0.55f, 0.35f, 0.2f).V(0.9f, O, 1.02f, 0.9f, 1f, 0.25f, 0.4f)
                 .V(0.8f, A, 0.92f, 0.72f, 0.8f, 0.3f, 0.5f).V(0.45f, U, 0.72f, 0.64f, 0.3f, 0.55f, 0.3f);
                s.Tail = 0.6f;
                break;
            case VoiceKind.Mutter: // low half-syllables to itself
                {
                    Vector3[] ph = { Uh, M, N, O, Uh };
                    int n = 4 + r.Next(3);
                    for (int i = 0; i < n; i++)
                    {
                        float p = 0.82f + 0.12f * (float)r.NextDouble();
                        s.V(0.1f + 0.1f * (float)r.NextDouble(), ph[r.Next(ph.Length)], p, p - 0.05f, 0.5f + 0.3f * (float)r.NextDouble(), 0.35f, 0.03f);
                        s.Gap(0.04f + 0.12f * (float)r.NextDouble());
                    }
                    s.Tail = 0.4f;
                    break;
                }
            case VoiceKind.Spotted: // an ingressive gasp, then a creak
                s.H(0.15f, U, 0.3f).H(0.15f, O, 0.6f).H(0.16f, A, 1f).Gap(0.03f).V(0.2f, A, 1.3f, 1.05f, 0.7f, 0.5f);
                s.ExtraFry = 0.4f;
                s.Tail = 0.4f;
                break;
            case VoiceKind.Scream: // dangling: a shaking "aAAAH" that cracks
                s.V(0.15f, E, 2.0f, 2.4f, 0.6f, 0.4f).V(0.6f, A, 2.5f, 2.85f, 1f, 0.35f, 0.08f).V(0.35f, A, 2.6f, 1.9f, 0.7f, 0.5f, 0.1f);
                s.ExtraDrive = 0.5f;
                s.ExtraTremHz = 8f;
                s.ExtraTremDepth = 0.25f;
                s.Tail = 0.4f;
                break;
            case VoiceKind.Trapped: // panicked "uh! uh! uh!" inside the glass, rattling
                for (int i = 0; i < 4; i++) s.V(0.09f, Uh, 1.75f - 0.05f * i, 1.5f, 1f, 0.4f, 0.02f).Gap(0.11f + 0.04f * (float)r.NextDouble());
                s.V(0.25f, U, 1.4f, 1.0f, 0.6f, 0.45f);
                s.LowpassHz = 1400f;
                s.ExtraFry = 0.35f;
                s.Tail = 0.3f;
                break;
            case VoiceKind.Burst: // a wet splat and a cut-off squeal
                s.H(0.04f, A, 1f).V(0.12f, I, 3.2f, 1.6f, 0.8f, 0.6f, 0.02f).H(0.1f, U, 0.4f);
                s.LowpassHz = 3000f;
                s.ExtraGurgle = 0.5f;
                s.Tail = 0.2f;
                break;
            case VoiceKind.Death: // the gurgle: a throat filling
                s.V(0.25f, O, 1.0f, 0.8f, 0.9f, 0.4f).V(0.5f, U, 0.7f, 0.45f, 0.7f, 0.3f, 0.2f).V(0.35f, U, 0.45f, 0.35f, 0.4f, 0.5f);
                s.ExtraFry = 0.7f;
                s.ExtraGurgle = 0.6f;
                s.Tail = 0.35f;
                break;
            case VoiceKind.Shriek: // repelled: a thin "eeee!"
                s.V(0.12f, I, 2.8f, 3.4f, 0.7f, 0.3f).V(0.4f, I, 3.4f, 3.65f, 1f, 0.3f).V(0.25f, E, 3.2f, 2.4f, 0.6f, 0.5f, 0.08f);
                s.ExtraDrive = 0.3f;
                s.Tail = 0.3f;
                break;
        }
        return s;
    }

    Script PleaScript(int variant, int theme, System.Random r)
    {
        var s = new Script();
        switch (variant)
        {
            case 0: // "help ... HELP!"
                s.H(0.07f, E, 0.5f).V(0.2f, E, 1.55f, 1.7f, 0.9f, 0.35f, 0.03f).V(0.07f, L, 1.7f, 1.6f, 0.6f).Gap(0.06f).H(0.025f, A, 0.7f)
                 .Gap(0.32f)
                 .H(0.08f, E, 0.6f).V(0.32f, E, 1.95f, 2.25f, 1f, 0.4f, 0.03f).V(0.08f, L, 2.2f, 2.0f, 0.6f).Gap(0.06f).H(0.03f, A, 0.8f);
                s.Tail = 0.8f;
                break;
            case 1: // "pleeease ... pleease"
                s.H(0.02f, U, 0.6f).V(0.06f, L, 1.45f, 1.45f, 0.5f).V(0.55f, I, 1.5f, 1.2f, 1f, 0.35f, 0.05f).H(0.14f, S, 0.45f)
                 .Gap(0.25f)
                 .H(0.02f, U, 0.4f).V(0.05f, L, 1.3f, 1.3f, 0.4f).V(0.6f, I, 1.3f, 1.0f, 0.7f, 0.5f, 0.05f).H(0.12f, S, 0.3f);
                s.ExtraTremHz = 6f;
                s.ExtraTremDepth = 0.2f;
                s.Tail = 0.7f;
                break;
            case 2: // sobbing: stuttered gasps, then "uh-huh-huhhh" falling
                s.H(0.09f, A, 0.5f).Gap(0.05f).H(0.09f, A, 0.6f).Gap(0.05f).H(0.12f, A, 0.8f)
                 .V(0.22f, Uh, 1.4f, 1.25f, 0.9f, 0.5f).Gap(0.07f).V(0.18f, Uh, 1.3f, 1.15f, 0.8f, 0.5f).Gap(0.07f)
                 .V(0.45f, U, 1.2f, 0.9f, 0.7f, 0.55f, 0.1f);
                s.Tail = 0.7f;
                break;
            case 3: // whimpering: a nasal "nnnn-ee-nnnn" up and down
                s.V(0.35f, N, 2.0f, 2.4f, 0.5f, 0.2f).V(0.25f, I, 2.4f, 2.1f, 0.6f, 0.25f).V(0.5f, N, 2.1f, 1.7f, 0.45f, 0.3f, 0.1f);
                s.ExtraTremHz = 7f;
                s.ExtraTremDepth = 0.3f;
                s.Tail = 0.6f;
                break;
            default: // a name called into the dark: "Maa-ryyy..." or "Jo-ohhn..."
                if (theme % 2 == 0)
                    s.V(0.08f, M, 1.3f, 1.35f, 0.4f).V(0.45f, A, 1.35f, 1.45f, 1f, 0.3f).V(0.1f, R, 1.45f, 1.3f, 0.7f)
                     .V(0.55f, I, 1.3f, 1.05f, 0.8f, 0.4f, 0.08f);
                else
                    s.H(0.05f, Sh, 0.5f).V(0.5f, O, 1.4f, 1.5f, 1f, 0.3f).V(0.35f, U, 1.5f, 1.2f, 0.8f, 0.35f, 0.1f)
                     .V(0.3f, N, 1.2f, 1.05f, 0.5f, 0.3f);
                s.Tail = 1.1f;
                break;
        }
        return s;
    }

    /// <summary>Brief 38: another take of the same cry - each segment longer or shorter, its pitch walked
    /// and its contour sometimes turned, its vowel sometimes a neighbour - so a state never sounds like a loop.</summary>
    static void Vary(Script s, System.Random r)
    {
        float walk = 0.9f + 0.2f * (float)r.NextDouble();
        for (int i = 0; i < s.Segs.Count; i++)
        {
            Seg g = s.Segs[i];
            g.Dur *= 0.75f + 0.55f * (float)r.NextDouble();
            walk = Mathf.Clamp(walk * (0.93f + 0.14f * (float)r.NextDouble()), 0.82f, 1.2f);
            g.P0 *= walk;
            g.P1 *= walk;
            if (g.Voice > 0f && r.NextDouble() < 0.35)
            {
                float t = g.P0;
                g.P0 = g.P1;
                g.P1 = t;
            }
            if (g.Voice > 0f && r.NextDouble() < 0.4)
                g.F = g.F == A ? O : g.F == O ? A : g.F == E ? I : g.F == I ? E : g.F == U ? O : g.F;
            g.Amp *= 0.85f + 0.3f * (float)r.NextDouble();
            s.Segs[i] = g;
        }
        s.Tail *= 0.8f + 0.5f * (float)r.NextDouble();
    }

    IEnumerator Build()
    {
        yield return null; // after the first frame: the scene is up
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var frame = new System.Diagnostics.Stopwatch();
        int frames = 1;
        frame.Start();
        // what the first wave needs first: the pleas and the moans, then the rest
        var jobs = new List<(int theme, int kind, int variant)>();
        // Restore interaction feedback before the larger procedural voice bank.
        for (int j = 0; j < SfxCount; j++) jobs.Add((-1, j, 0));
        for (int t = 0; t < Timbres.Length; t++)
            for (int v = 0; v < PleaVariants; v++) jobs.Add((t, (int)VoiceKind.Plea, v));
        for (int t = 0; t < Timbres.Length; t++) jobs.Add((t, (int)VoiceKind.Moan, 0));
        VoiceKind[] rest = { VoiceKind.Spotted, VoiceKind.Scream, VoiceKind.Burst, VoiceKind.Death, VoiceKind.Shriek, VoiceKind.Trapped, VoiceKind.Mutter };
        for (int t = 0; t < Timbres.Length; t++)
            foreach (VoiceKind k in rest) jobs.Add((t, (int)k, 0));
        // Brief 38: then the other phrase shapes per state (each is a different take, not a pitch copy)
        for (int v = 1; v < MaxPhrases; v++)
            for (int t = 0; t < Timbres.Length; t++)
                for (int k = 0; k < (int)VoiceKind.Plea; k++)
                    if (v < PhrasesPerKind[k]) jobs.Add((t, k, v));
        built = false;
        for (int j = 0; j < jobs.Count; j++)
        {
            var job = jobs[j];
            var rnd = new System.Random(2700 + job.theme * 31 + job.kind * 7 + job.variant);
            float[] data;
            string nm;
            if (job.theme < 0)
            {
                data = RenderSfx((Sfx)job.kind);
                nm = "Sfx " + (Sfx)job.kind;
            }
            else
            {
                Timbre tb = Timbres[job.theme];
                Script sc = job.kind == (int)VoiceKind.Plea ? PleaScript(job.variant, job.theme, rnd) : ScriptFor((VoiceKind)job.kind, job.theme, rnd);
                if (job.kind != (int)VoiceKind.Plea && job.variant > 0) Vary(sc, rnd);
                data = Render(sc, tb, rnd);
                nm = $"{tb.Theme} {(VoiceKind)job.kind}{(job.kind == (int)VoiceKind.Plea ? " " + PleaNames[job.variant] : job.variant > 0 ? " take " + job.variant : "")}";
            }
            AudioClip clip = AudioClip.Create(nm, data.Length, 1, sampleRate, false);
            clip.SetData(data, 0);
            if (job.theme < 0) sfxClips[job.kind] = clip;
            else if (job.kind == (int)VoiceKind.Plea) pleas[job.theme, job.variant] = clip;
            else clips[job.theme, job.kind, job.variant] = clip;
            clipCount++;
            samples += data.Length;
            if (j == SfxCount + Timbres.Length * (PleaVariants + 1) - 1) built = true; // pleas and moans: the director can start
            if (frame.Elapsed.TotalMilliseconds >= buildBudgetMs)
            {
                frames++;
                yield return null;
                frame.Restart();
            }
        }
        built = true;
        Debug.Log($"[GOLIATH voice] bank built: {clipCount} clips ({Timbres.Length} themes x (8 states in 1-{MaxPhrases} phrase takes + {PleaVariants} pleas) + {SfxCount} sfx), " +
                  $"{samples / (float)sampleRate:F0} s of audio at {sampleRate} Hz ({samples * 4 / 1048576f:F1} MB), " +
                  $"{watch.ElapsedMilliseconds} ms wall over {frames} frames (budget {buildBudgetMs:F0} ms/frame), {maxVoices} voice sources; " +
                  $"voice clips levelled to rms {EarProbe.Db(rmsMin)} .. {EarProbe.Db(rmsMax)} (mean {EarProbe.Db(rmsN > 0 ? (float)(rmsSum / rmsN) : 0f)}) over the sounding part");
    }

    /// <summary>One script through one theme's throat, normalised. The formant coefficients are refreshed
    /// every 16 samples; the reverb is a 4-comb, 2-allpass Schroeder room.</summary>
    float[] Render(Script sc, Timbre tb, System.Random rnd)
    {
        float sr = sampleRate;
        float dur = 0f;
        for (int i = 0; i < sc.Segs.Count; i++) dur += sc.Segs[i].Dur;
        float tail = sc.Tail * (0.4f + tb.Reverb);
        int n = Mathf.CeilToInt((dur + tail) * sr);
        var o = new float[n];
        float fry = Mathf.Clamp01(tb.Fry + sc.ExtraFry);
        float gurgle = Mathf.Clamp01(tb.Gurgle + sc.ExtraGurgle);
        float trHz = sc.ExtraTremHz > 0f ? sc.ExtraTremHz : tb.TremHz;
        float trD = Mathf.Max(sc.ExtraTremDepth, tb.TremDepth);
        uint seed = (uint)rnd.Next(1, int.MaxValue);

        int seg = 0;
        float segStart = 0f;
        Seg cur = sc.Segs[0];
        float f0 = cur.P0 * tb.F0, amp = 0f, voice = cur.Voice, breath = cur.Breath;
        Vector3 F = cur.F * tb.FormantK;
        double phase = 0.0, subPhase = 0.0;
        float periodMul = 1f, pulseAmp = 1f, gPrev = 0f;
        float r1a = 0, r1b = 0, r1c = 0, r2a = 0, r2b = 0, r2c = 0, r3a = 0, r3b = 0, r3c = 0;
        float y11 = 0, y12 = 0, y21 = 0, y22 = 0, y31 = 0, y32 = 0;
        float aP = 1f - Mathf.Exp(-1f / (0.03f * sr)), aA = 1f - Mathf.Exp(-1f / (0.012f * sr)), aV = 1f - Mathf.Exp(-1f / (0.015f * sr));
        float bubT = -1f, bubDur = 0f, bubF = 0f, crack = 0f, chatPh = 0f, chat = 0f, gate = 1f, gateT = 0f, gateTarget = 1f;
        float drift = 0f, driftT = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / sr;
            while (seg < sc.Segs.Count - 1 && t >= segStart + sc.Segs[seg].Dur)
            {
                segStart += sc.Segs[seg].Dur;
                seg++;
            }
            bool over = t >= dur;
            cur = sc.Segs[seg];
            float k = over ? 1f : Mathf.Clamp01((t - segStart) / Mathf.Max(cur.Dur, 1e-4f));
            // slow, wrong: a wandering pitch drift and a little vibrato
            driftT -= 1f / sr;
            if (driftT <= 0f)
            {
                driftT = 0.12f;
                drift = Mathf.Lerp(drift, (Rand(ref seed) * 2f - 1f) * 0.035f, 0.5f);
            }
            float vib = 0.012f * Mathf.Sin(2f * Mathf.PI * 5.1f * t) + drift;
            float targetP = Mathf.Lerp(cur.P0, cur.P1, k) * tb.F0 * (1f + vib);
            f0 += (targetP - f0) * aP;
            amp += ((over ? 0f : cur.Amp) - amp) * aA;
            voice += (cur.Voice * (1f - 0.75f * tb.Breath) - voice) * aV;
            breath += (Mathf.Max(cur.Breath, tb.Breath) - breath) * aV;
            if ((i & 15) == 0)
            {
                float aF = 1f - Mathf.Exp(-16f / (Mathf.Max(cur.Glide, 0.005f) * sr));
                F += (cur.F * tb.FormantK - F) * aF;
                Reso(F.x, 80f, sr, out r1a, out r1b, out r1c);
                Reso(F.y, 100f, sr, out r2a, out r2b, out r2c);
                Reso(F.z, 150f, sr, out r3a, out r3b, out r3c);
            }
            // the glottis: a Rosenberg pulse, differentiated; fry jitters periods and skips pulses
            phase += f0 * periodMul / sr;
            if (phase >= 1.0)
            {
                phase -= 1.0;
                periodMul = 1f + fry * 0.3f * (Rand(ref seed) - 0.5f);
                pulseAmp = Rand(ref seed) < fry * 0.25f ? 0.1f : 1f - fry * 0.3f * Rand(ref seed);
            }
            float p = (float)phase;
            float g = p < 0.45f ? 0.5f * (1f - Mathf.Cos(Mathf.PI * p / 0.45f)) : p < 0.6f ? Mathf.Cos(0.5f * Mathf.PI * (p - 0.45f) / 0.15f) : 0f;
            float src = (g - gPrev) * (sr / Mathf.Max(f0, 40f)) * 0.08f * pulseAmp;
            gPrev = g;
            float noise = Rand(ref seed) * 2f - 1f;
            float exc = voice * src + breath * noise * 0.32f * (0.6f + 0.4f * g);
            if (tb.Sub > 0f)
            {
                subPhase += 0.5f * f0 / sr;
                exc += tb.Sub * 0.25f * voice * (float)System.Math.Sin(2.0 * System.Math.PI * subPhase);
            }
            // the vocal tract: three formants in cascade
            float y = r1a * exc + r1b * y11 + r1c * y12; y12 = y11; y11 = y;
            float z = r2a * y + r2b * y21 + r2c * y22; y22 = y21; y21 = z;
            float w = r3a * z + r3b * y31 + r3c * y32; y32 = y31; y31 = w;
            // the theme's texture
            if (gurgle > 0f)
            {
                if (bubT < 0f && Rand(ref seed) < gurgle * 28f / sr)
                {
                    bubT = 0f;
                    bubDur = 0.015f + 0.03f * Rand(ref seed);
                    bubF = 250f + 500f * Rand(ref seed);
                }
                if (bubT >= 0f)
                {
                    float bk = bubT / bubDur;
                    float env = Mathf.Sin(Mathf.PI * bk);
                    w = w * (1f - 0.55f * gurgle * env) + 0.5f * gurgle * env * amp * Mathf.Sin(2f * Mathf.PI * bubF * (1f + 2.5f * bk) * bubT);
                    bubT += 1f / sr;
                    if (bubT >= bubDur) bubT = -1f;
                }
            }
            if (tb.Crackle > 0f)
            {
                if (Rand(ref seed) < tb.Crackle * 70f / sr) crack = (Rand(ref seed) < 0.5f ? -1f : 1f) * (0.4f + 0.6f * Rand(ref seed));
                w += crack * 0.6f * (0.3f + amp);
                crack *= 0.82f;
            }
            if (tb.Chatter > 0f)
            {
                chatPh += 13f / sr;
                if (chatPh >= 1f)
                {
                    chatPh -= 1f;
                    chat = 1f;
                }
                w += chat * noise * tb.Chatter * 0.5f * (0.3f + amp);
                chat *= 0.93f;
            }
            if (tb.Stutter > 0f)
            {
                gateT -= 1f / sr;
                if (gateT <= 0f)
                {
                    gateT = 0.05f + 0.06f * Rand(ref seed);
                    gateTarget = Rand(ref seed) < tb.Stutter * 0.45f ? 0.1f : 1f;
                }
                gate += (gateTarget - gate) * 0.01f;
                w *= gate;
            }
            if (tb.Ring > 0f) w = w * (1f - tb.Ring) + w * tb.Ring * Mathf.Sin(2f * Mathf.PI * 93f * t) * 1.6f;
            if (trD > 0f && trHz > 0f) w *= 1f - trD * (0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * trHz * t));
            o[i] = w * amp;
        }
        Normalise(o, 1f);
        // strain, muffling, the room
        float drive = Mathf.Clamp01(tb.Drive + sc.ExtraDrive);
        if (drive > 0f)
        {
            float d = 1f + drive * 4f, nd = 1f / Tanh(d);
            for (int i = 0; i < n; i++) o[i] = Tanh(o[i] * d) * nd;
        }
        float lp = sc.LowpassHz > 0f ? Mathf.Min(sc.LowpassHz, tb.LowpassHz) : tb.LowpassHz;
        Lowpass(o, lp, sr);
        Reverb(o, tb.Reverb, tb.Theme == "The Grand Dead" ? 0.86f : 0.78f);
        Normalise(o, 0.85f);
        Level(o);
        Fade(o, sr);
        return o;
    }

    /// <summary>Brief 36: loudness, not just peak. Raise the clip until its RMS over the sounding part reaches
    /// TargetRms (at most +14 dB), through a tanh limiter so the peaks stay under 0.95. A breathy whisper with
    /// one loud gasp no longer plays 25 dB under a moan.</summary>
    void Level(float[] o)
    {
        double sq = 0;
        int n = 0;
        for (int i = 0; i < o.Length; i++)
        {
            float a = Mathf.Abs(o[i]);
            if (a < 0.01f) continue;
            sq += a * a;
            n++;
        }
        if (n == 0) return;
        float rms = (float)System.Math.Sqrt(sq / n);
        float gain = Mathf.Clamp(TargetRms / Mathf.Max(rms, 1e-4f), 1f, 5f);
        if (gain > 1.01f)
        {
            float nd = 0.95f / Tanh(gain * 0.85f);
            for (int i = 0; i < o.Length; i++) o[i] = Tanh(o[i] * gain) * nd;
        }
        sq = 0;
        n = 0;
        for (int i = 0; i < o.Length; i++)
        {
            float a = Mathf.Abs(o[i]);
            if (a < 0.01f) continue;
            sq += a * a;
            n++;
        }
        float after = n > 0 ? (float)System.Math.Sqrt(sq / n) : 0f;
        rmsMin = Mathf.Min(rmsMin, after);
        rmsMax = Mathf.Max(rmsMax, after);
        rmsSum += after;
        rmsN++;
    }

    float[] RenderSfx(Sfx s)
    {
        float sr = sampleRate;
        float len = s == Sfx.Chime ? 1.6f : s == Sfx.Pop ? 0.6f : s == Sfx.Bang ? 0.25f : s == Sfx.Dirt ? 0.7f
            : s == Sfx.Boing ? 0.45f : s == Sfx.Squeak ? 0.5f : s == Sfx.Snicker ? 0.7f : s == Sfx.Cackle ? 1.3f
            : s == Sfx.Creak ? 0.7f : s == Sfx.Whoosh ? 0.35f : s == Sfx.Scuff ? 0.12f : s == Sfx.Squelch ? 0.6f
            : s == Sfx.Clatter ? 0.8f : s == Sfx.BatSqueak ? 0.5f : s == Sfx.Tear ? 1.8f : 0.7f;
        double ph = 0.0;
        int n = Mathf.CeilToInt(len * sr);
        var o = new float[n];
        uint seed = 27u + (uint)s * 101u;
        float lpState = 0f, lp2 = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = i / sr;
            float noise = Rand(ref seed) * 2f - 1f;
            float v = 0f;
            switch (s)
            {
                case Sfx.Chime:
                    {
                        // a glass bell struck three times rising (root, fifth, octave): the seal is cast
                        float[] at = { 0f, 0.07f, 0.14f };
                        float[] root = { 1320f, 1980f, 2640f };
                        float[] ratio = { 1f, 2.76f, 5.4f, 8.93f };
                        float[] dec = { 1.4f, 0.8f, 0.45f, 0.25f };
                        float[] amp = { 1f, 0.5f, 0.28f, 0.14f };
                        for (int strike = 0; strike < 3; strike++)
                        {
                            float tt = t - at[strike];
                            if (tt < 0f) continue;
                            for (int p = 0; p < 4; p++)
                                v += amp[p] * Mathf.Exp(-tt / dec[p] * 3f) * Mathf.Sin(2f * Mathf.PI * root[strike] * ratio[p] * tt) * (1f - 0.25f * strike);
                        }
                        v *= 0.35f;
                        break;
                    }
                case Sfx.Pop:
                    {
                        // the shell bursting: a crack, a falling squeak, a thump under it, glass sparkle after
                        float crackEnv = t < 0.008f ? 1f - t / 0.008f : 0f;
                        float f = Mathf.Lerp(1900f, 700f, Mathf.Clamp01(t / 0.05f));
                        v = noise * crackEnv * 1.2f + Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 45f) * 0.8f
                            + Mathf.Sin(2f * Mathf.PI * 110f * t) * Mathf.Exp(-t * 22f) * 0.9f;
                        for (int p = 0; p < 5; p++)
                        {
                            float tt = t - 0.02f - 0.035f * p;
                            if (tt > 0f) v += 0.12f * Mathf.Exp(-tt * 30f) * Mathf.Sin(2f * Mathf.PI * (4200f + 900f * p) * tt);
                        }
                        break;
                    }
                case Sfx.Bang:
                    {
                        // a fist on the inside of the glass: muffled knock, a short glassy ring
                        lpState += (noise - lpState) * 0.08f;
                        v = lpState * Mathf.Exp(-t * 90f) * 3f + Mathf.Sin(2f * Mathf.PI * 210f * t) * Mathf.Exp(-t * 35f) * 0.8f
                            + Mathf.Sin(2f * Mathf.PI * 1150f * t) * Mathf.Exp(-t * 18f) * 0.12f;
                        break;
                    }
                case Sfx.Dirt:
                    {
                        // earth sliding: brown noise with grit, swelling and settling
                        lpState += (noise - lpState) * 0.05f;
                        lp2 += (lpState - lp2) * 0.2f;
                        float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / len)) * (0.7f + 0.3f * Mathf.Sin(t * 37f));
                        float grit = Rand(ref seed) < 0.004f ? (Rand(ref seed) * 2f - 1f) * 2f : 0f;
                        v = (lp2 * 6f + grit * 0.4f) * env;
                        break;
                    }
                case Sfx.Boing:
                    {
                        // brief 29: intangible: a rubbery spring, pitch wobbling down
                        float f = 320f * (1f + 0.35f * Mathf.Sin(2f * Mathf.PI * 14f * t) * Mathf.Exp(-t * 6f)) * (1f - 0.35f * t / len);
                        ph += 2.0 * System.Math.PI * f / sr;
                        v = (float)System.Math.Sin(ph) * Mathf.Exp(-t * 7f) + 0.25f * (float)System.Math.Sin(2.0 * ph) * Mathf.Exp(-t * 12f);
                        break;
                    }
                case Sfx.Squeak:
                    {
                        // brief 29: the squeezed ghost's squeak/groan, a seamless loop (whole cycles of 6 Hz)
                        float f = 620f * (1f + 0.06f * Mathf.Sin(2f * Mathf.PI * 6f * t)) ;
                        ph += 2.0 * System.Math.PI * f / sr;
                        lpState += (noise - lpState) * 0.3f;
                        v = ((float)System.Math.Sin(ph) + 0.45f * (float)System.Math.Sin(2.0 * ph + 0.3) + 0.2f * (float)System.Math.Sin(3.0 * ph)) * 0.5f
                            * (0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 6f * t)) + lpState * 0.15f;
                        break;
                    }
                case Sfx.Snicker:
                    {
                        // brief 29: the smug one's wordless snicker: three nasal breaths
                        float u = Mathf.Repeat(t, 0.16f) / 0.16f;
                        float env = t < 0.48f ? Mathf.Sin(Mathf.PI * u) * Mathf.Exp(-u * 2f) : 0f;
                        lpState += (noise - lpState) * 0.25f;
                        float f = 260f + 60f * (1f - t);
                        ph += 2.0 * System.Math.PI * f / sr;
                        v = (lpState * 1.4f + 0.5f * (float)System.Math.Sin(ph)) * env;
                        break;
                    }
                case Sfx.Cackle:
                    {
                        // brief 32: the witch's cackle: a falling run of shrill "heh"s, rasped
                        float beat = 0.13f;
                        int k = (int)(t / beat);
                        float u = (t - k * beat) / beat;
                        float env = k < 9 ? Mathf.Sin(Mathf.PI * Mathf.Min(u * 1.4f, 1f)) * (1f - k / 10f) : 0f;
                        float f = (900f - 45f * k) * (1f + 0.08f * Mathf.Sin(2f * Mathf.PI * 30f * t));
                        ph += 2.0 * System.Math.PI * f / sr;
                        float tone = (float)System.Math.Sin(ph) + 0.6f * (float)System.Math.Sin(2.0 * ph) + 0.35f * (float)System.Math.Sin(3.0 * ph);
                        v = (tone * 0.45f + noise * 0.35f) * env;
                        break;
                    }
                case Sfx.Creak:
                    {
                        // brief 34: a bow drawn: a dry creak of stick-slip clicks rising in rate
                        float rate = Mathf.Lerp(30f, 90f, t / len);
                        float click = Rand(ref seed) < rate / sr * 3f ? 1f : 0f;
                        lpState += (click * (Rand(ref seed) * 2f - 1f) * 4f - lpState) * 0.35f;
                        lp2 += (lpState - lp2) * 0.5f;
                        v = (lpState - lp2) * Mathf.Sin(Mathf.PI * t / len);
                        break;
                    }
                case Sfx.Whoosh:
                    {
                        // brief 34: an arrow past the ear: band-swept noise
                        float a = Mathf.Lerp(0.05f, 0.35f, t / len);
                        lpState += (noise - lpState) * a;
                        v = lpState * Mathf.Sin(Mathf.PI * t / len) * 2f;
                        break;
                    }
                case Sfx.Scuff:
                    {
                        // brief 34: a small dragging footstep
                        lpState += (noise - lpState) * 0.12f;
                        v = lpState * Mathf.Exp(-t * 30f) * 3f;
                        break;
                    }
                case Sfx.Squelch:
                    {
                        // brief 32: pumpkin guts: a wet tear, bubbles of goo
                        lpState += (noise - lpState) * 0.07f;
                        float bub = Mathf.Sin(2f * Mathf.PI * (180f + 220f * Mathf.Sin(t * 23f)) * t) * Mathf.Exp(-Mathf.Repeat(t, 0.09f) * 40f);
                        v = (lpState * 4f * Mathf.Exp(-t * 6f) + bub * 0.5f) ;
                        break;
                    }
                case Sfx.Clatter:
                    {
                        // brief 32: the broom hits the floor: wooden knocks, bouncing faster
                        float[] hits = { 0f, 0.22f, 0.37f, 0.47f, 0.54f };
                        for (int b = 0; b < hits.Length; b++)
                        {
                            float tt = t - hits[b];
                            if (tt < 0f) continue;
                            v += Mathf.Sin(2f * Mathf.PI * (520f + 60f * b) * tt) * Mathf.Exp(-tt * 55f) * (1f - 0.15f * b);
                        }
                        v += noise * 0.08f * Mathf.Exp(-t * 4f);
                        break;
                    }
                case Sfx.Tear:
                    {
                        // brief 44, the tear in reality: a sub-bass swell (38 -> 55 Hz, beating), a slow rip of cloth (gated
                        // crackle through a rising band) that peaks as the seam splits (~0.6 s), and a breathy exhale out of it
                        float swell = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.9f)) * (1f - Mathf.SmoothStep(1.2f, 1.8f, t));
                        float f0 = Mathf.Lerp(38f, 55f, Mathf.Clamp01(t / 1.4f));
                        ph += 2.0 * System.Math.PI * f0 / sr;
                        float sub = (float)System.Math.Sin(ph) * (0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 3.1f * t));
                        float gate = Rand(ref seed) < Mathf.Lerp(0.002f, 0.05f, Mathf.Clamp01((t - 0.25f) / 0.4f)) ? 1f : 0f;
                        lpState += (gate * (Rand(ref seed) * 2f - 1f) * 3f - lpState) * Mathf.Lerp(0.15f, 0.5f, Mathf.Clamp01(t / 0.7f));
                        float ripEnv = Mathf.Exp(-Mathf.Pow((t - 0.62f) / 0.28f, 2f));
                        lp2 += (noise - lp2) * 0.06f;
                        float breath = lp2 * 2.2f * Mathf.Exp(-Mathf.Pow((t - 1.15f) / 0.3f, 2f));
                        v = sub * swell * 0.9f + lpState * ripEnv * 0.7f + breath;
                        break;
                    }
                case Sfx.BatSqueak:
                    {
                        // brief 32: a flutter of high squeaks
                        float u = Mathf.Repeat(t, 0.07f) / 0.07f;
                        float f = 3800f + 1200f * Mathf.Sin(t * 50f);
                        ph += 2.0 * System.Math.PI * f / sr;
                        v = (float)System.Math.Sin(ph) * Mathf.Sin(Mathf.PI * u) * (Rand(ref seed) < 0.7f ? 1f : 0.2f) * 0.6f;
                        break;
                    }
                default: // Thump: the grave closing
                    {
                        lpState += (noise - lpState) * 0.03f;
                        v = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(90f, 48f, Mathf.Clamp01(t / 0.3f)) * t) * Mathf.Exp(-t * 7f)
                            + lpState * Mathf.Exp(-t * 14f) * 4f;
                        break;
                    }
            }
            o[i] = v;
        }
        if (s == Sfx.Chime) Reverb(o, 0.45f, 0.8f);
        if (s == Sfx.Pop || s == Sfx.Thump || s == Sfx.Cackle || s == Sfx.Tear) Reverb(o, 0.25f, 0.75f);
        // brief 56, "the chime at sane volume": three bell strikes at 1.3-2.6 kHz (partials to 14 kHz) sit where the ear is
        // most sensitive; at the shared 0.9 peak the chime was the loudest thing in the mix. Its peak is 0.45 (-6 dB).
        Normalise(o, s == Sfx.Chime ? 0.45f : 0.9f);
        if (s != Sfx.Squeak) Fade(o, sr); // the squeak loops
        return o;
    }

    /// <summary>A two-pole resonator at f Hz, bandwidth bw (Klatt: unity gain at DC).</summary>
    static void Reso(float f, float bw, float sr, out float a, out float b, out float c)
    {
        f = Mathf.Min(f, sr * 0.45f);
        float r = Mathf.Exp(-Mathf.PI * bw / sr);
        b = 2f * r * Mathf.Cos(2f * Mathf.PI * f / sr);
        c = -r * r;
        a = 1f - b - c;
    }

    static void Lowpass(float[] o, float hz, float sr)
    {
        if (hz <= 0f || hz >= sr * 0.45f) return;
        float a = 1f - Mathf.Exp(-2f * Mathf.PI * hz / sr);
        float s1 = 0f, s2 = 0f;
        for (int i = 0; i < o.Length; i++)
        {
            s1 += (o[i] - s1) * a;
            s2 += (s1 - s2) * a;
            o[i] = s2;
        }
    }

    void Reverb(float[] o, float mix, float fb)
    {
        if (mix <= 0f) return;
        float k = sampleRate / 24000f;
        int[] cd = { (int)(709 * k), (int)(887 * k), (int)(983 * k), (int)(1049 * k) };
        int[] ad = { (int)(241 * k), (int)(83 * k) };
        var cb = new float[4][];
        for (int i = 0; i < 4; i++) cb[i] = new float[cd[i]];
        var ab = new float[2][];
        for (int i = 0; i < 2; i++) ab[i] = new float[ad[i]];
        var ci = new int[4];
        var ai = new int[2];
        var damp = new float[4];
        for (int n = 0; n < o.Length; n++)
        {
            float x = o[n];
            float acc = 0f;
            for (int i = 0; i < 4; i++)
            {
                float y = cb[i][ci[i]];
                damp[i] = y * 0.7f + damp[i] * 0.3f;
                cb[i][ci[i]] = x + damp[i] * fb;
                ci[i] = (ci[i] + 1) % cd[i];
                acc += y;
            }
            acc *= 0.25f;
            for (int i = 0; i < 2; i++)
            {
                float bv = ab[i][ai[i]];
                float y = -0.6f * acc + bv;
                ab[i][ai[i]] = acc + 0.6f * y;
                ai[i] = (ai[i] + 1) % ad[i];
                acc = y;
            }
            o[n] = x * (1f - 0.5f * mix) + acc * mix * 1.4f;
        }
    }

    static void Normalise(float[] o, float peak)
    {
        float m = 1e-6f;
        for (int i = 0; i < o.Length; i++) m = Mathf.Max(m, Mathf.Abs(o[i]));
        float g = peak / m;
        for (int i = 0; i < o.Length; i++) o[i] *= g;
    }

    static void Fade(float[] o, float sr)
    {
        int a = Mathf.Min((int)(0.003f * sr), o.Length / 2), b = Mathf.Min((int)(0.03f * sr), o.Length / 2);
        for (int i = 0; i < a; i++) o[i] *= i / (float)a;
        for (int i = 0; i < b; i++) o[o.Length - 1 - i] *= i / (float)b;
    }

    static float Tanh(float x)
    {
        float e = Mathf.Exp(2f * Mathf.Clamp(x, -10f, 10f));
        return (e - 1f) / (e + 1f);
    }

    static float Rand(ref uint s)
    {
        s ^= s << 13;
        s ^= s >> 17;
        s ^= s << 5;
        return (s & 0xFFFFFF) / 16777216f;
    }
}
