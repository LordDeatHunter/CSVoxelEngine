using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// What a world remembers of one Lost Garden (<see cref="GardenManager"/>): how far it was played and whether it is
/// conquered, which are saved, and the cells of its opened gates still to clear, which are not. A client holds one per
/// garden its server told it of.
/// Main thread only.
/// </summary>
public sealed class GardenRecord
{
    internal GardenRecord(GardenSite site)
    {
        Site = site;
        Progress = new GardenProgress(site.Layout);
    }

    public GardenSite Site { get; }

    /// <summary>The record's key: the landmass cell and set of the garden's island.</summary>
    public (int CellX, int CellZ, int Set) Key => Site.Key;

    /// <summary>The rooms finished, the keys on the rings and the gates opened so far.</summary>
    public GardenProgress Progress { get; }

    /// <summary>Whether its boss has died: every block of it is mineable and it may be built in from then on.</summary>
    public bool Conquered { get; internal set; }

    /// <summary>The cells of opened gates still to clear, each with the block it held.</summary>
    internal List<(int X, int Y, int Z, ushort Block)> GatesLeft { get; } = [];
}
