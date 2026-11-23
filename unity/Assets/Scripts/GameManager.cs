using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Score, wave counter, three lives, the red vignette, game over and restart. No menus: the HUD shows
/// "Flick." until the very first flick, which starts the game; after that the bottom stays empty for
/// good (brief 23). The corner holds the score, the wave and three hearts, nothing else; after game
/// over the hearts are empty and a flick restarts once restartLockMs has passed.
/// A ghost that reaches GHOST_REACH_DIST (horizontal, from the head) costs a life and dies unscored.
/// Also applies the Quest display settings (90 Hz, eye-buffer scale, foveation, sharpening) on device.
/// </summary>
[RequireComponent(typeof(FlickRecognizer), typeof(GhostFactory), typeof(WaveManager))]
[RequireComponent(typeof(KillJuice))]
public class GameManager : MonoBehaviour
{
    enum State { Ready, Playing, Over }

    [Header("Rules")]
    [Tooltip("product.md / tasks.md 2.2: three lives")]
    [SerializeField] int startLives = 3;
    [Tooltip("design.md juice table: life lost = red vignette 0.3 s")]
    [SerializeField] float vignetteMs = 300f;
    [Tooltip("Unity-only. A flick restarts only this long after game over (same length as the web WAVE_PAUSE_MS).")]
    [SerializeField] float restartLockMs = 2000f;
    [SerializeField] string prompt = "Flick.";

    [Header("HUD (web index.html, px on the virtual web screen)")]
    [Tooltip("Unity-only. Metres in front of the eyes for the head-locked HUD.")]
    [SerializeField] float hudDepth = 1f;
    [SerializeField] float hudFontPx = 18f;
    [SerializeField] float hudTopPx = 12f;
    [SerializeField] float hudRightPx = 16f;
    [SerializeField] Color hudColor = new Color32(0xcf, 0xe8, 0xd8, 0xff); // #cfe8d8
    [SerializeField] float messageFontPx = 28f;
    [SerializeField] float messageBottomPx = 24f;
    [SerializeField] Color messageColor = new Color32(0xe6, 0xff, 0xf0, 0xff); // #e6fff0
    [SerializeField] Color vignetteColor = Color.red;
    [Tooltip("Heart height in virtual web-screen px; the row sits under the wave counter.")]
    [SerializeField] float heartPx = 16f;
    [SerializeField] float heartGapPx = 6f;
    [SerializeField] Color heartColor = new Color32(0xd0, 0x10, 0x1c, 0xff);
    [SerializeField] Color heartLostColor = new Color32(0x50, 0x18, 0x1c, 0x60);

    [Header("Quest display (applied on device only)")]
    [SerializeField] float displayHz = 90f;
    [Tooltip("Brief 23: eye buffer at 1.25x the runtime's recommended size, about the Quest 3 panel's native " +
             "resolution (1.0 is under it, the founder saw blur). Costs ~56% more pixels; drop to 1.0 if frames slip.")]
    [SerializeField] float eyeTextureScale = 1.25f;
    [Tooltip("Camera near clip, metres (brief 19). The assembly sets it on the camera too.")]
    [SerializeField] float nearClipM = 0.01f;

    FlickRecognizer recognizer;
    GhostFactory factory;
    WaveManager waves;
    KillJuice juice;
    TextMeshPro scoreText;
    TextMeshPro waveText;
    TextMeshPro messageText;
    readonly List<Material> heartMats = new List<Material>();
    readonly List<MeshRenderer> hearts = new List<MeshRenderer>();
    bool everFlicked;
    Material vignetteMat;
    MeshRenderer vignetteRenderer;
    readonly List<Ghost> killed = new List<Ghost>();
    State state = State.Ready;
    int score;
    int lives;
    float popAt = -1e9f;
    float vignetteAt = -1e9f;
    float overAt = -1e9f;
    bool hudBuilt;

    public bool IsPlaying => state == State.Playing;
    public int Score => score;
    public int Lives => lives;

    void Awake()
    {
        recognizer = GetComponent<FlickRecognizer>();
        factory = GetComponent<GhostFactory>();
        waves = GetComponent<WaveManager>();
        juice = GetComponent<KillJuice>();
        QuestDisplaySetup();
    }

    void OnEnable()
    {
        recognizer.OnFlick += OnFlick;
    }

    void OnDisable()
    {
        recognizer.OnFlick -= OnFlick;
    }

