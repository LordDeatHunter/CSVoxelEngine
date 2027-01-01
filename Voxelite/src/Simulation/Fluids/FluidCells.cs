using System.Runtime.CompilerServices;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Simulation.Fluids;

/// <summary>The fluid tick's cell access for one frame: reads and writes through a direct-mapped chunk cache and collects the chunks the writes touch for one MarkDirty batch. Owned by <see cref="FluidManager"/>; main thread only.</summary>
internal sealed class FluidCells
{
    // The tick's own chunk cache and MarkDirty batch; never shared with the leaf decay, which
    // clears and flushes its own at its own point in World.Update
    private readonly ChunkCellCache _cache = new();

    /// <summary>The manager this frame's tick reads and writes through.</summary>
    internal ChunkManager Chunks => _cache.Chunks;

    /// <summary>Binds this frame's managers and empties the chunk cache; called by <see cref="FluidManager.Update"/> before any tick runs.</summary>
    internal void BeginFrame(ChunkManager chunks)
    {
        // The tick's helpers read through this and its chunk cache, so they need no manager
        // argument of their own
        _cache.BeginFrame(chunks);
    }

    /// <summary>Marks every chunk this frame's writes touched dirty, once each, then forgets them.</summary>
    internal void FlushDirty(ChunkManager chunks) => _cache.FlushDirty(chunks);

    /// <summary>
    /// Reads a world cell's block id and state through the tick's chunk cache. The contract
    /// matches <see cref="ChunkManager.TryGetCell"/>: false means the chunk is not loaded, and
    /// an unloaded cell must never read as air. A block fluid flows through reads as the fluid in it,
    /// or as air (<see cref="FloodedBlocks.SeeAs"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool TryGetCell(int x, int y, int z, out ushort id, out byte state)
    {
        if (!_cache.TryGetCell(x, y, z, out id, out state)) return false;
        FloodedBlocks.SeeAs(Fluid, ref id, ref state);
        return true;
    }

    /// <summary>The fluid of the cell being ticked, which decides what a block a fluid flows through is to it: air to the
    /// fluid it takes, a wall to every other (<see cref="FloodedBlocks.SeeAs"/>).</summary>
    internal ushort Fluid { get; set; }

    /// <summary>Whether a cell holds a block fluid flows through (<see cref="FloodedBlocks"/>), which a step fills or
    /// drains and never replaces.</summary>
    internal bool IsFloodable(int x, int y, int z) =>
        _cache.TryGetCell(x, y, z, out var id, out _) && FloodedBlocks.IsFloodable(id);

    /// <summary>
    /// Writes a cell's id and state with no remesh of its own, queueing the chunks whose mesh
    /// the change shows up in for the batch at the end of the tick: the cell's own chunk and the
    /// chunks across a border it touches, plus the light reach when the swap changes light (lava
    /// flowing into air or hardening into rock; water never does), once per chunk a tick
    /// (<see cref="ChunkCellCache.Write"/>). A block the fluid flows through keeps standing: it is
    /// written flooded at the level, or dry (<see cref="FloodedBlocks.TryFill"/>).
    /// </summary>
    internal void Write(int x, int y, int z, ushort id, byte state)
    {
        if (_cache.TryGetCell(x, y, z, out var held, out var heldState)
            && FloodedBlocks.TryFill(ref held, ref heldState, id, state))
            (id, state) = (held, heldState);
        _cache.Write(x, y, z, id, state, remesh: true);
    }
}
