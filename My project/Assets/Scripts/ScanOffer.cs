using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// Brief 34, the founder's play-flow trio and the clean room (added at runtime by GhostFactory):
/// - THE SCAN OFFER, every launch, the game's own head-anchored text beside the play field (never a system
///   dialog): no scan yet: "Scan the room? - open settings > RESCAN PLAY AREA · grab a ghost to play as-is" plus the brief
///   scan hint; the play spot moved (RoomScene.Moved): "You've moved - re-scan for this spot?"; a scan exists:
///   "Re-scan? (optional)". It never blocks: ghosts come and a grab plays with it still up; after 10 s it
///   folds to a small corner line, and after 30 more it is gone (the gear's SCAN button stays). Pinching the
///   cog while it shows (or the gear's SCAN) opens the system Space Setup once (RoomScene.RequestScan); on
///   return, finished or stopped early, whatever anchors loaded are played with.
/// - BOOT: the launch to the first grabbable lure in view, measured and logged ("[GOLIATH boot]").
/// - THE CLEAN ROOM: at 6 s, 20 s and after every room read, every enabled renderer is audited. At rest the
///   only things visible are ghosts, props and the HUD: anything else (a scene-mesh debug visualizer, a
///   controller or ray model, a stray primitive) is logged with its mesh, shader, size and path and switched
///   off ("[GOLIATH clean]"). Our UI draws no pointer rays: every interaction is a direct pinch.
/// </summary>
public class ScanOffer : MonoBehaviour
{
    [SerializeField] float offerPx = 15f;
    [SerializeField] float foldAfterS = 10f;
    [SerializeField] float goneAfterS = 30f;

    RoomScene room;
    KillJuice juice;
    GhostFactory factory;
    TextMeshPro text;
    Transform head;
    float shownAt = -1f, foldedAt = -1f;
    bool folded, gone, chosen, wasScanning;
    string mode = "";
    float doneMsgUntil = -1f;
    bool bootLogged;
    float nextAudit = 6f;
    int audits;
    bool roomWasReady;

    /// <summary>GhostGear: while true, pinching the cog chooses the scan.</summary>
    public bool Open => text != null && !gone && !chosen && room != null && !room.Scanning;

    public bool SetupComplete { get; private set; }
    Transform setupRoot;
    TextMeshPro setupStatus;
    readonly List<TextMeshPro> setupButtons = new List<TextMeshPro>();
    OVRSkeleton[] setupHands;
    AudioSource setupVoice;
    int setupHover = -1;
    float setupDwell;
    bool setupRelease;
    int speakerVolume = -1;
    bool settingsPrompted, soundTestPlayed, appAudioReady;
    float settingsDue = -1f;
    float setupReadySeconds;

    void AutomaticAudioPrompt(bool micAllowed, float now)
    {
        if (!appAudioReady) {
            appAudioReady = true;
            if (GoliathAudio.Master <= 0.001f) GoliathAudio.SetMaster(1f, "startup sound enabled");
            if (GoliathAudio.Voices <= 0.001f) GoliathAudio.SetVoices(0.7f, "startup voices enabled");
            GoliathAudio.Save();
        }
        var ear = GetComponent<GhostArgue>();
        // Let the native permission dialog finish before opening any other system UI.
        if (ear != null && !ear.MicrophonePermissionResolved) return;
        bool needsSettings = !micAllowed || systemMicMuted || speakerVolume == 0;
        if (!needsSettings) {
            settingsDue = -1f;
            if (!soundTestPlayed) {
                soundTestPlayed = true;
                setupVoice.clip = Resources.Load<AudioClip>("Narration/intro_01");
                setupVoice.volume = 1f;
                setupVoice.Play();
            }
            return;
        }
        if (settingsPrompted) return;
        if (settingsDue < 0f) settingsDue = now + 2.5f;
        if (now < settingsDue) return;
        settingsPrompted = true; // Once per launch: cancelling must never create a settings loop.
        OpenAudioSettings();
    }

