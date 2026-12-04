using System.Collections;
using UnityEngine;

/// <summary>
/// Brief 57, sound that survives contact with the founder's headset.
///
/// THE ROOT CAUSE, found on the founder's Quest (27 Nov, dumpsys audio + appops): the game's AAudio output stream was
/// "mutedState:appOps" for the founder's whole session. Horizon OS sets the app's PLAY_AUDIO app-op to "ignore" while
/// the headset sleeps; GOLIATH had been started (by adb) with the headset asleep, and when the founder put it on and the
/// app resumed, the op went back to "allow" but the stream it had muted stayed muted. Unity kept mixing (every WAV the
/// ear probe recorded was loud), AudioFlinger threw it away. Reproduced off-head: launch while asleep, wake = muted.
/// The fix here: after any suspension (a resume after 2 s away, a frame gap, a launch that ran its first frame late, the
/// op seen "ignore"), once the op reads "allow" again, the output stream is rebuilt (AudioSettings.Reset): a new AAudio
/// player is evaluated against the current op, unmuted. Every rebuild is logged as a HEAL.
///
/// Also here:
/// - The three volumes (the gear's VOLUME section): MASTER is AudioListener.volume (the game's own master, under the
///   Quest's system volume: the system volume is read and logged, never written), MUSIC is the bed's gain, VOICES is
///   GhostVoices.Master (every ghost voice and sfx) and the narrator. Saved in PlayerPrefs.
/// - The music bed (GoliathMusic): ducked under the voices, crossfaded per mode (room / cathedral).
/// - The boot sting: Sting(why) rings one deep bell toll (StoryMode at the intro's first frame; a launch without the
///   intro rings it 2.5 s in). If the founder hears nothing at that moment, the headset's output is at fault.
/// - The health line every 10 s: "[GOLIATH audio] master X, music Y, voices Z, active N, route DEVICE ..." with the
///   OS's PLAY_AUDIO op, the system volume and the heal count.
/// </summary>
public class GoliathAudio : MonoBehaviour
{
    public static GoliathAudio Instance { get; private set; }

    const string KMaster = "goliath_vol_master", KMusic = "goliath_vol_music", KVoices = "goliath_vol_voices";
    public static float Master { get; private set; } = 1f;
    public static float Music { get; private set; } = 0.6f;
    public static float Voices { get; private set; } = 0.7f; // brief 36's measured 0.7: two voices at 1.0 clipped
    static bool loaded;

    GhostFactory factory;
    GameManager game;
    GoliathMusic music;
    AudioSource musicSrc;
    float nextHealth = 10f, nextOp, healAt = -1f, lastFrameReal = -1f, pausedAtReal = -1f, focusLostReal = -1f, duck = 1f;
    string healWhy;
    int heals;
    string lastHeal = "none";
    bool firstFrame = true, interactiveAtLaunch = true;
    int opMode = -1, opWas = -1;
    float voicesApplied = -1f;

    public static void Load()
    {
        if (loaded) return;
        loaded = true;
        Master = Mathf.Clamp01(PlayerPrefs.GetFloat(KMaster, 1f));
        Music = Mathf.Clamp01(PlayerPrefs.GetFloat(KMusic, 0.6f));
        Voices = Mathf.Clamp01(PlayerPrefs.GetFloat(KVoices, 0.7f));
        // Brief 78 (the founder, 3 Dec: "there is no sound creepy reading at all"): a saved mix of MUSIC 0% +
        // VOICES 0% with MASTER up is total silence — a state no one chooses on purpose (the gear's sliders are
        // zeroed by stray grazes). Refuse it once at load: the audible buses return to their defaults. A
        // deliberate mute sets MASTER 0, which stays respected.
        if (Master > 0.01f && Music <= 0.001f && Voices <= 0.001f)
        {
            Music = 0.6f;
            Voices = 0.7f;
            PlayerPrefs.SetFloat(KMusic, Music);
            PlayerPrefs.SetFloat(KVoices, Voices);
            PlayerPrefs.Save();
            Debug.Log("[GOLIATH audio] the saved mix was MUSIC 0% + VOICES 0% (total silence): refusing it — both back to defaults (MUSIC 60%, VOICES 70%)");
        }
    }

    /// <summary>The listener's volume outside a pause (GameManager's audio watch holds it here).</summary>
    public static float ListenerVolume
    {
        get
        {
            Load();
            return Master;
        }
    }

    public static void SetMaster(float v, string why) => Set(ref v, KMaster, "MASTER", why, 0);
    public static void SetMusic(float v, string why) => Set(ref v, KMusic, "MUSIC", why, 1);
    public static void SetVoices(float v, string why) => Set(ref v, KVoices, "VOICES", why, 2);

