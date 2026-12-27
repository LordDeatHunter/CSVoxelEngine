namespace VoxelEngine.Effects.Sky;

/// <summary>
/// GL-free twin of <c>test-fragment.glsl</c>'s <c>FogAmount</c>: how much of a fragment the distance fog takes. Two squared
/// ramps from the same near distance: the haze, which ends where the fog does at the shortest far distance
/// (<c>FarDistances</c>), and the fog that hides the last terrain, however far that is. Moving the one ramp out alone left
/// everything in between crisp, a sky of islands without any depth; at the shortest far distance both are the same ramp.
/// </summary>
public static class DistanceFog
{
    /// <summary>The fog's share (0..1) at <paramref name="distance"/> blocks.</summary>
    public static float Amount(float distance, float near, float far, float hazeFar)
    {
        var fog = MathUtils.Clamp01((distance - near) / (far - near));
        var haze = MathUtils.Clamp01((distance - near) / (hazeFar - near));
        return MathUtils.Lerp(fog * fog, haze * haze, LightingConfig.FogHazeShare);
    }
}
