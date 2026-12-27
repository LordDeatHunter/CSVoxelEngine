using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// The integrity sweep of the machine structures (plans/TODO.md P-21): the multiblocks whose anchor is a power block (a
/// stamp mill), which no kiln or bloomery sweep watches. Mining a cell reverts a structure through the editor, but a blast
/// clears cells without that hook, so every <see cref="PowerConfig.SweepSeconds"/> the authoritative side checks each
/// loaded anchor (<see cref="Multiblock.IsIntact"/>) and each loaded part (<see cref="Multiblock.TryResolveAnchor"/>), and
/// reverts a broken structure to its blocks (<see cref="Multiblock.Revert"/>) the way a kiln's sweep does, freezing
/// while any cell of it is unloaded. Main thread only.
/// </summary>
public sealed class MachineStructures
{
    private static BlockIdMask? _ids;
    private float _clock;

    // The anchors and parts of every multiblock whose anchor is a power block
    private static BlockIdMask Ids => _ids ??= new BlockIdMask(BlockType.Types.Values
        .Where(t => (t.Multiblock != null && t.Power != null)
                    || (t.MultiblockAnchorId != 0 && BlockType.ById[t.MultiblockAnchorId]?.Power != null))
        .Select(t => t.Id));

    /// <summary>One authoritative frame: every <see cref="PowerConfig.SweepSeconds"/>, reverts the loaded machine structures
    /// that lost a cell.</summary>
    public void Update(float deltaTime, ChunkManager chunks)
    {
        _clock -= deltaTime;
        if (_clock > 0f) return;
        _clock = PowerConfig.SweepSeconds;
        var broken = new List<(Vector3 Anchor, int Facing, BlockType Type)>();
        foreach (var (cell, id) in PaletteSweep.CellsHolding(chunks, Ids))
        {
            if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out _, out var state)) continue;
            var type = BlockType.ById[id]!;
            var anchorType = type.MultiblockAnchorId != 0 ? BlockType.ById[type.MultiblockAnchorId]! : type;
            var (ax, ay, az) = Multiblock.AnchorCellOf(anchorType, state, cell.X, cell.Y, cell.Z);
            var (anchor, facing) = (new Vector3(ax, ay, az), state & 3);
            // A part whose anchor is gone, or an anchor whose volume lost a cell (an unloaded one is no verdict)
            var resolves = Multiblock.TryResolveAnchor(chunks, cell.X, cell.Y, cell.Z, out _, out _, out _);
            if (resolves && (Multiblock.IsIntact(chunks, anchor, facing, anchorType, out var anyUnloaded) || anyUnloaded))
                continue;
            broken.Add((anchor, facing, anchorType));
        }
        foreach (var (anchor, facing, type) in broken.Distinct())
        {
            var touched = new HashSet<Vector3>();
            Multiblock.Revert(chunks, anchor, facing, type, null, touched);
            foreach (var chunkPos in touched)
                if (chunks.Chunks.TryGetValue(chunkPos, out var chunk))
                    chunk.RemeshAfterBatchEdit(chunks);
        }
    }
}