    static void Set(ref float v, string key, string name, string why, int which)
    {
        Load();
        v = Mathf.Clamp01(v);
        float was = which == 0 ? Master : which == 1 ? Music : Voices;
        if (Mathf.Abs(was - v) < 1e-4f) return;
        if (which == 0) Master = v; else if (which == 1) Music = v; else Voices = v;
        PlayerPrefs.SetFloat(key, v);
        if (which == 0 && !GameManager.Paused) AudioListener.volume = v;
        if (Mathf.Abs(Mathf.Round(was * 20f) - Mathf.Round(v * 20f)) >= 1f || v <= 0.001f || v >= 0.999f)
            Debug.Log($"[GOLIATH audio] t={Time.unscaledTime:F2}: {name} {was * 100f:F0}% -> {v * 100f:F0}% ({why})");
    }

    /// <summary>The gear's drag ended: write the volumes to disk once.</summary>
    public static void Save() => PlayerPrefs.Save();

    void Awake()
    {
        Instance = this;
        Load();
        factory = GetComponent<GhostFactory>();
        game = GetComponent<GameManager>();
        var go = new GameObject("GOLIATH Music Bed");
        go.transform.SetParent(transform, false);
        musicSrc = go.AddComponent<AudioSource>();
        musicSrc.playOnAwake = false;
        musicSrc.spatialBlend = 0f;
        musicSrc.loop = true;
        musicSrc.priority = 0; // never stolen by a voice
        musicSrc.volume = 1f;
        musicSrc.clip = AudioClip.Create("silence", 1024, 2, Mathf.Max(8000, AudioSettings.outputSampleRate), false);
        music = go.AddComponent<GoliathMusic>();
        AudioSettings.OnAudioConfigurationChanged += OnConfigChanged;
#if UNITY_ANDROID && !UNITY_EDITOR
        InitJni();
        try { interactiveAtLaunch = power == null || power.Call<bool>("isInteractive"); } catch { interactiveAtLaunch = true; }
#endif
        Debug.Log($"[GOLIATH audio] the mix: MASTER {Master * 100f:F0}%, MUSIC {Music * 100f:F0}%, VOICES {Voices * 100f:F0}% " +
                  $"(saved settings); output {AudioSettings.outputSampleRate} Hz, {AudioSettings.speakerMode}; the headset was " +
                  $"{(interactiveAtLaunch ? "awake" : "ASLEEP")} at launch");
    }

    void OnDestroy()
    {
        AudioSettings.OnAudioConfigurationChanged -= OnConfigChanged;
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        musicSrc.Play();
        if (!GameManager.Paused) AudioListener.volume = Master;
        ApplyVoices();
        StartCoroutine(LaunchSting());
    }

    IEnumerator LaunchSting()
    {
        // a launch without the intro still rings the toll once (the intro rings its own at its first frame)
        while (Time.timeSinceLevelLoad < 3f) yield return null;
        if (!StoryMode.BootIntro && !StoryMode.Opening && !stung) Sting("the launch (no intro this time)");
    }

    bool stung;

    /// <summary>The boot sting: one loud deep bell toll. Logged with the state that decides whether it can be heard.</summary>
    public void Sting(string why)
    {
        stung = true;
        stungAt = Time.unscaledTime;
        music.Sting();
        Debug.Log($"[GOLIATH audio] t={Time.unscaledTime:F2}: BOOT STING ({why}): one deep bell toll (hum 98 Hz, nominal 392 Hz, ~9 s), " +
                  $"about -4.5 dBFS before MASTER {Master * 100f:F0}%; {OsLine()}. If the player hears nothing now, the headset's own output " +
                  "is at fault (system volume, the output device), not the game's mix");
    }

    void ApplyVoices()
    {
        if (factory == null || factory.Voices == null || Mathf.Abs(voicesApplied - Voices) < 1e-4f) return;
        voicesApplied = Voices;
        factory.Voices.Master = Voices;
    }

