using VoxelEngine.Content.Shapes;
using VoxelEngine.Simulation.Weathering;

namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// <c>randomTick.behavior: "melt"</c>, snow and ice. Heat in reach (<see cref="HeatField"/>: a <c>warms</c> block
/// within its radius, a lit fire within <see cref="WeatheringConfig.FireMeltRadius"/>, a wall between them blocking it)
/// melts the cell with the chance of the heat, so the nearer the sooner. Snow lying where it is not cold
/// (<see cref="SnowCover.IsCold"/>: carried there, or a column the snowfall reached past the snow line) also thaws with
/// <see cref="WeatheringConfig.SunThawChance"/> while the sun is up and nothing falls on it; natural snow in the cold
/// keeps. Melting takes one layer off a stacked block (snow) and the last layer empties the cell; a <c>meltsTo</c>
/// block (ice) goes the way a broken one does, to air the fluid around may flow into, so a frozen lake or a glacier
/// never pours out a new sea. Blocks meant to stay cold (igloo bricks, permafrost, frost stone) name no melt at all.
/// </summary>
internal sealed class Melt : IRandomTickBehavior
{
    public void Tick(RandomTickCells cells, BlockType type, int x, int y, int z, byte state)
    {
        var heat = cells.Heat.At(cells.Chunks, cells.Inputs.Fires, x, y, z);
        if (heat > 0f)
        {
            if (cells.Random.NextSingle() < heat) MeltOnce(cells, type, x, y, z, state);
            return;
        }
        if (type.StackMax >= 2 && Thaws(cells, x, y, z) && cells.Random.NextSingle() < WeatheringConfig.SunThawChance)
            MeltOnce(cells, type, x, y, z, state);
    }

    // The sun is up, nothing falls on the column and it is not cold there
    private static bool Thaws(RandomTickCells cells, int x, int y, int z)
    {
        var inputs = cells.Inputs;
        var columns = cells.Chunks.ColumnSource;
        return inputs.Daylight && SnowCover.PrecipitationAt(columns, inputs.Weather, x, z) <= 0f
               && !SnowCover.IsCold(columns, x, y, z);
    }

    private static void MeltOnce(RandomTickCells cells, BlockType type, int x, int y, int z, byte state)
    {
        if (type.StackMax >= 2)
        {
            var layers = SnowShape.CountWithState(x, y, z, state, type.StackMax);
            if (layers > 1)
            {
                cells.Replace(x, y, z, type.Id, (byte)(layers - 1));
                return;
            }
        }
        cells.Replace(x, y, z, 0, 0);
    }
}
