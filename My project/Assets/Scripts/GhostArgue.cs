using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using TMPro;

/// <summary>
/// Brief 28, the ghost argues with you. A held ghost always has a conversation going, fed three ways:
/// 1. your words: the mic opens while a ghost is held; an energy VAD frames the phrase (about 1 s of quiet
///    ends it), whisper transcribes it, the creature's own persona (LocalAI slot, built from its bestiary
///    record, three grumble-corpus lines and the real room's furniture) answers in 1-2 sentences, streamed
///    token by token into the grumble bubble, each finished sentence spoken by piper in the creature's own
///    LibriTTS-R speaker at its brief-27/38 voice pitch, through its own voice slot and signature filters;
/// 2. your voice's energy (no STT, zero latency): a shout makes it cower mid-word, a rant makes it roll its
///    eyes and wait you out, silence makes it fill the void (two held ghosts argue with each other);
/// 3. your hands: shaken it scolds, rolled palm-up (upside down) it protests, a squeeze toward the squish
///    makes it yelp and backpedal mid-sentence.
/// The thinking beat sits inside the latency: on hearing the phrase it sucks air through its teeth and
/// the bubble shows it leaning in; the first word never comes sooner than thinkBeatS after the phrase.
/// Short shouts (yes, no, liar, shut up, its name, laughter) are answered at once from the corpus, no LLM.
/// A squish mid-word cuts the voice (GhostVoices.Silence, called by every kill). Nothing here kills.
/// No AI (editor, no models, mic denied): GhostGrab's grumble rotation runs as before.
/// Logged as "[GOLIATH ear]" (VAD + transcript), "[GOLIATH brain]" (reply, tokens, latency) and
/// "[GOLIATH voice]" (each spoken sentence, phrase-to-voice latency).
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(GhostGrab))]
public class GhostArgue : MonoBehaviour
{
    [Header("VAD (16 kHz, 20 ms frames)")]
    [Tooltip("Speech when a frame's RMS is over this many times the tracked noise floor...")]
    [SerializeField] float startK = 2.0f; // brief 58: 3.2 never opened on the Quest mic's quiet capture (scripts/check-vad.py)
    [Tooltip("Brief 58: inside a phrase a frame stays voiced over this many times the floor (hysteresis).")]
    [SerializeField] float holdK = 1.4f;
    [Tooltip("...and over this absolute RMS.")]
    [SerializeField] float minRms = 0.0001f; // brief 58: -80 dBFS (was 0.006 = -44 dBFS: the founder's voice peaks near -59 dBFS on this mic)
    [Tooltip("This much quiet ends the phrase.")]
    [SerializeField] float endSilenceS = 0.45f; // brief 79: faster dialogue again (was 0.65, brief 71 had cut 1.0 -> 0.65)
    [SerializeField] float minVoicedS = 0.25f;
    [SerializeField] float maxPhraseS = 8f;
    [SerializeField] float prerollS = 0.3f;
    [Tooltip("While the ghost speaks, the mic hears it: a phrase must be this loud to start (half duplex).")]
    [SerializeField] float echoRms = 0.004f; // brief 58: the Quest capture drops the device's own playback (b43: -92 dBFS)

    [Header("The ear's energy (no STT)")]
    [Tooltip("A shout: RMS over this for shoutHoldS.")]
    [SerializeField] float shoutRms = 0.22f;
    [SerializeField] float shoutHoldS = 0.12f;
    [Tooltip("A rant: this much voiced speech in one phrase.")]
    [SerializeField] float rantS = 5f;

    [Header("The brain")]
    [SerializeField] int maxTokens = 32; // brief 79: shorter replies arrive sooner (was 40)
    [SerializeField] float temperature = 0.85f;
    [Tooltip("The first spoken word never comes sooner than this after the phrase ends (the ghost thinks).")]
    [SerializeField] float thinkBeatS = 0.15f; // brief 79: faster dialogue again (was 0.25, brief 71 had cut 0.5 -> 0.25)
    [Tooltip("This long with nobody talking and the ghost fills the void (random in the range).")]
    [SerializeField] Vector2 silenceS = new Vector2(3.5f, 5.5f); // brief 79: idle ghosts speak sooner (was 5-8 s)
    [Tooltip("Exchanges kept in the conversation (the persona prefix stays cached).")]
    [SerializeField] int historyTurns = 2;

    [Header("The hands")]
    [Tooltip("Shaken: this many velocity reversals over shakeSpeedMps within shakeWindowS.")]
    [SerializeField] int shakeReversals = 3;
    [SerializeField] float shakeSpeedMps = 0.8f;
    [SerializeField] float shakeWindowS = 0.8f;
    [Tooltip("Upside down: GhostGrab.PalmUp over this for upsideHoldS.")]
    [SerializeField] float upsideK = 0.55f;
    [SerializeField] float upsideHoldS = 0.4f;
    [Tooltip("The squeeze: pressure up by this within 0.5 s, past squeezeMinP (a slow drift never yelps).")]
    [SerializeField] float squeezeRise = 0.45f; // brief 60: 0.3 / 0.4 yelped on a calm hold's pressure jitter (0.00 -> 0.46 in 70 ms after every lift)
    [SerializeField] float squeezeMinP = 0.75f;

    const int Rate = 16000;
    const int Frame = 320;

    static GhostArgue instance;
    public static bool ConversationActive => instance != null && GoliathSettings.Talkative > 0.01f &&
                                              (instance.talks.Count > 0 || instance.held.Count > 0);
    public static bool Protects(Ghost g)
    {
        if (instance == null || g == null || GoliathSettings.Talkative <= 0.01f) return false;
        if (g.Held) return true;
        // The conversation outlives a momentary release; damage must use that same lifetime.
        foreach (Talk t in instance.talks) if (!t.Ended && t.G == g) return true;
        return false;
    }
    LocalAI ai;
    GhostGrab grab;
    GhostFactory factory;
    GameManager game;

    // ---------------------------------------------------------------- one held ghost's conversation

    enum State : byte { Idle, Hearing, Thinking, Speaking }

    class Talk
    {
        public Ghost G;
        public string Name;
        public int Slot = -1;
        public int Sid;
        public float Pitch = 1f;
        public State St;
        public int PrefixTokens = -1;
        public float PrefixMs;
        public readonly List<string> History = new List<string>(); // ChatML user/assistant pairs, oldest first
        public string LastUser = "", LastLine = "";
        // Brief 80 (the founder: "the ghosts do not repeat text, llm should work for them randomly"): the last
        // few lines it said — a reply that matches ANY of them (not just the one before) is asked again, once,
        // with a "say something new" nudge and a hotter temperature; only a second repeat falls to the corpus.
        public readonly List<string> Recent = new List<string>();
        public bool Retried;
        public float ReleasedAt = -1f;
        public bool Ended;
        public TextMeshPro Caption;
        public string CaptionLine = "";
        public int Epoch;            // bumped on every interruption: stale clips and replies are dropped
        public int ReplyGen = -1;
        public readonly StringBuilder Reply = new StringBuilder();
        public readonly StringBuilder Sentence = new StringBuilder();
        public int Pending;          // sentences still in the voice
        public readonly Queue<(AudioClip clip, string text, int epoch, float ms)> Clips = new Queue<(AudioClip, string, int, float)>();
        public AudioClip Playing;
        public float PlayingUntil = -1f;
        public float VoiceNotBefore;
        public float LastActivity;
        public float QuietFor;
        // the latency marks of the current exchange
        public float PhraseLastVoiced = -1f, PhraseClosed = -1f, SttMs, FirstTokenAt = -1f, FirstVoiceAt = -1f;
        public bool Exchange;
        public float[] NextPhrase;
        public float NextPhraseClosed, NextPhraseLastVoiced, NextPhraseVoiced;
        public string Heard = "";
        public int Tokens;
        public int Spoken;
        public bool InCache;         // the slot's KV cache holds this conversation up to its last LLM reply
        public readonly List<string> Unsent = new List<string>(); // corpus exchanges since then (user, ghost pairs)           // sentences of the current reply sent to the voice (two is the cap)
        // the hands
        public Vector3 LastPos, LastVel, ShakeDir;
        public readonly List<float> Reversals = new List<float>();
        public float UpsideSince = -1f;
        public readonly List<(float t, float p)> Press = new List<(float, float)>();
        public float NextHandsAt;
        public bool RantNoted;
        public float NextShoutAt;
    }

    readonly List<Talk> talks = new List<Talk>();
    readonly List<Ghost> held = new List<Ghost>();
    readonly List<string> furniture = new List<string>();

    // ---------------------------------------------------------------- the mic and the VAD

    AudioClip mic;
    /// <summary>Brief 43: the one open capture clip (16 kHz ring, Microphone.GetPosition(null)); null while closed.</summary>
    public static AudioClip SharedMic { get; private set; }
    bool micAllowed, micAsked;
    bool micNoteShown; // brief 63: the no-mic HUD note fires once per launch, not per ghost
    float micLogAt, micPeak;
    int micSamples;
    int micRead;
    float micOffSince = -1f;
    readonly float[] micChunk = new float[Rate];
    readonly float[] frame = new float[Frame];
    int frameFill;
    readonly Queue<float> inject = new Queue<float>();
    float noise = 0.0005f; // brief 58: start near the Quest mic's real floor
    int voicedRun;
    bool inPhrase;
    readonly List<float> phrase = new List<float>(Rate * 8);
    readonly Queue<float[]> preroll = new Queue<float[]>();
    float phraseStart, lastVoiced, voicedTotal, loudRun, phrasePeak;
    float seatedS;
    bool soaking;
    int shouts;
    float micCheckUntil = -1f;
    int micCheckSamples;
    double micCheckSum;

    /// <summary>True while the local AI drives g's bubble (GhostGrab skips its line rotation).</summary>
    public bool Owns(Ghost g)
    {
        if (ai == null || !ai.BrainReady || g == null) return false;
        for (int i = 0; i < talks.Count; i++) if (talks[i].G == g) return true;
        return false;
    }

    void Awake()
    {
        instance = this;
        grab = GetComponent<GhostGrab>();
        factory = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
        ai = GetComponent<LocalAI>();
    }

    public bool MicrophonePermissionResolved { get; private set; }

    void Start()
    {
        MicState("launch");
#if UNITY_ANDROID && !UNITY_EDITOR
        StartCoroutine(AskMic());
#else
        MicrophonePermissionResolved = true;
#endif
    }

    /// <summary>Brief 43: the exact mic state, not an assumption: the Android grant (checkSelfPermission), Unity's
    /// view of it, the capture devices and their rates, the local AI's ear.</summary>
    void MicState(string when)
    {
        string grant = "n/a (editor)";
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                int r = activity.Call<int>("checkSelfPermission", "android.permission.RECORD_AUDIO");
                grant = $"checkSelfPermission {r} ({(r == 0 ? "GRANTED" : "DENIED")}), Unity HasUserAuthorizedPermission " +
                        UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
            }
        }
        catch (System.Exception e)
        {
            grant = "unreadable: " + e.Message;
        }
