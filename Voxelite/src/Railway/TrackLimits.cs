namespace VoxelEngine.Railway;

/// <summary>
/// The rules a span has to keep to be laid, read from <c>assets/data/railway/track.json</c> (<see cref="TrackLimitsLoader"/>):
/// its longest length, its tightest turn as a radius, its steepest grade (rise over run), the longest stretch it may
/// bridge over nothing, how far below its bed the ground may lie and still hold it up, and the blocks of length one
/// rail lays. GL-free.
/// </summary>
public sealed record TrackLimits(
    float MaxSpanBlocks,
    float MinRadiusBlocks,
    float MaxGrade,
    float MaxBridgeBlocks,
    int SupportDepth,
    float BlocksPerRail,
    float MinSpanBlocks = 2f)
{
    /// <summary>The limits a run without content uses (tests that build a graph by hand).</summary>
    public static TrackLimits Default { get; } = new(32f, 5f, 0.5f, 4f, 2, 1f);

    /// <summary>The limits loaded with the content; <see cref="Default"/> until then.</summary>
    public static TrackLimits Current { get; internal set; } = Default;

    /// <summary>The rails a span of <paramref name="length"/> blocks takes: one per <see cref="BlocksPerRail"/>, at least one.</summary>
    public int RailsFor(float length) => System.Math.Max(1, (int)System.MathF.Ceiling(length / BlocksPerRail - 1e-3f));
}