    void Update()
    {
        float real = Time.realtimeSinceStartup;
        float now = Time.unscaledTime;
        if (firstFrame)
        {
            firstFrame = false;
            // a launch whose first frame ran long after the process started (the headset asleep at launch)
            if (!interactiveAtLaunch || real > 15f) Due(real, $"the first frame ran {real:F0} s after launch{(interactiveAtLaunch ? "" : " (the headset was asleep)")}");
            // brief 58 (57's known issue 1): ALWAYS rebuild once just after boot. A stream opened while the op was 'ignore'
            // stays muted with nothing to trigger a heal when the first frame comes on time; one rebuild costs ~60 ms.
            else Due(real, "the boot (one unconditional rebuild: a stream opened while PLAY_AUDIO was 'ignore' never un-mutes)");
        }
        else if (lastFrameReal >= 0f && real - lastFrameReal > 2f) Due(real, $"a {real - lastFrameReal:F1} s gap between frames (suspended)");
        lastFrameReal = real;
        ApplyVoices();

        // Only intelligible dialogue ducks the music; routine cries must not suppress the whole game.
        bool narrating = StoryMode.Instance != null && StoryMode.Instance.Narrating;
        bool speaking = factory != null && factory.Voices != null && factory.Voices.Speaking;
        float targetDuck = narrating ? 0.45f : speaking ? 0.25f : 1f;
        duck = Mathf.MoveTowards(duck, targetDuck, Time.unscaledDeltaTime * (targetDuck < duck ? 4f : 1.5f));
        float gameplayGain = game != null && game.IsPlaying ? 1.25f : 1f;
        music.SetGain(Music * duck * gameplayGain);
        music.SetGameplayPresence(game != null && game.IsPlaying && !narrating);
        music.SetMode(WorldMode.On);
        if (!musicSrc.isPlaying && !GameManager.Paused) musicSrc.Play();

        if (real >= nextOp)
        {
            nextOp = real + 1f;
            PollOp(real);
        }
        if (healAt >= 0f && real >= healAt && !GameManager.Paused)
        {
            if (opMode == 0 || opMode == 3 || opMode < 0) Heal(now);
            else healAt = real + 1f; // the OS still says ignore: rebuilding now would be muted again
        }
        if (now >= nextHealth)
        {
            nextHealth = now + 10f;
            Health(now);
        }
    }

    void Due(float real, string why)
    {
        if (healAt < 0f) healWhy = why;
        else healWhy += "; " + why;
        healAt = real + 1.5f;
        Debug.Log($"[GOLIATH audio] t={Time.unscaledTime:F2}: output stream rebuild DUE in 1.5 s ({why}): the OS mutes a stream that " +
                  "started while PLAY_AUDIO was 'ignore' and never un-mutes it");
    }

    void OnApplicationPause(bool paused)
    {
        float real = Time.realtimeSinceStartup;
        if (paused) pausedAtReal = real;
        else if (pausedAtReal >= 0f && real - pausedAtReal > 2f) Due(real, $"resumed after {real - pausedAtReal:F0} s paused");
        PollOp(real);
    }

    void OnApplicationFocus(bool focus)
    {
        float real = Time.realtimeSinceStartup;
        if (!focus) focusLostReal = real;
        else if (focusLostReal >= 0f && real - focusLostReal > 2f) Due(real, $"focus back after {real - focusLostReal:F0} s away");
        PollOp(real);
    }

    void PollOp(float real)
    {
        int op = ReadOp();
        if (op < 0) return;
        opMode = op;
        bool ok = op == 0 || op == 3;
        bool wasOk = opWas < 0 || opWas == 0 || opWas == 3;
        if (!ok && wasOk)
        {
            Debug.Log($"[GOLIATH audio] t={Time.unscaledTime:F2}: the OS set this app's PLAY_AUDIO op to {OpName(op)}: Android is muting the game " +
                      $"(focused {Application.isFocused}); the stream is rebuilt once it is allowed again");
        }
        if (ok && !wasOk) Due(real, $"the OS put PLAY_AUDIO back to {OpName(op)}");
        opWas = op;
    }

    void Heal(float now)
    {
        healAt = -1f;
        heals++;
        AudioConfiguration cfg = AudioSettings.GetConfiguration();
        float t0 = Time.realtimeSinceStartup;
        bool ok = AudioSettings.Reset(cfg);
        lastHeal = $"t={now:F0}: {healWhy}";
        Debug.Log($"[GOLIATH audio] t={now:F2}: HEAL #{heals}: the output stream rebuilt ({healWhy}): Reset {(ok ? "ok" : "PARTIAL")} in " +
                  $"{(Time.realtimeSinceStartup - t0) * 1000f:F0} ms, {AudioSettings.outputSampleRate} Hz; {OsLine()}");
        healWhy = null;
        // brief 58: a Reset stops every source: a boot sting cut by the boot rebuild rings again
        if (stung && now - stungAt < 4f) { music.Sting(); Debug.Log($"[GOLIATH audio] t={now:F2}: the boot sting rings again after the rebuild"); }
    }

