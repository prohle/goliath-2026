using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Brief 48, the settings panel: REAL PUSH BUTTONS. A bone-white cog floats world-anchored low-left in front of the
/// player. POKE it with an index fingertip (either hand) and a panel opens beside it:
///   RESCAN PLAY AREA (button), GHOST SIZE 5-45 cm, HOW FAST 0-2x, HOW TALKATIVE 0-2 (silent..chatty),
///   MODE MR / WORLD, HAND LOOK REAL / GHOST / OFF. With no room read, WORLD is the big gold button.
/// Every control: (a) HOVER, the instant a fingertip is over it a dark shadow ring lands on it and it darkens;
/// (b) a push presses the cap IN (travel), clicks and flashes white; (c) the generous capture: a fingertip within the
/// control's drawn bounds plus 2 cm always counts. A slider is dragged by the poking fingertip. A quick pinch on the cog
/// also toggles it; pinch-hold its rim 0.5 s and drag to MOVE it (the panel follows; the anchor is logged).
///
/// Why the old menu "did not respond" (founder, 26 Nov): it only ever listened to a thumb-index PINCH, taken at the
/// midpoint of the thumb and index tips (a pointing finger has its thumb curled away, so that point sits 3-5 cm behind
/// the fingertip and the pinch never started), on a 1.4 cm cog; a poke, the natural way to press a thing in the air,
/// had no code path at all. Nothing showed a finger was near it either. Now the fingertip bone (IndexTip) itself is
/// tested against the drawn bounds in the panel's own plane, with hover feedback before the press.
/// Hot(p, eye) still gives the gear priority over GhostGrab: the cog, the whole open panel and 2 cm round them.
/// Logged as "[GOLIATH gear]".
/// </summary>
[RequireComponent(typeof(GhostFactory), typeof(KillJuice))]
public class GhostGear : MonoBehaviour
{
    // ---- tuning (consts: nothing here is serialized, so no stale scene value can shadow a fix)
    const float CogRadius = 0.028f;
    const float CogSpinDegPerS = 40f;
    const float CogPokeSlack = 0.02f;      // a fingertip this far outside the cog's drawn edge still pokes it
    const float CogRearm = 0.045f;         // ...and must leave this far before it can poke again
    const float RimHoldS = 0.5f;           // pinch-hold the cog this long to move it
    const float Capture = 0.02f;           // a fingertip within this of a control's drawn bounds counts
    const float PressZ = -0.002f;          // fingertip depth (metres, + away from the player) at which a push registers
    const float ReleaseZ = -0.012f;        // pulled back past this, the push is over
    const float HoverNear = -0.08f;        // hover zone, in front of the face...
    const float HoverFar = 0.15f;          // ...and through it
    const float DragEndZ = -0.03f;         // a slider drag ends when the fingertip is pulled this far back
    const float MaxTravel = 0.010f;
    const float CapDepth = 0.008f;
    const float TrackHalf = 0.12f;
    const float FlashS = 0.22f;
    const float CloseAfterS = 25f;
    const float MaxSpeedMul = 2f;
    const float LabelPx = 14f;
    const float GrabStrength = 0.8f, ReleaseStrength = 0.4f, ProxPinchM = 0.02f, ProxReleaseM = 0.035f;
    // Brief 51 (the founder: "the gear constantly change place, it should stay to the left of the user and not moving
    // around"): anchored ONCE at launch at the player's left, about arm height; only the player's own rim drag moves it.
    static readonly Vector3 CogAnchorOffset = new Vector3(0.24f, 0.4f, 0.45f); // ahead, left, down from the eye
    static readonly Color CogColor = new Color(0.92f, 0.86f, 0.72f, 1f);
    static readonly Color CapIdle = new Color(0.55f, 0.66f, 0.62f, 0.96f);
    static readonly Color CapOn = new Color(0.9f, 0.75f, 0.3f, 0.97f);
    static readonly Color CapGold = new Color(1f, 0.8f, 0.2f, 0.98f);
    static readonly Color BoardColor = new Color(0.03f, 0.03f, 0.05f, 0.82f);
    static readonly Color TrackColor = new Color(0.08f, 0.12f, 0.12f, 1f);
    static readonly Color KnobColor = new Color(1f, 0.95f, 0.6f, 1f);
    static readonly Color InkColor = new Color(0.04f, 0.06f, 0.06f, 1f);
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

    class HandState
    {
        public OVRHand Hand;
        public OVRSkeleton Skeleton;
        public Transform Thumb, Index, Wrist;
        public bool Left;
        public bool Pinching;
        public Vector3 Mid;        // thumb/index midpoint (the pinch point)
        public Vector3 Tip;        // the index fingertip (the poke point)
        public bool Tracked;
        public bool Synthetic;
        public bool Latched;       // fired a push: must pull back before the next
        public bool CogArmed = true;
        public float CogHold = -1f;
        public bool Moving;
        public Vector3 MoveOffset;
        public Vector3 MoveFrom; // brief 80: where the cog sat when the pinch closed (a small jiggle is a toggle, a pull is a move)
        public Transform Ring;
        public Material RingMat;
        public string Who => Synthetic ? "synthetic fingertip" : Left ? "left fingertip" : "right fingertip";
    }

    class Ctl
    {
        public string Name;
        public bool Slider;
        public bool Active = true;
        public float X, Y, Hw, Hh;
        public Transform Cap, Track, Knob;
        public Material Mat;
        public TextMeshPro Label;
        public System.Action Act;          // buttons
        public System.Func<bool> IsOn;     // a segment's "this is the current value"
        public System.Action<float> Apply; // sliders
        public System.Func<float> Read;    // sliders: current T
        public string Fmt;                 // slider label format ({0:0.0})
        public float T = -1f, ShownT = -1f;
        public bool Hover;
        public HandState Downer, Dragger;
        public float Travel, FlashAt = -1e9f;
        public int Acts;
        public bool Gold;
    }

    readonly List<HandState> hands = new List<HandState>();
    readonly List<Ctl> ctls = new List<Ctl>();
    GhostFactory factory;
    KillJuice juice;
    FlickRecognizer recognizer;
    ScanOffer offer;
    Transform cog, panel, board;
    Material cogMat;
    Texture2D ringTex;
    Ctl cSize, cSpeed, cTalk, cScan, cMR, cWorld, cReal, cGhost, cOff, cStory;
    Ctl cMaster, cMusic, cVoices, cExit, cCaptions, cCrowd;
    const float VolX = 0.335f;    // the VOLUME board's centre, to the right of the main board
    /// <summary>Brief 69: EXIT is armed at this time; a second press within three seconds quits.</summary>
    float exitArmAt = -1f;
    bool open, built, placed, userMoved, soaking;
    float lastTouch, nextDiscovery, spin, cogFlashAt = -1e9f, nextRefresh;
    Vector3 cogAt;
    HandState mover;
    int presses;
    bool lastNoRoom;

