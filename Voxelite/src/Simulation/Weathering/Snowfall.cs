using VoxelEngine.Content.Shapes;
using VoxelEngine.Simulation.RandomTicks;

namespace VoxelEngine.Simulation.Weathering;

/// <summary>
/// Falling snow building up, the weather draw's snowfall: a drawn column is judged with the chance
/// <see cref="WeatheringConfig.SnowSettleChance"/> times how hard it snows there (<see cref="SnowCover.SnowfallAt"/>:
/// only where the sky itself shows snow, so a warm biome never gets any and a heavier fall settles faster). Its exposed
/// top then takes one layer of <paramref name="snow"/>: a snow cell grows by one, a block top that carries snow
/// (<see cref="SnowCover.CarriesSnow"/>) gets a first layer in the air over it, and a small plant on such a top
/// (<see cref="SnowCover.BuriedBySnow"/>) is buried under a first layer in its own cell. Never past the cap
/// (<see cref="SnowCover.CapAt"/>: half a block, under the stack's solid height, so a grown layer never traps or lifts
/// a body standing in it), never more than <see cref="WeatheringConfig.SnowDriftStep"/> layers above a neighbor that
/// carries snow (a drift, not a spike) and never where heat reaches (<see cref="HeatField"/>), which would only melt it.
/// Every layer goes through <see cref="RandomTickCells.Replace"/>, the full edit path.
/// </summary>
internal sealed class Snowfall(BlockType snow, HeatField heat) : IWeatherDrawBehavior
{
    public bool Active(in WeatheringInputs inputs) => inputs.Weather.Precipitation > 0f;

    public float Chance(RandomTickCells cells, in WeatheringInputs inputs, int x, int z) =>
        WeatheringConfig.SnowSettleChance * SnowCover.SnowfallAt(cells.Chunks.ColumnSource, inputs.Weather, x, z);

    public void Visit(RandomTickCells cells, in WeatheringInputs inputs, int x, int y, int z, ushort id, byte state)
    {
        int layers;
        if (id == snow.Id)
        {
            layers = SnowShape.CountWithState(x, y, z, state, snow.StackMax);
        }
        else if (SnowCover.CarriesSnow(id, state, cells.Chunks, x, y, z))
        {
            y++;
            layers = 0;
        }
        else if (BuriesPlant(cells, x, y, z, id))
        {
            layers = 0;
        }
        else
        {
            return;
        }

        var grown = layers + 1;
        if (grown > SnowCover.CapAt(snow, x, y, z) || !WithinDrift(cells, x, y, z, grown)) return;
        if (heat.At(cells.Chunks, inputs.Fires, x, y, z) > 0f) return;
        cells.Replace(x, y, z, snow.Id, (byte)grown);
    }

    // A small plant standing on a top that carries snow
    private static bool BuriesPlant(RandomTickCells cells, int x, int y, int z, ushort id) =>
        BlockType.ById[id] is { } type && SnowCover.BuriedBySnow(type)
        && cells.TryGetCell(x, y - 1, z, out var below, out var belowState)
        && SnowCover.CarriesSnow(below, belowState, cells.Chunks, x, y - 1, z);

    // Whether no neighbor column at this height that carries snow lies more than the drift step under the grown depth
    private bool WithinDrift(RandomTickCells cells, int x, int y, int z, int grown) =>
        grown <= WeatheringConfig.SnowDriftStep
        || (Fits(cells, x + 1, y, z, grown) && Fits(cells, x - 1, y, z, grown)
            && Fits(cells, x, y, z + 1, grown) && Fits(cells, x, y, z - 1, grown));

    // A neighbor cell beside the snow: its own snow depth, or 0 over a bare block that carries snow (or a plant snow
    // buries), must be within the drift step of the grown depth. A wall, a drop or an unloaded cell is no neighbor the
    // drift follows.
    private bool Fits(RandomTickCells cells, int x, int y, int z, int grown)
    {
        if (!cells.TryGetCell(x, y, z, out var id, out var state)) return true;
        if (id == snow.Id) return grown - SnowShape.CountWithState(x, y, z, state, snow.StackMax) <= WeatheringConfig.SnowDriftStep;
        var open = id == 0 || (BlockType.ById[id] is { } plant && SnowCover.BuriedBySnow(plant));
        if (!open || !cells.TryGetCell(x, y - 1, z, out var below, out var belowState)) return true;
        return !SnowCover.CarriesSnow(below, belowState, cells.Chunks, x, y - 1, z) || grown <= WeatheringConfig.SnowDriftStep;
    }
}
