using UnityEngine;

/// <summary>
/// Brief 49's per-setting half of WorldMode (the ten story settings). Brief 51 found WorldMode.cs committed with its
/// calls into this file but without the file, so the project did not compile. This is the placeholder that keeps the
/// build green: setting 0 (the cathedral) is the only arena, Configure keeps the cathedral's numbers, and BuildSetting
/// builds nothing. Brief 49 (re-dispatched after 51) replaces this file with the real settings.
/// </summary>
public partial class WorldMode
{
    /// <summary>The cathedral's numbers (the field initialisers), restored before every arena build.</summary>
    void Defaults()
    {
        HalfW = 5f; ZBack = -5f; ZFar = 21f; Hgt = 4.2f; WallH = 4.2f;
        Ceiling = true;
        Fog = new Color(0.13f, 0.15f, 0.2f, 1f);
        fogP = new Vector4(0.085f, 0.6f, 0f, 0.93f);
        // brief 53, lighting drama: near-darkness between the candle pools. Brief 55: that crushed the hall to black on the
        // device ("there is no background scene"); the stone's ambient and moon are back at brief 48's (the candle pools
        // keep 53's brighter heart and cubic falloff, the grade's crush is eased in Cinematic).
        ambC = new Color(0.07f, 0.08f, 0.115f);
        moonC = new Color(0.08f, 0.1f, 0.17f);
        moonDir = new Vector3(0.25f, 0.7f, 0.65f).normalized;
        drift = new Vector4(0f, 4f, 0.011f, 0f);
        moteC = new Color(150f / 255f, 140f / 255f, 110f / 255f);
        moteN = 150;
    }

    /// <summary>Placeholder: the story settings are brief 49's; every setting keeps the cathedral's numbers.</summary>
    void Configure(int s) { }

    /// <summary>The story settings beyond the cathedral (brief 49: ten). The placeholder has none, so Select clamps to 0.</summary>
    const int SettingCount = 0;

    /// <summary>Placeholder names until brief 49 lands the ten settings.</summary>
    static string SettingName(int s) => "setting " + s;

    /// <summary>Placeholder: brief 49 builds the setting's stone, water and sky here. Until then, the cathedral.</summary>
    void BuildSetting(int s, Geo stone, Geo water, Geo sky) => BuildCathedral(stone);
}
