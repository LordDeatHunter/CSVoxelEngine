namespace VoxelEngine.WorldGen;

/// <summary>
/// The one question everything about the insects' home asks: whether a cell lies in the underground jungle, where the
/// giant centipedes, dragonflies, spiders and wasps live in numbers (<see cref="Simulation.InsectSpawns"/>,
/// <see cref="Structures.WaspNestPlacement"/>, the spiders of <c>CaveMobManager</c>, the danger of
/// <see cref="Entities.RegionDanger"/>). Pure and thread-safe.
/// </summary>
internal static class InsectHome
{
    /// <summary>Whether the cell lies in the open space of the underground jungle. No world generates that land yet, so
    /// no cell does; the land's own rule belongs here once one does.</summary>
    internal static bool Contains(int x, int y, int z) => false;
}