    void QuestDisplaySetup()
    {
        // 5 cm ghosts in the hand sit 0.2-0.4 m from the eye: a 0.1 m near plane would cut them.
        Camera eye = Camera.main;
        if (eye != null && eye.nearClipPlane > nearClipM) eye.nearClipPlane = nearClipM;
#if UNITY_ANDROID && !UNITY_EDITOR
        // Brief 23, "not crisp": High + dynamic foveation rendered everything off the lens centre at a
        // fraction of the resolution, and the ghosts are mostly off-centre (on the floor, in the hand).
        // Low keeps a mild periphery saving; dynamic off stops it climbing back to High under load.
        OVRManager.foveatedRenderingLevel = OVRManager.FoveatedRenderingLevel.Low;
        OVRManager.useDynamicFoveatedRendering = false;
        XRSettings.eyeTextureResolutionScale = eyeTextureScale;
        if (OVRManager.instance != null) OVRManager.instance.sharpenType = OVRPlugin.LayerSharpenType.Quality;
        if (OVRManager.display != null) OVRManager.display.displayFrequency = displayHz;
        Debug.Log($"GameManager: display {displayHz} Hz, eye texture scale {XRSettings.eyeTextureResolutionScale}, " +
                  $"{XRSettings.eyeTextureWidth}x{XRSettings.eyeTextureHeight}, foveation {OVRManager.foveatedRenderingLevel}, " +
                  $"dynamic {OVRManager.useDynamicFoveatedRendering}, sharpen Quality");
#endif
    }

    void OnFlick(Flick f)
    {
        float now = Time.unscaledTime * 1000f;
        everFlicked = true; // the prompt has done its job
        if (state == State.Ready || (state == State.Over && now - overAt >= restartLockMs)) StartGame();
    }

    void StartGame()
    {
        factory.KillAll();
        score = 0;
        lives = startLives;
        state = State.Playing;
        waves.Begin();
    }

    /// <summary>
    /// Called by FlickSweep with the ghosts the flick hit, on the classification frame, and by
    /// GhostFactory when a lifted ghost lands (dropped or thrown) or a thrown one hits others. Each takes 1
    /// damage (product.md: 1 flick = 1 damage); the ones it killed score and get the juice.
    /// </summary>
    public void FlickKills(List<Ghost> hits)
    {
        if (state != State.Playing || hits.Count == 0) return;
        killed.Clear();
        for (int i = 0; i < hits.Count; i++)
            if (hits[i].Hit()) killed.Add(hits[i]);
        if (killed.Count == 0) return;
        waves.Killed(killed.Count);
        score += killed.Count * juice.PointsPerKill;
        popAt = Time.unscaledTime * 1000f;
        juice.Kill(killed);
    }

    /// <summary>
    /// Brief 24, HandSmash: the squash (an open hand pushed down onto ghosts) and the fist smash (a fist
    /// pounded onto the ground) kill outright whatever their hp. Scored like flick kills, no bonus;
    /// big = the fist's big shake.
    /// </summary>
    public void InstantKills(List<Ghost> hits, bool big)
    {
        if (state != State.Playing || hits.Count == 0) return;
        killed.Clear();
        for (int i = 0; i < hits.Count; i++)
        {
            if (!hits[i].Alive) continue;
            hits[i].Kill();
            killed.Add(hits[i]);
        }
        if (killed.Count == 0) return;
        waves.Killed(killed.Count);
        score += killed.Count * juice.PointsPerKill;
        popAt = Time.unscaledTime * 1000f;
        juice.Kill(killed, big);
    }

    /// <summary>Called by GhostFactory when a ghost reaches the player.</summary>
    public void GhostReached(Ghost g)
    {
        if (!g.Alive) return;
        g.Kill();
        if (state != State.Playing) return;
        waves.Killed();
        lives--;
        vignetteAt = Time.unscaledTime * 1000f;
        juice.LifeLost();
        if (lives <= 0) GameOver();
    }

    void GameOver()
    {
        state = State.Over;
        overAt = Time.unscaledTime * 1000f;
        waves.Stop();
        factory.KillAll();
    }

    void Update()
    {
        if (!hudBuilt) BuildHud();
        if (!hudBuilt) return;
        float now = Time.unscaledTime * 1000f;

        bool playing = state == State.Playing;
        scoreText.gameObject.SetActive(state != State.Ready);
        waveText.gameObject.SetActive(playing);
        scoreText.text = score.ToString();
        scoreText.transform.localScale = Vector3.one * juice.PopScale(now - popAt);
        waveText.text = "WAVE " + waves.Wave;
        messageText.text = everFlicked ? "" : prompt;
        for (int i = 0; i < heartMats.Count; i++)
        {
            heartMats[i].SetColor("_BaseColor", i < lives ? heartColor : heartLostColor);
            hearts[i].enabled = state != State.Ready;
        }

        float v = now - vignetteAt;
        Color c = vignetteColor;
        c.a = v >= 0f && v < vignetteMs ? 1f - v / vignetteMs : 0f;
        vignetteMat.SetColor("_BaseColor", c);
        vignetteRenderer.enabled = c.a > 0f; // no full-screen overdraw while idle
    }

