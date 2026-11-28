using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Brief 28, the local AI: the three on-device models behind P/Invoke (IL2CPP-safe: flat pointers, ints and
/// UTF-8 byte arrays only), on two background threads, never the main one.
/// - the ear: whisper.cpp tiny.en (libgoliath_ear.so) - one VAD-framed phrase of 16 kHz PCM to text;
/// - the brain: llama.cpp + Qwen2.5 Instruct Q4_K_M (libgoliath_brain.so) - a ChatML persona prefix cached
///   per hand slot, then a short reply streamed token by token;
/// - the voice: a piper VITS voice (LibriTTS-R, 904 speakers) through sherpa-onnx + onnxruntime
///   (libgoliath_voice.so) - one sentence to mono PCM.
/// The models ship inside the APK (StreamingAssets/ai, listed in ai/manifest.txt by unity/fetch-ai.ps1) and are
/// copied once to persistentDataPath (native code cannot read inside the APK). No network at any point.
/// The ear and the brain share the brain thread (they never overlap: a phrase is heard, then answered); the
/// voice has its own thread so sentence one is spoken while sentence two is still being thought. Every
/// native thread runs at a raised nice value under the game's main and render threads (90 Hz first).
/// Anything missing (no plugin, no models, the editor) leaves the stage unavailable and the game unchanged.
/// Logged as "[GOLIATH brain]" (and the ear's and the voice's own tags).
/// </summary>
public class LocalAI : MonoBehaviour
{
    public const string Dir = "ai";
    public const string Manifest = "manifest.txt";
    public const string EarModel = "whisper/ggml-tiny.en-q8_0.bin";
    // Brief 61: swap to Qwen 0.5B for faster response (the 1.5B was too slow on the Quest CPU)
    public const string BrainModel05B = "llm/qwen2.5-0.5b-instruct-q4_k_m.gguf";
    public const string BrainModel15B = "llm/qwen2.5-1.5b-instruct-q4_k_m.gguf";
    public const string TtsModel = "tts/en_US-libritts_r-medium.onnx";
    public const string TtsTokens = "tts/tokens.txt";
    public const string TtsEspeak = "tts/espeak-ng-data";
    // Brief 53 (brief 50's swap): Kokoro-82M v1.0 (int8), 53 voice packs; bundled by unity/fetch-ai.ps1. Piper is the fallback.
    public const string KokoroModel = "kokoro/model.int8.onnx";
    public const string KokoroVoices = "kokoro/voices.bin";
    public const string KokoroTokens = "kokoro/tokens.txt";
    public const string KokoroEspeak = "kokoro/espeak-ng-data";
    public const string KokoroLexicon = "kokoro/lexicon-us-en.txt";

    [Header("Threads (Quest 3: 2 x 2.05 GHz + 4 x 2.36 GHz cores; Unity's main and render threads come first)")]
    [SerializeField] int brainThreads = 3;
    [SerializeField] int earThreads = 3;
    [SerializeField] int voiceThreads = 2;
    [Tooltip("Linux nice of every AI thread (higher = yields to the game's threads under contention).")]
    [SerializeField] int niceValue = 8;
    [Tooltip("Context per hand slot, tokens (persona ~300 + the last turns + a 40-token reply).")]
    [SerializeField] int contextPerSlot = 1024;

    public static LocalAI Instance { get; private set; }

    public bool EarReady { get; private set; }
    public bool BrainReady { get; private set; }
    public bool VoiceReady { get; private set; }
    public int VoiceRate { get; private set; }
    public int Speakers { get; private set; }
    /// <summary>Brief 53: the voice stage runs Kokoro-82M (voice packs) rather than piper (LibriTTS-R speakers).</summary>
    public bool Kokoro { get; private set; }
    public string VoiceName => Kokoro ? "kokoro" : "piper";
    /// <summary>The LLM file under ai/llm (whichever unity/fetch-ai.ps1 bundled).</summary>
    public string BrainModel { get; private set; } = "";
    /// <summary>"tier 1" when all three stages run; otherwise what is missing.</summary>
    public string Tier => EarReady && BrainReady && VoiceReady ? "tier 1 (whisper + llama + " + VoiceName + ", on-device)"
        : EarReady && BrainReady ? "tier 2 (whisper + llama, babble voice)" : "off (grumble corpus only)";
    public bool Failed { get; private set; }

    Worker brainW, voiceW;
    readonly ConcurrentQueue<Action> main = new ConcurrentQueue<Action>();
    volatile int replyGen;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        ApplyIntentOverrides();
        StartCoroutine(Boot());
#else
        Debug.Log("[GOLIATH brain] editor / non-Android: the local AI is off (the plugins are arm64 Android only); held ghosts use the grumble corpus");
#endif
    }

    void Update()
    {
        int n = 0;
        while (n++ < 64 && main.TryDequeue(out Action a))
        {
            try { a(); }
            catch (Exception e) { Debug.LogError("[GOLIATH brain] callback threw: " + e); }
        }
    }

    void OnDestroy()
    {
        brainW?.Stop();
        voiceW?.Stop();
    }

    void Post(Action a) => main.Enqueue(a);

    // ---------------------------------------------------------------- boot: copy the models, load them

#if UNITY_ANDROID && !UNITY_EDITOR
    void ApplyIntentOverrides()
    {
        // adb shell am start ... -e goliath_ai_threads 3,3,2 -e goliath_ai_nice 8 (brain, ear, voice threads)
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = activity.Call<AndroidJavaObject>("getIntent"))
            {
                string t = intent.Call<string>("getStringExtra", "goliath_ai_threads");
                if (!string.IsNullOrEmpty(t))
                {
                    string[] p = t.Split(',');
                    if (p.Length > 0 && int.TryParse(p[0], out int b)) brainThreads = b;
                    if (p.Length > 1 && int.TryParse(p[1], out int e)) earThreads = e;
                    if (p.Length > 2 && int.TryParse(p[2], out int v)) voiceThreads = v;
                }
                string nv = intent.Call<string>("getStringExtra", "goliath_ai_nice");
                if (!string.IsNullOrEmpty(nv) && int.TryParse(nv, out int nn)) niceValue = nn;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GOLIATH brain] intent extras unreadable: " + e.Message);
        }
    }
