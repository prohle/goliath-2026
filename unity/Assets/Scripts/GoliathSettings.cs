/// <summary>
/// Brief 48, the player's live settings from the gear's panel (GhostGear writes, the rest read).
/// Talkative: 0 = silent (the AI never starts an argument, ghosts hold their tongues), 1 = default, 2 = chatty
/// (shorter waits before a ghost speaks: divide a wait by it; GhostArgue does for the silence fill).
/// </summary>
public static class GoliathSettings
{
    public const float TalkativeMax = 2f;
    public static float Talkative = 1f;
    /// <summary>Brief 48: the batch soak's synthetic hands run alone: the tracked hands are ignored by the gear, the
    /// spells and the grab (on the first batch soak a person's hands in front of the parked headset closed the gear's
    /// panel mid-soak, moved the gear and stole a magnet target).</summary>
    public static bool SoakIsolate;
}
