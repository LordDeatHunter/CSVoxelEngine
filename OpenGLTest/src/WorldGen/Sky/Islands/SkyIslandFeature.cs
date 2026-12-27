namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// What an organic sky island carries beside its form: at most one feature an island, rolled by
/// <see cref="SkyIslandFeatures.Roll"/> and built into the finished body by <see cref="SkyIslandFeatures.Apply"/>, which
/// may refuse it. A new feature is a value here, its share in the roll and its case in the build.
/// </summary>
public enum SkyIslandFeature
{
    /// <summary>Plain land.</summary>
    None,

    /// <summary>A lake in a basin its shore stands over all round.</summary>
    Lake,

    /// <summary>An apple orchard round a square pool (<see cref="SkyOrchards"/>).</summary>
    Orchard,
}