    float stungAt = -10f;

    void OnConfigChanged(bool deviceWasChanged)
    {
        // a Reset (or a new output device) stops every source: the bed starts again; voices re-arm on their next line
        if (music != null) music.Rebuild();
        if (musicSrc != null) {
            AudioClip old = musicSrc.clip;
            musicSrc.Stop();
            musicSrc.clip = AudioClip.Create("silence", 1024, 2, Mathf.Max(8000, AudioSettings.outputSampleRate), false);
            if (old != null) Destroy(old);
            musicSrc.Play();
        }
        if (factory != null && factory.Voices != null) factory.Voices.RestoreGeneratedAudio();
        Debug.Log($"[GOLIATH audio] t={Time.unscaledTime:F2}: the audio configuration changed ({(deviceWasChanged ? "a new output DEVICE" : "the rebuild")}): " +
                  $"the music bed restarted, {AudioSettings.outputSampleRate} Hz");
        if (deviceWasChanged) Due(Time.realtimeSinceStartup, "the output device changed");
    }

    void Health(float now)
    {
        int active = 0;
        foreach (AudioSource s in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            if (s.isPlaying) active++;
        EarProbe ear = EarProbe.Instance;
        Debug.Log($"[GOLIATH audio] master {Master:F2}, music {Music:F2}, voices {Voices:F2}, active {active}, route {Route()} " +
                  $"(t={now:F0}; {OsLine()}; listener volume {AudioListener.volume:F2}{(AudioListener.pause ? " PAUSED" : "")}; bed {(WorldMode.On ? "cathedral" : "room")} " +
                  $"peak {Db(music.LastPeak)}, {(musicSrc.isPlaying ? "playing" : "STOPPED")}; heals {heals} (last {lastHeal}); " +
                  $"mix frames {(ear != null ? ear.Frames : -1)})");
    }

    static string Db(float a) => a <= 1e-6f ? "-inf dB" : $"{20f * Mathf.Log10(a):F1} dB";

    static string OpName(int op) => op == 0 ? "allow" : op == 1 ? "IGNORE" : op == 2 ? "ERRORED" : op == 3 ? "default" : op == 4 ? "foreground" : op < 0 ? "unknown" : op.ToString();

    string OsLine()
    {
        return $"os PLAY_AUDIO {OpName(opMode)}, system volume {SystemVolume()}";
    }

    // ---------------------------------------------------------------- Android

#if UNITY_ANDROID && !UNITY_EDITOR
    AndroidJavaObject appOps, audioManager, power;
    int uid;
    string pkg;
    bool jniOk;

    void InitJni()
    {
        try
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                appOps = activity.Call<AndroidJavaObject>("getSystemService", "appops");
                audioManager = activity.Call<AndroidJavaObject>("getSystemService", "audio");
                power = activity.Call<AndroidJavaObject>("getSystemService", "power");
                pkg = activity.Call<string>("getPackageName");
            }
            using (var proc = new AndroidJavaClass("android.os.Process")) uid = proc.CallStatic<int>("myUid");
            jniOk = appOps != null && audioManager != null;
        }
        catch (System.Exception e)
        {
            jniOk = false;
            Debug.LogWarning("[GOLIATH audio] the Android audio services are unreadable: " + e.Message);
        }
    }

    int ReadOp()
    {
        if (!jniOk) return -1;
        try { return appOps.Call<int>("unsafeCheckOpNoThrow", "android:play_audio", uid, pkg); }
        catch { return -1; }
    }

    string SystemVolume()
    {
        if (!jniOk) return "unknown";
        try
        {
            int v = audioManager.Call<int>("getStreamVolume", 3);
            int m = audioManager.Call<int>("getStreamMaxVolume", 3);
            bool muted = audioManager.Call<bool>("isStreamMute", 3);
            return $"{v}/{m}{(muted ? " MUTED" : "")}{(v == 0 ? " (ZERO: raise it in the universal menu)" : "")}";
        }
        catch { return "unknown"; }
    }

    string Route()
    {
        if (!jniOk) return "unknown";
        try
        {
            if (audioManager.Call<bool>("isBluetoothA2dpOn")) return "bluetooth A2DP (headphones or a speaker paired to the headset)";
            if (audioManager.Call<bool>("isWiredHeadsetOn")) return "wired headset (the USB-C/3.5 mm port)";
            return "the headset's built-in speakers";
        }
        catch { return "unknown"; }
    }
#else
    int ReadOp() => -1;
    string SystemVolume() => "n/a (editor)";
    string Route() => "editor";
#endif
}
