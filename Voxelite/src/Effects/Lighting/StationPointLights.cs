using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Smithing;

namespace VoxelEngine.Effects.Lighting;

/// <summary>
/// An authoritative world's man-made point lights (<see cref="IManMadePointLights"/>): its lit campfires, kilns,
/// bloomeries and coke ovens, each read from the station that owns it.
/// </summary>
public sealed class StationPointLights(CampfireManager campfires, KilnManager kilns, SmithingStations smithing)
    : IManMadePointLights
{
    public void AppendLitCells(List<(int X, int Y, int Z)> cells)
    {
        AppendFlames(campfires.LitCells, cells);
        AppendFlames(kilns.LitCells, cells);
        AppendFlames(smithing.Bloomeries.LitCells, cells);
        AppendFlames(smithing.CokeOvens.LitCells, cells);
    }

    // A fire's light origin sits within its own cell (a campfire's cell itself, a kiln's flame under its lintel)
    private static void AppendFlames(IReadOnlyList<Vector3> flames, List<(int X, int Y, int Z)> cells)
    {
        foreach (var flame in flames)
            cells.Add(flame.BlockCell());
    }
}
