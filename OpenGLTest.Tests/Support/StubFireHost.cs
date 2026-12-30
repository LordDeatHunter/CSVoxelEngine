using System.Collections.Generic;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Fire;

namespace VoxelEngine.Tests.Support;

/// <summary>A fire host that only records what the fires ask of the world: the cells burnt away (cleared from
/// <see cref="Chunks"/> when one is given) and the fuses lit.</summary>
internal sealed class StubFireHost : IFireHost
{
    public ChunkManager? Chunks { get; init; }

    public HashSet<(int X, int Y, int Z)> Protected { get; } = [];

    public List<(int X, int Y, int Z)> Burnt { get; } = [];

    public List<(int X, int Y, int Z)> Primed { get; } = [];

    public bool Protects(int x, int y, int z) => Protected.Contains((x, y, z));

    public void BurnAway(int x, int y, int z, ushort id, byte state, BurnProfile profile)
    {
        Burnt.Add((x, y, z));
        Chunks?.ChunkAt(x, y, z)?.SetBlockRaw(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask, 0, 0);
    }

    public bool Explodes(int x, int y, int z, ushort id) => BlockType.ById[id]?.Explosive != null;

    public bool Prime(int x, int y, int z, ushort id)
    {
        Primed.Add((x, y, z));
        return true;
    }
}