    // --- head-locked HUD: score and wave top-right, the prompt bottom-centre, the vignette ---

    void BuildHud()
    {
        Transform head = recognizer.Head;
        if (head == null) return;
        float k = recognizer.PxPerUnitAt1;
        float halfW = recognizer.ReferenceScreenWidthPx * 0.5f;
        float halfH = recognizer.ReferenceScreenHeightPx * 0.5f;
        float d = hudDepth;
        float m = d / k; // metres per virtual px at the HUD depth

        scoreText = juice.MakeText("HUD Score", head, hudColor, TextAlignmentOptions.TopRight, new Vector2(1f, 1f));
        scoreText.fontSize = juice.FontSizeFor(hudFontPx, d);
        scoreText.transform.localPosition = new Vector3((halfW - hudRightPx) * m, (halfH - hudTopPx) * m, d);

        waveText = juice.MakeText("HUD Wave", head, hudColor, TextAlignmentOptions.TopRight, new Vector2(1f, 1f));
        waveText.fontSize = juice.FontSizeFor(hudFontPx, d);
        waveText.transform.localPosition = new Vector3((halfW - hudRightPx) * m, (halfH - hudTopPx - hudFontPx * 1.4f) * m, d);

        messageText = juice.MakeText("HUD Message", head, messageColor, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f));
        messageText.fontSize = juice.FontSizeFor(messageFontPx, d);
        messageText.transform.localPosition = new Vector3(0f, -(halfH - messageBottomPx) * m, d);

        // Lives: three hearts right-aligned under the wave counter.
        float hy = (halfH - hudTopPx - hudFontPx * 2.8f - heartPx * 0.5f) * m;
        for (int i = 0; i < startLives; i++)
        {
            float hx = (halfW - hudRightPx - heartPx * 0.5f - i * (heartPx + heartGapPx)) * m;
            BuildHeart(head, new Vector3(hx, hy, d), heartPx * m);
        }

        BuildVignette(head);
        hudBuilt = true;
    }

    /// <summary>One head-locked heart: a fan of the classic heart curve, unlit, over the ghosts.</summary>
    void BuildHeart(Transform head, Vector3 at, float height)
    {
        const int n = 32;
        var verts = new Vector3[n + 1];
        var tris = new int[n * 3];
        verts[0] = new Vector3(0f, 0.1f, 0f);
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)n * Mathf.PI * 2f;
            float x = 16f * Mathf.Pow(Mathf.Sin(t), 3f);
            float y = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t);
            verts[i + 1] = new Vector3(x / 34f, (y + 2.5f) / 34f, 0f); // ~1 unit tall, centred
            tris[i * 3] = 0;
            tris[i * 3 + 1] = i + 1;
            tris[i * 3 + 2] = (i + 1) % n + 1;
        }
        var mesh = new Mesh { name = "Heart", vertices = verts, triangles = tris };
        mesh.RecalculateBounds();
        var go = new GameObject("HUD Heart");
        go.transform.SetParent(head, false);
        go.transform.localPosition = at;
        go.transform.localScale = Vector3.one * height;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var mat = new Material(factory.UnlitMaterial) { renderQueue = 4000 };
        mat.SetColor("_BaseColor", heartColor);
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        heartMats.Add(mat);
        hearts.Add(mr);
    }

    void BuildVignette(Transform head)
    {
        Camera cam = head.GetComponent<Camera>();
        float near = cam != null ? cam.nearClipPlane : 0.1f;
        float fov = cam != null ? cam.fieldOfView : 100f;
        float d = near * 2f;
        float h = 2f * d * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * 1.5f;

        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Destroy(q.GetComponent<Collider>());
        q.name = "Vignette";
        q.transform.SetParent(head, false);
        q.transform.localPosition = new Vector3(0f, 0f, d);
        q.transform.localScale = new Vector3(h * 2f, h, 1f);

        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        Color[] px = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size - 0.5f;
                float w = (y + 0.5f) / size - 0.5f;
                float r = Mathf.Clamp01(Mathf.Sqrt(u * u + w * w) * 2f); // 0 centre, 1 at the edge midpoints
                px[y * size + x] = new Color(1f, 1f, 1f, r * r);
            }
        }
        tex.SetPixels(px);
        tex.Apply();

        vignetteMat = new Material(factory.UnlitMaterial);
        vignetteMat.SetTexture("_BaseMap", tex);
        vignetteMat.mainTexture = tex;
        vignetteMat.renderQueue = 4000; // over the ghosts
        vignetteRenderer = q.GetComponent<MeshRenderer>();
        vignetteRenderer.sharedMaterial = vignetteMat;
        vignetteRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        vignetteRenderer.receiveShadows = false;
        vignetteRenderer.enabled = false;
    }
}