#endif
        var devs = new StringBuilder();
        string[] names = Microphone.devices;
        for (int i = 0; i < names.Length; i++)
        {
            Microphone.GetDeviceCaps(names[i], out int lo, out int hi);
            devs.Append(i > 0 ? ", " : "").Append('"').Append(names[i]).Append("\" ").Append(lo).Append('-').Append(hi).Append(" Hz");
        }
        Debug.Log($"[GOLIATH ear] {when}: RECORD_AUDIO {grant}; {names.Length} capture device(s) [{devs}]; micAllowed {micAllowed}, " +
                  $"ear (whisper) {(ai != null && ai.EarReady)}, brain {(ai != null && ai.BrainReady)}, voice {(ai != null && ai.VoiceReady)}, open {mic != null}");
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    /// <summary>RECORD_AUDIO at runtime, after the scene permission has had its turn. Denied: no arguing,
    /// everything else unchanged (the ear's energy and the hands still feed the conversation).
    /// Brief 43: realtime waits (a paused world, Time.timeScale 0, held the old scaled wait forever: no ear at all),
    /// and the grant is polled after the request (in the headset the system dialog may never call back).</summary>
    IEnumerator AskMic()
    {
        float t0 = Time.unscaledTime;
        RoomScene room = factory.Room;
        while (room != null && !room.Resolved && Time.unscaledTime - t0 < 8f) yield return null;
        yield return new WaitForSecondsRealtime(0.5f);
        micAsked = true;
        if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
        {
            micAllowed = true;
            MicrophonePermissionResolved = true;
            Debug.Log("[GOLIATH ear] RECORD_AUDIO already granted: the ghosts can hear you");
            MicState("granted");
            yield break;
        }
        var cb = new UnityEngine.Android.PermissionCallbacks();
        cb.PermissionGranted += id => { MicrophonePermissionResolved = true; micAllowed = true; Debug.Log("[GOLIATH ear] RECORD_AUDIO granted: the ghosts can hear you"); };
        cb.PermissionDenied += id => { MicrophonePermissionResolved = true; Debug.Log("[GOLIATH ear] RECORD_AUDIO denied: voice is optional"); };
        cb.PermissionRequestDismissed += id => { MicrophonePermissionResolved = true; Debug.Log("[GOLIATH ear] RECORD_AUDIO dismissed"); };
        Debug.Log("[GOLIATH ear] RECORD_AUDIO not granted at launch: asking");
        UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone, cb);
        float asked = Time.unscaledTime;
        while (!micAllowed)
        {
            yield return new WaitForSecondsRealtime(2f);
            if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
            {
                micAllowed = true;
                MicrophonePermissionResolved = true;
                Debug.Log($"[GOLIATH ear] RECORD_AUDIO granted {Time.unscaledTime - asked:F0} s after asking (polled): the ghosts can hear you");
            }
        }
        MicState("granted");
    }
#endif

    // ---------------------------------------------------------------- brief 43: the mic open, every attempt logged

    int micAttempts;
    float micRetryAt;

    /// <summary>Microphone.Start returns null when the capture cannot open (another app holds it, the grant arrived
    /// late, the device list was empty): brief 40's NullReferenceException read .frequency off that null. Every
    /// attempt and its result is logged; a failure retries after 1, 2, 4 then every 5 s.</summary>
    void OpenMic(float now)
    {
        if (now < micRetryAt) return;
        micAttempts++;
        string[] names = Microphone.devices;
        if (names.Length == 0)
        {
            micRetryAt = now + Mathf.Min(5f, Mathf.Pow(2f, Mathf.Min(micAttempts - 1, 3)));
            Debug.Log($"[GOLIATH ear] mic open attempt {micAttempts}: FAILED, no capture device (Microphone.devices is empty); retry in {micRetryAt - now:F0} s");
            return;
        }
        AudioClip c = null;
        string err = "";
        try { c = Microphone.Start(null, true, 4, Rate); }
        catch (System.Exception e) { err = e.GetType().Name + ": " + e.Message; }
        if (c == null)
        {
            micRetryAt = now + Mathf.Min(5f, Mathf.Pow(2f, Mathf.Min(micAttempts - 1, 3)));
            Debug.Log($"[GOLIATH ear] mic open attempt {micAttempts}: FAILED, Microphone.Start(\"{names[0]}\", {Rate} Hz) returned null{(err.Length > 0 ? " (" + err + ")" : "")}; " +
                      $"recording {Microphone.IsRecording(null)}; retry in {micRetryAt - now:F0} s");
            return;
        }
        mic = c;
        SharedMic = c;
        micRead = 0;
        micLogAt = now + 5f; // brief 46: the first line covers a full 5 s, never the 0-sample "-120 dBFS" of the open frame
        micSamples = 0;
        micPeak = 0f;
        Debug.Log($"[GOLIATH ear] mic open attempt {micAttempts}: OPEN ({names[0]}, {mic.frequency} Hz, {mic.samples} samples ring, " +
                  $"recording {Microphone.IsRecording(null)}, position {Microphone.GetPosition(null)}): a ghost is held");
    }

    // ---------------------------------------------------------------- brief 46: a dead capture is reopened

    int deadWindows, micRestarts;
    float deadTelegraphAt; // brief 73: the dead-mic HUD warning throttles to one note per 30 s
    bool micSettingsOpened; // brief 76: the Privacy-settings prompt fires once per session
    bool micReopenDue;

    /// <summary>Brief 46: Android hands an AudioRecord digital zeros (exactly -120 dBFS here, a live Quest mic never
    /// reads under about -85) when the capture lost its route: opened before the activity had focus, a pause and
    /// resume, another app or the system taking the input. Unity keeps reporting "recording" and the position keeps
    /// moving, so nothing fails: the clip is silent forever. Reopen it.</summary>
    void ReopenMic(string why)
    {
        micRestarts++;
        Debug.Log($"[GOLIATH ear] mic REOPEN #{micRestarts}: {why}");
        Microphone.End(null);
        mic = null;
        SharedMic = null;
        micAttempts = 0;
        micRetryAt = 0f;
        deadWindows = 0;
    }

    void OnApplicationPause(bool paused) { if (!paused && mic != null) micReopenDue = true; }

    /// <summary>Brief 76 (the founder, 2 Dec: "prompt the settings microphone to turn on for the game"): RECORD_AUDIO
    /// is granted yet the capture is digital silence — the headset's system mic privacy switch is off, and only the
    /// user can flip it. The game opens the Privacy settings itself (once per session); falls back to the app's own
    /// details page, then to plain Settings, if the Privacy page does not resolve.</summary>
    void OpenPrivacySettings()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var act = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = new AndroidJavaObject("android.content.Intent", "android.settings.PRIVACY_SETTINGS"))
            {
                act.Call("startActivity", intent);
            }
            Debug.Log("[GOLIATH ear] opening the headset's Privacy settings: the Microphone switch is there — flip it ON so the ghosts can hear you");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[GOLIATH ear] the Privacy settings did not open ({e.Message}): open Settings → Privacy → Microphone by hand");
        }
