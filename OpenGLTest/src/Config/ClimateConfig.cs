namespace VoxelEngine.Config;

/// <summary>
/// Climate exposure tuning (<see cref="VoxelEngine.Player.Climate.ClimateExposure"/>, read where the world is
/// authoritative by <see cref="VoxelEngine.Player.Climate.ClimateProbe"/>): how fast the heat and cold gauges fill and
/// empty, what a full heat gauge drains and how often a full cold gauge renews the frostburn, and the shelter
/// and warmth reaches. A gauge is 0..1; "seconds" below are the time to cross it once at the base rate.
/// </summary>
public static class ClimateConfig
{
    // --- Heat (the scorchlands and charred land; hell and the volcano are the deep heat) ---

    /// <summary>Seconds an unprotected body takes to fill the heat gauge in the scorchlands.</summary>
    public const float ScorchFillSeconds = 45f;

    /// <summary>Seconds an unprotected body takes to fill the heat gauge in hell or inside the volcano.</summary>
    public const float DeepHeatFillSeconds = 20f;

    /// <summary>Seconds a full heat gauge takes to empty away from the heat (or fully cooled).</summary>
    public const float HeatCoolSeconds = 12f;

    /// <summary>Seconds a full heat gauge takes to empty while the body is in water.</summary>
    public const float HeatWaterCoolSeconds = 3f;

    /// <summary>Seconds between the heat's one-point blows once the gauge is full, in the scorchlands: about four
    /// minutes from a full pool to none, so it pushes a player out rather than killing on the spot.</summary>
    public const float ScorchDrainSeconds = 2.5f;

    /// <summary>Seconds between the heat's one-point blows once the gauge is full, in hell or the volcano: about two
    /// minutes from a full pool.</summary>
    public const float DeepHeatDrainSeconds = 1.2f;

    // --- Cold (the taiga, the frozen wasteland and snowy peaks) ---

    /// <summary>Seconds an unprotected body takes to fill the cold gauge in the taiga (and on a snowy peak).</summary>
    public const float TaigaFillSeconds = 150f;

    /// <summary>Seconds an unprotected body takes to fill the cold gauge in the frozen wasteland.</summary>
    public const float FrozenFillSeconds = 50f;

    /// <summary>Seconds a full cold gauge takes to empty out of the cold.</summary>
    public const float ColdThawSeconds = 20f;

    /// <summary>Seconds a full cold gauge takes to empty by a fire (a lit campfire or a warming block).</summary>
    public const float ColdWarmSeconds = 6f;

    /// <summary>How much faster the cold fills at night.</summary>
    public const float NightColdFactor = 1.5f;

    /// <summary>How much faster the cold fills in falling snow or rain under the open sky, at full precipitation.</summary>
    public const float PrecipitationColdFactor = 1.5f;

    /// <summary>How much faster the cold fills with the body in water.</summary>
    public const float WaterColdFactor = 3f;

    /// <summary>Seconds between renewals of the frostburn effect while the cold gauge is full; its own duration is
    /// longer, so it never lapses while the cold holds and lingers a few seconds once it lets go.</summary>
    public const float FrostburnRenewSeconds = 1f;

    // --- Where the climate reaches ---

    /// <summary>How deep under its column's terrain top an eye is sheltered from the surface climate: the caves under a
    /// cold or scorched biome are neither cold nor hot. Hell and the volcano are hot at any depth.</summary>
    public const int ShelterDepthBlocks = 12;

    /// <summary>How far, in blocks, a lit campfire's warmth reaches.</summary>
    public const int CampfireWarmRadius = 5;

    /// <summary>The farthest a warming block's own radius (<c>warms.radius</c> in its JSON) may reach; also the
    /// scan's reach.</summary>
    public const int MaxWarmRadius = 6;

    /// <summary>How many cells over the eye the roof check of a <c>warms.sheltered</c> block (a torch) looks for a
    /// solid block.</summary>
    public const int RoofScanBlocks = 6;

    /// <summary>Seconds between two scans of the body's surroundings for warmth and shelter (the biome is read every
    /// tick).</summary>
    public const float ProbeSeconds = 0.5f;

    /// <summary>How many steps a gauge travels the wire in (<c>PlayerStatus</c>); a server marks the status dirty only
    /// when a gauge crosses a step.</summary>
    public const int NetSteps = 50;

    // --- How it looks ---

    /// <summary>The strongest the frost rim or heat haze gets, at a full gauge (0..1 of the vignette's alpha).</summary>
    public const float EdgeTintStrength = 0.8f;
}
