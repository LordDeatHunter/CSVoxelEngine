using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Support;
using VoxelEngine.Simulation.Weathering;

namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// The random tick's cell access for one frame, handed to every <see cref="IRandomTickBehavior"/>: reads
/// through a direct-mapped chunk cache (an unloaded cell reads as absent, never as air, so a behavior that
/// meets one does nothing), the frame's <see cref="Random"/>, its sky and fires (<see cref="Inputs"/>) and the
/// <see cref="Heat"/> they make, and <see cref="Replace"/>, the random
/// tick's one block-edit path, which runs the whole edit-path checklist. Owned by
/// <see cref="RandomTickManager"/>; main thread only.
/// </summary>
internal sealed class RandomTickCells
{
    private readonly ChunkCellCache _cache = new();

    // The side systems every change runs through
    private readonly DropManager _drops;
    private readonly FluidManager _fluids;
    private readonly LeafDecayManager _leafDecay;
    private readonly FallingBlockManager _falling;

    /// <summary>The draw every behavior takes its chances from (a seeded one in the tests).</summary>
    internal Random Random { get; }

    /// <summary>The heat reaching a cell (the melt reads it, and the snowfall settles nowhere it reaches).</summary>
    internal HeatField Heat { get; }

    /// <summary>This frame's sky and lit fires, set by the manager before any behavior runs.</summary>
    internal WeatheringInputs Inputs { get; set; } = WeatheringInputs.Calm;

    internal RandomTickCells(Random random, DropManager drops, FluidManager fluids, LeafDecayManager leafDecay,
        FallingBlockManager falling)
    {
        Random = random;
        Heat = new HeatField();
        _drops = drops;
        _fluids = fluids;
        _leafDecay = leafDecay;
        _falling = falling;
    }

    /// <summary>The manager this frame's reads and writes go through.</summary>
    internal ChunkManager Chunks => _cache.Chunks;

    /// <summary>Binds the frame's chunk manager and empties the chunk cache.</summary>
    internal void BeginFrame(ChunkManager chunks) => _cache.BeginFrame(chunks);

    /// <summary>Marks every chunk this frame's writes touched dirty, once each.</summary>
    internal void FlushDirty() => _cache.FlushDirty(_cache.Chunks);

    /// <summary>A world cell's id and state; false when its chunk is not loaded.</summary>
    internal bool TryGetCell(int x, int y, int z, out ushort id, out byte state) => _cache.TryGetCell(x, y, z, out id, out state);

    /// <summary>
    /// Whether the cell above (x, y, z) is loaded and its block covers this cell's top
    /// (<see cref="BlockShape.CoversCellBelow"/>). <paramref name="loaded"/> is false when the cell above is
    /// in an unloaded chunk, which a behavior must not judge from.
    /// </summary>
    internal bool IsTopCovered(int x, int y, int z, out bool loaded)
    {
        loaded = _cache.TryGetCell(x, y + 1, z, out var above, out var aboveState);
        return loaded && above != 0 && BlockShape.CoversCellBelow(above, aboveState, Chunks, x, y + 1, z);
    }

    /// <summary>
    /// Turns the loaded, breakable cell (x, y, z) into <paramref name="id"/> with <paramref name="state"/>, the
    /// random tick's only write, and runs the edit-path hooks: the raw write (saved, journaled to clients through
    /// the chunk's write hook, reported to the far LOD) remeshes the cell's chunk and those across a border it
    /// touches, or the whole light radius when the change alters light or shadow; the player-placed mark goes (the
    /// block is nature's now); the fluid next to it re-checks; the leaf decay re-derives when a leaf or tree wood
    /// is involved or the ground under a trunk changed; a falling block in the cell or above
    /// it topples; and whatever the cell held up that the new block cannot hold pops (<see cref="SupportPop"/>).
    /// No loot: the old block was not broken. False (nothing written) for an unloaded or unbreakable cell.
    /// </summary>
    internal bool Replace(int x, int y, int z, ushort id, byte state)
    {
        if (!_cache.TryGetCell(x, y, z, out var previous, out _) || BlockType.IsUnbreakable(previous)) return false;

        // The write queues the light radius itself when the swap changes light or shadow
        _cache.Write(x, y, z, id, state, remesh: true);
        var cell = new Vector3(x, y, z);
        Chunks.UnmarkPlayerPlaced(x, y, z);

        _fluids.ScheduleAround(x, y, z);
        _leafDecay.ScheduleAroundChange(Chunks, x, y, z, previous, id);
        _falling.TryTopple(Chunks, _fluids, x, y, z);
        _falling.TryTopple(Chunks, _fluids, x, y + 1, z);
        SupportPop.PopAround(_cache, _drops, cell);
        return true;
    }
}