#endif
    }

    void OnApplicationFocus(bool focus) { if (focus && mic != null) micReopenDue = true; }

    void Update()
    {
        float now = Time.unscaledTime;
        if (micReopenDue) { micReopenDue = false; if (mic != null) ReopenMic("the app regained focus (Android may have silenced the old capture)"); }
        grab.HeldGhosts(held);
        Track(now);
        Seated(now);
        Listen(now);
        for (int i = 0; i < talks.Count; i++)
        {
            Talk t = talks[i];
            UpdateCaption(t);
            Hands(t, now);
            Playback(t, now);
            if (t.NextPhrase != null && t.St == State.Idle && t.Playing == null &&
                t.Pending == 0 && t.Clips.Count == 0 && t.ReplyGen < 0)
            {
                float[] next = t.NextPhrase;
                t.NextPhrase = null;
                Heard(t, next, t.NextPhraseClosed, t.NextPhraseLastVoiced, t.NextPhraseVoiced);
            }
            Silence(t, now);
        }
    }

    // ---------------------------------------------------------------- who is held

    void Track(float now)
    {
        for (int i = talks.Count - 1; i >= 0; i--)
        {
            Talk t = talks[i];
            if (t.G != null && t.G.Alive)
            {
                if (held.Contains(t.G)) { t.ReleasedAt = -1f; continue; }
                if (t.ReleasedAt < 0f) t.ReleasedAt = now;
                // A released nearby ghost can hear and finish an exchange without a perfect sustained pinch.
                bool responding = t.Exchange || t.St == State.Hearing || t.St == State.Thinking ||
                                  t.ReplyGen >= 0 || t.Pending > 0 || t.Clips.Count > 0 || t.Playing != null;
                float grace = responding ? 20f : 8f;
                if (now - t.ReleasedAt < grace && Vector3.Distance(t.G.Centre, factory.HeadWorld) < 1.6f) continue;
            }
            End(t, t.G != null && t.G.Alive ? "let go" : "killed");
            talks.RemoveAt(i);
        }
        if (ai == null || !ai.BrainReady) return;
        for (int i = 0; i < held.Count; i++)
        {
            Ghost g = held[i];
            bool known = false;
            for (int j = 0; j < talks.Count; j++) if (talks[j].G == g) known = true;
            if (known) continue;
            int slot = FreeSlot();
            if (slot < 0) continue; // a third held ghost keeps the grumble corpus
            Begin(g, slot, now);
        }
    }

    /// <summary>Brief 53: a held ghost is in conversation (the live Director never takes the brain from it).</summary>
    public bool Busy => talks.Count > 0;

    int FreeSlot()
    {
        for (int s = 0; s < 2; s++)
        {
            bool used = false;
            for (int i = 0; i < talks.Count; i++) if (talks[i].Slot == s) used = true;
            if (!used) return s;
        }
        return -1;
    }

    void Begin(Ghost g, int slot, float now)
    {
        Bestiary.Record r = g.Record;
        var t = new Talk
        {
            G = g,
            Name = r != null && !string.IsNullOrEmpty(r.name) ? r.name : g.name,
            Slot = slot,
            LastPos = grab.HoldPoint(g, out Vector3 hp0) ? hp0 : g.Centre,
            LastActivity = now,
            QuietFor = Random.Range(silenceS.x, silenceS.y),
        };
        int id = r != null ? r.id : (g.name.GetHashCode() & 0x7fff);
        t.Sid = ai.SidFor(r, id); // brief 53: a Kokoro voice pack by theme and size (piper: one LibriTTS-R speaker per creature)
        t.Pitch = Mathf.Clamp(g.VoicePitch, 0.72f, 1.45f); // brief 27/38's per-creature pitch (size, id)
        talks.Add(t);
        string persona = Persona(t);
        ai.Prefix(slot, persona, (n, ms) =>
        {
            t.PrefixTokens = n;
            t.PrefixMs = ms;
            Debug.Log($"[GOLIATH brain] persona for {t.Name} in slot {slot}: {(n >= 0 ? n + " tokens" : n == -2 ? "SKIPPED (the conversation ended first)" : "FAILED " + n)} read in {ms:F0} ms " +
                      $"(speaker {t.Sid}, pitch {t.Pitch:F2})");
        });
        Debug.Log($"[GOLIATH brain] t={now:F2}: {t.Name} lifted: a conversation opens in slot {slot} ({ai.Tier}); persona:\n{persona}");
        // The lift line GhostGrab put in the bubble is its first word, spoken now.
        string opener = grab.BubbleText(g);
        if (!string.IsNullOrEmpty(opener)) SpeakLine(t, opener, now, "lift");
        // Brief 63: never a silent channel. The first held ghost with the mic off tells the player on the HUD, once.
        if (!micAllowed && !micNoteShown)
        {
            micNoteShown = true;
            if (game != null) game.Telegraph("The mic is off — the ghosts can't hear you. Shake, squeeze and shout: your hands still reach them.", 6f);
            Debug.Log("[GOLIATH ear] a ghost is held but the mic is off: the player is told, once (the hands still talk)");
        }
    }

    void End(Talk t, string why)
    {
        t.Ended = true;
        if (t.Caption != null) Destroy(t.Caption.gameObject);
        t.Epoch++;
        if (t.PrefixTokens < 0 && ai != null) ai.CancelPrefix(t.Slot); // brief 43: never read a persona nobody holds
        if (t.ReplyGen >= 0) ai.CancelReply(t.ReplyGen);
        foreach (var c in t.Clips) Drop(c.clip);
        t.Clips.Clear();
        if (t.Playing != null) Drop(t.Playing, 1f);
        Debug.Log($"[GOLIATH brain] {t.Name}: the conversation ends ({why}) after {t.History.Count / 2} exchanges");
    }

    // ---------------------------------------------------------------- the persona (under ~350 tokens)

    /// <summary>Per bestiary theme: what it goes on about, how it greets being picked up, and its threat
    /// when you threaten it ({room}: what it was standing on). Small models follow examples, not essays.</summary>
    static readonly Dictionary<string, (string obsession, string hello, string squish)> Themes = new Dictionary<string, (string, string, string)>
    {
        { "The Drowned", ("water, the river, eels, being cold and wet",
            "Hello? You pinch a lady off your filthy {room} and say HELLO? I've seen cleaner riverbeds.",
            "Squish me and I'll drip river water into your {room} until it rots, you great dry lump.") },
        { "The Hanged", ("ropes, knots, necks and the drop",
            "Hello? I've had a noose round my neck that was gentler than your fingers.",
            "Squish me and I'll hang from your ceiling every night, creaking, right over your {room}.") },
        { "The Plague-Dead", ("the crowd of sick dead you travel with, the pox and the coughing",
            "Hello? Breathe on me again, giant, and we'll be sharing more than a room.",
            "Squish me and my whole cart of dead will cough on your {room} for a hundred years.") },
        { "The Dismembered", ("your missing parts, saws, and who took your pieces",
            "Hello? Have you seen my other hand? It's probably under your {room}, like everything else.",
            "Squish me? I've been sawn in half, you think your sausage fingers scare me?") },
        { "The Buried Alive", ("coffins, dirt, scratching at the lid, the dark",
            "Hello? I clawed through six feet of dirt for THIS view? Your nostrils?",
            "Squish me and I'll bury myself under your {room} and knock all night.") },
        { "The Burned", ("fire, smoke, the stake, the smell of cooking",
            "Hello? Your breath is worse than the smoke that took me.",
            "Squish me and I'll smoulder in your {room} until the whole place catches.") },
        { "The Starved", ("hunger, food, the giant's kitchen, crumbs",
            "Hello? Is that food on your shirt? Give it here, you hoarding mountain.",
            "Squish me? There's nothing left of me to squish, I starved, remember?") },
        { "The Anatomised", ("surgeons, scalpels, jars, being cut open and labelled",
            "Hello? Careful, the surgeon numbered my organs and you're mixing them up.",
            "Squish me and you'll find my liver in a jar under your {room}.") },
        { "The Frozen", ("cold, ice, frostbite, the giant's horribly warm room",
            "Hello? Your fingers are disgustingly warm. Put me back on the cold {room}.",
            "Squish me and I'll frost your {room} solid, you sweaty giant.") },
        { "The Grand Dead", ("your rank, your titles, your grand old tomb",
            "Hello? You will address me as Your Grace, you overgrown peasant.",
            "Squish me? My family tomb is grander than your whole {room}.") },
    };

    static readonly (string, string, string) AnyTheme = ("being dead, haunting, and the giant's room",
        "Hello? You yank me off your grubby {room} and expect manners?",
        "Squish me and I'll haunt your {room} until you move house.");

    string Persona(Talk t)
    {
        Ghost g = t.G;
        Bestiary.Record r = g.Record;
        var th = r != null && r.theme != null && Themes.TryGetValue(r.theme, out var tt) ? tt : AnyTheme;
        RoomScene room = factory.Room;
        string under = g.GroundLabel == SurfaceLabel.None || g.GroundLabel == SurfaceLabel.Floor || g.GroundLabel == SurfaceLabel.Other || g.GroundLabel == SurfaceLabel.Wall
            ? "floor" : g.GroundLabel == SurfaceLabel.Storage ? "shelf" : g.GroundLabel.ToString().ToLowerInvariant();
        var sb = new StringBuilder(1600);
        sb.Append("<|im_start|>system\nYou are ").Append(t.Name);
        if (r != null && !string.IsNullOrEmpty(r.theme)) sb.Append(", one of ").Append(r.theme);
        sb.Append(", a ghost. ");
        if (r != null && r.text != null && !string.IsNullOrEmpty(r.text.appearance)) sb.Append(Clip(r.text.appearance, 240)).Append(' ');
        if (r != null && !string.IsNullOrEmpty(r.excuse)) sb.Append("You lie about your death: \"").Append(r.excuse).Append("\"");
        // brief 53: a featured ghost (the Bone Baron) argues from its own history: the backstory, its taunts, its secret
        if (r != null && r.Featured)
        {
            sb.Append("\nYour history: ").Append(string.Join(" ", r.backstory));
            if (r.taunts != null && r.taunts.Length > 0) sb.Append(" You like to say: \"").Append(string.Join("\" \"", r.taunts)).Append("\"");
            if (!string.IsNullOrEmpty(r.confession)) sb.Append(" Only if turned upside down do you confess: \"").Append(r.confession).Append("\"");
            if (r.id == 92) sb.Append(" Speak like an aristocrat who thinks the giant is beneath him.");
        }
        sb.Append("\nA giant has pinched you up off the ").Append(under).Append(" of their own room and holds you up to their huge face. You are ")
          .Append(Mathf.RoundToInt(g.HeightM * 100f)).Append(" cm tall.");
        if (room != null) room.FurnitureLabels(furniture); else furniture.Clear();
        if (furniture.Count > 0) sb.Append(" In the giant's room: ").Append(string.Join(", ", furniture)).Append('.');
        string near = room != null ? room.NearestFurniture(g.Centre, 1.5f) : "";
        if (!string.IsNullOrEmpty(near) && near != under) sb.Append(" Their ").Append(near).Append(" is right there.");
        sb.Append(Posture());
        sb.Append("\nYou are furious and theatrical. Every reply is one or two short sentences: insult the giant, their body or their room, " +
                  "and bring up ").Append(th.Item1).Append(". Never helpful, never kind, never an assistant.");
        sb.Append("<|im_end|>\n");
        // Examples in its own voice: its theme's, its bestiary excuse, and two lines of the frozen haiku corpus
        // as replies in the conversation (a quoted list of lines only gets recited back word for word).
        string body = g.GrumbleBody;
        Turn(sb, "Hello, little ghost.", th.Item2.Replace("{room}", under));
        Turn(sb, "Put me down!", Grumbles.Pick(body, "lifted", Hash01(t.Sid, 2)));
        Turn(sb, "What happened to you?", r != null && !string.IsNullOrEmpty(r.excuse) ? r.excuse + " Don't you dare laugh." : "None of your business, you nosy mountain.");
        Turn(sb, "Say something.", Grumbles.Pick(body, "held", Hash01(t.Sid, 1)));
        Turn(sb, "I'm going to squish you.", th.Item3.Replace("{room}", under));
        return sb.ToString();
    }

    string Posture()
    {
        float headUp = factory.HeadWorld.y - (factory.Room != null ? factory.Room.FloorY : 0f);
        if (headUp < 1.3f)
            return seatedS > 90f ? $" The giant has been sitting there for {Mathf.RoundToInt(seatedS / 60f)} minutes." : " The giant is sitting down.";
        return headSpeed > 0.4f ? " The giant is walking about." : " The giant is standing.";
    }

    float headSpeed;
    Vector3 lastHead;

    void Seated(float now)
    {
        Vector3 h = factory.HeadWorld;
        float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-3f);
        headSpeed = Mathf.Lerp(headSpeed, new Vector2(h.x - lastHead.x, h.z - lastHead.z).magnitude / dt, 0.05f);
        lastHead = h;
        float headUp = h.y - (factory.Room != null ? factory.Room.FloorY : 0f);
        seatedS = headUp < 1.3f ? seatedS + dt : 0f;
    }

    static void Turn(StringBuilder sb, string user, string ghost)
    {
        sb.Append("<|im_start|>user\n").Append(user).Append("<|im_end|>\n<|im_start|>assistant\n").Append(ghost).Append("<|im_end|>\n");
    }

    static string Clip(string s, int max)
    {
        if (s.Length <= max) return s;
        int cut = s.LastIndexOf('.', max);
        return cut > 40 ? s.Substring(0, cut + 1) : s.Substring(0, max);
    }

    static float Hash01(int a, int b)
    {
        uint x = (uint)(a * 73856093) ^ (uint)(b * 19349663);
        x ^= x >> 13;
        x *= 0x5bd1e995;
        x ^= x >> 15;
        return (x & 0xffffff) / (float)0x1000000;
    }

    // ---------------------------------------------------------------- 1. your words

    /// <summary>The mic (when a ghost is held and the ear is up) plus any injected PCM, through the VAD.</summary>
    void Listen(float now)
    {
        // Brief 43: ONE owner for the device. SmugRoast opened the same mic with its own Microphone.Start (1 s ring)
        // and each Start restarted the device under the other: GhostArgue's clip went stale (brief 40's NRE), and
        // GhostArgue's Microphone.End on letting go silenced SmugRoast. Now the mic stays open while it is allowed
        // and SmugRoast reads this clip (SharedMic).
        bool want = micAllowed;
        if (want && mic == null) OpenMic(now);
        if (!want && mic != null)
        {
            if (micOffSince < 0f) micOffSince = now;
            if (now - micOffSince > 2f)
            {
                Microphone.End(null);
                mic = null;
                SharedMic = null;
                micOffSince = -1f;
                micAttempts = 0;
                micRetryAt = 0f;
                Debug.Log("[GOLIATH ear] mic closed: no ghost held");
            }
        }
        else micOffSince = -1f;
        if (mic != null)
        {
            int pos = Microphone.GetPosition(null);
            int len = mic.samples;
            if (len <= 0) { mic = null; return; }
            int avail = (pos - micRead + len) % len;
            while (avail > 0)
            {
                int n = Mathf.Min(avail, Mathf.Min(micChunk.Length, len - micRead));
                if (n <= 0) break;
                float[] chunk = n == micChunk.Length ? micChunk : new float[n];
                mic.GetData(chunk, micRead);
                if (soaking)
                {
                    // the soak's mic check: the samples arrive (the injected phrase is the VAD's input instead)
                    micCheckSamples += n;
                    for (int i = 0; i < n; i++) micCheckSum += chunk[i] * chunk[i];
                }
                else
                {
                    float mp = 0f;
                    for (int i = 0; i < n; i++)
                    {
                        Push(chunk[i], now);
                        float ab = chunk[i] < 0f ? -chunk[i] : chunk[i];
                        if (ab > mp) mp = ab;
                    }
                    micPeak = Mathf.Max(micPeak, mp);
                    micSamples += n;
                }
                micRead = (micRead + n) % len;
                avail -= n;
            }
        }
        if (mic != null && now >= micLogAt)
        {
            micLogAt = now + 5f;
            bool granted = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            granted = UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#endif
            // brief 46: zeros (or nothing) while the soak's check isn't swallowing the samples = a dead capture
            // Brief 78: never count the pause's silence — the headset-off/backgrounded mic is muted by the OS
            // (RECORD_AUDIO is foreground-only), and counting those windows made the b76 privacy prompt open the
            // Settings panel over the player's face the moment they put the headset on (3 Dec session).
            bool dead = !soaking && !GameManager.Paused && Application.isFocused && (micSamples == 0 || micPeak < 1e-5f);
            deadWindows = dead ? deadWindows + 1 : 0;
            Debug.Log($"[GOLIATH ear] mic live: {micSamples} samples in the last 5 s, peak {Db(micPeak)}, noise floor {Db(noise)}, " +
                      $"RECORD_AUDIO {(granted ? "granted" : "NOT granted")}, recording {Microphone.IsRecording(null)}, reopens {micRestarts}, " +
                      $"{(dead ? $"DEAD ({deadWindows} window(s))" : "live")}, {(inPhrase ? "in a phrase" : "listening")}, {talks.Count} conversation(s)");
            micSamples = 0;
            micPeak = 0f;
            if (!granted) { micAllowed = false; Debug.Log("[GOLIATH ear] RECORD_AUDIO revoked while open: the mic closes"); }
            else if (deadWindows >= 2 && micRestarts < 20)
                ReopenMic("10 s of digital silence (peak under -100 dBFS) with RECORD_AUDIO granted");
            // Brief 73 (the founder, 2 Dec: "the ghost does not talk back... i can't grasp many of the ghost"):
            // RECORD_AUDIO is granted yet AudioRecord delivers pure digital silence — the classic signature of
            // the Quest system mic privacy switch being off, which reopens cannot fix. Tell the player where to
            // look instead of silently never replying. Throttled to one note per 30 s.
            // Brief 76 (the founder, 2 Dec: "prompt the settings microphone to turn on for the game, it was working
            // like that before"): the FIRST detection opens the headset's Privacy settings itself (once per
            // session) — the prompt the founder asked for; later detections only remind.
            if (granted && deadWindows >= 4 && now >= deadTelegraphAt)
            {
                deadTelegraphAt = now + 30f;
                if (!micSettingsOpened)
                {
                    micSettingsOpened = true;
                    if (game != null) game.Telegraph("The mic hears nothing — opening the headset's Privacy settings: flip Microphone ON, then the ghosts can hear you.", 9f);
                    OpenPrivacySettings();
                }
                else if (game != null) game.Telegraph("The mic still hears nothing — Settings → Privacy → Microphone must be ON for the ghosts to hear you.", 8f);
            }
        }
        // the scripted utterance: fed at the real-time rate, as a mic would
        int due = Mathf.Min(inject.Count, Mathf.CeilToInt(Time.unscaledDeltaTime * Rate) + 32);
        for (int i = 0; i < due; i++) Push(inject.Dequeue(), now);
    }

    void Push(float x, float now)
    {
        frame[frameFill++] = x;
        if (frameFill < Frame) return;
        frameFill = 0;
        Vad(now);
    }

    void Vad(float now)
    {
        float sum = 0f, pk = 0f;
        for (int i = 0; i < Frame; i++)
        {
            float v = frame[i];
            sum += v * v;
            pk = Mathf.Max(pk, Mathf.Abs(v));
        }
        float rms = Mathf.Sqrt(sum / Frame);
        bool echo = AnySpeaking(now);
        float gate = Mathf.Max(noise * (inPhrase ? holdK : startK), minRms);
        if (echo && !inPhrase) gate = Mathf.Max(gate, echoRms);
        bool voiced = rms > gate;
        // brief 58: the floor also creeps up under a steady voiced level (a fan over the low gate must not hold a phrase open forever)
        if (!inPhrase) noise = Mathf.Lerp(noise, Mathf.Max(rms, 1e-5f), voiced ? 0.002f : 0.05f);
        voicedRun = voiced ? voicedRun + 1 : 0;

        // 2. the voice's energy, at once: the shout
        // brief 58: relative to the player's own speech level (the mic's gain is ~50 dB under the soak's broadcast level)
        if (voiced) speechLevel = Mathf.Lerp(speechLevel, rms, 0.02f);
        float shoutAt = Mathf.Min(shoutRms, Mathf.Max(0.004f, speechLevel * 8f));
        loudRun = rms > shoutAt ? loudRun + Frame / (float)Rate : 0f;
        if (loudRun >= shoutHoldS) { loudRun = -10f; Shout(now, rms); }
        if (rms <= shoutAt && loudRun < 0f) loudRun = 0f;

        if (!inPhrase)
        {
            var copy = (float[])frame.Clone();
            preroll.Enqueue(copy);
            while (preroll.Count > Mathf.CeilToInt(prerollS * Rate / Frame)) preroll.Dequeue();
            if (voicedRun >= 2 && (talks.Count > 0 || vadSoak))
            {
                inPhrase = true;
                phrase.Clear();
                foreach (float[] f in preroll) phrase.AddRange(f);
                phraseStart = now;
                voicedTotal = 0f;
                phrasePeak = 0f;
                lastVoiced = now;
                Talk t = Focus();
                if (t != null) { t.RantNoted = false; if (t.St == State.Idle) { t.St = State.Hearing; Say(t, "<i>*perks up*</i>"); } } // brief 63: the player SEES it hear them
            }
            return;
        }
        phrase.AddRange(frame);
        phrasePeak = Mathf.Max(phrasePeak, pk);
        if (voiced)
        {
            lastVoiced = now;
            voicedTotal += Frame / (float)Rate;
        }
        Talk ft = Focus();
        if (ft != null && voicedTotal >= rantS && !ft.RantNoted) Rant(ft, now);
        float dur = phrase.Count / (float)Rate;
        if (now - lastVoiced < endSilenceS && dur < maxPhraseS) return;
        inPhrase = false;
        voicedRun = 0;
        // keep 0.25 s after the last voiced frame
        int keep = Mathf.Min(phrase.Count, Mathf.CeilToInt((dur - Mathf.Max(0f, now - lastVoiced - 0.25f)) * Rate));
        if (ft != null && ft.St == State.Hearing) ft.St = State.Idle;
        if (voicedTotal < minVoicedS)
        {
            if (ft != null || vadSoak) Debug.Log($"[GOLIATH ear] t={now:F2}: VAD blip {voicedTotal:F2} s voiced, ignored (noise floor {Db(noise)})");
            return;
        }
        float[] pcm = new float[keep];
        phrase.CopyTo(0, pcm, 0, keep);
        vadCloses++;
        if (ft == null)
        {
            if (vadSoak) SoakHeard(pcm, now, lastVoiced, voicedTotal);
            return;
        }
        Heard(ft, pcm, now, lastVoiced, voicedTotal);
    }

    /// <summary>The held ghost nearest the eye hears the phrase.</summary>
    Talk Focus()
    {
        Talk best = null;
        float bd = float.PositiveInfinity;
        Vector3 eye = factory.HeadWorld;
        for (int i = 0; i < talks.Count; i++)
        {
            float d = Vector3.Distance(talks[i].G.Centre, eye) + (talks[i].G.Held ? 0f : 10f);
            if (d < bd) { bd = d; best = talks[i]; }
        }
        return best;
    }

    bool AnySpeaking(float now)
    {
        for (int i = 0; i < talks.Count; i++) if (talks[i].PlayingUntil > now - 0.25f) return true;
        return false;
    }

    int phrasesHeard;

    void Heard(Talk t, float[] pcm, float now, float lastVoicedAt, float voiced)
    {
        // Preserve the answer already being generated instead of repeatedly cancelling it.
        if (t.Exchange && (t.St == State.Thinking || t.ReplyGen >= 0 || t.Pending > 0))
        {
            t.NextPhrase = pcm;
            t.NextPhraseClosed = now;
            t.NextPhraseLastVoiced = lastVoicedAt;
            t.NextPhraseVoiced = voiced;
            Debug.Log($"[GOLIATH ear] {t.Name}: follow-up queued until the current answer finishes");
            return;
        }
        phrasesHeard++;
        float dur = pcm.Length / (float)Rate;
        Debug.Log($"[GOLIATH ear] t={now:F2}: VAD phrase {dur:F2} s ({voiced:F2} s voiced, peak {Db(phrasePeak)}, noise floor {Db(noise)}) " +
                  $"closed {now - lastVoicedAt:F2} s after the last word -> {t.Name}");
        Interrupt(t, "you spoke");
        t.Exchange = true;
        t.Heard = "";
        t.PhraseLastVoiced = lastVoicedAt;
        t.PhraseClosed = now;
        t.FirstTokenAt = t.FirstVoiceAt = -1f;
        t.VoiceNotBefore = now + thinkBeatS;
        t.St = State.Thinking;
        t.LastActivity = now;
        // The thinking beat: it leans in and sucks air through its teeth.
        Say(t, "<i>*leans in* tsss...</i>");
        if (factory.Voices != null) factory.Voices.Play(Sfx.Whoosh, t.G.Centre, 0.35f, 1.9f);
        int epoch = t.Epoch;
        Normalize(pcm);
        ai.Transcribe(pcm, pcm.Length, (text, ms) =>
        {
            t.SttMs = ms;
            Debug.Log($"[GOLIATH ear] transcript \"{text}\" in {ms:F0} ms ({dur:F2} s of audio) for {t.Name}");
            if (epoch != t.Epoch || !Alive(t)) return;
            if (string.IsNullOrWhiteSpace(text) || text.StartsWith("[") && text.EndsWith("]") && !Laugh(text))
            {
                // Founder's law (brief 62): no canned dialogue. Even the unintelligible case
                // goes through the LLM — generated, in character, varied every time.
                Ask(t, "The player said something to you but you could not make out the words. "
                     + "Ask them to repeat it or react in character to a muffled mumble, one short sentence.",
                    "unintelligible -> LLM");
                return;
            }
            t.Heard = text;
            if (Rude(text)) t.G.Gesture(Ghost.HeldGesture.HeadShake); // brief 43: a shake of the head at your worst points
            if (t.PrefixTokens < 0) Ask(t, "The player is about to speak to you and your memory is still settling. "
                + "Say one short impatient line in character.", "fast path (its persona is still being read)");
            else Ask(t, text, "your words");
        });
    }

    // ---------------------------------------------------------------- fast-path interjections (no LLM)

    static readonly string[] YesWords = { "yes", "yeah", "yep", "yup", "sure", "okay", "ok" };
    static readonly string[] NoWords = { "no", "nope", "nah", "never" };

    /// <summary>Brief 69: the corpus lines for a moment this ghost has not said yet. When the corpus runs
    /// out the pool refills (and logs it), so a haunting line never repeats while any line is still fresh.</summary>
    public static List<string> FreshPool(HashSet<string> said, string body, string moment)
    {
        List<string> all = Grumbles.For(body, moment);
        var fresh = new List<string>(all.Count);
        for (int i = 0; i < all.Count; i++)
            if (!said.Contains(all[i])) fresh.Add(all[i]);
        if (fresh.Count == 0 && all.Count > 0)
        {
            for (int i = 0; i < all.Count; i++) said.Remove(all[i]);
            fresh.AddRange(all);
            Debug.Log($"[GOLIATH grumble] the {body}/{moment} corpus is exhausted: the pool refills");
        }
        return fresh;
    }

    /// <summary>Brief 69: takes one line out of a fresh pool (r in [0, 1)) and remembers it as said.</summary>
    public static string Take(HashSet<string> said, List<string> pool, float r)
    {
        if (pool == null || pool.Count == 0) return "";
        int i = Mathf.Min((int)(r * pool.Count), pool.Count - 1);
        string line = pool[i];
        pool.RemoveAt(i);
        said.Add(line);
        return line;
    }

    /// <summary>Brief 69: a corpus line the ghost has not said yet (the pool refills when exhausted).</summary>
    public static string Fresh(HashSet<string> said, string body, string moment, float r)
        => Take(said, FreshPool(said, body, moment), r);

    string FastPath(Talk t, string text)
    {
        string s = Norm(text);
        string[] w = s.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
        string body = t.G.GrumbleBody;
        Bestiary.Record r = t.G.Record;
        if (Laugh(text)) return Fresh(t.G.SaidLines, body, "thrown", Random.value);
        if (s.Contains("liar") || s.Contains("you lie") || s.Contains("lying"))
            return r != null && !string.IsNullOrEmpty(r.excuse) ? r.excuse : Fresh(t.G.SaidLines, body, "held", Random.value);
        if (s.Contains("shut up") || s == "quiet" || s == "be quiet" || s == "silence") return Fresh(t.G.SaidLines, body, "dropped", Random.value);
        string first = t.Name.Split(' ')[0].ToLowerInvariant();
        if (w.Length <= 3 && first.Length > 2 && s.Contains(first))
            return r != null && !string.IsNullOrEmpty(r.excuse) ? r.excuse : Fresh(t.G.SaidLines, body, "lifted", Random.value);
        if (w.Length > 0 && w.Length <= 2)
        {
            if (System.Array.IndexOf(YesWords, w[0]) >= 0) return Fresh(t.G.SaidLines, body, "held", Random.value);
            if (System.Array.IndexOf(NoWords, w[0]) >= 0) return Fresh(t.G.SaidLines, body, "lifted", Random.value);
        }
        return null;
    }

    static readonly string[] RudeWords = { "no", "liar", "lie", "squish", "kill", "crush", "ugly", "stupid", "shut", "die", "dead", "never", "wrong", "smell", "stink", "idiot", "hate" };

    /// <summary>Brief 43: one of your worst points (it shakes its head before it answers).</summary>
    static bool Rude(string text)
    {
        string[] w = Norm(text).Split(' ');
        for (int i = 0; i < w.Length; i++)
            for (int k = 0; k < RudeWords.Length; k++)
                if (w[i] == RudeWords[k] || w[i].StartsWith(RudeWords[k]) && RudeWords[k].Length >= 4) return true;
        return false;
    }

    static bool Laugh(string text)
    {
        string s = text.ToLowerInvariant();
        return s.Contains("laugh") || s.Contains("haha") || s.Contains("ha ha") || s.Contains("hehe") || s.Contains("chuckl");
    }

    static string Norm(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s.ToLowerInvariant()) sb.Append(char.IsLetterOrDigit(c) || c == '\'' ? c : ' ');
        return string.Join(" ", sb.ToString().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>An answer without the brain: the bubble at once, spoken as soon as the voice has it.</summary>
    void Answer(Talk t, string line, string why)
    {
        Debug.Log($"[GOLIATH brain] {t.Name} answers by {why}: \"{line}\" ({(t.PhraseClosed > 0f ? (Time.unscaledTime - t.PhraseClosed) * 1000f : 0f):F0} ms after the phrase closed, no LLM)");
        Remember(t, t.Heard, line);
        t.Unsent.Add(string.IsNullOrEmpty(t.Heard) ? "(The giant mumbles.)" : t.Heard);
        t.Unsent.Add(line);
        while (t.Unsent.Count > 4) t.Unsent.RemoveRange(0, 2);
        SpeakLine(t, line, Time.unscaledTime, why);
    }

    // ---------------------------------------------------------------- the brain

    void Ask(Talk t, string user, string why, bool retry = false)
    {
        if (!Alive(t)) return;
        var turns = new StringBuilder(512);
        int from = Mathf.Max(0, t.History.Count - 2 * historyTurns);
        for (int i = from; i + 1 < t.History.Count; i += 2) Turn(turns, t.History[i], t.History[i + 1]);
        // brief 80: on the retry the user turn carries the nudge, so the model steers off its own repeat
        turns.Append("<|im_start|>user\n").Append(retry ? user + " (Answer with something completely new — never anything you have said before.)" : user).Append("<|im_end|>\n<|im_start|>assistant\n");
        // the cheap path: the conversation is already in the cache, so only the new turns are read
        string follow = null;
        if (t.InCache)
        {
            var f = new StringBuilder(256);
            f.Append("<|im_end|>\n");
            for (int i = 0; i + 1 < t.Unsent.Count; i += 2) Turn(f, t.Unsent[i], t.Unsent[i + 1]);
            f.Append("<|im_start|>user\n").Append(retry ? user + " (Answer with something completely new — never anything you have said before.)" : user).Append("<|im_end|>\n<|im_start|>assistant\n");
            follow = f.ToString();
        }
        t.InCache = true;
        t.Unsent.Clear();
        t.LastUser = user;
        t.Reply.Length = 0;
        t.Sentence.Length = 0;
        t.Tokens = 0;
        t.St = State.Thinking;
        t.LastActivity = Time.unscaledTime;
        int epoch = t.Epoch;
        float asked = Time.unscaledTime;
        Debug.Log($"[GOLIATH brain] t={asked:F2}: {t.Name} thinks ({why}): \"{user}\" (slot {t.Slot}, {t.History.Count / 2} earlier exchanges, brain backlog {ai.BrainBacklog})");
        t.Spoken = 0;
        int gen = -1;
        bool finished = false;
        // it argues, it does not lecture: two sentences, or a new line (the model starting another turn), end it
        void Finish(string all, int tokens, float firstMs, float totalMs)
        {
            finished = true;
            t.ReplyGen = -1;
            string line = Clean(all ?? "");
            bool loop = line.Length > 0 && Repeats(t, line); // brief 80: any of its recent lines, not just the last
            if (loop && !t.Retried)
            {
                // brief 80: a repeat is asked again ONCE, nudged and hotter — never served to the player twice
                t.Retried = true;
                Debug.Log($"[GOLIATH brain] {t.Name}: the model repeated a recent line (\"{line}\"): asking again, nudged and hotter");
                Ask(t, t.LastUser, "repeated itself", true);
                return;
            }
            if (Refusal(line) || line.Length < 2 || loop)
            {
                Debug.Log($"[GOLIATH brain] {t.Name}: the model {(loop ? "repeated its last reply" : "broke character")} (\"{line}\"): a corpus line instead");
                line = Fresh(t.G.SaidLines, t.G.GrumbleBody, "held", Random.value);
                t.InCache = false; // the cache holds the broken reply: rebuild from the history next time
                t.Sentence.Length = 0;
                Interrupt(t, "broke character");
                SpeakLine(t, line, Time.unscaledTime, "corpus (broke character)");
            }
            else
            {
                Say(t, line);
                string rest = Clean(t.Sentence.ToString());
                t.Sentence.Length = 0;
                if (Words(rest) >= 1) Voice(t, rest, epoch);
                else if (t.Spoken == 0) t.St = State.Idle;
            }
            Remember(t, t.LastUser, line);
            Debug.Log($"[GOLIATH brain] {t.Name} replies \"{line}\": {tokens} tokens, first token {firstMs:F0} ms, " +
                      $"all {totalMs:F0} ms ({(totalMs > firstMs && firstMs >= 0f ? (tokens - 1) * 1000f / (totalMs - firstMs) : 0f):F1} tok/s) after asking; " +
                      $"phrase closed -> first token {(t.Exchange && t.FirstTokenAt > 0f ? (t.FirstTokenAt - t.PhraseClosed) * 1000f : -1f):F0} ms " +
                      $"(stt {t.SttMs:F0} ms, persona {t.PrefixTokens} tokens cached)");
        }
        gen = ai.Reply(t.Slot, follow, turns.ToString(), maxTokens, retry ? temperature + 0.15f : temperature, // brief 80: hotter on the retry
            piece =>
            {
                if (finished || epoch != t.Epoch || !Alive(t)) return;
                if (t.FirstTokenAt < 0f) t.FirstTokenAt = Time.unscaledTime;
                t.Tokens++;
                int nl = piece.IndexOf('\n');
                bool stop = nl >= 0 && Words(t.Reply.ToString() + piece.Substring(0, nl)) >= 2;
                if (nl >= 0) piece = piece.Substring(0, nl);
                t.Reply.Append(piece);
                t.Sentence.Append(piece);
                Say(t, Clean(t.Reply.ToString()));
                string sent = t.Sentence.ToString();
                int cut = Boundary(sent, ".!?", 3);
                if (cut > 0)
                {
                    // a whole sentence (the boundary can sit inside a token: ". Finally")
                    t.Sentence.Remove(0, cut);
                    Voice(t, Clean(sent.Substring(0, cut)), epoch);
                    if (++t.Spoken >= 2) stop = true;
                }
                else if (t.Spoken == 0 && t.Clips.Count == 0 && t.Pending == 0 && (cut = Boundary(sent, ",;:\u2014", 5)) > 0)
                {
                    // the first words go to the voice at the first comma: it starts talking sooner
                    t.Sentence.Remove(0, cut);
                    Voice(t, Clean(sent.Substring(0, cut)), epoch);
                }
                if (!stop) return;
                ai.CancelReply(gen);
                Finish(t.Reply.ToString(), t.Tokens, t.FirstTokenAt > 0f ? (t.FirstTokenAt - asked) * 1000f : -1f, (Time.unscaledTime - asked) * 1000f);
            },
            (all, tokens, firstMs, totalMs, ok) =>
            {
                if (tokens < 0) t.InCache = false; // the native side refused: the cache is not this conversation
                if (finished) return;
                t.ReplyGen = -1;
                if (epoch == t.Epoch && !ok) t.St = State.Idle;
                if (!ok || epoch != t.Epoch || !Alive(t)) return;
                Finish(all, tokens, firstMs, totalMs);
            });
        t.ReplyGen = gen;
    }

    void Remember(Talk t, string user, string line)
    {
        if (string.IsNullOrEmpty(user)) user = "(The giant glares at you.)";
        t.History.Add(user);
        t.History.Add(line);
        while (t.History.Count > 2 * historyTurns) t.History.RemoveRange(0, 2);
        t.LastLine = line;
        t.Retried = false; // brief 80: a served line clears the retry flag (set again by the next repeat)
        t.Recent.Add(line); // brief 80: the no-repeat window
        while (t.Recent.Count > 4) t.Recent.RemoveAt(0);
    }

    /// <summary>Brief 80: true when this line (normalized) matches its last line or any of its recent ones —
    /// the founder heard the same haunting twice and called it out.</summary>
    static bool Repeats(Talk t, string line)
    {
        string n = Norm(line);
        if (string.Equals(n, Norm(t.LastLine))) return true;
        for (int i = 0; i < t.Recent.Count; i++) if (string.Equals(n, Norm(t.Recent[i]))) return true;
        return false;
    }

    /// <summary>The length of s up to and including its first mark (one of marks) that ends a run of at least
    /// minWords words and is followed by a space (or ends s); 0 when there is none yet.</summary>
    static int Boundary(string s, string marks, int minWords)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (marks.IndexOf(s[i]) < 0) continue;
            if (i + 1 < s.Length && s[i + 1] != ' ' && marks.IndexOf(s[i + 1]) < 0) continue;
            int end = i + 1;
            while (end < s.Length && marks.IndexOf(s[end]) >= 0) end++; // "?!", "..."
            if (end < s.Length && s[end] != ' ') continue;
            if (Words(s.Substring(0, end)) >= minWords) return end;
        }
        return 0;
    }

    static int Words(string s) => s.Split(new[] { ' ', '\n' }, System.StringSplitOptions.RemoveEmptyEntries).Length;

    static bool Refusal(string s)
    {
        string l = s.ToLowerInvariant();
        return l.Contains("assist") || l.Contains("as an ai") || l.Contains("language model") || l.Contains("i'm sorry, but") ||
               l.Contains("i can't help") || l.Contains("i cannot help") || l.Contains("<|");
    }

    /// <summary>The reply as the bubble and the voice take it: no quotes, no speaker label, no markup, no emoji.</summary>
    static string Clean(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (char.IsSurrogate(c) || c == '*' || c == '"' || c == '\u201c' || c == '\u201d' || c == '<' || c == '>' || c == '#') continue;
            sb.Append(c == '\n' ? ' ' : c);
        }
        string r = sb.ToString().Trim();
        int colon = r.IndexOf(':');
        if (colon > 0 && colon < 28 && Words(r.Substring(0, colon)) <= 3) r = r.Substring(colon + 1).Trim(); // "Nell: ..."
        return r;
    }

    // ---------------------------------------------------------------- the voice

    /// <summary>A line straight to the bubble and the voice (corpus, interjections).</summary>
    void SpeakLine(Talk t, string line, float now, string why)
    {
        Say(t, line);
        t.LastActivity = now;
        Voice(t, line, t.Epoch);
    }

    void Voice(Talk t, string text, int epoch)
    {
        if (string.IsNullOrWhiteSpace(text) || !Alive(t)) return;
        // Brief 60 (the founder: "none of them speak at all"): every fixed line (the corpus, the interjections) is baked on
        // the PC by tools/bake_lines.py and plays at once; only the LLM's own replies wait on the headset's synthesis.
        AudioClip baked = Baked(text, t.Sid);
        if (baked != null)
        {
            t.Clips.Enqueue((baked, text, epoch, 0f));
            t.St = State.Speaking;
            return;
        }
        if (ai == null || !ai.VoiceReady)
        {
            // Tier 2: brief 27's procedural voice carries the line's rhythm; the bubble carries the words.
            if (factory.Voices != null) factory.Voices.Say(t.G, VoiceKind.Mutter);
            t.PlayingUntil = Time.unscaledTime + 0.07f * text.Length;
            return;
        }
        // Brief 53 (brief 50's budget): Kokoro is slower than piper per sentence, so a long sentence is spoken in two halves
        // at its first clause break: the first half plays while the second is still being synthesised (the voice
        // thread is first in, first out, so the halves keep their order).
        if (ai.Kokoro && Words(text) > 8)
        {
            int cut = ClauseBreak(text);
            if (cut > 0)
            {
                VoicePiece(t, text.Substring(0, cut + 1).Trim(), epoch);
                VoicePiece(t, text.Substring(cut + 1).Trim(), epoch);
                t.St = State.Speaking;
                return;
            }
        }
        VoicePiece(t, text, epoch);
        t.St = State.Speaking;
    }

    /// <summary>Brief 60: a speech clip is freed when it is done, unless it is a baked asset (Resources/Lines: shared, reused).</summary>
    void Drop(AudioClip c, float after = 0f)
    {
        if (c == null || c.name.StartsWith("m_") || c.name.StartsWith("f_")) return;
        Destroy(c, after);
    }

    /// <summary>Brief 60: the PC-baked clip of a fixed line (Resources/Lines/m_|f_ + FNV-1a 32 of its UTF-8), or null.
    /// Female Kokoro packs (af_*, bf_*) take the bf_emma take, the rest am_onyx; the creature's pitch is applied on playback.</summary>
    static AudioClip Baked(string text, int sid)
    {
        uint h = 0x811C9DC5;
        foreach (byte b in Encoding.UTF8.GetBytes(text)) h = (h ^ b) * 0x01000193;
        bool female = sid <= LocalAI.AfSky || sid >= LocalAI.BfAlice && sid <= LocalAI.BfLily;
        return Resources.Load<AudioClip>("Lines/" + (female ? "f_" : "m_") + h.ToString("x8"));
    }

    /// <summary>Brief 53: the first comma, semicolon, colon or dash after the third word (-1: none).</summary>
    static int ClauseBreak(string text)
    {
        int words = 0;
        for (int i = 0; i < text.Length - 4; i++)
        {
            char c = text[i];
            if (c == ' ') words++;
            if (words >= 3 && (c == ',' || c == ';' || c == ':' || c == '\u2014')) return i;
        }
        return -1;
    }

    void VoicePiece(Talk t, string text, int epoch)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        t.Pending++;
        float speed = 1f; // Speech plays at natural pitch; do not compensate for the removed pitch effect.
        ai.Speak(text, t.Sid, speed, (pcm, ms) =>
        {
            // Brief 60: only this epoch's sentences count (Interrupt zeroes Pending; a stale callback drove it to -1 and the
            // talk never left Speaking: no silence fill, no reply state, a mute ghost for the rest of the hold)
            if (epoch == t.Epoch) t.Pending = Mathf.Max(0, t.Pending - 1);
            if (pcm == null)
            {
                Debug.Log($"[GOLIATH voice] {t.Name}: the voice returned nothing for \"{text}\" ({ms:F0} ms)");
                // brief 65 (the founder: "i still dont hear the voice of the replying monster"): a silent failure must not
                // be silent — the player learns the voice broke, not that the ghost ignored them
                if (game != null) game.Telegraph($"{t.Name}'s voice broke — it still hears you. Try again.", 3f);
            }
            if (pcm == null || epoch != t.Epoch || !Alive(t)) return;
            // Level quieter generated lines before limiting; source volume alone already saturates at 1.
            double energy = 0;
            for (int i = 0; i < pcm.Length; i++) energy += (double)pcm[i] * pcm[i];
            float rms = (float)System.Math.Sqrt(energy / System.Math.Max(1, pcm.Length));
            float speechDrive = rms > 0.0001f ? Mathf.Clamp(0.32f / rms, 5f, 16f) : 5f;
            for (int i = 0; i < pcm.Length; i++) pcm[i] = 0.95f * (float)System.Math.Tanh(pcm[i] * speechDrive);
            AudioClip clip = AudioClip.Create("Speech " + t.Name, pcm.Length, 1, ai.VoiceRate, false);
            clip.SetData(pcm, 0);
            t.Clips.Enqueue((clip, text, epoch, ms));
        });
    }

    void Playback(Talk t, float now)
    {
        if (t.Playing != null && now >= t.PlayingUntil)
        {
            Drop(t.Playing);
            t.Playing = null;
        }
        if (t.Playing != null || t.Clips.Count == 0)
        {
            if (t.Playing == null && t.Clips.Count == 0 && t.Pending == 0 && t.ReplyGen < 0 && t.St == State.Speaking)
            {
                t.St = State.Idle;
                t.LastActivity = now;
            }
            return;
        }
        if (now < t.VoiceNotBefore) return; // the thinking beat
        var c = t.Clips.Dequeue();
        if (c.epoch != t.Epoch) { Drop(c.clip); return; }
        AudioSource src = factory.Voices != null ? factory.Voices.Speech(t.G, c.clip, t.Pitch) : null;
        if (src == null) { Drop(c.clip); return; }
        t.Playing = c.clip;
        t.PlayingUntil = now + c.clip.length / t.Pitch;
        t.LastActivity = now;
        string lat = "";
        if (t.Exchange && t.FirstVoiceAt < 0f)
        {
            t.FirstVoiceAt = now;
            t.Exchange = false;
            lat = $"; FIRST SPOKEN REPLY {(now - t.PhraseLastVoiced):F2} s after your last word, {(now - t.PhraseClosed):F2} s after the VAD closed the phrase " +
                  $"(stt {t.SttMs:F0} ms, first token {(t.FirstTokenAt > 0f ? (t.FirstTokenAt - t.PhraseClosed) * 1000f : -1f):F0} ms, tts {c.ms:F0} ms, beat {thinkBeatS:F1} s)";
        }
        Debug.Log($"[GOLIATH voice] t={now:F2}: {t.Name} says \"{c.text}\" ({ai.VoiceName} voice {t.Sid}, pitch {t.Pitch:F2}, {c.clip.length:F2} s, synthesised in {c.ms:F0} ms){lat}");
    }

    void Interrupt(Talk t, string why)
    {
        bool speaking = t.Playing != null || t.Clips.Count > 0 || t.ReplyGen >= 0;
        t.Epoch++;
        if (t.ReplyGen >= 0) { ai.CancelReply(t.ReplyGen); t.ReplyGen = -1; }
        foreach (var c in t.Clips) Drop(c.clip);
        t.Clips.Clear();
        if (t.Playing != null)
        {
            if (factory.Voices != null) factory.Voices.Silence(t.G);
            Drop(t.Playing, 0.5f);
            t.Playing = null;
        }
        t.PlayingUntil = -1f;
        t.Pending = 0;
        t.Sentence.Length = 0;
        t.St = State.Idle;
        if (why != "you spoke") t.Exchange = false; // an interjection is not the reply to your phrase
        if (speaking) Debug.Log($"[GOLIATH voice] {t.Name} cut off mid-sentence ({why})");
    }

    void Say(Talk t, string line)
    {
        t.CaptionLine = line;
        grab.SayLine(t.G, line);
    }

    void UpdateCaption(Talk t)
    {
        bool visible = GoliathSettings.GhostCaptions && !t.G.Held && !string.IsNullOrWhiteSpace(t.CaptionLine);
        if (!visible) { if (t.Caption != null) t.Caption.gameObject.SetActive(false); return; }
        var juice = GetComponent<KillJuice>();
        Camera eye = Camera.main;
        if (juice == null || eye == null) return;
        if (t.Caption == null)
        {
            t.Caption = juice.MakeText("Ghost dialogue", null, Color.white, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f));
            t.Caption.outlineWidth = 0.25f;
            t.Caption.outlineColor = Color.black;
        }
        Vector3 at = t.G.Centre + Vector3.up * (t.G.HeightM * 0.5f + 0.03f);
        t.Caption.text = t.CaptionLine;
        t.Caption.fontSize = juice.FontSizeFor(32f, Mathf.Max(0.1f, Vector3.Distance(eye.transform.position, at)));
        t.Caption.transform.SetPositionAndRotation(at, eye.transform.rotation);
        t.Caption.gameObject.SetActive(true);
    }

    static bool Alive(Talk t) => !t.Ended && t.G != null && t.G.Alive;

    // ---------------------------------------------------------------- 2. the voice's energy

    static readonly string[] CowerLines =
    {
        "Don't SHOUT! I have ears! Somewhere!", "Eek! Inside voice, you foghorn!", "Ah! My ectoplasm curdled!", "Not the yelling! Anything but the yelling!",
    };

    static readonly string[] RantLines = { "*rolls its eyes*", "*yawns theatrically*", "*examines its fingernails*" };

    void Shout(float now, float rms)
    {
        Talk t = Focus();
        if (t == null || now < t.NextShoutAt) return;
        t.NextShoutAt = now + 3f;
        shouts++;
        Debug.Log($"[GOLIATH ear] t={now:F2}: SHOUT ({Db(rms)} rms) at {t.Name}: it cowers{(t.Playing != null ? " mid-word" : "")}");
        t.G.Gesture(Ghost.HeldGesture.Cower); // brief 43: a flinch from the limp hold
        Interrupt(t, "shouted at");
        SpeakLine(t, CowerLines[Random.Range(0, CowerLines.Length)], now, "shout");
    }

    void Rant(Talk t, float now)
    {
        t.RantNoted = true;
        Debug.Log($"[GOLIATH ear] t={now:F2}: a RANT ({voicedTotal:F1} s and counting): {t.Name} rolls its eyes and waits you out");
        Interrupt(t, "ranted at");
        Say(t, "<i>" + RantLines[Random.Range(0, RantLines.Length)] + "</i>");
    }

    // ---------------------------------------------------------------- silence: it fills the void

    void Silence(Talk t, float now)
    {
        if (!t.G.Held) return;
        if (t.St != State.Idle || inPhrase || t.Playing != null || t.Clips.Count > 0 || t.Pending > 0 || t.PrefixTokens < 0) return;
        // Brief 48: the gear's HOW TALKATIVE slider: 0 = the AI never starts an argument, 2 = it waits half as long
        float talk = GoliathSettings.Talkative;
        if (talk <= 0.01f) return;
        if (now - t.LastActivity < t.QuietFor / talk) return;
        t.QuietFor = Random.Range(silenceS.x, silenceS.y);
        t.Exchange = false;
        Talk other = null;
        for (int i = 0; i < talks.Count; i++)
            if (talks[i] != t && !string.IsNullOrEmpty(talks[i].LastLine)) other = talks[i];
        if (other != null && other.LastActivity > t.LastActivity - 0.5f)
            Ask(t, $"{other.Name}, the other ghost in the giant's other hand, says: {other.LastLine}", "argues with " + other.Name);
        else
            Ask(t, Random.value < 0.5f ? "(The giant says nothing and just stares at you.)" : "(Silence. The giant is not even answering you.)", "the silence");
    }

    // ---------------------------------------------------------------- 3. the hands

    static readonly string[] ShakeLines = { "Stop SHAKING me, you tremor!", "My bones are not maracas!", "I'm going to be sick! Ectoplasm everywhere!", "Steady, you earthquake!" };
    static readonly string[] UpsideLines = { "I'm upside down! My blood is in my HAT!", "Wrong way up, you oaf!", "Turn me over! Turn me OVER!" };
    static readonly string[] SqueezeLines = { "Ow ow OW! I take it back! I take it ALL back!", "No no no, not the squeeze! I was joking!", "Gentle! I'm sorry! I'm SORRY!" };

    void Hands(Talk t, float now)
    {
        if (!t.G.Held) return;
        Ghost g = t.G;
        float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-3f);
        // the hand's pinch point, not the ghost (it wiggles and struggles on its own), smoothed over ~3 frames
        if (!grab.HoldPoint(g, out Vector3 hp)) hp = t.LastPos;
        Vector3 v = Vector3.Lerp(t.LastVel, (hp - t.LastPos) / dt, 0.4f);
        t.LastPos = hp;
        if (v.magnitude > shakeSpeedMps && t.ShakeDir.sqrMagnitude > 0f && Vector3.Dot(v, t.ShakeDir) < 0f) t.Reversals.Add(now);
        if (v.magnitude > shakeSpeedMps) t.ShakeDir = v;
        t.LastVel = v;
        while (t.Reversals.Count > 0 && now - t.Reversals[0] > shakeWindowS) t.Reversals.RemoveAt(0);

        float palm = grab.PalmUp(g);
        if (palm > upsideK) { if (t.UpsideSince < 0f) t.UpsideSince = now; }
        else t.UpsideSince = -1f;

        t.Press.Add((now, g.Squeezed));
        while (t.Press.Count > 2 && now - t.Press[0].t > 0.5f) t.Press.RemoveAt(0);
        float low = 1f;
        for (int i = 0; i < t.Press.Count; i++) low = Mathf.Min(low, t.Press[i].p);

        // Holding/turning the character must not cancel a reply to the player's actual question.
        if (now < t.NextHandsAt || t.Exchange || t.ReplyGen >= 0 || t.Pending > 0 || t.Playing != null) return;
        if (g.Squeezed > squeezeMinP && g.Squeezed - low > squeezeRise)
        {
            t.NextHandsAt = now + 2.5f;
            Debug.Log($"[GOLIATH brain] t={now:F2}: {t.Name} SQUEEZED (pressure {low:F2} -> {g.Squeezed:F2} in 0.5 s): it yelps and backpedals");
            if (t.Playing != null || t.ReplyGen >= 0) Interrupt(t, "squeezed"); // brief 60: never drop a line still being voiced
            if (factory.Voices != null) factory.Voices.Play(Sfx.Squeak, g.Centre, 0.9f, 1.4f);
            SpeakLine(t, SqueezeLines[Random.Range(0, SqueezeLines.Length)], now, "squeeze");
        }
        else if (t.Reversals.Count >= shakeReversals)
        {
            t.NextHandsAt = now + 4f;
            t.Reversals.Clear();
            Debug.Log($"[GOLIATH brain] t={now:F2}: {t.Name} SHAKEN ({v.magnitude:F1} m/s): it scolds");
            Interrupt(t, "shaken");
            SpeakLine(t, ShakeLines[Random.Range(0, ShakeLines.Length)], now, "shake");
        }
        else if (t.UpsideSince >= 0f && now - t.UpsideSince >= upsideHoldS)
        {
            t.NextHandsAt = now + 6f;
            t.UpsideSince = -1f;
            Debug.Log($"[GOLIATH brain] t={now:F2}: {t.Name} UPSIDE DOWN (palm up {palm:F2}): it protests");
            Interrupt(t, "turned upside down");
            SpeakLine(t, UpsideLines[Random.Range(0, UpsideLines.Length)], now, "upside down");
        }
    }

    static string Db(float x) => (20f * Mathf.Log10(Mathf.Max(x, 1e-6f))).ToString("F1") + " dBFS";

    // ---------------------------------------------------------------- the off-head proof (FrameStats: -e goliath_argue 1)

    /// <summary>
    /// Brief 28, off-head there is no voice: a scripted utterance. The real piper voice (speaker 0, the
    /// "player") says each phrase, resampled to 16 kHz and fed through the VAD at the real-time rate exactly as
    /// the mic would be, so the whole chain runs for real: VAD, whisper, the persona LLM, piper. Then a
    /// fast-path shout ("Liar!"), a silence (the monologue) and a loud shout (it cowers). The synthetic hold
    /// carries the ghost (GhostGrab.SoakHold); its follow-up squeeze soak pops a talking ghost mid-sentence.
    /// Logged as "[GOLIATH brain] SOAK ...".
    /// </summary>
    public IEnumerator Soak()
    {
        float t0 = Time.unscaledTime;
        while (ai == null || !(ai.EarReady && ai.BrainReady && ai.VoiceReady))
        {
            if (ai != null && ai.Failed || Time.unscaledTime - t0 > 120f)
            {
                Debug.Log($"[GOLIATH brain] SOAK FAILED: the local AI never came up ({(ai != null ? ai.Tier : "no LocalAI")})");
                yield break;
            }
            yield return null;
        }
        Debug.Log($"[GOLIATH brain] SOAK: {ai.Tier} up {Time.unscaledTime - t0:F1} s after the soak began");
        soaking = true;
        while (!micAsked && Time.unscaledTime - t0 < 30f) yield return null;
        micCheckUntil = Time.unscaledTime + 1.5f;
        yield return new WaitForSeconds(1.6f);
        Debug.Log(micAllowed
            ? $"[GOLIATH ear] SOAK mic check: {micCheckSamples} samples in 1.5 s at {Rate} Hz from {(Microphone.devices.Length > 0 ? Microphone.devices[0] : "no device")}, " +
              $"room level {Db((float)System.Math.Sqrt(micCheckSum / System.Math.Max(micCheckSamples, 1)))} rms; the scripted phrases go through the same VAD"
            : "[GOLIATH ear] SOAK mic check: RECORD_AUDIO not granted (adb shell pm grant com.intentionalstudio.goliath android.permission.RECORD_AUDIO)");
        if (game != null) game.Soak(1);
        GhostGrab.SoakNearM = 0.35f;
        grab.SoakHold(95f);
        t0 = Time.unscaledTime;
        while (talks.Count == 0 || talks[0].PrefixTokens < 0)
        {
            if (Time.unscaledTime - t0 > 40f) { Debug.Log("[GOLIATH brain] SOAK FAILED: no held ghost started a conversation"); yield break; }
            yield return null;
        }
        Talk t = talks[0];
        Debug.Log($"[GOLIATH brain] SOAK: {t.Name} held; persona {t.PrefixTokens} tokens");
        string[] lines =
        {
            "Put me down, you ugly little ghost. What is your name?",
            "Why are you standing on my couch?",
            "Liar!",
            "What do you think of my kitchen?",
        };
        var latencies = new List<float>();
        int passed = 0;
        foreach (string say in lines)
        {
            yield return WaitIdle(t, 20f);
            if (!Alive(t)) break;
            float[] pcm = null;
            bool done = false;
            ai.Speak(say, 0, 1f, (p, ms) => { pcm = p; done = true; });
            while (!done) yield return null;
            if (pcm == null) { Debug.Log("[GOLIATH brain] SOAK: the player's voice failed"); continue; }
            float[] p16 = Resample(pcm, ai.VoiceRate, Rate);
            Level(p16, 0.3f); // a voice at arm's length into the headset mic, not a broadcast
            Debug.Log($"[GOLIATH brain] SOAK: the player says \"{say}\" ({p16.Length / (float)Rate:F2} s of piper speech into the VAD at 16 kHz)");
            Feed(p16, 0.4f, 1.6f);
            float s0 = Time.unscaledTime;
            while (Alive(t) && Time.unscaledTime - s0 < 20f && (t.FirstVoiceAt < 0f || t.FirstVoiceAt < s0)) yield return null;
            if (t.FirstVoiceAt >= s0)
            {
                passed++;
                latencies.Add(t.FirstVoiceAt - t.PhraseLastVoiced);
                Debug.Log($"[GOLIATH brain] SOAK exchange: said \"{say}\" | heard \"{t.Heard}\" | {t.Name}: \"{t.LastLine}\" | " +
                          $"last word -> first spoken reply {t.FirstVoiceAt - t.PhraseLastVoiced:F2} s (VAD close -> voice {t.FirstVoiceAt - t.PhraseClosed:F2} s)");
            }
            else Debug.Log($"[GOLIATH brain] SOAK exchange FAILED: said \"{say}\", no spoken reply in 20 s (heard \"{t.Heard}\")");
        }
        // the silence: it fills the void
        yield return WaitIdle(t, 20f);
        float q0 = Time.unscaledTime;
        string before = t.LastLine;
        while (Alive(t) && Time.unscaledTime - q0 < 15f && t.LastLine == before) yield return null;
        Debug.Log(t.LastLine != before ? $"[GOLIATH brain] SOAK silence PASSED: after {Time.unscaledTime - q0:F1} s of nothing, {t.Name}: \"{t.LastLine}\""
                                       : "[GOLIATH brain] SOAK silence FAILED: no monologue in 15 s");
        // the shout: a loud burst while it speaks
        yield return new WaitForSeconds(0.3f);
        float[] shout = null;
        bool sd = false;
        ai.Speak("HEY! STOP!", 0, 1f, (p, ms) => { shout = p; sd = true; });
        while (!sd) yield return null;
        if (shout != null)
        {
            float[] s16 = Resample(shout, ai.VoiceRate, Rate);
            float pk = 1e-4f;
            for (int i = 0; i < s16.Length; i++) pk = Mathf.Max(pk, Mathf.Abs(s16[i]));
            for (int i = 0; i < s16.Length; i++) s16[i] = Mathf.Clamp(s16[i] * 2.5f / pk, -1f, 1f); // a shout clips
            int before0 = shouts;
            Feed(s16, 0.1f, 1.4f);
            float h0 = Time.unscaledTime;
            while (Time.unscaledTime - h0 < 3f && shouts == before0) yield return null;
            Debug.Log(shouts > before0 ? $"[GOLIATH brain] SOAK shout PASSED: a clipped \"HEY! STOP!\" made {t.Name} cower (no STT: the energy alone)"
                                       : "[GOLIATH brain] SOAK shout FAILED: the loud burst was not heard as a shout");
            yield return WaitIdle(t, 15f);
        }
        float mean = 0f;
        foreach (float l in latencies) mean += l / Mathf.Max(latencies.Count, 1);
        float worst = 0f;
        foreach (float l in latencies) worst = Mathf.Max(worst, l);
        Debug.Log($"[GOLIATH brain] SOAK {(passed == lines.Length ? "PASSED" : "FAILED")}: {passed}/{lines.Length} exchanges answered aloud; " +
                  $"last word -> first spoken reply mean {mean:F2} s, worst {worst:F2} s (includes the {endSilenceS:F1} s VAD silence and the {thinkBeatS:F1} s beat); {ai.Tier}");
    }

    /// <summary>
    /// Brief 43, the real mic end to end (no injection): a ghost is held (the synthetic hold), the mic opens live, and
    /// a recording of the player's voice (piper speaker 0, the soak's own "player") plays out of the headset's own
    /// speaker. The mic must hear it: the VAD frames the phrase, whisper transcribes it, the ghost answers aloud.
    /// The conversation is recorded (EarProbe, 45 s) for the WAV. Logged as "[GOLIATH b43] SOAK mic".
    /// </summary>
    public IEnumerator SoakMic()
    {
        float t0 = Time.unscaledTime;
        while (ai == null || !(ai.EarReady && ai.BrainReady && ai.VoiceReady))
        {
            if (ai != null && ai.Failed || Time.unscaledTime - t0 > 150f)
            {
                Debug.Log($"[GOLIATH b43] SOAK mic FAILED: the local AI never came up ({(ai != null ? ai.Tier : "no LocalAI")})");
                yield break;
            }
            yield return null;
        }
        while (!micAsked && Time.unscaledTime - t0 < 30f) yield return null;
        MicState("soak");
        if (!micAllowed) { Debug.Log("[GOLIATH b43] SOAK mic FAILED: RECORD_AUDIO not granted"); yield break; }
        EarProbe.RecordFor(45f);
        GhostGrab.SoakNearM = 0.35f;
        GhostGrab.SoakHoldOnly = true;
        grab.SoakHold(120f);
        t0 = Time.unscaledTime;
        while (talks.Count == 0 || talks[0].PrefixTokens < 0)
        {
            if (Time.unscaledTime - t0 > 60f) { Debug.Log("[GOLIATH b43] SOAK mic FAILED: no held ghost started a conversation"); yield break; }
            yield return null;
        }
        Talk t = talks[0];
        t0 = Time.unscaledTime;
        while (mic == null && Time.unscaledTime - t0 < 10f) yield return null;
        Debug.Log($"[GOLIATH b43] SOAK mic: {t.Name} held, mic {(mic != null ? "OPEN" : "NOT OPEN")} after {micAttempts} attempt(s)");
        if (mic == null) yield break;
        AudioSource src = gameObject.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 0f;
        src.volume = 1f;
        string[] says = { "Hey little ghost, what is your name?", "Why were you standing on my floor?", "You are a liar and you smell!" };
        int heard = 0;
        foreach (string say in says)
        {
            yield return WaitIdle(t, 20f);
            if (!Alive(t)) break;
            float[] pcm = null;
            bool done = false;
            ai.Speak(say, 0, 1f, (pc, ms) => { pcm = pc; done = true; });
            while (!done) yield return null;
            if (pcm == null) { Debug.Log("[GOLIATH b43] SOAK mic: the recording failed to synthesise"); continue; }
            Level(pcm, 0.95f);
            AudioClip clip = AudioClip.Create("Soak recording", pcm.Length, 1, ai.VoiceRate, false);
            clip.SetData(pcm, 0);
            int before = phrasesHeard;
            t.Heard = "";
            src.clip = clip;
            src.Play();
            float p0 = Time.unscaledTime;
            Debug.Log($"[GOLIATH b43] SOAK mic: the recording plays out of the headset speaker: \"{say}\" ({clip.length:F2} s, peak -0.4 dBFS, 2D)");
            while (Time.unscaledTime - p0 < clip.length + 6f && phrasesHeard == before) yield return null;
            bool got = phrasesHeard > before;
            float h0 = Time.unscaledTime;
            while (got && Time.unscaledTime - h0 < 10f && string.IsNullOrEmpty(t.Heard)) yield return null;
            if (got) heard++;
            Debug.Log(got ? $"[GOLIATH b43] SOAK mic: CAPTURED from the speaker into the mic: played \"{say}\" -> heard \"{t.Heard}\" ({Time.unscaledTime - p0:F1} s after it began)"
                          : $"[GOLIATH b43] SOAK mic: the mic did NOT frame \"{say}\" (noise floor {Db(noise)}, mic peak {Db(micPeak)})");
            Destroy(clip, clip.length + 0.5f);
        }
        yield return WaitIdle(t, 20f);
        Destroy(src);
        Debug.Log($"[GOLIATH b43] SOAK mic {(heard > 0 ? "PASSED" : "FAILED")}: {heard}/{says.Length} played phrases captured by the real mic, transcribed and answered; {ai.Tier}");
        GhostGrab.SoakHoldOnly = false;
    }

    IEnumerator WaitIdle(Talk t, float maxS)
    {
        float w0 = Time.unscaledTime;
        while (Alive(t) && Time.unscaledTime - w0 < maxS &&
               (t.St != State.Idle || t.Playing != null || t.Clips.Count > 0 || t.Pending > 0 || t.ReplyGen >= 0 || inject.Count > 0 || inPhrase))
            yield return null;
        yield return new WaitForSeconds(0.6f);
    }

    /// <summary>Brief 58: whisper gets the phrase at a sane level (the Quest mic hands over speech near -60 dBFS).</summary>
    static void Normalize(float[] x)
    {
        float pk = 1e-6f;
        for (int i = 0; i < x.Length; i++) pk = Mathf.Max(pk, Mathf.Abs(x[i]));
        float g = Mathf.Min(0.5f / pk, 300f);
        if (g <= 1f) return;
        for (int i = 0; i < x.Length; i++) x[i] *= g;
    }

    // ---------------------------------------------------------------- brief 58: the VAD soak (-e goliath_vad 1)

    bool vadSoak;
    int vadCloses;
    float speechLevel = 0.002f;
    string soakHeard;

    void SoakHeard(float[] pcm, float now, float lastVoicedAt, float voiced)
    {
        float pk = 0f;
        for (int i = 0; i < pcm.Length; i++) pk = Mathf.Max(pk, Mathf.Abs(pcm[i]));
        Debug.Log($"[GOLIATH ear] t={now:F2}: VAD phrase {pcm.Length / (float)Rate:F2} s ({voiced:F2} s voiced, peak {Db(pk)}, noise floor {Db(noise)}) " +
                  $"closed {now - lastVoicedAt:F2} s after the last word (the VAD soak)");
        Normalize(pcm);
        ai.Transcribe(pcm, pcm.Length, (text, ms) => { soakHeard = text ?? ""; Debug.Log($"[GOLIATH ear] SOAK vad transcript \"{text}\" in {ms:F0} ms"); });
    }

    /// <summary>
    /// Brief 58, the VAD gate at the founder's level: ten recorded phrases (the local TTS's own voice, the soak's
    /// "player"), levelled to the 57 log's -58.9 dBFS speech peak, over a -80 dBFS noise floor, fed through the real VAD
    /// at the real-time rate. Each must close as a phrase; each closed phrase goes through whisper. No ghost is needed.
    /// </summary>
    public IEnumerator SoakVad()
    {
        float t0 = Time.unscaledTime;
        while (ai == null || !(ai.EarReady && ai.VoiceReady))
        {
            if (ai != null && ai.Failed || Time.unscaledTime - t0 > 120f) { Debug.Log("[GOLIATH ear] SOAK vad FAILED: the ear or the voice never came up"); yield break; }
            yield return null;
        }
        soaking = true;
        vadSoak = true;
        string[] lines =
        {
            "Put me down, you ugly little ghost.", "What is your name?", "Why are you standing on my couch?",
            "Stop crying, I am not going to hurt you.", "Where did you come from?", "Tell me about the cathedral.",
            "You smell like an old basement.", "Are you afraid of the black hole?", "I will throw you out of the window.",
            "Say something nice and I might let you go.",
        };
        float speechPeak = Mathf.Pow(10f, -58.9f / 20f);
        int closed = 0, heard = 0;
        var r = new System.Random(58);
        for (int k = 0; k < lines.Length; k++)
        {
            float[] pcm = null;
            bool done = false;
            ai.Speak(lines[k], 0, 1f, (p, ms) => { pcm = p; done = true; });
            float w0 = Time.unscaledTime;
            while (!done && Time.unscaledTime - w0 < 20f) yield return null;
            if (pcm == null) { Debug.Log($"[GOLIATH ear] SOAK vad {k + 1}/10: no recording (the voice failed)"); continue; }
            float[] p16 = Resample(pcm, ai.VoiceRate, Rate);
            Level(p16, speechPeak);
            float floorAmp = 1e-4f * 1.732f; // uniform noise at -80 dBFS rms
            for (int i = 0; i < p16.Length; i++) p16[i] += (float)(r.NextDouble() * 2.0 - 1.0) * floorAmp;
            int before = vadCloses;
            soakHeard = null;
            for (int i = 0; i < (int)(1.5f * Rate); i++) inject.Enqueue((float)(r.NextDouble() * 2.0 - 1.0) * floorAmp);
            foreach (float x in p16) inject.Enqueue(x);
            for (int i = 0; i < (int)(1.8f * Rate); i++) inject.Enqueue((float)(r.NextDouble() * 2.0 - 1.0) * floorAmp);
            float s0 = Time.unscaledTime;
            while (Time.unscaledTime - s0 < p16.Length / (float)Rate + 4f && (vadCloses == before || soakHeard == null)) yield return null;
            bool ok = vadCloses > before;
            if (ok) closed++;
            if (!string.IsNullOrWhiteSpace(soakHeard) && !soakHeard.StartsWith("[")) heard++;
            Debug.Log($"[GOLIATH ear] SOAK vad {k + 1}/10: \"{lines[k]}\" at peak -58.9 dBFS: {(ok ? "the phrase CLOSED" : "NO phrase")} | heard \"{soakHeard}\"");
            while (inject.Count > 0) yield return null;
        }
        vadSoak = false;
        soaking = false;
        string result = $"[GOLIATH ear] SOAK vad {(closed == lines.Length ? "PASSED" : "FAILED")}: {closed}/{lines.Length} phrases closed at -58.9 dBFS peak over a -80 dBFS floor; " +
                  $"{heard}/{lines.Length} transcribed to words (gate: {startK:F1} x the noise floor, never under {Db(minRms)})";
        Debug.Log(result);
        // Brief 60: write the VAD soak output file for verification
        string path = System.IO.Path.Combine(Application.persistentDataPath, "vad-soak-device.txt");
        try
        {
            var details = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Length; i++)
                details.AppendLine($"{i + 1}. \"{lines[i]}\" - {(i < closed ? "CLOSED" : "MISSED")}");
            System.IO.File.WriteAllText(path, $"GOLIATH VAD Soak Test\n{System.DateTime.Now}\n\n{result}\n\nDetails:\n{details}");
            Debug.Log($"[GOLIATH ear] VAD soak results written to {path}");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[GOLIATH ear] Failed to write VAD soak file: {e.Message}");
        }
    }

    static void Level(float[] x, float peak)
    {
        float pk = 1e-4f;
        for (int i = 0; i < x.Length; i++) pk = Mathf.Max(pk, Mathf.Abs(x[i]));
        for (int i = 0; i < x.Length; i++) x[i] *= peak / pk;
    }

    void Feed(float[] pcm, float leadS, float tailS)
    {
        var r = new System.Random(7);
        for (int i = 0; i < (int)(leadS * Rate); i++) inject.Enqueue((float)(r.NextDouble() - 0.5) * 0.004f);
        foreach (float x in pcm) inject.Enqueue(x);
        for (int i = 0; i < (int)(tailS * Rate); i++) inject.Enqueue((float)(r.NextDouble() - 0.5) * 0.004f);
    }

    static float[] Resample(float[] x, int from, int to)
    {
        int n = (int)((long)x.Length * to / from);
        var y = new float[n];
        for (int i = 0; i < n; i++)
        {
            double p = (double)i * from / to;
            int a = (int)p;
            float f = (float)(p - a);
            y[i] = a + 1 < x.Length ? x[a] * (1f - f) + x[a + 1] * f : x[x.Length - 1];
        }
        return y;
    }
}
