using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// The state byte a cell travels with. An untouched pebble pile (state 0) takes its stone count and its obsidian from
/// seed-keyed hashes (<see cref="PebbleGenerator.CountAt"/>, <see cref="PebbleGenerator.ObsidianCountWithState"/>),
/// which a client cannot compute (it never applies the server's seed), so the server sends such a cell as the explicit
/// pile it is (<see cref="PebbleGenerator.StateFor"/>): every client then draws, picks up and predicts the same
/// stones the server counts. An untouched snow cell (state 0) draws its natural depth from the seed-keyed climate
/// (<see cref="SnowGenerator.DepthAt"/>), so it goes out as that explicit depth, kept below the stack's solid count so its
/// collision (<see cref="BlockType.IsSolidCell"/>, false for a bare cell) stays the server's. The server's own cell keeps
/// its 0. GL-free; any thread.
/// </summary>
internal static class WireCellState
{
    /// <summary>The state the cell (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) holding
    /// <paramref name="id"/> with <paramref name="state"/> goes out with.</summary>
    public static byte Resolve(int x, int y, int z, ushort id, byte state)
    {
        if (state != 0 || !NeedsResolve(id)) return state;
        var pile = BlockType.ById[id]!;
        if (pile.Renderer == BlockRenderer.SnowLayers)
        {
            var solidAt = BlockType.StackSolidStateById[id];
            var cap = solidAt > 1 ? System.Math.Min(pile.StackMax, solidAt - 1) : pile.StackMax;
            return (byte)System.Math.Clamp(SnowGenerator.DepthAt(x, z, y), 1, System.Math.Max(1, cap));
        }
        var max = pile.StackMax >= 2 ? pile.StackMax : 3;
        var total = System.Math.Clamp(PebbleGenerator.CountAt(x, z), 1, max);
        var obsidian = pile.HasPileSecondary ? System.Math.Min(PebbleGenerator.ObsidianCountWithState(x, z, 0, max), total) : 0;
        return PebbleGenerator.StateFor(total, obsidian);
    }

    /// <summary>
    /// <paramref name="snapshot"/> of the chunk at chunk coordinates (<paramref name="cx"/>, <paramref name="cy"/>,
    /// <paramref name="cz"/>) as it goes out: the same snapshot when no cell needs resolving (most chunks: none of its
    /// ids is a pebble pile or snow), else one sharing its blocks with every untouched pile's and snow cell's state filled in.
    /// </summary>
    public static ChunkSnapshot ResolveChunk(ChunkSnapshot snapshot, int cx, int cy, int cz)
    {
        var storage = snapshot.Storage;
        var any = false;
        foreach (var id in storage.IdSpan)
        {
            if (!NeedsResolve(id)) continue;
            any = true;
            break;
        }
        if (!any) return snapshot;

        var state = snapshot.State is { } own ? (byte[])own.Clone() : new byte[Chunk.BlockCount];
        int x0 = cx * Chunk.Size, y0 = cy * Chunk.Size, z0 = cz * Chunk.Size;
        for (var i = 0; i < Chunk.BlockCount; i++)
        {
            if (state[i] != 0) continue;
            var id = storage.Get(i);
            if (!NeedsResolve(id)) continue;
            var local = Chunk.LocalOfIdx(i);
            state[i] = Resolve(x0 + (int)local.X, y0 + (int)local.Y, z0 + (int)local.Z, id, 0);
        }
        return new ChunkSnapshot(storage, state, snapshot.PlayerPlaced);
    }

    private static bool NeedsResolve(ushort id) =>
        BlockType.ById[id] is { Renderer: BlockRenderer.Pebbles or BlockRenderer.SnowLayers };
}
