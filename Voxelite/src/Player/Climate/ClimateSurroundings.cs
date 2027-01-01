using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Effects.Sky;

namespace VoxelEngine.Player.Climate;

/// <summary>
/// What an authoritative <see cref="World"/> hands every player's <see cref="ClimateProbe"/> (singleplayer's
/// <c>LocalPlayer</c> and the server's <c>PlayerSessions</c> read the same rule): the sky (night is the sun under the
/// horizon, the precipitation and the storm the weather's) and the lit fire cells (campfires, kilns and alloy furnaces, bloomeries, coke ovens).
/// </summary>
public static class ClimateSurroundings
{
    /// <summary>The night, precipitation and storm of <paramref name="world"/>'s clock and weather now.</summary>
    public static ClimateSky SkyOf(World world) =>
        new(DayCycle.SunDirection(world.Clock.LightingTime).Y < 0f, world.WeatherNow.Precipitation, world.WeatherNow.Storm);

    /// <summary>The lit fire cells of <paramref name="world"/>, each list live (read, never kept).</summary>
    public static IReadOnlyList<IReadOnlyList<Vector3>> FiresOf(World world) =>
        [world.Stations.Campfires.LitCells, world.Stations.Kilns.LitCells, world.Stations.Smithing.Bloomeries.LitCells, world.Stations.Smithing.CokeOvens.LitCells,
            world.Fires.HeatCells];
}
