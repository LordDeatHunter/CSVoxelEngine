namespace VoxelEngine.Config;

/// <summary>Tuning of the temporary scene camera (<see cref="Player.Scenes.SceneCamera"/>), whatever scene it shows.</summary>
public static class SceneConfig
{
    /// <summary>Seconds to black, and from black again, at either cut.</summary>
    public const float CutSeconds = 0.35f;

    /// <summary>The share of the screen's height each black bar covers.</summary>
    public const float BarShare = 0.11f;

    /// <summary>Seconds jump is held to leave a scene early.</summary>
    public const float SkipHoldSeconds = 0.5f;
}