#endif

    IEnumerator Boot()
    {
        float t0 = Time.realtimeSinceStartup;
        string src = Path.Combine(Application.streamingAssetsPath, Dir);
        string dst = Path.Combine(Application.persistentDataPath, Dir);
        string list = null;
        using (UnityWebRequest r = UnityWebRequest.Get(src + "/" + Manifest))
        {
            yield return r.SendWebRequest();
            if (r.result == UnityWebRequest.Result.Success) list = r.downloadHandler.text;
        }
        if (string.IsNullOrEmpty(list))
        {
            Failed = true;
            Debug.LogWarning($"[GOLIATH brain] no {Dir}/{Manifest} in the APK: built without models (run unity/fetch-ai.ps1). The local AI is off; held ghosts use the grumble corpus");
            yield break;
        }
        int copied = 0, kept = 0;
        long bytes = 0;
        foreach (string raw in list.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            int sp = line.LastIndexOf(' ');
            if (sp <= 0 || !long.TryParse(line.Substring(sp + 1), out long size)) continue;
            string rel = line.Substring(0, sp);
            // Brief 61: prefer 0.5B (faster), fall back to 1.5B
            if (rel.StartsWith("llm/") && rel.EndsWith(".gguf"))
            {
                if (string.IsNullOrEmpty(BrainModel)) BrainModel = rel;
                if (rel.Contains("0.5b")) BrainModel = rel;
            }
            string to = Path.Combine(dst, rel);
            if (File.Exists(to) && new FileInfo(to).Length == size)
            {
                kept++;
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            using (UnityWebRequest r = new UnityWebRequest(src + "/" + rel, UnityWebRequest.kHttpVerbGET))
            {
                r.downloadHandler = new DownloadHandlerFile(to) { removeFileOnAbort = true };
                yield return r.SendWebRequest();
                if (r.result != UnityWebRequest.Result.Success)
                {
                    Failed = true;
                    Debug.LogError($"[GOLIATH brain] copying {rel} out of the APK failed: {r.error}. The local AI is off");
                    yield break;
                }
            }
            copied++;
            bytes += size;
        }
        Debug.Log($"[GOLIATH brain] models in {dst}: {copied} copied out of the APK ({bytes / 1048576f:F0} MB), {kept} already there, " +
                  $"{Time.realtimeSinceStartup - t0:F1} s; brain model {BrainModel}");

        brainW = new Worker("GOLIATH brain");
        voiceW = new Worker("GOLIATH voice");
        int nice = niceValue;
        string earPath = Path.Combine(dst, EarModel), llmPath = Path.Combine(dst, BrainModel);
        string ttsModel = Path.Combine(dst, TtsModel), ttsTokens = Path.Combine(dst, TtsTokens), ttsData = Path.Combine(dst, TtsEspeak);
        string kModel = Path.Combine(dst, KokoroModel), kVoices = Path.Combine(dst, KokoroVoices), kTokens = Path.Combine(dst, KokoroTokens),
               kData = Path.Combine(dst, KokoroEspeak), kLex = Path.Combine(dst, KokoroLexicon);
        bool kokoro = File.Exists(kModel) && File.Exists(kVoices) && File.Exists(kTokens);
        if (!File.Exists(kLex)) kLex = "";
        int bt = brainThreads, et = earThreads, vt = voiceThreads, ctx = contextPerSlot;
        brainW.Run(() =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int e = Native.ear_load(earPath, et, nice);
            long earMs = sw.ElapsedMilliseconds;
            int b = string.IsNullOrEmpty(BrainModel) ? -9 : Native.brain_load(llmPath, ctx, bt, nice);
            long brainMs = sw.ElapsedMilliseconds - earMs;
            Post(() =>
            {
                EarReady = e == 0;
                BrainReady = b == 0;
                Debug.Log($"[GOLIATH ear] whisper tiny.en {(e == 0 ? "loaded" : "FAILED " + e)} in {earMs} ms ({et} threads, nice {nice})");
                Debug.Log($"[GOLIATH brain] {Path.GetFileName(llmPath)} {(b == 0 ? "loaded" : "FAILED " + b)} in {brainMs} ms ({bt} threads, nice {nice}, {ctx} tokens x {Slots} slots: the hands and the Director); {Tier}");
            });
        });
        voiceW.Run(() =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int v = kokoro ? Native.voice_load_kokoro(kModel, kVoices, kTokens, kData, kLex, vt, nice) : -10;
            bool k = v == 0;
            if (!k) v = Native.voice_load(ttsModel, ttsTokens, ttsData, vt, nice); // brief 53: piper is the fallback
            int rate = v == 0 ? Native.voice_rate() : 0, spk = v == 0 ? Native.voice_speakers() : 0;
            long ms = sw.ElapsedMilliseconds;
            Post(() =>
            {
                VoiceReady = v == 0 && rate > 0;
                VoiceRate = rate;
                Speakers = spk;
                Kokoro = k && VoiceReady;
                Debug.Log($"[GOLIATH voice] {(k ? "Kokoro-82M v1.0 int8" : "piper LibriTTS-R" + (kokoro ? " (Kokoro FAILED to load: the fallback)" : " (no Kokoro bundled)"))} " +
                          $"{(v == 0 ? "loaded" : "FAILED " + v)} in {ms} ms: {rate} Hz, {spk} {(k ? "voice packs" : "speakers")} ({vt} threads, nice {nice}); {Tier}");
            });
        });
    }

    // ---------------------------------------------------------------- the stages (callbacks on the main thread)

    /// <summary>Phrase (16 kHz mono) to text. done(text, ms) on the main thread; text null on failure.</summary>
    public void Transcribe(float[] pcm, int n, Action<string, float> done)
    {
        if (!EarReady) { done(null, 0f); return; }
        int nice = niceValue;
        brainW.Run(() =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            byte[] buf = new byte[1024];
            int len = Native.ear_transcribe(pcm, n, buf, buf.Length, 0, nice);
            string text = len >= 0 ? Encoding.UTF8.GetString(buf, 0, len).Trim() : null;
            float ms = sw.ElapsedMilliseconds;
            Post(() => done(text, ms));
        });
    }

    /// <summary>Caches a persona (ChatML up to and including the system turn and its examples) in slot 0/1.
    /// done(tokens, ms); tokens &lt; 0 on failure.</summary>
    public void Prefix(int slot, string chatml, Action<int, float> done)
    {
        if (!BrainReady) { done(-1, 0f); return; }
        byte[] z = Z(chatml);
        int nice = niceValue;
        int si = Mathf.Clamp(slot, 0, Slots - 1);
        int pg = Interlocked.Increment(ref prefixGen[si]);
        brainW.Run(() =>
        {
            // brief 43: a persona whose conversation ended (or was replaced in its slot) before the brain got to it is
            // skipped: twenty quick grabs queued twenty 6-7 s persona reads and the ghost in the hand waited minutes
            if (Volatile.Read(ref prefixGen[si]) != pg) { Post(() => done(-2, 0f)); return; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int n = Native.brain_prefix(z, slot, nice);
            float ms = sw.ElapsedMilliseconds;
            Post(() => done(n, ms));
        });
    }

    /// <summary>Streams a reply in slot. follow (when not null): only what follows the conversation already in
    /// the slot's cache ("&lt;|im_end|&gt;\n&lt;|im_start|&gt;user ..."), the cheap path; turns: the whole conversation after
    /// the persona prefix, used when follow is null or the slot's context is full. Both end with the assistant
    /// header. piece(text) per token, then done(fullText, tokens, msToFirst, msTotal, ok), all on the main
    /// thread; tokens &lt; 0 = the native error (the slot's cache no longer holds the conversation).
    /// A newer Reply or CancelReply(gen) stops it at the next token. Returns gen.</summary>
    public int Reply(int slot, string follow, string turns, int maxTokens, float temperature, Action<string> piece,
                     Action<string, int, float, float, bool> done)
    {
        if (!BrainReady) { done(null, -1, 0f, 0f, false); return -1; }
        int gen = Interlocked.Increment(ref replyGen);
        byte[] z = Z(turns);
        byte[] zf = follow != null ? Z(follow) : null;
        int nice = niceValue;
        uint seed = (uint)UnityEngine.Random.Range(1, int.MaxValue);
        brainW.Run(() =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (gen != replyGen) return;
            int fed = zf != null ? Native.brain_reply(zf, slot, 1, temperature, 0.95f, 40, 1.28f, maxTokens, seed, nice) : -3;
            if (fed == -3) fed = Native.brain_reply(z, slot, 0, temperature, 0.95f, 40, 1.28f, maxTokens, seed, nice);
            if (fed < 0)
            {
                Post(() => done(null, fed, 0f, sw.ElapsedMilliseconds, false));
                return;
            }
            var sb = new StringBuilder(256);
            byte[] buf = new byte[256];
            int tokens = 0;
            float first = -1f;
            while (gen == replyGen)
            {
                int k = Native.brain_next(buf, buf.Length, nice);
                if (k < 0) break;
                tokens++;
                if (k == 0) continue;
                string p = Encoding.UTF8.GetString(buf, 0, k);
                if (first < 0f) first = sw.ElapsedMilliseconds;
                sb.Append(p);
                if (gen == replyGen) Post(() => { if (gen == replyGen) piece(p); });
            }
            bool ok = gen == replyGen;
            string all = sb.ToString();
            float total = sw.ElapsedMilliseconds;
            Post(() => done(all, tokens, first, total, ok));
        });
        return gen;
    }

    /// <summary>Brief 53: KV slots in libgoliath_brain (0 and 1 the hands, 2 the live Director).</summary>
    public const int Slots = 3, DirectorSlot = 2;
    readonly int[] prefixGen = new int[Slots];

    /// <summary>Brief 43: drop slot's queued persona read (its conversation ended before it ran).</summary>
    public void CancelPrefix(int slot) => Interlocked.Increment(ref prefixGen[Mathf.Clamp(slot, 0, Slots - 1)]);

    /// <summary>Stops reply gen at its next token (a newer reply has already replaced it: nothing to do).</summary>
    public void CancelReply(int gen) => Interlocked.CompareExchange(ref replyGen, gen + 1, gen);

    /// <summary>Text to mono PCM at VoiceRate as speaker sid. done(samples or null, ms) on the main thread.</summary>
    public void Speak(string text, int sid, float speed, Action<float[], float> done)
    {
        if (!VoiceReady) { done(null, 0f); return; }
        byte[] z = Z(text);
        int nice = niceValue, rate = VoiceRate;
        voiceW.Run(() =>
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            float[] buf = new float[rate * 20];
            int n = Native.voice_say(z, sid, speed, buf, buf.Length, nice);
            float[] pcm = null;
            if (n > 0)
            {
                pcm = new float[n];
                Array.Copy(buf, pcm, n);
            }
            float ms = sw.ElapsedMilliseconds;
            Post(() => done(pcm, ms));
        });
    }

    // ---------------------------------------------------------------- brief 53: who speaks with which voice

    /// <summary>Kokoro v1.0's voice packs used here (sherpa-onnx kokoro-multi-lang-v1_0 speaker ids).</summary>
    public const int AfHeart = 3, AfNicole = 6, AfNova = 7, AfRiver = 8, AfSarah = 9, AfSky = 10, AmAdam = 11, AmEcho = 12, AmEric = 13,
                     AmFenrir = 14, AmLiam = 15, AmMichael = 16, AmOnyx = 17, AmPuck = 18, BfAlice = 20, BfEmma = 21, BfIsabella = 22,
                     BfLily = 23, BmDaniel = 24, BmFable = 25, BmGeorge = 26, BmLewis = 27;
    /// <summary>The narrator (the intro, the setting beats): Kokoro's best-rated pack, af_heart.</summary>
    public const int NarratorKokoro = AfHeart;
    /// <summary>The narrator on piper (the fallback): LibriTTS-R speaker 92 (design/intro-script.md).</summary>
    public const int NarratorPiper = 92;
    public int NarratorSid => Kokoro ? NarratorKokoro : NarratorPiper % Mathf.Max(Speakers, 1);

    /// <summary>Brief 50's per-theme families, deepest first: a theme's creatures share a family, size picks within it
    /// (the biggest the deepest). The per-creature pitch and filters still layer on top.
    /// Brief 61: separate male/female families for gender-matched voices.</summary>
    public static readonly Dictionary<string, int[]> ThemePacksMale = new Dictionary<string, int[]>
    {
        { "The Drowned", new[] { AmOnyx, BmGeorge, AmFenrir } },        // a gurgle on the bass packs
        { "The Hanged", new[] { BmLewis, AmEcho, BmDaniel } },          // strangled, hollow
        { "The Plague-Dead", new[] { BmDaniel, AmEric, AmAdam } },      // feverish, clipped
        { "The Dismembered", new[] { AmPuck, AmLiam, AmEcho } },        // manic
        { "The Buried Alive", new[] { AmAdam, BmFable, AmMichael } },   // muffled, desperate
        { "The Burned", new[] { AmFenrir, AmMichael, AmEric } },        // rasping
        { "The Starved", new[] { AmEcho, AmAdam, AmLiam } },            // hollow, weak
        { "The Anatomised", new[] { BmFable, AmEcho, AmMichael } },     // clinical
        { "The Frozen", new[] { AmLiam, AmAdam, BmDaniel } },           // brittle, clear
        { "The Grand Dead", new[] { BmGeorge, BmLewis, AmOnyx, AmFenrir } }, // the aristocrats
    };

    public static readonly Dictionary<string, int[]> ThemePacksFemale = new Dictionary<string, int[]>
    {
        { "The Drowned", new[] { AfSarah, BfAlice, AfNova } },          // darker female voices
        { "The Hanged", new[] { BfLily, AfRiver, BfEmma } },            // hollow, strained
        { "The Plague-Dead", new[] { BfAlice, AfNova, AfSarah } },      // feverish
        { "The Dismembered", new[] { AfNova, AfSky, AfRiver } },        // manic, broken
        { "The Buried Alive", new[] { AfSky, BfIsabella, AfNicole } },  // muffled, desperate
        { "The Burned", new[] { AfSarah, AfNova, AfRiver } },           // rasping
        { "The Starved", new[] { AfSky, AfNicole, BfLily } },           // the breathy, whispering packs
        { "The Anatomised", new[] { BfEmma, AfSarah, AfRiver } },       // clinical
        { "The Frozen", new[] { BfEmma, AfRiver, BfLily } },            // brittle, clear
        { "The Grand Dead", new[] { AfHeart, BfIsabella, BfLily, AfSarah } }, // the aristocrats
    };

    /// <summary>The voice for a creature: a Kokoro pack from its theme's family (size picks within it), or the brief 28
    /// LibriTTS-R speaker on piper. Brief 61: gender-matched (male creatures → male packs, female → female).</summary>
    public int SidFor(Bestiary.Record r, int id)
    {
        if (!Kokoro) return (id * 131 + 17) % Mathf.Max(Speakers, 1);
        if (r != null && r.id == 92) return BmGeorge; // the Bone Baron: the aristocrat
        
        // Brief 61: select pack family by gender
        bool female = r != null && r.gender != null && r.gender.ToLowerInvariant().Contains("female");
        var packDict = female ? ThemePacksFemale : ThemePacksMale;
        int[] fam = r != null && r.theme != null && packDict.TryGetValue(r.theme, out int[] f) ? f : packDict["The Grand Dead"];
        
        float size = r != null && r.size > 0f ? r.size : 1f;
        int i = size >= 1.4f ? 0 : size <= 0.8f ? fam.Length - 1 : 1 + (id % Mathf.Max(fam.Length - 2, 1));
        int sid = Mathf.Clamp(fam[Mathf.Clamp(i, 0, fam.Length - 1)], 0, Mathf.Max(Speakers - 1, 0));
        
        Debug.Log($"[GOLIATH voice] creature {id} ({r?.name ?? "unknown"}, {r?.theme ?? "none"}, gender {r?.gender ?? "unset"}, size {size:F2}): " +
                  $"voice pack {sid} ({(female ? "female" : "male")} family)");
        return sid;
    }

    /// <summary>Work queued on the brain thread (the ear and the brain) right now.</summary>
    public int BrainBacklog => brainW != null ? brainW.Backlog : 0;

    static byte[] Z(string s)
    {
        int n = Encoding.UTF8.GetByteCount(s);
        byte[] b = new byte[n + 1];
        Encoding.UTF8.GetBytes(s, 0, s.Length, b, 0);
        return b;
    }

    /// <summary>One background thread draining a job queue, at below-normal priority.</summary>
    sealed class Worker
    {
        readonly BlockingCollection<Action> q = new BlockingCollection<Action>();
        readonly Thread t;
        volatile int backlog;

        public int Backlog => backlog;

        public Worker(string name)
        {
            t = new Thread(Loop) { Name = name, IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal };
            t.Start();
        }

        public void Run(Action a)
        {
            Interlocked.Increment(ref backlog);
            q.Add(a);
        }

        public void Stop() => q.CompleteAdding();

        void Loop()
        {
            foreach (Action a in q.GetConsumingEnumerable())
            {
                try { a(); }
                catch (Exception e) { Debug.LogError($"[GOLIATH brain] {t.Name} job threw: {e}"); }
                Interlocked.Decrement(ref backlog);
            }
        }
    }

    static class Native
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        const string Ear = "goliath_ear", Brain = "goliath_brain", Voice = "goliath_voice";
        [DllImport(Ear)] public static extern int ear_load([MarshalAs(UnmanagedType.LPStr)] string path, int threads, int nice);
        [DllImport(Ear)] public static extern int ear_transcribe(float[] pcm, int n, byte[] output, int outLen, int audioCtx, int nice);
        [DllImport(Brain)] public static extern int brain_load([MarshalAs(UnmanagedType.LPStr)] string path, int nCtx, int threads, int nice);
        [DllImport(Brain)] public static extern int brain_prefix(byte[] utf8z, int slot, int nice);
        [DllImport(Brain)] public static extern int brain_reply(byte[] utf8z, int slot, int keep, float temp, float topP, int topK, float repeat, int maxTokens, uint seed, int nice);
        [DllImport(Brain)] public static extern int brain_next(byte[] output, int outLen, int nice);
        [DllImport(Voice)] public static extern int voice_load([MarshalAs(UnmanagedType.LPStr)] string model, [MarshalAs(UnmanagedType.LPStr)] string tokens,
                                                               [MarshalAs(UnmanagedType.LPStr)] string espeakData, int threads, int nice);
        [DllImport(Voice)] public static extern int voice_load_kokoro([MarshalAs(UnmanagedType.LPStr)] string model, [MarshalAs(UnmanagedType.LPStr)] string voices,
                                                                      [MarshalAs(UnmanagedType.LPStr)] string tokens, [MarshalAs(UnmanagedType.LPStr)] string espeakData,
                                                                      [MarshalAs(UnmanagedType.LPStr)] string lexicon, int threads, int nice);
        [DllImport(Voice)] public static extern int voice_rate();
        [DllImport(Voice)] public static extern int voice_speakers();
        [DllImport(Voice)] public static extern int voice_say(byte[] utf8z, int sid, float speed, float[] output, int max, int nice);
#else
        public static int ear_load(string path, int threads, int nice) => -100;
        public static int ear_transcribe(float[] pcm, int n, byte[] output, int outLen, int audioCtx, int nice) => -100;
        public static int brain_load(string path, int nCtx, int threads, int nice) => -100;
        public static int brain_prefix(byte[] utf8z, int slot, int nice) => -100;
        public static int brain_reply(byte[] utf8z, int slot, int keep, float temp, float topP, int topK, float repeat, int maxTokens, uint seed, int nice) => -100;
        public static int brain_next(byte[] output, int outLen, int nice) => -100;
        public static int voice_load(string model, string tokens, string espeakData, int threads, int nice) => -100;
        public static int voice_load_kokoro(string model, string voices, string tokens, string espeakData, string lexicon, int threads, int nice) => -100;
        public static int voice_rate() => 0;
        public static int voice_speakers() => 0;
        public static int voice_say(byte[] utf8z, int sid, float speed, float[] output, int max, int nice) => -100;
#endif
    }
}
