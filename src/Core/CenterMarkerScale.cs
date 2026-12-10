// CenterMarkerScale: the distance scale law of the play space center marker (never below 1, no upper limit); pure, no OpenVR or WinForms.

/// <summary>
/// With "Scale with distance" the marker has its set size up to the reference distance and grows in step with the distance beyond it,
/// so it looks the same size from anywhere. Scale 1 (the Size slider's width) is the minimum.
/// </summary>
internal static class CenterMarkerScale
{
    /// <summary>Up to this distance (meters) the marker has its set size.</summary>
    public const float ReferenceDistance = 2f;

    /// <summary>The factor on the marker width: distance / 2 m, at least 1; a distance that is not finite gives 1.</summary>
    public static float For(float distance) =>
        float.IsFinite(distance) ? Math.Max(1f, distance / ReferenceDistance) : 1f;
}
