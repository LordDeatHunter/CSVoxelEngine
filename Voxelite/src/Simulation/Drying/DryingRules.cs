using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Fire;
using VoxelEngine.Simulation.Weathering;
using VoxelEngine.Weather;

namespace VoxelEngine.Simulation.Drying;

/// <summary>
/// The drying rack's rules, GL-free: a thing that has its catalyst dries while the rack stands in the open and nothing falls
/// on it, each peg on its own clock, and waits otherwise; nothing is ever lost to a pause. No rain falls over the clouds, so a rack on a sky
/// island dries in any weather.
/// </summary>
public static class DryingRules
{
    /// <summary>What the air at the rack in the cell does (<see cref="DryingAir"/>).</summary>
    public static DryingAir AirAt(ChunkManager chunks, in WeatherState weather, int x, int y, int z)
    {
        if (!Roofs.IsOpen(chunks, x, y, z, DryingConfig.RoofSearch)) return DryingAir.Roofed;
        return y < WorldGenerationConfig.CloudSlabBottomY && FireRules.RainAt(chunks.ColumnSource, weather, x, z).Rain > 0f
            ? DryingAir.Wet
            : DryingAir.Dry;
    }

    /// <summary>Dries everything started on the rack for <paramref name="deltaTime"/> seconds of dry air.</summary>
    public static void Step(RackState rack, float deltaTime)
    {
        if (deltaTime <= 0f) return;
        for (var i = 0; i < rack.Pegs.Length; i++)
            if (rack.IsStarted(i) && !rack.IsDry(i))
                rack.Pegs[i] = rack.Pegs[i] with { Seconds = rack.Pegs[i].Seconds + deltaTime };
    }
}
