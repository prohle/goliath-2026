using UnityEngine;

/// <summary>
/// One classified flick. World points are the index fingertip; px points are the same stroke
/// projected onto the virtual web screen (see FlickRecognizer.Project).
/// </summary>
public struct Flick
{
    public Vector3 StartWorld;
    public Vector3 EndWorld;
    public Vector2 StartPx;
    public Vector2 EndPx;
    public float LengthPx;
    public float SpeedPxPerMs;
}
