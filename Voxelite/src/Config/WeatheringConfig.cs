namespace VoxelEngine.Config;

/// <summary>
/// What the weather and heat do to the blocks (<c>Simulation/Weathering</c>): how fast falling snow settles and builds up
/// on exposed column tops (<c>Snowfall</c>, drawn by <c>WeatherDraw</c>), how high it may pile, and how heat and a warm
/// sun take it and ice away again (<c>Melt</c>, a random tick, reading <c>HeatField</c>).
/// </summary>
public static class WeatheringConfig
{
    // --- The weather draw (WeatherDraw): every SimulationConfig.RandomTickSeconds it visits every loaded chunk column
    // within SimulationConfig.RandomTickChunkRadius chunks of a player, a stretch each frame like the random tick, and
    // draws ColumnDrawsPerChunkColumn random columns of each, whose exposed top a weather behavior then judges.

    /// <summary>Random columns drawn in each chunk column per pass of the weather draw.</summary>
    public const int ColumnDrawsPerChunkColumn = 1;

    // --- Snowfall: a drawn column under full snow (LocalWeather.Snow 1) takes a layer with SnowSettleChance, so one
    // column of a chunk column's 256 settles about every 256 * RandomTickSeconds / SnowSettleChance seconds: about one
    // layer per column every 4 minutes, a first dusting on a third of the ground in two minutes and two or three layers
    // over a whole spell (WeatherConfig.SpellSeconds). Lighter snow settles in proportion.

    /// <summary>The chance a drawn column under full snow takes a layer.</summary>
    public const float SnowSettleChance = 0.25f;

    /// <summary>The deepest falling snow builds a column, in layers (the snow block holds 16, solid at 16): half a
    /// block, so doors, paths and farms stay usable. Where worldgen lays a deeper drift that depth is the cap.</summary>
    public const int SnowfallMaxLayers = 8;

    /// <summary>How many layers deeper than any of its four neighbors that carry snow a column may grow, so a snowfall
    /// drifts smoothly instead of building spikes.</summary>
    public const int SnowDriftStep = 2;

    // --- Melting (Melt, the snow's and the ice's random tick)

    /// <summary>How far a lit fire cell (a campfire, a kiln, an alloy furnace or boiler, a bloomery) melts snow and
    /// ice, in blocks: a warming block's own reach is its <c>warms.radius</c>.</summary>
    public const int FireMeltRadius = 4;

    /// <summary>The chance a random tick takes one layer off snow lying where it is not cold, in the sun and with
    /// nothing falling (about one layer every six minutes); natural snow in the cold never thaws.</summary>
    public const float SunThawChance = 0.25f;
}
