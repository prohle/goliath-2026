using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Brief 29, the roast that breaks a smug ghost (Ghost.Smug: intangible, grabs whiff, squashes split it).
/// - The taunt: a grab that whiffs through a smug ghost shows its EXCUSE (the bestiary's lie about its death)
///   over it for 2.4 s, with a wordless snicker. Text only: brief 34 keeps speech for the ghost in the hand.
/// - The tone path (no words needed): the microphone's energy. A shout (RMS over max(0.08, 5x the room's
///   noise floor) for 120 ms) makes every smug ghost in front of you (50 degrees, 4 m) flinch for 2 s; a grab
///   in that window cracks it (GhostGrab). The microphone is asked for only after the first whiff, so the
///   permission prompt never stands between launch and play.
/// - The stare (the rail when the room is noisy or the mic refused): hold a smug ghost dead centre in your
///   gaze (7 degrees, 3.5 m) for 2.5 s and it flinches the same way. It knows it has been seen through.
/// - On the crack its CALL-OUT ("You drowned.") shows over it in red.
/// The keyword fast path and the LLM path (brief 28's transcript) are not here: brief 28's STT has not been
/// built. Logged as "[GOLIATH smug]".
/// </summary>
public class SmugRoast : MonoBehaviour
{
    [SerializeField] float shoutMinRms = 0.08f;
    [SerializeField] float shoutFloorK = 5f;
    [SerializeField] float shoutHoldS = 0.12f;
    // brief 70 (the founder: "i can't grasp/ squish some ghosts"): the flinch window grew from 2 s to 3.5 s and
    // the stare crack from 2.5 s to 1.6 s — the crack path is discoverable and reachable, the whiff explains it.
    // brief 73 (the founder, 2 Dec: "i can't grasp many of the ghost"): the mic privacy toggle can kill the shout
    // path entirely, so the stare must carry it — a wider cone (7->10 deg) and a shorter hold (1.6->1.0 s).
    [SerializeField] float flinchS = 3.5f;
    [SerializeField] float stareDeg = 10f;
    [SerializeField] float stareS = 1.0f;
    [SerializeField] float bubblePx = 22f;

    class Bubble
    {
        public TextMeshPro T;
        public Ghost G;
        public float Until;
    }

    GhostFactory f;
    KillJuice juice;
    readonly List<Bubble> bubbles = new List<Bubble>();
    Ghost stareG;
    float stareT;
    bool micAsked, micOn;
    AudioClip mic;
    string dev;
    float floorRms = 0.01f, loudT, shoutReadyAt;
    readonly float[] buf = new float[512];
    float nextMicLog;

    void Awake()
    {
        f = GetComponent<GhostFactory>();
        juice = GetComponent<KillJuice>();
    }

    /// <summary>GhostGrab: a pinch closed on a smug ghost and went straight through it.</summary>
    public void Taunt(Ghost g)
    {
        string line = g.Record != null && !string.IsNullOrEmpty(g.Record.excuse) ? g.Record.excuse : "Can't touch me.";
        Show(g, line, new Color(0.9f, 1f, 0.94f, 1f), 2.4f);
        if (f.Voices != null) f.Voices.Play(Sfx.Snicker, g.Centre, 0.8f, g.VoicePitch);
        Debug.Log($"[GOLIATH smug] t={Time.unscaledTime:F2}: grab WHIFFS through {g.name} (smug): \"{line}\"");
        AskMic();
    }

    /// <summary>GhostGrab: the grab landed in the flinch window: its call-out, the truth that broke it.</summary>
    public void CalledOut(Ghost g)
    {
        string line = g.Record != null && !string.IsNullOrEmpty(g.Record.callout) ? g.Record.callout : "Liar.";
        Show(g, line, new Color(1f, 0.35f, 0.3f, 1f), 2f);
    }

    void Show(Ghost g, string line, Color c, float s)
    {
        Bubble b = null;
        for (int i = 0; i < bubbles.Count; i++) if (bubbles[i].G == g || bubbles[i].Until < Time.unscaledTime) { b = bubbles[i]; break; }
        if (b == null)
        {
            if (bubbles.Count >= 4) b = bubbles[0];
            else
            {
                b = new Bubble { T = juice.MakeText("Taunt", null, c, TextAlignmentOptions.Bottom, new Vector2(0.5f, 0f)) };
                b.T.fontStyle = FontStyles.Bold | FontStyles.Italic;
                b.T.outlineWidth = 0.25f;
                b.T.outlineColor = new Color32(0, 0, 0, 255);
                b.T.rectTransform.sizeDelta = new Vector2(0.6f, 0.2f);
                bubbles.Add(b);
            }
        }
        b.G = g;
        b.Until = Time.unscaledTime + s;
        b.T.color = c;
        b.T.text = line;
        b.T.gameObject.SetActive(true);
    }

