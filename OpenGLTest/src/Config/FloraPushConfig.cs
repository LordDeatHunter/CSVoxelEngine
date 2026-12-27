namespace VoxelEngine.Config;

/// <summary>
/// Tuning of the plants that lean away from whoever walks through them (<c>Effects/Flora/</c>, uFloraPush* in
/// test-vertex.glsl and shadow-vertex.glsl).
/// </summary>
public static class FloraPushConfig
{
    /// <summary>Bodies that push at once, the nearest to the eye (const MaxFloraPushes in both shaders).</summary>
    public const int MaxBodies = 16;

    /// <summary>A body farther than this from the eye pushes nothing: its plants are a few pixels tall.</summary>
    public const float ViewBlocks = 48f;

    /// <summary>How far past its own side a body still moves a plant's stem, in blocks.</summary>
    public const float ReachBlocks = 2.2f;

    /// <summary>The gap in blocks between a body and a plant above or below it over which the push fades out.</summary>
    public const float GapFadeBlocks = 0.5f;

    /// <summary>How far the tip of a plant leans at the most, as a share of the plant's height.</summary>
    public const float LeanShare = 0.7f;

    /// <summary>How far that tip sinks, as a share of the plant's height: a leaning stem gets no longer, and a plant
    /// under a body's middle, which has no side to lean to, is trodden down.</summary>
    public const float PressShare = 0.3f;

    /// <summary>Seconds a body takes to push fully once it is there, and its plants to stand up again once it is gone.</summary>
    public const float EaseSeconds = 0.35f;

    /// <summary>A body that moves farther than this within one frame was put there: its old plants ease back, the new ones
    /// ease over.</summary>
    public const float TeleportBlocks = 4f;

    /// <summary>The half width and the height in blocks from which a body pushes fully; a smaller one pushes as much less
    /// as it is smaller, so a mouse only stirs the grass.</summary>
    public const float FullRadius = 0.3f;

    public const float FullHeight = 0.9f;

    /// <summary>The widest a body counts, in blocks from its middle.</summary>
    public const float MaxRadius = 1.5f;
}
