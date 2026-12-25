using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// What a world remembers of one Lost Garden (<see cref="GardenManager"/>): whether it is conquered, which is saved, and
/// the cells of its gates still to clear after that, which is not. A client holds one per garden its server told it of.
/// Main thread only.
/// </summary>
public sealed class GardenRecord
{
    internal GardenRecord(GardenSite site)
    {
        Site = site;
    }

    public GardenSite Site { get; }

    /// <summary>The record's key: the landmass cell and set of the garden's island.</summary>
    public (int CellX, int CellZ, int Set) Key => Site.Key;

    /// <summary>Whether its boss has died: every block of it is mineable and it may be built in from then on.</summary>
    public bool Conquered { get; internal set; }

    /// <summary>The gate cells still to clear after the conquest, each with the block it held.</summary>
    internal List<(int X, int Y, int Z, ushort Block)> GatesLeft { get; } = [];
}
