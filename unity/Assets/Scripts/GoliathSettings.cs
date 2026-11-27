/// <summary>
/// Brief 48, the player's live settings from the gear's panel (GhostGear writes, the rest read).
/// Talkative: 0 = silent (the AI never starts an argument, ghosts hold their tongues), 1 = default, 2 = chatty
/// (shorter waits before a ghost speaks: divide a wait by it; GhostArgue does for the silence fill).
/// </summary>
public static class GoliathSettings
{
    public const float TalkativeMax = 2f;
    public static float Talkative = 1f;
}
