using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Simulation.Fire;

/// <summary>
/// What a fire does to the world beyond its own set of burning cells, supplied by the authoritative
/// <see cref="World"/> (<see cref="WorldFireHost"/>): taking a burnt block out through the break path and lighting a
/// fuse it reached.
/// </summary>
public interface IFireHost
{
    /// <summary>Whether the cell is spoken for by something with fire rules of its own (a log of a lit charcoal
    /// pile), which no block fire may light.</summary>
    bool Protects(int x, int y, int z);

    /// <summary>Removes the burnt-through block <paramref name="id"/> at the cell as a break would, with every hook
    /// (what it held up falls, pops or decays, what it holds spills), leaving ash by <paramref name="profile"/>
    /// instead of its loot.</summary>
    void BurnAway(int x, int y, int z, ushort id, byte state, BurnProfile profile);

    /// <summary>Whether the block <paramref name="id"/> at the cell goes off when a flame reaches it.</summary>
    bool Explodes(int x, int y, int z, ushort id);

    /// <summary>Lights the fuse of the block at the cell that <see cref="Explodes"/>; false when it did not prime.</summary>
    bool Prime(int x, int y, int z, ushort id);
}
