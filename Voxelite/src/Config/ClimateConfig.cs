namespace VoxelEngine.Config;

/// <summary>
/// Climate exposure tuning (<see cref="VoxelEngine.Player.Climate.ClimateExposure"/>, read where the world is
/// authoritative by <see cref="VoxelEngine.Player.Climate.ClimateProbe"/>): how fast the heat and cold gauges fill and
/// empty, where they start to hurt and how hard, how the cold slows a body, the shelter and warmth reaches, and how the
/// frost crystals grow on screen. A gauge is 0..1; "seconds" below are the time to cross it once at the base rate.
/// </summary>
public static class ClimateConfig
{
    /// <summary>The gauge from which the heat drains and the cold hits; below it a gauge only shows (the haze, the
    /// crystals). The gauges keep filling past it to full, where the cold hits hardest.</summary>
    public const float HurtThreshold = 0.7f;

    // --- Heat (the scorchlands and charred land; hell and the volcano are the deep heat) ---

    /// <summary>Seconds an unprotected body takes to fill the heat gauge in the scorchlands.</summary>
    public const float ScorchFillSeconds = 35f;

    /// <summary>Seconds an unprotected body takes to fill the heat gauge in hell or inside the volcano.</summary>
    public const float DeepHeatFillSeconds = 16f;

    /// <summary>How much faster the heat fills in a full storm under the open sky.</summary>
    public const float StormHeatFactor = 1.75f;

    /// <summary>Seconds a full heat gauge takes to empty away from the heat (or fully cooled).</summary>
    public const float HeatCoolSeconds = 12f;

    /// <summary>Seconds a full heat gauge takes to empty while the body is in water.</summary>
    public const float HeatWaterCoolSeconds = 3f;

    /// <summary>Seconds between the heat's one-point blows from <see cref="HurtThreshold"/> on, in the scorchlands:
    /// about four minutes from a full pool to none, so it pushes a player out rather than killing on the spot.</summary>
    public const float ScorchDrainSeconds = 2.5f;

    /// <summary>Seconds between the heat's one-point blows from <see cref="HurtThreshold"/> on, in hell or the
    /// volcano: about two minutes from a full pool.</summary>
    public const float DeepHeatDrainSeconds = 1.2f;

    // --- Cold (the taiga, the frozen wasteland and snowy peaks) ---

    /// <summary>Seconds the taiga's cold (and a snowy peak's) would take to fill the whole gauge of an unprotected body;
    /// it stops short of that, at <see cref="TaigaCalmCeiling"/> to <see cref="TaigaCeiling"/>.</summary>
    public const float TaigaFillSeconds = 130f;

    /// <summary>How far the taiga's cold fills the gauge on a calm, dry day or in its caves: under
    /// <see cref="HurtThreshold"/>, so it shows and slows but never hits. What makes the cold worse (night, snow, a storm,
    /// water: <c>ClimateExposure.ColdFactor</c>) raises it by as much, at most to <see cref="TaigaCeiling"/>.</summary>
    public const float TaigaCalmCeiling = 0.6f;

    /// <summary>The most the taiga's cold ever fills the gauge: past the threshold, but short of the full gauge's
    /// quick hits, which only the frozen wasteland reaches.</summary>
    public const float TaigaCeiling = 0.85f;

    /// <summary>Seconds an unprotected body takes to fill the cold gauge in the frozen wasteland.</summary>
    public const float FrozenFillSeconds = 38f;

    /// <summary>Seconds a full cold gauge takes to empty out of the cold.</summary>
    public const float ColdThawSeconds = 20f;

    /// <summary>Seconds a full cold gauge takes to empty by a fire (a lit campfire or a warming block).</summary>
    public const float ColdWarmSeconds = 6f;

    /// <summary>How long a body that climbs out of hot water (water a <c>heatsWater</c> block keeps hot, a hot spring's
    /// sulfur; in it the body is warmed as by a fire, worn warmth or none) stays warm: for this many seconds after the dip
    /// the cold gauge keeps thawing, so a soak carries a player a little way across the frozen wasteland, then the cold
    /// takes over again (and fills faster while the body is wet in falling snow, as ever).</summary>
    public const float HotWaterAfterglowSeconds = 15f;

    /// <summary>How much faster the cold fills at night.</summary>
    public const float NightColdFactor = 1.5f;

    /// <summary>How much faster the cold fills in falling snow or rain under the open sky, at full precipitation.</summary>
    public const float PrecipitationColdFactor = 1.5f;

    /// <summary>How much faster still the cold fills in a full storm under the open sky, on top of its snow.</summary>
    public const float StormColdFactor = 1.5f;

    /// <summary>How much faster the cold fills with the body in water.</summary>
    public const float WaterColdFactor = 3f;

    /// <summary>Health one of the cold's hits takes (armor does not soften it).</summary>
    public const int ColdHitDamage = 2;

    /// <summary>Seconds between the cold's hits with the gauge at <see cref="HurtThreshold"/>: rare at first.</summary>
    public const float ColdHitSecondsAtThreshold = 6f;

    /// <summary>Seconds between the cold's hits with the gauge full: about a point a second.</summary>
    public const float ColdHitSecondsAtFull = 2f;

    /// <summary>The walk-speed factor of a full cold gauge; it eases in from 1 as the crystals grow
    /// (<see cref="VoxelEngine.Player.Climate.ClimateTint.Frost"/>), so the body stiffens gradually.</summary>
    public const float ColdMoveFactorAtFull = 0.55f;

    /// <summary>The share of a frost mob's chill (<c>ClimateExposure.Chill</c>: a yeti's roar, a frost wisp) that gets
    /// through even full warmth: warm clothes soften it, they never cancel it.</summary>
    public const float ChillFloorShare = 0.4f;

    // --- Where the climate reaches ---

    /// <summary>How deep under its column's terrain top an eye is out of the sky's reach: night, snow and storms no
    /// longer make the climate worse there, and a <c>warms.sheltered</c> block (a torch) warms as under a roof. The
    /// biome's own heat or cold goes all the way down; only a snowy peak's altitude cold stops here.</summary>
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

    /// <summary>The strongest the heat haze gets, at a full gauge (0..1 of the vignette's alpha).</summary>
    public const float EdgeTintStrength = 0.8f;

    /// <summary>The cold gauge at which the frost crystals start to grow in from the screen's border.</summary>
    public const float FrostVisibleFrom = 0.25f;

    /// <summary>The exponent of the crystals' growth over the rest of the gauge: slow at first, faster near the end.</summary>
    public const float FrostCurveExponent = 1.4f;

    /// <summary>Seconds the shown gauge takes to settle on the real one (the client's comes in
    /// <see cref="NetSteps"/> steps; this smooths them).</summary>
    public const float FrostSmoothSeconds = 0.35f;

    /// <summary>The most the shown cold gauge falls per second, so the crystals always melt back rather than vanish
    /// (a respawn, a teleport out of the cold).</summary>
    public const float FrostMeltPerSecond = 0.3f;

    /// <summary>Seconds a cold hit's red flash on the crystals takes to fade.</summary>
    public const float FrostFlashSeconds = 0.45f;

    /// <summary>The cold gauge the crystals show for the frostburn effect (a frost spell or a frost mob's bite) with
    /// no cold around: a faint rim.</summary>
    public const float FrostEffectGauge = 0.5f;
}
