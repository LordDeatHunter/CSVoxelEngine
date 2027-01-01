namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// What an organic sky island carries beside its form: at most one feature an island, rolled by
/// <see cref="SkyIslandFeatures.Roll"/> and built into the finished body by <see cref="SkyIslandFeatures.Build"/>, which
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

    /// <summary>A room in the rock, open at the flank, with a hanging garden and a pool in it
    /// (<see cref="Wonders.HollowCarver"/>).</summary>
    Hollow,

    /// <summary>Trees and great roots growing down from the underside (<see cref="Wonders.HangingGrove"/>).</summary>
    Grove,

    /// <summary>A pond or lake that spills over the rim in a tall fall (<see cref="Wonders.FallDigger"/>).</summary>
    Falls,

    /// <summary>One or two platforms the sky people built, hung from the underside on ropes and chains
    /// (<see cref="Wonders.Platforms.HangingPlatforms"/>).</summary>
    Platform,

    /// <summary>One wide terrace of theirs under a large island, smaller decks round it and a waystone in a shrine on it
    /// (<see cref="Wonders.Platforms.Terrace.TerraceDeck"/>).</summary>
    Terrace,
}