    /// <summary>Startup and the gear share the user's system microphone controls.</summary>
    public void OpenAudioSettings()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        bool micAllowed = UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
        try {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var intent = new AndroidJavaObject("android.content.Intent", "android.intent.action.VIEW"))
            using (var uriClass = new AndroidJavaClass("android.net.Uri"))
            using (var uri = uriClass.CallStatic<AndroidJavaObject>("parse", "systemux://settings")) {
                using (intent.Call<AndroidJavaObject>("setClassName", "com.oculus.vrshell", "com.oculus.vrshell.MainActivity")) { }
                using (intent.Call<AndroidJavaObject>("setData", uri)) { }
                using (intent.Call<AndroidJavaObject>("putExtra", "uri", micAllowed ? "" : "/applications?package=" + Application.identifier)) { }
                activity.Call("startActivity", intent);
            }
            Debug.Log("[GOLIATH setup] opened Quest audio/microphone settings");
        } catch (System.Exception e) { Debug.LogWarning("[GOLIATH setup] settings could not open: " + e.Message); }
#endif
    }

    void OnApplicationFocus(bool focused) { if (focused) nextMicCheck = 0f; }

    void Startup(float now)
    {
        if (GameManager.Paused || Time.timeSinceLevelLoad < 2.5f) return;
        if (text != null) text.gameObject.SetActive(false);
        if (setupRoot == null) {
            setupRoot = new GameObject("HUD Startup Setup").transform;
            setupRoot.SetParent(transform, false);
            setupRoot.position = head.position;
            setupRoot.rotation = Quaternion.Euler(0f, head.eulerAngles.y, 0f);
            Debug.Log("[GOLIATH setup] startup panel placed using tracked eye " + head.name);
            setupStatus = juice.MakeText("HUD Setup Instructions", setupRoot, Color.white, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
            setupStatus.transform.localPosition = new Vector3(0f, 0.08f, 0.65f);
            setupStatus.rectTransform.sizeDelta = new Vector2(0.9f, 0.40f);
            setupStatus.enableAutoSizing = false;
            setupStatus.fontSize = juice.FontSizeFor(30f, 0.65f);
            setupStatus.textWrappingMode = TextWrappingModes.Normal;
            string[] labels = { "SCAN SPACE", "CONTINUE" };
            for (int i = 0; i < labels.Length; i++) {
                var button = juice.MakeText("HUD Setup " + labels[i], setupRoot, new Color(0.9f, 1f, 0.94f), TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
                button.transform.localPosition = new Vector3((i - 0.5f) * 0.38f, -0.23f, 0.5f);
                button.rectTransform.sizeDelta = new Vector2(0.35f, 0.12f);
                button.enableAutoSizing = false;
                button.fontSize = juice.FontSizeFor(28f, 0.5f);
                button.textWrappingMode = TextWrappingModes.Normal;
                button.text = labels[i];
                setupButtons.Add(button);
            }
            setupVoice = setupRoot.gameObject.AddComponent<AudioSource>();
            setupVoice.playOnAwake = false;
            setupVoice.spatialBlend = 0f;
            setupVoice.priority = 0;
        }
        setupRoot.gameObject.SetActive(!room.Scanning);
        if (room.Scanning || GameManager.Paused) { setupReadySeconds = 0f; setupDwell = 0f; return; }
        CheckMicrophone(now);
        bool micAllowed = true;
#if UNITY_ANDROID && !UNITY_EDITOR
        micAllowed = UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#endif
        bool voiceUnavailable = systemMicMuted || !micAllowed;
        string mic = systemMicMuted
            ? "<color=#FFD080>MICROPHONE IS OFF</color>\nQuest settings will open. Unmute the microphone,\nthen return here so ghosts can hear you."
            : !micAllowed ? "<color=#FFD080>MICROPHONE ACCESS NEEDED</color>\nAllow microphone access in the Quest prompt."
            : "MICROPHONE READY\nHold a ghost and speak to it.";
        setupStatus.text = mic + (speakerVolume == 0
            ? "\n<color=#FFD080>SOUND IS OFF</color> � press the headset volume-up button."
            : "\nSound is checked automatically.")
            + "\nSCAN SPACE maps your room (optional).";
        setupButtons[1].text = voiceUnavailable ? "PLAY WITHOUT VOICE" : "CONTINUE";
        AutomaticAudioPrompt(micAllowed, now);
        var ear = GetComponent<GhostArgue>();
        bool ready = !voiceUnavailable && speakerVolume != 0
            && (ear == null || ear.MicrophonePermissionResolved) && Application.isFocused;
        setupReadySeconds = ready ? setupReadySeconds + Mathf.Min(Time.unscaledDeltaTime, 0.1f) : 0f;
        if (ready) setupStatus.text += "\nStarting in " + Mathf.CeilToInt(Mathf.Max(0f, 6f - setupReadySeconds)) + " seconds...";
        if (setupReadySeconds >= 6f) { CompleteSetup(now, "audio ready; continuing automatically"); return; }
        if (setupHands == null || setupHands.Length == 0) setupHands = FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None);
        int hit = -1;
        foreach (var hand in setupHands) {
            if (hand == null || !hand.IsDataValid) continue;
            var tip = HandBones.IndexTip(hand);
            if (tip == null) continue;
            for (int i = 0; i < setupButtons.Count; i++) {
                Vector3 p = setupButtons[i].transform.InverseTransformPoint(tip.position);
                if (Mathf.Abs(p.x) < 0.175f && Mathf.Abs(p.y) < 0.06f && Mathf.Abs(p.z) < 0.035f) hit = i;
            }
        }
        for (int i = 0; i < setupButtons.Count; i++) setupButtons[i].color = hit == i ? new Color(1f, 0.8f, 0.25f) : Color.white;
        if (hit < 0) setupRelease = false;
        if (hit != setupHover) { setupHover = hit; setupDwell = 0f; }
        if (hit < 0 || setupRelease) return;
        setupDwell += Time.unscaledDeltaTime;
        if (setupDwell < 0.4f) return;
        setupRelease = true;
        if (hit == 0) room.RequestScan("startup scan choice");
        else CompleteSetup(now, "player continued");
    }

    void CompleteSetup(float now, string reason)
    {
        if (setupVoice != null) setupVoice.Stop();
        if (setupRoot != null) setupRoot.gameObject.SetActive(false);
        SetupComplete = true;
        shownAt = now;
        Debug.Log("[GOLIATH setup] completed: " + reason);
    }

    void Awake()
    {
        room = GetComponent<RoomScene>();
        juice = GetComponent<KillJuice>();
        factory = GetComponent<GhostFactory>();
    }

    /// <summary>The player chose to scan (the cog, or the gear's SCAN button).</summary>
    public void Choose(string via)
    {
        if (room == null || room.Scanning) return;
        chosen = true;
        Debug.Log($"[GOLIATH scan] t={Time.unscaledTime:F2}: the player chose to scan ({via}), offer mode '{mode}'");
        room.RequestScan(via);
        if (text != null) text.text = "Scanning - stop whenever you like";
    }

    void Update()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float now = Time.unscaledTime;
        if (head == null) head = factory != null && factory.HeadTransform != null
            ? factory.HeadTransform : Camera.main != null ? Camera.main.transform : null;
        if (room == null) room = GetComponent<RoomScene>();
        if (juice == null) juice = GetComponent<KillJuice>();
        if (head != null && text == null && juice != null) Build();
        if (head != null && juice != null && room != null && StoryMode.BootIntro && !SetupComplete) {
            Startup(now);
            return;
        }
        if (text != null) Offer(now);
        Boot();
        if (Time.realtimeSinceStartup >= nextAudit || room != null && room.Ready && !roomWasReady)
        {
            roomWasReady = room != null && room.Ready;
            nextAudit = audits == 0 ? 20f : float.PositiveInfinity;
            Audit();
            audits++;
        }
        FrameCost.Add(FrameCost.Scan, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    void Build()
    {
        text = juice.MakeText("HUD Scan Offer", head, new Color(0.9f, 1f, 0.94f, 1f), TextAlignmentOptions.Left, new Vector2(0f, 0.5f));
        text.fontStyle = FontStyles.Bold;
        text.rectTransform.sizeDelta = new Vector2(0.42f, 0.2f);
        text.textWrappingMode = TextWrappingModes.Normal;
        text.fontSize = juice.FontSizeFor(offerPx, 1f);
        text.transform.localPosition = new Vector3(-0.5f, -0.14f, 1f);
        text.outlineWidth = 0.2f;
        text.outlineColor = new Color32(0, 0, 0, 255);
        shownAt = Time.unscaledTime;
        Debug.Log("[GOLIATH scan] offer up (head-anchored, beside the play field): it never blocks play");
    }

    float nextMicCheck;
    bool systemMicMuted;
    void CheckMicrophone(float now) {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (now < nextMicCheck) return;
        nextMicCheck = now + 2f;
        try {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var audio = activity.Call<AndroidJavaObject>("getSystemService", "audio"))
            {
                systemMicMuted = audio.Call<bool>("isMicrophoneMute");
                speakerVolume = audio.Call<int>("getStreamVolume", 3);
            }
        } catch (System.Exception e) { Debug.LogWarning("[GOLIATH setup] Microphone check: " + e.Message); }
#endif
    }
    const string Hint = "\n<size=80%>Quick scan: floor + nearest furniture (~1 min) is enough - stop whenever you like.</size>";

    void Offer(float now)
    {
        if (room == null) return;
        if (StoryMode.Opening && !room.Scanning)
        {
            // brief 56: nothing over the opening; the offer's clock starts when the room comes back
            if (text.gameObject.activeSelf) text.gameObject.SetActive(false);
            shownAt = now;
            foldedAt = now;
            return;
        }
        if (room.Scanning)
        {
            wasScanning = true;
            return;
        }
        if (wasScanning)
        {
            // back from the system flow: play with whatever made it in
            wasScanning = false;
            chosen = false;
            gone = false;
            folded = true;
            foldedAt = now;
            doneMsgUntil = now + 4f;
            mode = "back";
        }
        if (doneMsgUntil > now)
        {
            string got = room.Ready ? $"Room read: {room.WallCount} walls, {room.ObstacleCount} furniture - playing" : "Reading the room - playing meanwhile";
            if (text.text != got) text.text = got;
            Place(true);
            return;
        }
        CheckMicrophone(now);
        if (systemMicMuted) {
            text.text = "MICROPHONE OFF\nOpen Quest settings and unmute your microphone so ghosts can hear you.";
            Place(false);
            shownAt = now; foldedAt = now;
            return;
        }
        if (chosen) return;
        if (gone)
        {
            if (text.gameObject.activeSelf) text.gameObject.SetActive(false);
            return;
        }
        string m = room.HasScan ? (room.Moved ? "moved" : "rescan") : "first";
        if (!folded && now - shownAt >= foldAfterS)
        {
            folded = true;
            foldedAt = now;
            Debug.Log($"[GOLIATH scan] offer folds to the corner after {foldAfterS:F0} s ({m})");
        }
        if (folded && now - foldedAt >= goneAfterS)
        {
            gone = true;
            Debug.Log("[GOLIATH scan] offer gone (the gear's SCAN button stays)");
            return;
        }
        if (m != mode)
        {
            if (mode.Length > 0) Debug.Log($"[GOLIATH scan] offer now '{m}'{(m == "moved" ? " (" + room.MovedWhy + ")" : "")}");
            mode = m;
        }
        string s;
        if (folded) s = m == "rescan" ? "re-scan: settings > RESCAN PLAY AREA" : "scan the room: settings > RESCAN PLAY AREA";
        else if (m == "moved") s = "You've moved - re-scan for this spot?\nopen settings > RESCAN PLAY AREA · grab a ghost to play as-is" + Hint;
        else if (m == "rescan") s = "Re-scan? (optional) - settings > RESCAN PLAY AREA";
        else s = "Scan the room? - open settings > RESCAN PLAY AREA · grab a ghost to play as-is" + Hint;
        if (text.text != s) text.text = s;
        Place(folded);
    }

    void Place(bool corner)
    {
        Vector3 at = corner ? new Vector3(-0.42f, 0.28f, 1f) : new Vector3(-0.5f, -0.14f, 1f);
        if (text.transform.localPosition != at) text.transform.localPosition = at;
        float px = corner ? offerPx * 0.8f : offerPx;
        float size = juice.FontSizeFor(px, 1f);
        if (Mathf.Abs(text.fontSize - size) > 1e-4f) text.fontSize = size;
        if (!text.gameObject.activeSelf) text.gameObject.SetActive(true);
    }

    void Boot()
    {
        if (bootLogged || factory == null) return;
        IReadOnlyList<Ghost> live = factory.Live;
        for (int i = 0; i < live.Count; i++)
        {
            if (!live[i].Lure) continue;
            bootLogged = true;
            float t = Time.realtimeSinceStartup + factory.MaterialiseMs / 1000f;
            Debug.Log($"[GOLIATH boot] first lure {live[i].name} spawned {Time.realtimeSinceStartup:F2} s after launch, whole and grabbable at {t:F2} s " +
                      $"({Flat(live[i].transform.position - factory.HeadWorld):F2} m ahead; the room was {(room != null ? room.Source : "none")} then, nothing waited on it)");
            return;
        }
    }

    static float Flat(Vector3 v) => Mathf.Sqrt(v.x * v.x + v.z * v.z);

    static readonly string[] OurRoots =
    {
        "Horde", "Particles", "Gear", "Spell", "Trap", "Grave", "Ward", "Flick Trail", "Soak", "Halloween", "Arrow", "Bat",
        "Broom", "Seal", "Clods", "Kill Label", "Grumble", "Taunt", "HUD", "Vignette", "Wall Crack", "Rope",
        // brief 55: the audit was switching off our own later additions whenever they happened to be on at an audit: the
        // whole cathedral ("there is no background scene"), the reality tears and the black hole. Everything parented to
        // the Game root is ours (the ghost world, the spell clouds), and so are the runtime roots below.
        "Game", "Ghost World", "Reality Tear", "Black Hole", "Story Stage", "Troop", "Splat", "Bristles", "Stick", "Rag",
    };

    /// <summary>The clean room: every enabled renderer either belongs to a ghost, a prop, the HUD or the
    /// hands, or it is switched off and reported.</summary>
    void Audit()
    {
        var kinds = new Dictionary<string, int>();
        var hidden = new StringBuilder();
        int n = 0, off = 0;
        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
            n++;
            string why = Allowed(r);
            if (why != null)
            {
                kinds.TryGetValue(why, out int k);
                kinds[why] = k + 1;
                continue;
            }
            off++;
            Mesh m = r is SkinnedMeshRenderer smr ? smr.sharedMesh : r.GetComponent<MeshFilter>() is MeshFilter mf ? mf.sharedMesh : null;
            Material mat = r.sharedMaterial;
            hidden.Append($" '{Path(r.transform)}' ({r.GetType().Name}, mesh {(m != null ? m.name : "-")}, " +
                          $"{(mat != null ? mat.shader.name : "no material")}, {r.bounds.size.x * 100f:F0} x {r.bounds.size.y * 100f:F0} x {r.bounds.size.z * 100f:F0} cm " +
                          $"at {r.bounds.center.ToString("F2")});");
            r.enabled = false;
        }
        var sb = new StringBuilder();
        foreach (var kv in kinds) sb.Append(sb.Length > 0 ? ", " : "").Append(kv.Key).Append(' ').Append(kv.Value);
        Debug.Log($"[GOLIATH clean] audit {audits + 1} t={Time.realtimeSinceStartup:F1} s: {n} renderers on: {sb}; " +
                  (off == 0 ? "nothing else in the room" : $"{off} STRAY renderer(s) switched off:{hidden}"));
    }

    static string Allowed(Renderer r)
    {
        if (r.GetComponentInParent<Ghost>() != null) return "ghost";
        if (r.GetComponent<TMP_Text>() != null) return "text";
        if (r.GetComponentInParent<OVRHand>() != null || r.GetComponentInParent<OVRMeshRenderer>() != null || r.GetComponentInParent<OVRSkeleton>() != null)
            return r is SkinnedMeshRenderer ? "hand glove" : null;
        Transform t = r.transform;
        while (t != null)
        {
            string nm = t.name;
            for (int i = 0; i < OurRoots.Length; i++)
                if (nm.StartsWith(OurRoots[i], System.StringComparison.Ordinal)) return OurRoots[i].ToLowerInvariant();
            t = t.parent;
        }
        return null;
    }

    static string Path(Transform t)
    {
        string p = t.name;
        for (Transform x = t.parent; x != null && p.Length < 160; x = x.parent) p = x.name + "/" + p;
        return p;
    }
}
