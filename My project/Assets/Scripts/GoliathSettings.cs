/// <summary>
/// Brief 48, the player's live settings from the gear's panel (GhostGear writes, the rest read).
/// Talkative: 0 = silent (the AI never starts an argument, ghosts hold their tongues), 1 = default, 2 = chatty
/// (shorter waits before a ghost speaks: divide a wait by it; GhostArgue does for the silence fill).
/// </summary>
public static class GoliathSettings
{
    public const float TalkativeMax = 2f;
    public static float Talkative = 1f;
    const string CrowdKey = "goliath_crowd_intensity";
    public static float CrowdIntensity { get; private set; } = UnityEngine.Mathf.Clamp(UnityEngine.PlayerPrefs.GetFloat(CrowdKey, 1f), 1f, 2f);
    public static void SetCrowdIntensity(float value)
    {
        CrowdIntensity = UnityEngine.Mathf.Clamp(value, 1f, 2f);
        UnityEngine.PlayerPrefs.SetFloat(CrowdKey, CrowdIntensity);
    }
    public static int CrowdCount(int normalCount) => UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(normalCount * CrowdIntensity), normalCount, 16);
    const string CaptionsKey = "goliath_ghost_captions";
    public static bool GhostCaptions { get; private set; } = UnityEngine.PlayerPrefs.GetInt(CaptionsKey, 1) != 0;

    public static void SetGhostCaptions(bool enabled)
    {
        GhostCaptions = enabled;
        UnityEngine.PlayerPrefs.SetInt(CaptionsKey, enabled ? 1 : 0);
        UnityEngine.PlayerPrefs.Save();
    }
    /// <summary>Brief 48: the batch soak's synthetic hands run alone: the tracked hands are ignored by the gear, the
    /// spells and the grab (on the first batch soak a person's hands in front of the parked headset closed the gear's
    /// panel mid-soak, moved the gear and stole a magnet target).</summary>
    public static bool SoakIsolate;

    // Brief 57, mode pinning (the founder: "do not transition to real world unless it is set so"): the mode is a setting.
    // The game stays in the ghost world or the real room until the player changes it on the gear's MODE row. Saved; every
    // change logged "[GOLIATH mode]". The default is the ghost world (the opening plays in it, and nothing leaves it unasked).
    const string ModeKey = "goliath_mode_b57";

    /// <summary>True: the ghost world (WORLD); false: the real room (MR).</summary>
    public static bool ModeWorld
    {
        get => UnityEngine.PlayerPrefs.GetInt(ModeKey, 1) == 1;
    }

    public static void SetMode(bool world, string why)
    {
        bool was = ModeWorld;
        UnityEngine.PlayerPrefs.SetInt(ModeKey, world ? 1 : 0);
        UnityEngine.PlayerPrefs.Save();
        UnityEngine.Debug.Log($"[GOLIATH mode] t={UnityEngine.Time.unscaledTime:F2}: the mode setting {(was ? "WORLD" : "MR")} -> {(world ? "WORLD" : "MR")} ({why})" +
                              (was == world ? " (unchanged)" : ""));
    }
}