    void AskMic()
    {
        if (micAsked) return;
        micAsked = true;
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone))
        {
            var cb = new UnityEngine.Android.PermissionCallbacks();
            cb.PermissionGranted += _ => StartMic();
            cb.PermissionDenied += _ => Debug.Log("[GOLIATH smug] microphone refused: the stare is the roast");
            cb.PermissionRequestDismissed += _ => Debug.Log("[GOLIATH smug] microphone dismissed: the stare is the roast");
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone, cb);
            Debug.Log("[GOLIATH smug] asking for the microphone (the shout cracks smug ghosts)");
            return;
        }
#endif
        StartMic();
    }

    void StartMic()
    {
        if (micOn) return;
        try
        {
            if (Microphone.devices.Length == 0)
            {
                Debug.Log("[GOLIATH smug] no microphone: the stare is the roast");
                return;
            }
            dev = null; // brief 43: GhostArgue owns the device; the shout is read from its clip (GhostArgue.SharedMic)
            micOn = true;
            Debug.Log($"[GOLIATH smug] microphone '{Microphone.devices[0]}' shared with the ear (GhostArgue.SharedMic, 16 kHz): shout at a smug ghost to make it flinch");
        }
        catch (System.Exception e)
        {
            Debug.Log("[GOLIATH smug] microphone failed: " + e.Message);
        }
    }

    void Update()
    {
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        float now = Time.unscaledTime;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        Vector3 eye = f.HeadWorld;
        Quaternion face = Camera.main != null ? Camera.main.transform.rotation : Quaternion.identity;
        for (int i = 0; i < bubbles.Count; i++)
        {
            Bubble b = bubbles[i];
            if (!b.T.gameObject.activeSelf) continue;
            if (now > b.Until || b.G == null || !b.G.Alive)
            {
                b.T.gameObject.SetActive(false);
                continue;
            }
            Vector3 at = b.G.Centre + Vector3.up * (b.G.HeightM * 0.6f + 0.02f);
            b.T.fontSize = juice.FontSizeFor(bubblePx, Mathf.Max(Vector3.Distance(eye, at), 0.1f));
            b.T.transform.SetPositionAndRotation(at, face);
        }
        Stare(dt, eye);
        if (micOn) Listen(dt, now, eye);
        FrameCost.Add(FrameCost.Smug, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
    }

    void Stare(float dt, Vector3 eye)
    {
        Vector3 fwd = f.HeadForwardWorld;
        Ghost best = null;
        float bestA = stareDeg;
        IReadOnlyList<Ghost> live = f.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || !g.Smug || g.Flickering) continue;
            Vector3 to = g.Centre - eye;
            if (to.sqrMagnitude > 3.5f * 3.5f) continue;
            float a = Vector3.Angle(fwd, to);
            if (a < bestA)
            {
                bestA = a;
                best = g;
            }
        }
        if (best == null || best != stareG)
        {
            stareG = best;
            stareT = 0f;
            return;
        }
        stareT += dt;
        if (stareT < stareS) return;
        stareT = -2f;
        best.Flicker(flinchS, $"stared down for {stareS:F1} s");
    }

    void Listen(float dt, float now, Vector3 eye)
    {
        mic = GhostArgue.SharedMic;
        if (mic == null) return;
        int pos = Microphone.GetPosition(dev);
        if (pos < buf.Length) return;
        mic.GetData(buf, pos - buf.Length);
        double sq = 0;
        for (int i = 0; i < buf.Length; i++) sq += buf[i] * buf[i];
        float rms = (float)System.Math.Sqrt(sq / buf.Length);
        float thr = Mathf.Max(shoutMinRms, shoutFloorK * floorRms);
        if (rms < thr)
        {
            floorRms = Mathf.Lerp(floorRms, rms, 0.02f);
            loudT = 0f;
        }
        else loudT += dt;
        if (now >= nextMicLog)
        {
            nextMicLog = now + 20f;
            Debug.Log($"[GOLIATH smug] mic: rms {rms:F3}, room floor {floorRms:F3}, shout over {thr:F3}");
        }
        if (loudT < shoutHoldS || now < shoutReadyAt) return;
        shoutReadyAt = now + 1f;
        loudT = 0f;
        Vector3 fwd = f.HeadForwardWorld;
        int n = 0;
        IReadOnlyList<Ghost> live = f.Live;
        for (int i = 0; i < live.Count; i++)
        {
            Ghost g = live[i];
            if (!g.Alive || !g.Smug) continue;
            Vector3 to = g.Centre - eye;
            if (to.sqrMagnitude > 16f || Vector3.Angle(fwd, to) > 50f) continue;
            g.Flicker(flinchS, $"a shout (rms {rms:F2} over {thr:F2})");
            n++;
        }
        Debug.Log($"[GOLIATH smug] t={now:F2}: SHOUT (rms {rms:F2}, floor {floorRms:F3}): {n} smug ghost(s) in front flinch");
    }
}