    void Awake()
    {
        Instance = this;
        factory = GetComponent<GhostFactory>();
        juice = GetComponent<KillJuice>();
        recognizer = GetComponent<FlickRecognizer>();
    }

    // ---------------------------------------------------------------- the contract GhostGrab uses

    /// <summary>True when p (a pinch point; eye the head) or any tracked fingertip is on the cog or the open panel,
    /// each plus 2 cm (and the pinch reach of the cog): GhostGrab grabs nothing there.</summary>
    public bool Hot(Vector3 p, Vector3 eye)
    {
        if (!built) return false;
        if (InZone(p)) return true;
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].Tracked && InZone(hands[i].Tip)) return true;
        return false;
    }

    bool InZone(Vector3 q)
    {
        if (cog.gameObject.activeSelf && (q - cog.position).sqrMagnitude <= (CogRadius + 0.04f) * (CogRadius + 0.04f)) return true;
        if (!open) return false;
        Vector3 l = panel.InverseTransformPoint(q);
        return l.x >= -0.15f - Capture && l.x <= VolX + 0.16f + Capture && l.y >= -0.212f - Capture && l.y <= 0.16f + Capture && l.z >= HoverNear - 0.02f && l.z <= HoverFar;
    }

    // ---------------------------------------------------------------- build

    Material NewMat(Color c, int queue, Texture2D tex = null)
    {
        var m = new Material(factory.UnlitMaterial) { renderQueue = queue };
        if (tex != null)
        {
            m.SetTexture(BaseMapId, tex);
            m.mainTexture = tex;
        }
        m.SetColor(BaseColorId, c);
        return m;
    }

    static void Plain(GameObject go)
    {
        Collider c = go.GetComponent<Collider>();
        if (c != null) Destroy(c);
        Renderer r = go.GetComponent<Renderer>();
        if (r != null)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }

    void Build()
    {
        cogMat = NewMat(CogColor, 3100);
        var cg = new GameObject("Gear Cog");
        cg.AddComponent<MeshFilter>().sharedMesh = CogMesh();
        var mr = cg.AddComponent<MeshRenderer>();
        mr.sharedMaterial = cogMat;
        Plain(cg);
        cog = cg.transform;
        cog.localScale = Vector3.one * CogRadius;
        cg.SetActive(false);

        panel = new GameObject("Gear Panel").transform;
        GameObject bd = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Plain(bd);
        bd.name = "Gear Board";
        bd.transform.SetParent(panel, false);
        bd.transform.localPosition = new Vector3(0f, -0.026f, CapDepth + 0.006f);
        bd.transform.localScale = new Vector3(0.32f, 0.392f, 0.004f);
        bd.GetComponent<Renderer>().sharedMaterial = NewMat(BoardColor, 3099);
        board = bd.transform;

        cScan = AddButton("Rescan play area", "RESCAN", -0.07f, 0.130f, 0.066f, () => DoScan());
        // brief 53: STORY MODE (the intro, the cathedral, the Bone Baron) is one poke away; endless is the default
        cStory = AddButton("Story mode", "STORY", 0.07f, 0.130f, 0.066f, () =>
        {
            Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: STORY pressed");
            if (StoryMode.Instance != null) StoryMode.Instance.Begin("the gear's STORY button");
        });
        cStory.IsOn = () => StoryMode.Active;
        cSize = AddSlider("Ghost size", "GHOST SIZE {0:0} cm", 0.078f,
            () => Mathf.InverseLerp(factory.MinHeightM, factory.MaxHeightM, factory.TargetHeightM),
            t => factory.SetTargetHeight(Mathf.Lerp(factory.MinHeightM, factory.MaxHeightM, t)));
        cSpeed = AddSlider("How fast", "HOW FAST {0:0.0}x", 0.026f,
            () => Mathf.Clamp01(factory.SpeedMul / MaxSpeedMul),
            t => factory.SpeedMul = t * MaxSpeedMul);
        cTalk = AddSlider("How talkative", "HOW TALKATIVE {0:0.0}", -0.026f,
            () => Mathf.Clamp01(GoliathSettings.Talkative / GoliathSettings.TalkativeMax),
            t => GoliathSettings.Talkative = t * GoliathSettings.TalkativeMax);
        cCrowd = AddSlider("Crowd next assault", "CROWD NEXT {0:0.0}x", -0.078f,
            () => GoliathSettings.CrowdIntensity - 1f,
            t => GoliathSettings.SetCrowdIntensity(1f + t));
        cMR = AddButton("Mode MR", "MR", -0.07f, -0.130f, 0.066f, () => DoMode(false));
        cWorld = AddButton("Mode WORLD", "WORLD", 0.07f, -0.130f, 0.066f, () => DoMode(true));
        cMR.IsOn = () => !WorldMode.On;
        cWorld.IsOn = () => WorldMode.On;
        cReal = AddButton("Hand look REAL", "REAL", -0.095f, -0.182f, 0.043f, () => DoLook(HandLook.Real));
        cGhost = AddButton("Hand look GHOST", "GHOST", 0f, -0.182f, 0.043f, () => DoLook(HandLook.Ghost));
        cOff = AddButton("Hand look OFF", "OFF", 0.095f, -0.182f, 0.043f, () => DoLook(HandLook.Off));
        cReal.IsOn = () => RealHands.Look == HandLook.Real;
        cGhost.IsOn = () => RealHands.Look == HandLook.Ghost;
        cOff.IsOn = () => RealHands.Look == HandLook.Off;

        // Brief 57 (the founder: "no background music configuration (loudness)"): the VOLUME board, right of the main one:
        // MASTER (the game's own master, under the Quest's system volume), MUSIC (the bed), VOICES (ghosts and narrator)
        GameObject vb = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Plain(vb);
        vb.name = "Gear Volume Board";
        vb.transform.SetParent(panel, false);
        vb.transform.localPosition = new Vector3(VolX, 0f, CapDepth + 0.006f);
        vb.transform.localScale = new Vector3(0.32f, 0.34f, 0.004f);
        vb.GetComponent<Renderer>().sharedMaterial = NewMat(BoardColor, 3099);
        volTitle = juice.MakeText("Gear Volume Title", panel, HelpInk, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        OnTop(volTitle);
        volTitle.transform.localPosition = new Vector3(VolX, 0.13f, -0.004f);
        volTitle.text = "VOLUME";
        cMaster = AddSlider("Master volume", "MASTER {0:0}%", 0.078f, () => GoliathAudio.Master, t => GoliathAudio.SetMaster(t, "the gear's MASTER slider"), VolX);
        cMusic = AddSlider("Music volume", "MUSIC {0:0}%", 0.026f, () => GoliathAudio.Music, t => GoliathAudio.SetMusic(t, "the gear's MUSIC slider"), VolX);
        cVoices = AddSlider("Voices volume", "VOICES {0:0}%", -0.026f, () => GoliathAudio.Voices, t => GoliathAudio.SetVoices(t, "the gear's VOICES slider"), VolX);
        cCaptions = AddButton("Ghost dialogue captions", GoliathSettings.GhostCaptions ? "DIALOGUE ON" : "DIALOGUE OFF", VolX, -0.078f, 0.14f, () =>
        {
            GoliathSettings.SetGhostCaptions(!GoliathSettings.GhostCaptions);
            cCaptions.Label.text = GoliathSettings.GhostCaptions ? "DIALOGUE ON" : "DIALOGUE OFF";
        });
        cCaptions.IsOn = () => GoliathSettings.GhostCaptions;
        AddButton("Microphone settings", "MIC SETUP", VolX - 0.075f, -0.145f, 0.066f, () =>
        {
            var setup = GetComponent<ScanOffer>();
            if (setup != null) setup.OpenAudioSettings();
        });
        // Brief 69: EXIT (the founder: "ensure on the gear user can exit the game option is available").
        // Two presses: the first arms it (SURE?), the second within three seconds quits.
        cExit = AddButton("Exit game", "EXIT", VolX + 0.075f, -0.145f, 0.066f, () => DoExit());

        // Brief 51: the help card over the panel: the kill menu, always there when the gear is open
        GameObject hb = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Plain(hb);
        hb.name = "Gear Help Board";
        hb.transform.SetParent(panel, false);
        hb.transform.localPosition = new Vector3(0f, 0.25f, CapDepth + 0.006f);
        hb.transform.localScale = new Vector3(0.32f, 0.14f, 0.004f);
        hb.GetComponent<Renderer>().sharedMaterial = NewMat(BoardColor, 3099);
        helpText = juice.MakeText("Gear Help", panel, HelpInk, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        OnTop(helpText);
        helpText.transform.localPosition = new Vector3(0f, 0.25f, -0.004f);
        helpText.rectTransform.sizeDelta = new Vector2(0.3f, 0.13f);
        helpText.textWrappingMode = TextWrappingModes.Normal;
        helpText.enableAutoSizing = true; // the largest size that fits the card (SetOpen sets the ceiling for the depth)
        helpText.text = HelpCard;

        ringTex = RingTexture();
        panel.gameObject.SetActive(false);
        built = true;
    }

    /// <summary>Brief 51: the kill menu on the gear's help card (the brief's verb list).</summary>
    public const string HelpCard = "YOUR HANDS\ngrab \u00b7 slap \u00b7 clap \u00b7 squish \u00b7 throw \u00b7 bubble\n" +
                                   "black hole \u00b7 tornado \u00b7 galaxy \u00b7 garlic \u00b7 cross\n" +
                                   "circle on a surface = a black hole (10 s)";
    static readonly Color HelpInk = new Color(0.9f, 0.95f, 0.88f, 1f);
    TextMeshPro helpText, volTitle, volNote;

    /// <summary>Brief 51, "the panel's labels do not render" (brief 48's photos): TMP draws at queue 3000, the caps and the
    /// board (transparent, no depth write) at 3099-3100 painted over every word. The labels now draw after them.</summary>
    static void OnTop(TextMeshPro t)
    {
        if (t != null && t.fontMaterial != null) t.fontMaterial.renderQueue = 3110;
    }

    Ctl AddButton(string name, string label, float x, float y, float hw, System.Action act)
    {
        var c = new Ctl { Name = name, X = x, Y = y, Hw = hw, Hh = 0.02f, Act = act };
        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Plain(cap);
        cap.name = "Gear " + name;
        cap.transform.SetParent(panel, false);
        c.Mat = NewMat(CapIdle, 3100);
        cap.GetComponent<Renderer>().sharedMaterial = c.Mat;
        c.Cap = cap.transform;
        c.Label = juice.MakeText("Gear " + name + " label", panel, InkColor, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f));
        OnTop(c.Label);
        c.Label.text = label;
        Geom(c, x, hw);
        ctls.Add(c);
        return c;
    }

    Ctl AddSlider(string name, string fmt, float y, System.Func<float> read, System.Action<float> apply, float x = 0f)
    {
        var c = new Ctl { Name = name, Slider = true, X = x, Y = y, Hw = 0.14f, Hh = 0.024f, Read = read, Apply = apply, Fmt = fmt };
        GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Plain(cap);
        cap.name = "Gear " + name + " row";
        cap.transform.SetParent(panel, false);
        c.Mat = NewMat(CapIdle, 3100);
        cap.GetComponent<Renderer>().sharedMaterial = c.Mat;
        c.Cap = cap.transform;
        GameObject tr = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Plain(tr);
        tr.name = "Gear " + name + " track";
        tr.transform.SetParent(panel, false);
        tr.transform.localScale = new Vector3(TrackHalf * 2f, 0.004f, 0.004f);
        tr.GetComponent<Renderer>().sharedMaterial = NewMat(TrackColor, 3101);
        c.Track = tr.transform;
        GameObject kn = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Plain(kn);
        kn.name = "Gear " + name + " knob";
        kn.transform.SetParent(panel, false);
        kn.transform.localScale = Vector3.one * 0.018f;
        kn.GetComponent<Renderer>().sharedMaterial = NewMat(KnobColor, 3102);
        c.Knob = kn.transform;
        c.Label = juice.MakeText("Gear " + name + " label", panel, InkColor, TextAlignmentOptions.Left, new Vector2(0f, 0.5f));
        OnTop(c.Label);
        Geom(c, x, c.Hw);
        ctls.Add(c);
        return c;
    }

    void Geom(Ctl c, float x, float hw)
    {
        c.X = x;
        c.Hw = hw;
        c.Cap.localScale = new Vector3(hw * 2f, c.Hh * 2f, CapDepth);
    }

    // ---------------------------------------------------------------- actions (each logs its change)

    void DoScan()
    {
        Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: RESCAN PLAY AREA pressed{(soaking ? " (soak: Space Setup NOT requested)" : "")}");
        if (soaking) return;
        if (offer == null) offer = GetComponent<ScanOffer>();
        SetOpen(false, recognizer.Head);
        if (offer != null) offer.Choose("the gear's RESCAN PLAY AREA");
        else if (GetComponent<RoomScene>() is RoomScene rs) rs.RequestScan("the gear's RESCAN PLAY AREA");
    }

    void DoMode(bool world)
    {
        Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: MODE -> {(world ? "WORLD" : "MR")} (was {(WorldMode.On ? "WORLD" : "MR")}){(WorldMode.Instance == null ? ", no WorldMode in the scene" : "")}");
        if (!soaking) GoliathSettings.SetMode(world, "the player pressed the gear's MODE row"); // brief 57: the mode is a setting
        if (WorldMode.Instance != null) WorldMode.Instance.SetOn(world, "the gear's mode switch");
    }

    void DoLook(HandLook look)
    {
        Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: HAND LOOK -> {look.ToString().ToUpperInvariant()} (was {RealHands.Look}){(RealHands.Instance == null ? ", no RealHands in the scene" : "")}");
        if (RealHands.Instance != null) RealHands.Instance.SetLook(look, "the gear's hand-look switch");
    }

    /// <summary>Brief 69 (the founder: "ensure on the gear user can exit the game option is available"):
    /// the first press arms EXIT (the cap reads SURE?); pressing again within three seconds leaves the cathedral.</summary>
    void DoExit()
    {
        float now = Time.unscaledTime;
        if (exitArmAt >= 0f && now - exitArmAt <= 3f)
        {
            Debug.Log($"[GOLIATH gear] t={now:F2}: EXIT confirmed{(soaking ? " (soak: NOT quitting)" : " — leaving the cathedral")}");
            exitArmAt = -1f;
            if (cExit != null && cExit.Label != null) cExit.Label.text = "EXIT";
            if (!soaking) Application.Quit();
            return;
        }
        exitArmAt = now;
        if (cExit != null && cExit.Label != null) cExit.Label.text = "SURE?";
        Debug.Log($"[GOLIATH gear] t={now:F2}: EXIT armed — press again within 3 s to leave the game");
    }

    // ---------------------------------------------------------------- the cog

    /// <summary>Brief 58: the cog's place in the play frame (PlayFrame: tracking-space pinned, hand height): LEFT,
    /// ahead and out to the side, within arm's reach. Before the frame is derived: the head, as brief 51 did.</summary>
    Vector3 AnchorFor(Transform head)
    {
        if (PlayFrame.Valid) return PlayFrame.At(CogAhead, -CogSide, CogUp);
        Vector3 fwd = head.forward;
        fwd.y = 0f;
        fwd = fwd.sqrMagnitude > 1e-6f ? fwd.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, fwd);
        return head.position + fwd * CogAnchorOffset.x - right * CogAnchorOffset.y + Vector3.down * CogAnchorOffset.z;
    }

    const float CogAhead = 0.36f, CogSide = 0.18f, CogUp = 0.06f;

    void PlaceCog(Transform head)
    {
        if (!placed)
        {
            placed = true;
            cogAt = AnchorFor(head);
            crossAt = PlayFrame.Valid ? PlayFrame.At(CrossAhead, CrossSide, CrossUp) : cogAt + Vector3.down * 0.11f;
            Vector3 af = PlayFrame.Valid ? PlayFrame.Forward : head.forward;
            af.y = 0f;
            anchorFwd = af.sqrMagnitude > 1e-6f ? af.normalized : Vector3.forward;
            Vector3 gright = Vector3.Cross(Vector3.up, anchorFwd);
            garlicAt = PlayFrame.Valid ? PlayFrame.At(0.34f, -0.34f, -0.05f) : cogAt - gright * 0.16f + Vector3.down * 0.11f; // brief 79: planted once; rim drags move the cog alone
            PlayFrame.Rederived -= OnRederived;
            PlayFrame.Rederived += OnRederived;
            Debug.Log($"[GOLIATH gear] the cog is anchored at hand height on the LEFT of the play frame ({CogAhead * 100f:F0} cm ahead, " +
                      $"{CogSide * 100f:F0} cm left, y {cogAt.y:F2} = hand height {PlayFrame.HandY:F2} + {CogUp * 100f:F0} cm, frame derived {PlayFrame.Valid}) " +
                      $"at {cogAt.ToString("F2")}, {Vector3.Distance(head.position, cogAt):F2} m from the eye; poke it with a fingertip, or pinch it and pull to move it anywhere (brief 80)");
        }
        // brief 51: no recall, no glide: it never wanders on its own (brief 48's look-away recall moved it on every turn)
        cog.position = cogAt;
    }

    /// <summary>Brief 58: an OS recenter re-derived the play frame: the cog (and the rack under it) keeps its place round the player.</summary>
    void OnRederived()
    {
        Vector3 was = cogAt;
        cogAt = PlayFrame.Carry(cogAt);
        crossAt = PlayFrame.Carry(crossAt);
        garlicAt = PlayFrame.Carry(garlicAt); // brief 79: the recenter carries the garlic's own spot too
        anchorFwd = Quaternion.Euler(0f, PlayFrame.CarryYawDeg, 0f) * anchorFwd;
        if (open && panel != null) panel.position += cogAt - was;
        if (cog != null) cog.position = cogAt;
        Debug.Log($"[GOLIATH recenter] the gear is carried from {was.ToString("F2")} to {cogAt.ToString("F2")} (the frame turned {PlayFrame.CarryYawDeg:F0} deg)");
    }

    void OnDestroy() => PlayFrame.Rederived -= OnRederived;

    /// <summary>Brief 51: the anchor's facing (the player's forward at launch), for the ward rack beside the cog.</summary>
    Vector3 anchorFwd = Vector3.forward;

    /// <summary>Brief 51: the gear, once anchored (the ward rack stands under it).</summary>
    public static GhostGear Instance { get; private set; }
    public bool Anchored => placed;
    public Vector3 CogAt => cogAt;

    /// <summary>Brief 79 (the founder, 3 Dec: "the gear location should be separated from the garlic and will not
    /// move with the garlic"): the garlic's slot is planted ONCE beside the cog's anchor — a rim drag moves the
    /// gear alone, never the garlic; both are repositioned independently (brief 68's drag/hold/pinch).</summary>
    public bool RackSlots(out Vector3 garlic, out Vector3 cross, out float yawDeg)
    {
        garlic = garlicAt;
        cross = crossAt;
        yawDeg = Mathf.Atan2(anchorFwd.x, anchorFwd.z) * Mathf.Rad2Deg;
        return placed;
    }

    /// <summary>Brief 58: the cross rack's place, RIGHT, hand height (mirror of the cog, a little lower).</summary>
    Vector3 crossAt;
    /// <summary>Brief 79: the garlic rack's own place, planted beside the cog at anchor time and never re-derived.</summary>
    Vector3 garlicAt;
    public const float CrossAhead = 0.34f, CrossSide = 0.34f, CrossUp = -0.05f;

    void ToggleFromCog(Vector3 at, string who)
    {
        presses++;
        cogFlashAt = Time.unscaledTime;
        Click(at);
        Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: {who} PRESSES the COG");
        SetOpen(!open, recognizer.Head);
    }

    void Click(Vector3 at)
    {
        if (factory.Voices != null) factory.Voices.Play(Sfx.Pop, at, 0.5f, 1.3f);
    }

    // ---------------------------------------------------------------- frame

    void Update()
    {
        if (!built)
        {
            if (factory.UnlitMaterial == null || recognizer == null || recognizer.Head == null) return;
            Build();
        }
        float now = Time.unscaledTime;
        // brief 69: the armed EXIT disarms after three seconds
        if (exitArmAt >= 0f && now - exitArmAt > 3f)
        {
            exitArmAt = -1f;
            if (cExit != null && cExit.Label != null) cExit.Label.text = "EXIT";
        }
        if (now >= nextDiscovery)
        {
            Discover();
            nextDiscovery = now + 1f;
        }
        Transform head = recognizer.Head;
        bool anyTracked = false;
        for (int i = 0; i < hands.Count; i++)
        {
            Read(hands[i]);
            if (hands[i].Tracked) anyTracked = true;
        }

        bool cogOn = placed || PlayFrame.Valid; // brief 58: anchored once the play frame is derived (a trustworthy head pose, never a pre-tracking one)
        if (cog.gameObject.activeSelf != cogOn) cog.gameObject.SetActive(cogOn);
        if (cogOn)
        {
            Vector3 prev = cogAt;
            for (int i = 0; i < hands.Count; i++) PinchCog(hands[i], now);
            if (mover != null) cogAt = mover.Mid + mover.MoveOffset;
            PlaceCog(head);
            if (open && cogAt != prev) panel.position += cogAt - prev;
            Vector3 at = cog.position;
            spin += CogSpinDegPerS * Time.unscaledDeltaTime * (open ? 3f : 1f);
            Vector3 look = at - head.position;
            if (look.sqrMagnitude > 1e-6f) cog.rotation = Quaternion.LookRotation(look, Vector3.up) * Quaternion.Euler(0f, 0f, spin);
            bool hover = false;
            for (int i = 0; i < hands.Count; i++)
            {
                HandState h = hands[i];
                if (!h.Tracked) continue;
                float d = Vector3.Distance(h.Tip, at);
                if (d <= CogRadius + CogPokeSlack)
                {
                    hover = true;
                    if (h.CogArmed && !h.Pinching)
                    {
                        h.CogArmed = false;
                        ToggleFromCog(h.Tip, h.Who);
                    }
                }
                else if (d > CogRadius + CogRearm) h.CogArmed = true;
            }
            float k = Mathf.Clamp01(1f - (now - cogFlashAt) / FlashS);
            float pulse = 0.65f + 0.35f * Mathf.Sin(now * (hover ? 9f : 3f));
            Color c = Color.Lerp(CogColor, Color.white, k);
            c.a = open || k > 0f ? 1f : pulse;
            cogMat.SetColor(BaseColorId, hover && k <= 0f ? Color.Lerp(c, new Color(0.45f, 0.4f, 0.3f, 1f), 0.5f) : c);
            cog.localScale = Vector3.one * (CogRadius * ((hover ? 1.2f : 1f) + 0.5f * k));
        }
        if (!open) return;

        if (now >= nextRefresh)
        {
            nextRefresh = now + 0.25f;
            LayoutMode();
        }
        for (int i = 0; i < ctls.Count; i++) ctls[i].Hover = false;
        for (int i = 0; i < hands.Count; i++) PanelHand(hands[i], now);
        for (int i = 0; i < ctls.Count; i++) Paint(ctls[i], now);
        if (now - lastTouch > CloseAfterS) SetOpen(false, head);
    }

    void Read(HandState h)
    {
        if (h.Synthetic) return;
        h.Tracked = !GoliathSettings.SoakIsolate && h.Hand != null && h.Hand.IsTracked && h.Index != null;
        if (!h.Tracked)
        {
            h.Pinching = false;
            return;
        }
        h.Tip = h.Index.position;
        h.Mid = h.Thumb != null ? 0.5f * (h.Thumb.position + h.Index.position) : h.Tip;
    }

    /// <summary>The pinch route to the cog: a quick pinch on it toggles the panel; pinch and PULL and the cog
    /// follows the hand at once (brief 80 — the founder: "gear should be pinch and draggable": no rim, no hold).</summary>
    void PinchCog(HandState h, float now)
    {
        if (!h.Tracked || h.Synthetic || h.Hand == null || h.Thumb == null) return;
        float strength = h.Hand.GetFingerPinchStrength(OVRHand.HandFinger.Index);
        float gap = Vector3.Distance(h.Thumb.position, h.Index.position);
        bool was = h.Pinching;
        if (!was && (strength > GrabStrength || gap < ProxPinchM)) h.Pinching = true;
        else if (was && strength < ReleaseStrength && gap > ProxReleaseM) h.Pinching = false;
        bool near = cog.gameObject.activeSelf && Vector3.Distance(h.Mid, cog.position) <= CogRadius + 0.03f;
        if (!was && h.Pinching && near && mover == null) { h.CogHold = now; h.MoveFrom = cog.position; }
        if (h.Pinching && h.CogHold >= 0f && !h.Moving && mover == null)
        {
            // brief 80: the grab IS the drag — the gear follows the hand from the moment it is pinched
            h.Moving = true;
            mover = h;
            h.MoveOffset = cog.position - h.Mid;
            cogFlashAt = now;
            Debug.Log($"[GOLIATH gear] t={now:F2}: {h.Who} pinch-grabs the cog: it follows the hand at once (drag it anywhere, out of the fight)");
        }
        if (was && !h.Pinching)
        {
            if (h.Moving)
            {
                h.Moving = false;
                mover = null;
                // brief 80: a quick pinch in place still toggles; a pull (2 cm or a beat) is the move
                if (Vector3.Distance(cogAt, h.MoveFrom) < 0.02f && now - h.CogHold < RimHoldS)
                    ToggleFromCog(h.Mid, h.Who + " (pinch)");
                else
                {
                    Debug.Log($"[GOLIATH gear] t={now:F2}: the gear is MOVED{(userMoved ? " again" : "")} by the player: new anchor {cogAt.ToString("F2")} " +
                              $"({Vector3.Distance(cogAt, recognizer.Head.position):F2} m from the eye)");
                    userMoved = true;
                }
            }
            else if (h.CogHold >= 0f && near) ToggleFromCog(h.Mid, h.Who + " (pinch)");
            h.CogHold = -1f;
        }
        else if (!h.Tracked) { h.Moving = false; if (mover == h) mover = null; }
    }

    // ---------------------------------------------------------------- the panel: hover, push, drag

    /// <summary>The control nearest the fingertip's local (x, y) by its drawn bounds plus Capture; null when none.</summary>
    Ctl Pick(Vector3 local)
    {
        Ctl best = null;
        float bestOver = float.MaxValue, bestCentre = float.MaxValue;
        for (int i = 0; i < ctls.Count; i++)
        {
            Ctl c = ctls[i];
            if (!c.Active) continue;
            float dx = Mathf.Max(Mathf.Abs(local.x - c.X) - c.Hw, 0f), dy = Mathf.Max(Mathf.Abs(local.y - c.Y) - c.Hh, 0f);
            float over = Mathf.Sqrt(dx * dx + dy * dy);
            if (over > Capture) continue;
            float centre = Mathf.Abs(local.x - c.X) + Mathf.Abs(local.y - c.Y);
            if (over < bestOver - 1e-5f || (Mathf.Abs(over - bestOver) <= 1e-5f && centre < bestCentre))
            {
                best = c;
                bestOver = over;
                bestCentre = centre;
            }
        }
        return best;
    }

    void PanelHand(HandState h, float now)
    {
        if (h.Ring == null) MakeRing(h);
        bool ringOn = false;
        // continue / end this hand's holds
        for (int i = 0; i < ctls.Count; i++)
        {
            Ctl c = ctls[i];
            if (c.Downer == h && (!h.Tracked || panel.InverseTransformPoint(h.Tip).z < ReleaseZ)) c.Downer = null;
            if (c.Dragger == h)
            {
                Vector3 l = panel.InverseTransformPoint(h.Tip);
                if (!h.Tracked || l.z < DragEndZ) EndDrag(c);
                else
                {
                    c.T = Mathf.Clamp01((l.x - (c.X - TrackHalf)) / (2f * TrackHalf));
                    c.Apply(c.T);
                    lastTouch = now;
                }
            }
        }
        if (h.Tracked)
        {
            Vector3 local = panel.InverseTransformPoint(h.Tip);
            Ctl c = local.z >= HoverNear && local.z <= HoverFar ? Pick(local) : null;
            if (h.Latched && (c == null || local.z < ReleaseZ)) h.Latched = false;
            bool dragging = false;
            for (int i = 0; i < ctls.Count; i++) if (ctls[i].Dragger == h) dragging = true;
            if (c != null || dragging)
            {
                float near = Mathf.Clamp01(1f - Mathf.Max(-local.z, 0f) / -HoverNear);
                ringOn = true;
                h.Ring.localPosition = new Vector3(local.x, local.y, -0.003f);
                float s = Mathf.Lerp(0.07f, 0.03f, near);
                h.Ring.localScale = new Vector3(s, s, 1f);
                h.RingMat.SetColor(BaseColorId, new Color(1f, 1f, 1f, Mathf.Lerp(0.35f, 1f, near)));
            }
            if (c != null)
            {
                c.Hover = true;
                lastTouch = now;
                if (!h.Latched && local.z >= PressZ && !dragging) Push(c, h, now, local);
            }
        }
        if (h.Ring.gameObject.activeSelf != ringOn) h.Ring.gameObject.SetActive(ringOn);
    }

    void Push(Ctl c, HandState h, float now, Vector3 local)
    {
        if (c.Slider ? c.Dragger != null : c.Downer != null) return;
        h.Latched = true;
        presses++;
        c.Acts++;
        c.FlashAt = now;
        Vector3 world = panel.TransformPoint(local);
        Click(world);
        float off = Mathf.Max(Mathf.Max(Mathf.Abs(local.x - c.X) - c.Hw, Mathf.Abs(local.y - c.Y) - c.Hh), 0f) * 100f;
        Debug.Log($"[GOLIATH gear] t={now:F2}: {h.Who} PUSHES {c.Name.ToUpperInvariant()} ({off:F1} cm outside its drawn edge, {local.z * 100f:F1} cm deep)");
        if (c.Slider)
        {
            c.Dragger = h;
            c.T = Mathf.Clamp01((local.x - (c.X - TrackHalf)) / (2f * TrackHalf));
            c.Apply(c.T);
        }
        else
        {
            c.Downer = h;
            c.Act();
        }
    }

    void EndDrag(Ctl c)
    {
        c.Dragger = null;
        if (c == cMaster || c == cMusic || c == cVoices) GoliathAudio.Save();
        if (c == cCrowd) PlayerPrefs.Save();
        Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: {c.Name.ToUpperInvariant()} set to {string.Format("{0:0.0}", Shown(c))}");
    }

    float Shown(Ctl c) => c == cSize ? Mathf.Lerp(factory.MinHeightM, factory.MaxHeightM, c.T) * 100f
        : c == cCrowd ? 1f + c.T
        : c == cSpeed ? c.T * MaxSpeedMul : c == cMaster || c == cMusic || c == cVoices ? c.T * 100f : c.T * GoliathSettings.TalkativeMax;

    /// <summary>Colour, travel, label and knob of one control, every frame the panel is open.</summary>
    void Paint(Ctl c, float now)
    {
        if (!c.Active) return;
        float dt = Time.unscaledDeltaTime;
        float flash = Mathf.Clamp01(1f - (now - c.FlashAt) / FlashS);
        Color baseC = c.Gold ? Color.Lerp(CapGold, new Color(1f, 0.95f, 0.6f, 1f), 0.5f + 0.5f * Mathf.Sin(now * 5f))
            : c.IsOn != null && c.IsOn() ? CapOn : CapIdle;
        Color col = c.Hover ? new Color(baseC.r * 0.55f, baseC.g * 0.55f, baseC.b * 0.55f, baseC.a) : baseC;
        c.Mat.SetColor(BaseColorId, Color.Lerp(col, Color.white, flash));
        float target = 0f;
        if (!c.Slider)
        {
            if (c.Downer != null) target = MaxTravel * 0.85f;
            if (c.Hover)
                for (int i = 0; i < hands.Count; i++)
                {
                    if (!hands[i].Tracked) continue;
                    float z = panel.InverseTransformPoint(hands[i].Tip).z;
                    target = Mathf.Max(target, Mathf.Clamp(z + 0.004f, 0f, MaxTravel));
                }
        }
        c.Travel = Mathf.Lerp(c.Travel, target, Mathf.Clamp01(dt * 40f));
        float z0 = CapDepth * 0.5f + c.Travel;
        c.Cap.localPosition = new Vector3(c.X, c.Y, z0);
        if (c.Slider)
        {
            if (c.Dragger == null) c.T = c.Read();
            c.Track.localPosition = new Vector3(c.X, c.Y - 0.009f, -0.002f);
            c.Knob.localPosition = new Vector3(c.X + TrackHalf * (2f * c.T - 1f), c.Y - 0.009f, -0.006f);
            c.Knob.localScale = Vector3.one * (0.018f * (c.Dragger != null ? 1.4f : c.Hover ? 1.2f : 1f) * (1f + 0.5f * flash));
            c.Label.transform.localPosition = new Vector3(c.X - c.Hw + 0.01f, c.Y + 0.009f, -0.004f);
            if (Mathf.Abs(c.ShownT - c.T) > 1e-4f)
            {
                c.ShownT = c.T;
                c.Label.SetText(c.Fmt, Shown(c));
            }
        }
        else c.Label.transform.localPosition = new Vector3(c.X, c.Y, -0.004f + c.Travel);
    }

    /// <summary>With no room read the WORLD button is the whole mode row, in gold: the ghost world, offered prominently.</summary>
    void LayoutMode()
    {
        RoomScene room = factory.Room;
        bool noRoom = room != null && !room.RoomRead;
        if (noRoom == lastNoRoom) return;
        lastNoRoom = noRoom;
        cMR.Active = !noRoom;
        cMR.Cap.gameObject.SetActive(!noRoom);
        cMR.Label.gameObject.SetActive(!noRoom);
        cWorld.Gold = noRoom;
        Geom(cWorld, noRoom ? 0f : 0.07f, noRoom ? 0.14f : 0.066f);
        cWorld.Label.text = noRoom ? "NO ROOM READ: ENTER THE GHOST WORLD" : "WORLD";
        if (noRoom) Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: the room read is zero: the panel offers the GHOST WORLD as the gold button");
    }

    void SetOpen(bool on, Transform head)
    {
        open = on;
        lastTouch = Time.unscaledTime;
        if (on)
        {
            Vector3 right = head.right;
            right.y = 0f;
            right = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
            Vector3 at = cog.position + right * (0.15f + 0.07f) + Vector3.up * 0.06f;
            panel.SetPositionAndRotation(at, Quaternion.LookRotation(at - head.position, Vector3.up));
            float depth = Mathf.Max(Vector3.Distance(head.position, at), 0.1f);
            for (int i = 0; i < ctls.Count; i++)
            {
                ctls[i].Label.fontSize = juice.FontSizeFor(LabelPx, depth);
                if (volTitle != null) volTitle.fontSize = juice.FontSizeFor(LabelPx * 1.1f, depth);
                if (volNote != null) volNote.fontSize = juice.FontSizeFor(LabelPx * 0.8f, depth);
                if (helpText != null)
                {
                    helpText.fontSizeMax = juice.FontSizeFor(LabelPx, depth);
                    helpText.fontSizeMin = helpText.fontSizeMax * 0.35f;
                }
                ctls[i].ShownT = -1f;
                ctls[i].Downer = null;
                ctls[i].Dragger = null;
                ctls[i].Travel = 0f;
            }
            lastNoRoom = !lastNoRoom; // force LayoutMode to run
            LayoutMode();
            nextRefresh = Time.unscaledTime + 0.25f;
            for (int i = 0; i < hands.Count; i++) hands[i].Latched = true; // a finger already in the panel must pull back first
        }
        else
            for (int i = 0; i < ctls.Count; i++)
            {
                ctls[i].Downer = null;
                ctls[i].Dragger = null;
            }
        panel.gameObject.SetActive(on);
        Debug.Log($"[GOLIATH gear] t={Time.unscaledTime:F2}: {(on ? "open" : "closed")}, size {factory.TargetHeightM * 100f:F1} cm, " +
                  $"speed {factory.SpeedMul:F2}x, talkative {GoliathSettings.Talkative:F1}");
    }

    void MakeRing(HandState h)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Plain(go);
        go.name = "Gear Fingertip Shadow";
        go.transform.SetParent(panel, false);
        h.RingMat = NewMat(Color.white, 3105, ringTex);
        go.GetComponent<Renderer>().sharedMaterial = h.RingMat;
        h.Ring = go.transform;
        go.SetActive(false);
    }

    /// <summary>The fingertip shadow: a soft dark disc with a darker ring at its edge.</summary>
    static Texture2D RingTexture()
    {
        const int N = 64;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N * 2f - 1f, w = (y + 0.5f) / N * 2f - 1f;
                float r = Mathf.Sqrt(u * u + w * w);
                float disc = r >= 1f ? 0f : 0.4f * (1f - r) * (1f - r) + 0.12f;
                float rim = Mathf.Exp(-((r - 0.82f) * (r - 0.82f)) / 0.004f) * 0.75f;
                px[y * N + x] = new Color(0f, 0f, 0.02f, r >= 1f ? 0f : Mathf.Clamp01(disc + rim));
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }

    void Discover()
    {
        foreach (OVRSkeleton skel in FindObjectsByType<OVRSkeleton>(FindObjectsSortMode.None))
        {
            HandState h = null;
            for (int i = 0; i < hands.Count; i++)
                if (hands[i].Skeleton == skel) h = hands[i];
            if (h == null)
            {
                OVRHand hand = skel.GetComponent<OVRHand>();
                if (hand == null) continue;
                h = new HandState
                {
                    Hand = hand,
                    Skeleton = skel,
                    Left = skel.GetSkeletonType().ToString().IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0,
                };
                hands.Add(h);
            }
            if (h.Thumb == null) h.Thumb = HandBones.Find(skel, "ThumbTip");
            if (h.Index == null) h.Index = HandBones.IndexTip(skel);
            if (h.Wrist == null) h.Wrist = HandBones.Wrist(skel);
        }
    }

    // ---------------------------------------------------------------- the soak

    /// <summary>FrameStats' old entry point (brief 44's soak): now the full menu soak.</summary>
    public IEnumerator Soak44() { yield return SoakMenu(); }

    /// <summary>
    /// Brief 48: a SYNTHETIC fingertip (a HandState with no bones, the same Update path the tracked fingertips take)
    /// opens the panel by poking the cog and presses EVERY control 20 times (sliders: dragged to 3 values in turn;
    /// buttons and sliders alternate a dead-centre poke with one 1.8 cm outside the drawn edge). RESCAN does not open
    /// the system Space Setup (the soak flag logs instead). All settings are restored afterwards.
    /// </summary>
    public IEnumerator SoakMenu()
    {
        float t0 = Time.unscaledTime;
        while ((!built || recognizer == null || recognizer.Head == null) && Time.unscaledTime - t0 < 10f) yield return null;
        if (!built) { Debug.Log("[GOLIATH gear] SOAK menu FAILED 0/10: the gear was never built"); yield break; }
        if (!placed)
        {
            cog.gameObject.SetActive(true);
            PlaceCog(recognizer.Head);
        }
        soaking = true;
        float size0 = factory.TargetHeightM, speed0 = factory.SpeedMul, talk0 = GoliathSettings.Talkative;
        float master0 = GoliathAudio.Master, music0 = GoliathAudio.Music, voices0 = GoliathAudio.Voices;
        bool world0 = WorldMode.On;
        HandLook look0 = RealHands.Look;
        var h = new HandState { Synthetic = true, Tracked = true };
        hands.Add(h);
        if (open) SetOpen(false, recognizer.Head);
        yield return null;
        int controlsPassed = 0, controlsTotal = 0;
        Transform head = recognizer.Head;

        // 1: the cog, 20 times in, 20 times out
        controlsTotal++;
        int okCog = 0;
        for (int i = 0; i < 20; i++)
        {
            bool a = false, b = false;
            for (int pass = 0; pass < 2; pass++)
            {
                Vector3 toEye = (head.position - cog.position).normalized;
                Vector3 side = Vector3.Cross(toEye, Vector3.up).normalized;
                bool was = open;
                h.Tip = cog.position + toEye * 0.12f;
                yield return null; yield return null;
                h.Tip = cog.position + toEye * (CogRadius * 0.5f) + side * (CogRadius + (i % 2 == 0 ? 0f : 0.015f) - CogRadius * 0.5f);
                yield return null; yield return null; yield return null;
                if (pass == 0) a = open != was; else b = open != was;
                h.Tip = cog.position + toEye * 0.12f;
                yield return null; yield return null;
            }
            if (a && b) okCog++;
        }
        Debug.Log($"[GOLIATH gear] SOAK cog {okCog}/20 (each: a poke opens the panel, a second closes it)");
        if (okCog == 20) controlsPassed++;
        if (!open) { SetOpen(true, head); yield return null; yield return null; }

        // 2: the screenshot, hovering the size slider
        Vector3 Lp(float x, float y, float z) => panel.TransformPoint(new Vector3(x, y, z));
        h.Tip = Lp(cSize.X + TrackHalf * (2f * cSize.T - 1f), cSize.Y, -0.02f);
        for (int i = 0; i < 12; i++) yield return null;
        string shot = System.IO.Path.Combine(Application.persistentDataPath, "b48-menu.png");
        ScreenCapture.CaptureScreenshot(shot);
        yield return new WaitForSecondsRealtime(1f);
        Debug.Log($"[GOLIATH gear] SOAK SHOT menu now: {shot} (panel at {panel.position.ToString("F2")}, a fingertip hovering GHOST SIZE)");
        h.Tip = Lp(0f, 0.3f, -0.2f);
        yield return null; yield return null;

        // 3: the buttons and segments, then the sliders
        Ctl[] buttons = { cScan, cMR, cWorld, cReal, cGhost, cOff };
        for (int b = 0; b < buttons.Length; b++)
        {
            Ctl c = buttons[b];
            controlsTotal++;
            int ok = 0;
            for (int i = 0; i < 20; i++)
            {
                // the WORLD button is the whole row when there is no room read: refresh the layout first
                LayoutMode();
                if (!c.Active) { ok++; continue; } // MR is folded away in the gold-world layout
                float off = (c == cScan && c.Hw > 0.1f && i % 2 == 1) ? c.Hw + 0.018f : 0f; // brief 53: the half-row RESCAN is probed at its centre
                int before = c.Acts;
                float[] zs = { -0.06f, -0.015f, 0.006f, 0.006f, -0.05f };
                for (int z = 0; z < zs.Length; z++)
                {
                    h.Tip = Lp(c.X + (c == cScan ? off : 0f), c.Y, zs[z]);
                    yield return null; yield return null;
                }
                if (c.Acts == before + 1) ok++;
            }
            Debug.Log($"[GOLIATH gear] SOAK {c.Name} {ok}/20");
            if (ok == 20) controlsPassed++;
        }
        float[] targets = { 0.15f, 0.5f, 0.85f };
        Ctl[] sliders = { cSize, cSpeed, cTalk, cMaster, cMusic, cVoices };
        for (int s = 0; s < sliders.Length; s++)
        {
            Ctl c = sliders[s];
            controlsTotal++;
            int ok = 0;
            for (int i = 0; i < 20; i++)
            {
                float tt = targets[i % 3];
                float x0 = c.X + TrackHalf * (2f * c.T - 1f);
                float xOut = i % 2 == 1 ? c.X + c.Hw + 0.018f : x0; // an odd poke starts 1.8 cm past the row's end
                h.Tip = Lp(xOut, c.Y, -0.05f); yield return null; yield return null;
                h.Tip = Lp(xOut, c.Y, 0.006f); yield return null; yield return null;
                float xt = c.X + TrackHalf * (2f * tt - 1f);
                for (int f = 1; f <= 6; f++)
                {
                    h.Tip = Lp(Mathf.Lerp(xOut, xt, f / 6f), c.Y, 0.006f);
                    yield return null;
                }
                yield return null; yield return null;
                float reached = c.T;
                h.Tip = Lp(xt, c.Y, -0.05f); yield return null; yield return null;
                if (Mathf.Abs(reached - tt) < 0.06f && c.Dragger == null) ok++;
            }
            Debug.Log($"[GOLIATH gear] SOAK {c.Name} {ok}/20 (dragged to 0.15, 0.50, 0.85 in turn)");
            if (ok == 20) controlsPassed++;
        }
        Debug.Log($"[GOLIATH gear] SOAK menu {(controlsPassed == controlsTotal ? "PASSED" : "FAILED")} {controlsPassed}/{controlsTotal} controls took 20/20 pushes");

        // restore the defaults (size 11 cm, speed 1x, talkative 1, MR, the hand look as found)
        hands.Remove(h);
        if (h.Ring != null) Destroy(h.Ring.gameObject);
        factory.SetTargetHeight(0.11f);
        factory.SpeedMul = 1f;
        GoliathSettings.Talkative = 1f;
        GoliathAudio.SetMaster(master0, "the gear's soak restores it");
        GoliathAudio.SetMusic(music0, "the gear's soak restores it");
        GoliathAudio.SetVoices(voices0, "the gear's soak restores it");
        GoliathAudio.Save();
        // brief 57: the soak puts the mode back as it found it (never an automatic trip to the real room)
        if (WorldMode.Instance != null && WorldMode.On != world0)
        {
            if (world0) WorldMode.Instance.Select(0, "the gear's soak restores WORLD");
            else WorldMode.Instance.SetOn(false, "the gear's soak restores MR");
        }
        if (RealHands.Instance != null && RealHands.Look != look0) RealHands.Instance.SetLook(look0, "the gear's soak restores the hand look");
        soaking = false;
        SetOpen(false, head);
        Debug.Log($"[GOLIATH gear] SOAK restored: size {size0 * 100f:F0}->11 cm, speed {speed0:F1}->1x, talkative {talk0:F1}->1, mode {(world0 ? "WORLD" : "MR")} as found, " +
                  $"hand look {look0}, volumes {GoliathAudio.Master:F2}/{GoliathAudio.Music:F2}/{GoliathAudio.Voices:F2}");
    }

    /// <summary>A flat ten-toothed cog, radius 1, 0.25 thick, facing -Z/+Z: 160 triangles.</summary>
    static Mesh CogMesh()
    {
        const int teeth = 10;
        const int n = teeth * 4;
        var outline = new Vector2[n];
        for (int i = 0; i < teeth; i++)
        {
            float a0 = i / (float)teeth * Mathf.PI * 2f;
            float w = Mathf.PI * 2f / teeth;
            float[] at = { 0f, 0.18f, 0.5f, 0.68f };
            float[] r = { 0.74f, 1f, 1f, 0.74f };
            for (int k = 0; k < 4; k++)
            {
                float a = a0 + at[k] * w;
                outline[i * 4 + k] = new Vector2(Mathf.Cos(a) * r[k], Mathf.Sin(a) * r[k]);
            }
        }
        const float hz = 0.125f;
        var verts = new List<Vector3>();
        var tris = new List<int>();
        verts.Add(new Vector3(0f, 0f, -hz)); // 0 front centre
        verts.Add(new Vector3(0f, 0f, hz));  // 1 back centre
        for (int i = 0; i < n; i++) verts.Add(new Vector3(outline[i].x, outline[i].y, -hz)); // 2..
        for (int i = 0; i < n; i++) verts.Add(new Vector3(outline[i].x, outline[i].y, hz));  // 2+n..
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            tris.Add(0); tris.Add(2 + j); tris.Add(2 + i);                 // front (faces -Z)
            tris.Add(1); tris.Add(2 + n + i); tris.Add(2 + n + j);         // back
            tris.Add(2 + i); tris.Add(2 + j); tris.Add(2 + n + j);         // side
            tris.Add(2 + i); tris.Add(2 + n + j); tris.Add(2 + n + i);
        }
        var m = new Mesh { name = "GearCog" };
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
